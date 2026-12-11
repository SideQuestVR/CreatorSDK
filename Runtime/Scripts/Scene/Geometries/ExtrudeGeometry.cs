using System;
using System.Collections.Generic;
using UnityEngine;

namespace BS
{
    /// <summary>
    /// Ported from three.js ExtrudeGeometry - a 2D shape given depth along Z, with caps at both
    /// ends. Handedness is handled once by ConvertToUnityHandedness.
    ///
    /// Caps and walls do not share vertices. A cap is flat and is shaded flat; a wall is smooth
    /// along the outline's curves and has a hard edge at each of its corners. Sharing them, as
    /// this once did, bent every cap normal towards the walls: a flat face shaded like a pillow.
    /// Texture coordinates are in metres, as three.js's are: a cap's are its outline's x and y,
    /// a wall's run along the outline and along the extrusion, so a texture is not smeared down
    /// the walls and a wall can be laid out in a lightmap as the strip it is.
    ///
    /// Bevelling is not implemented. three.js's bevel offsets each contour inward with mitre
    /// handling for reflex vertices and is the fiddliest part of the whole port, so it is
    /// deliberately left out rather than shipped half-right - <see cref="ExtrudeGeometry"/>
    /// callers get a flat extrusion and the bevel fields are absent from the component, so the
    /// wire contract does not promise something the mesh does not do.
    /// </summary>
    public class ExtrudeGeometry : Geometry
    {
        public ExtrudeGeometry(Shape shape, float depth = 1, int steps = 1, int curveSegments = 12, Curve extrudePath = null)
        {
            indices = new List<int>();
            vertices = new List<Vector3>();
            normals = new List<Vector3>();
            uvs = new List<Vector2>();

            if (shape == null)
            {
                return;
            }

            steps = Math.Max(1, steps);

            AddShape(shape, depth, steps, curveSegments, extrudePath);

            ConvertToUnityHandedness();
            Recentre();
        }

        void AddShape(Shape shape, float depth, int steps, int curveSegments, Curve extrudePath)
        {
            shape.ExtractPoints(curveSegments, out var outline, out var holes);

            // three.js normalises the outline counter-clockwise and holes clockwise before
            // triangulating, so a shape authored either way extrudes the same.
            if (ShapeUtils.IsClockWise(outline))
            {
                outline.Reverse();
            }

            for (int h = 0; h < holes.Count; h++)
            {
                if (!ShapeUtils.IsClockWise(holes[h]))
                {
                    holes[h].Reverse();
                }
            }

            var faces = ShapeUtils.TriangulateShape(outline, holes);

            // one flat vertex list: outline first, then each hole in order
            var contour = new List<Vector2>(outline);
            foreach (var hole in holes)
            {
                contour.AddRange(hole);
            }

            int vlen = contour.Count;

            // If an extrude path is given the shape is swept along it using rotation-minimising
            // frames; otherwise it is a straight push along Z.
            List<Vector3> spine = null;
            List<Vector3> spineNormals = null;
            List<Vector3> spineBinormals = null;

            if (extrudePath != null)
            {
                spine = extrudePath.GetSpacedPoints(steps);
                extrudePath.ComputeFrenetFrames(steps, false, out _, out spineNormals, out spineBinormals);
            }

            // How far along the extrusion each layer is, for the walls' texture coordinates.
            var along = new float[steps + 1];
            for (int s = 1; s <= steps; s++)
            {
                along[s] = extrudePath != null
                    ? along[s - 1] + (spine[s] - spine[s - 1]).magnitude
                    : depth * s / steps;
            }

            Vector3 Place(Vector2 p, int s)
            {
                if (extrudePath != null)
                {
                    var pos = spine[s];
                    var n = spineNormals[s] * p.x;
                    var b = spineBinormals[s] * p.y;
                    return new Vector3(pos.x + n.x + b.x, pos.y + n.y + b.y, pos.z + n.z + b.z);
                }

                return new Vector3(p.x, p.y, depth * s / steps);
            }

            // ---- caps ----
            // front cap faces -Z, back cap faces +Z, so the front is wound in reverse.
            for (int end = 0; end < 2; end++)
            {
                int first = vertices.Count;
                for (int i = 0; i < vlen; i++)
                {
                    vertices.Add(Place(contour[i], end == 0 ? 0 : steps));
                    uvs.Add(contour[i]);
                    normals.Add(Vector3.zero); // replaced below
                }

                foreach (var f in faces)
                {
                    indices.Add(first + f);
                }
                ChartFlat(first, vlen);
                if (end == 0)
                {
                    ReverseLastTriangles(faces.Count);
                }
            }

            // ---- walls ----
            var seams = new List<int>();
            AddWalls(outline, steps, along, Place, seams);

            foreach (var hole in holes)
            {
                AddWalls(hole, steps, along, Place, seams);
            }

            RecomputeSmoothNormals();

            // The two columns where a smooth wall closes on itself are one line of the surface.
            for (int i = 0; i + 1 < seams.Count; i += 2)
            {
                var joined = normals[seams[i]] + normals[seams[i + 1]];
                if (joined.sqrMagnitude > 1e-12f)
                {
                    normals[seams[i]] = normals[seams[i + 1]] = joined.normalized;
                }
            }
        }

        /// <summary>Flips the winding of the last <paramref name="count"/> indices.</summary>
        void ReverseLastTriangles(int count)
        {
            int start = indices.Count - count;
            for (int i = start; i + 2 < indices.Count; i += 3)
            {
                int first = indices[i];
                indices[i] = indices[i + 2];
                indices[i + 2] = first;
            }
        }

        /// <summary>A corner of the outline turning more than this gets a hard edge up the wall.</summary>
        const float SharpCornerDegrees = 30f;

        /// <summary>
        /// Quads joining consecutive layers around one closed contour. A column of vertices is
        /// shared by the quads on both sides of it where the outline runs smoothly, and doubled
        /// at a sharp corner and where the contour closes (two texture coordinates meet there).
        /// <paramref name="seams"/> gets the vertex pairs of a smooth closing, for their normals.
        /// </summary>
        void AddWalls(List<Vector2> points, int steps, float[] along, Func<Vector2, int, Vector3> place, List<int> seams)
        {
            int count = points.Count;
            if (count < 2)
            {
                return;
            }

            float cosSharp = Mathf.Cos(SharpCornerDegrees * Mathf.Deg2Rad);
            bool Sharp(int i)
            {
                var before = (points[i] - points[(i + count - 1) % count]).normalized;
                var after = (points[(i + 1) % count] - points[i]).normalized;
                return Vector2.Dot(before, after) < cosSharp;
            }

            var columnPoint = new List<int>();
            var columnAt = new List<float>();
            var from = new int[count];
            var to = new int[count];
            float at = 0;
            var runStarts = new List<int>();

            for (int e = 0; e < count; e++)
            {
                int j = (e + 1) % count;

                if (e > 0 && !Sharp(e))
                {
                    from[e] = to[e - 1];
                }
                else
                {
                    runStarts.Add(columnPoint.Count);
                    from[e] = columnPoint.Count;
                    columnPoint.Add(e);
                    columnAt.Add(at);
                }

                at += (points[j] - points[e]).magnitude;
                to[e] = columnPoint.Count;
                columnPoint.Add(j);
                columnAt.Add(at);
            }

            int first = vertices.Count;
            int columns = columnPoint.Count;

            for (int s = 0; s <= steps; s++)
            {
                for (int c = 0; c < columns; c++)
                {
                    vertices.Add(place(points[columnPoint[c]], s));
                    uvs.Add(new Vector2(columnAt[c], along[s]));
                    normals.Add(Vector3.zero); // replaced by the caller
                }
            }

            // One lightmap chart per run of columns between sharp corners, so the lighting break at a corner
            // falls on a chart border. Its rows are the outline at each step.
            for (int r = 0; r < runStarts.Count; r++)
            {
                int start = runStarts[r], end = r + 1 < runStarts.Count ? runStarts[r + 1] : columns;
                ChartGrid(first + start, end - start, 1, steps + 1, columns);
            }

            for (int s = 0; s < steps; s++)
            {
                for (int e = 0; e < count; e++)
                {
                    int a = first + s * columns + from[e];
                    int b = first + s * columns + to[e];
                    int c = first + (s + 1) * columns + to[e];
                    int d = first + (s + 1) * columns + from[e];

                    indices.Add(a);
                    indices.Add(b);
                    indices.Add(d);

                    indices.Add(b);
                    indices.Add(c);
                    indices.Add(d);
                }
            }

            if (!Sharp(0))
            {
                for (int s = 0; s <= steps; s++)
                {
                    seams.Add(first + s * columns + from[0]);
                    seams.Add(first + s * columns + to[count - 1]);
                }
            }
        }

    }
}
