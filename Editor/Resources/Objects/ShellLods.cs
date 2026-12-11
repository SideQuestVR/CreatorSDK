using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Collections;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace BS.SDKEditor.Objects
{
    /// <summary>
    /// Far LODs from one closed shell instead of the reduced parts: the mesh is filled as a volume, its outside surface taken
    /// (surface nets), smoothed and snapped back onto the mesh, then reduced by quadric edge collapses. No loose shards or holes, about half the
    /// triangles. Each shell triangle draws one colour: all its corners take the atlas UV under its middle. Skin weights come
    /// from the nearest part of the mesh; blend shapes leave it be.
    /// </summary>
    internal static class ShellLods
    {
        /// <summary>LOD levels under this many triangles get the shell.</summary>
        const int MostTriangles = 3000;

        /// <summary>Voxels along the avatar's height per square root of the level's triangles: coarser for fewer, so thin parts merge.</summary>
        const float VoxelsPerRoot = 2.8f;

        /// <summary>
        /// Replaces <paramref name="mesh"/>'s far levels (under <see cref="MostTriangles"/>, never LOD 0) with the shell, each
        /// at half the triangles the level had. Returns how many levels changed.
        /// </summary>
        internal static int Apply(Mesh mesh)
        {
            if (mesh == null || mesh.lodCount < 2) return 0;
            var levels = mesh.lodCount;
            var lodTriangles = Enumerable.Range(0, levels).Select(l => Enumerable.Range(0, mesh.subMeshCount).Sum(s => (int)mesh.GetLod(s, l).indexCount / 3)).ToArray();
            var first = Array.FindIndex(lodTriangles, t => t < MostTriangles);
            if (first < 1) return 0;

            // Every part's index ranges, as absolute vertex indices.
            int[] all;
            using (var data = Mesh.AcquireReadOnlyMeshData(mesh))
                all = mesh.indexFormat == IndexFormat.UInt32 ? data[0].GetIndexData<int>().ToArray() : data[0].GetIndexData<ushort>().Select(i => (int)i).ToArray();
            int[] Range(int sub, int lod)
            {
                var range = mesh.GetLod(sub, lod);
                var start = (int)mesh.GetIndexStart(sub) + (int)range.indexStart;
                var baseVertex = (int)mesh.GetBaseVertex(sub);
                var result = new int[range.indexCount];
                for (var i = 0; i < result.Length; i++) result[i] = all[start + i] + baseVertex;
                return result;
            }
            // The shell goes in the part with the most detail (the solid one after a full bake); its atlas gives the colours.
            var main = Enumerable.Range(0, mesh.subMeshCount).OrderByDescending(s => mesh.GetLod(s, 0).indexCount).First();

            var positions = mesh.vertices;
            var uvs = new List<Vector2>();
            mesh.GetUVs(0, uvs);
            var source = new List<int>();
            var mainSource = new List<int>();
            for (var s = 0; s < mesh.subMeshCount; s++)
            {
                var tris = Range(s, 0);
                source.AddRange(tris);
                if (s == main) mainSource.AddRange(tris);
            }

            var everything = new TriangleFinder(positions, source.ToArray(), Mathf.Max(mesh.bounds.size.y, 0.1f) / 48f);
            // The new vertices: each shell triangle its own three, one colour.
            var oldCount = positions.Length;
            var addPositions = new List<Vector3>();
            var addNormals = new List<Vector3>();
            var addUvs = new List<Vector2>();
            var addWeightsFrom = new List<int>();
            var levelIndices = new List<int[]>();
            for (var lod = first; lod < levels; lod++)
            {
                var target = Math.Max(12, lodTriangles[lod] / 2);
                var shell = Shell(positions, source.ToArray(), Mathf.Clamp(Mathf.RoundToInt(Mathf.Sqrt(target) * VoxelsPerRoot), 16, 128), out var cell);
                if (shell.triangles.Length == 0) return 0;
                var coloured = uvs.Count == positions.Length ? new TriangleFinder(positions, mainSource.ToArray(), cell * 2f) : null;

                // Snapped back onto the mesh, so it keeps the shape the voxels rounded off.
                var shellWeights = new int[shell.positions.Length];
                for (var v = 0; v < shell.positions.Length; v++)
                {
                    if (!everything.Closest(shell.positions[v], cell * 3f, out var on, out var tri, out var bary)) { shellWeights[v] = -1; continue; }
                    if ((on - shell.positions[v]).magnitude < cell * 1.5f) shell.positions[v] = on;
                    shellWeights[v] = source[tri * 3 + (bary.x >= bary.y && bary.x >= bary.z ? 0 : bary.y >= bary.z ? 1 : 2)];
                }

                // Reduced as a clean, closed surface by edge collapses (quadric error, as Blender's Decimate › Collapse).
                var (at, tris) = Quadrics.Reduce(shell.positions, shell.triangles, new[] { target })[0];
                var normals = new Vector3[at.Length];
                // Weights from where each vertex ended up, not where it started: a collapsed vertex can travel to another limb.
                var weightsFrom = new Dictionary<int, int>();
                foreach (var v in tris)
                    if (!weightsFrom.ContainsKey(v))
                    {
                        var from = shellWeights[v];
                        if (everything.Closest(at[v], cell * 12f, out _, out var near, out var w))
                            from = source[near * 3 + (w.x >= w.y && w.x >= w.z ? 0 : w.y >= w.z ? 1 : 2)];
                        weightsFrom[v] = from;
                    }
                for (var t = 0; t < tris.Length; t += 3)
                {
                    var n = Vector3.Cross(at[tris[t + 1]] - at[tris[t]], at[tris[t + 2]] - at[tris[t]]);
                    normals[tris[t]] += n; normals[tris[t + 1]] += n; normals[tris[t + 2]] += n;
                }
                var indices = new int[tris.Length];
                for (var t = 0; t < tris.Length; t += 3)
                {
                    // The colour just outside the triangle: the clothes, not the skin under them.
                    var face = Vector3.Cross(at[tris[t + 1]] - at[tris[t]], at[tris[t + 2]] - at[tris[t]]).normalized;
                    var middle = (at[tris[t]] + at[tris[t + 1]] + at[tris[t + 2]]) / 3f + face * cell;
                    var uv = Vector2.zero;
                    if (coloured != null && coloured.Closest(middle, cell * 6f, out _, out var tri, out var bary))
                        uv = uvs[mainSource[tri * 3]] * bary.x + uvs[mainSource[tri * 3 + 1]] * bary.y + uvs[mainSource[tri * 3 + 2]] * bary.z;
                    for (var c = 0; c < 3; c++)
                    {
                        var v = tris[t + c];
                        indices[t + c] = oldCount + addPositions.Count;
                        addPositions.Add(at[v]);
                        addNormals.Add(normals[v].normalized);
                        addUvs.Add(uv);
                        addWeightsFrom.Add(weightsFrom[v]);
                    }
                }
                levelIndices.Add(indices);
            }

            Append(mesh, addPositions, addNormals, addUvs, addWeightsFrom);

            // The index buffer again: each part's levels in order, the main part's far ones now the shell's.
            var parts = new List<List<int[]>>();
            for (var s = 0; s < mesh.subMeshCount; s++)
                parts.Add(Enumerable.Range(0, levels).Select(l => s == main && l >= first ? levelIndices[l - first] : Range(s, l)).ToList());
            SetLevels(mesh, parts);
            return levels - first;
        }

        /// <summary>Every part's index list per LOD level ([part][level]), as absolute vertex indices.</summary>
        internal static List<List<int[]>> Levels(Mesh mesh)
        {
            int[] all;
            using (var data = Mesh.AcquireReadOnlyMeshData(mesh))
                all = mesh.indexFormat == IndexFormat.UInt32 ? data[0].GetIndexData<int>().ToArray() : data[0].GetIndexData<ushort>().Select(i => (int)i).ToArray();
            var parts = new List<List<int[]>>();
            for (var s = 0; s < mesh.subMeshCount; s++)
            {
                var levels = new List<int[]>();
                for (var l = 0; l < Math.Max(1, mesh.lodCount); l++)
                {
                    var range = mesh.lodCount > 0 ? mesh.GetLod(s, l) : new MeshLodRange(0, mesh.GetIndexCount(s));
                    var start = (int)mesh.GetIndexStart(s) + (int)range.indexStart;
                    var baseVertex = (int)mesh.GetBaseVertex(s);
                    var result = new int[range.indexCount];
                    for (var i = 0; i < result.Length; i++) result[i] = all[start + i] + baseVertex;
                    levels.Add(result);
                }
                parts.Add(levels);
            }
            return parts;
        }

        /// <summary>Writes the index buffer from <see cref="Levels"/>-shaped lists: each part's levels in order.</summary>
        internal static void SetLevels(Mesh mesh, List<List<int[]>> parts)
        {
            var curve = mesh.lodSelectionCurve;
            var bounds = mesh.bounds;
            // One LOD range (LOD 0, which stays in place) while the parts' index ranges change: they are checked against them.
            mesh.lodCount = 1;
            var total = parts.Sum(p => p.Sum(l => l.Length));
            var wide = mesh.vertexCount > 65535;
            mesh.SetIndexBufferParams(total, wide ? IndexFormat.UInt32 : IndexFormat.UInt16);
            var flat = parts.SelectMany(p => p.SelectMany(l => l)).ToArray();
            if (wide) mesh.SetIndexBufferData(flat, 0, 0, flat.Length, MeshUpdateFlags.DontValidateIndices);
            else mesh.SetIndexBufferData(flat.Select(i => (ushort)i).ToArray(), 0, 0, flat.Length, MeshUpdateFlags.DontValidateIndices);
            var at0 = 0;
            for (var s = 0; s < parts.Count; s++)
            {
                var count = parts[s].Sum(l => l.Length);
                mesh.SetSubMesh(s, new SubMeshDescriptor(at0, count));
                at0 += count;
            }
            mesh.lodCount = parts[0].Count;
            for (var s = 0; s < parts.Count; s++)
            {
                var ranges = new MeshLodRange[parts[s].Count];
                uint start = 0;
                for (var l = 0; l < parts[s].Count; l++)
                {
                    ranges[l] = new MeshLodRange(start, (uint)parts[s][l].Length);
                    start += (uint)parts[s][l].Length;
                }
                mesh.SetLods(ranges, s, MeshUpdateFlags.DontRecalculateBounds);
            }
            mesh.lodSelectionCurve = curve;
            mesh.bounds = bounds;
        }

        /// <summary>Adds vertices to every attribute the mesh has; blend shapes and other UV sets get zeros, colours white.</summary>
        internal static void Append(Mesh mesh, List<Vector3> positions, List<Vector3> normals, List<Vector2> uvs, List<int> weightsFrom)
        {
            var oldCount = mesh.vertexCount;
            var newCount = oldCount + positions.Count;

            // Blend shapes, read before the vertex count changes.
            var shapes = new List<(string name, List<(float weight, Vector3[] dv, Vector3[] dn, Vector3[] dt)> frames)>();
            for (var s = 0; s < mesh.blendShapeCount; s++)
            {
                var frames = new List<(float, Vector3[], Vector3[], Vector3[])>();
                for (var f = 0; f < mesh.GetBlendShapeFrameCount(s); f++)
                {
                    Vector3[] dv = new Vector3[oldCount], dn = new Vector3[oldCount], dt = new Vector3[oldCount];
                    mesh.GetBlendShapeFrameVertices(s, f, dv, dn, dt);
                    Array.Resize(ref dv, newCount); Array.Resize(ref dn, newCount); Array.Resize(ref dt, newCount);
                    frames.Add((mesh.GetBlendShapeFrameWeight(s, f), dv, dn, dt));
                }
                shapes.Add((mesh.GetBlendShapeName(s), frames));
            }
            var perVertex = mesh.GetBonesPerVertex().ToArray();
            var weights = mesh.GetAllBoneWeights().ToArray();
            var starts = new int[perVertex.Length];
            for (int v = 1; v < perVertex.Length; v++) starts[v] = starts[v - 1] + perVertex[v - 1];

            var hasNormals = mesh.HasVertexAttribute(VertexAttribute.Normal);
            var hasTangents = mesh.HasVertexAttribute(VertexAttribute.Tangent);
            var hasColors = mesh.HasVertexAttribute(VertexAttribute.Color);
            var oldNormals = mesh.normals;
            var oldTangents = mesh.tangents;
            var oldColors = mesh.colors32;
            var uvSets = new List<(int channel, int dimension, List<Vector4> values)>();
            for (var c = 0; c < 8; c++)
            {
                if (!mesh.HasVertexAttribute(VertexAttribute.TexCoord0 + c)) continue;
                var values = new List<Vector4>();
                mesh.GetUVs(c, values);
                uvSets.Add((c, mesh.GetVertexAttributeDimension(VertexAttribute.TexCoord0 + c), values));
            }

            var allPositions = mesh.vertices.Concat(positions).ToArray();
            mesh.vertices = allPositions;
            if (hasNormals) mesh.normals = oldNormals.Concat(normals).ToArray();
            if (hasTangents)
                mesh.tangents = oldTangents.Concat(normals.Select(n =>
                {
                    var t = Vector3.Cross(n, Mathf.Abs(n.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
                    return new Vector4(t.x, t.y, t.z, 1f);
                })).ToArray();
            if (hasColors) mesh.colors32 = oldColors.Concat(Enumerable.Repeat(new Color32(255, 255, 255, 255), positions.Count)).ToArray();
            foreach (var (channel, dimension, values) in uvSets)
            {
                values.AddRange(channel == 0 ? uvs.Select(u => (Vector4)u) : Enumerable.Repeat(Vector4.zero, positions.Count));
                if (dimension <= 2) mesh.SetUVs(channel, values.Select(v => (Vector2)v).ToList());
                else if (dimension == 3) mesh.SetUVs(channel, values.Select(v => (Vector3)v).ToList());
                else mesh.SetUVs(channel, values);
            }
            if (perVertex.Length == oldCount)
            {
                var newPer = new List<byte>(perVertex);
                var newWeights = new List<BoneWeight1>(weights);
                foreach (var from in weightsFrom)
                {
                    if (from < 0 || perVertex[from] == 0) { newPer.Add(1); newWeights.Add(new BoneWeight1 { boneIndex = 0, weight = 1f }); continue; }
                    newPer.Add(perVertex[from]);
                    for (var w = 0; w < perVertex[from]; w++) newWeights.Add(weights[starts[from] + w]);
                }
                using (var per = new NativeArray<byte>(newPer.ToArray(), Allocator.Temp))
                using (var all = new NativeArray<BoneWeight1>(newWeights.ToArray(), Allocator.Temp))
                    mesh.SetBoneWeights(per, all);
            }
            mesh.ClearBlendShapes();
            foreach (var (name, frames) in shapes)
                foreach (var (weight, dv, dn, dt) in frames)
                    mesh.AddBlendShapeFrame(name, weight, dv, dn, dt);
        }

        // ------------------------------------------------------------------ the shell

        /// <summary>The outside of the mesh as a volume: voxels it touches, filled inside, their surface (surface nets), smoothed.</summary>
        static (Vector3[] positions, int[] triangles) Shell(Vector3[] positions, int[] triangles, int resolution, out float cell)
        {
            var used = triangles.Distinct().Select(i => positions[i]).ToList();
            var bounds = new Bounds(used[0], Vector3.zero);
            foreach (var p in used) bounds.Encapsulate(p);
            cell = Mathf.Max(bounds.size.y, 0.1f) / resolution;
            while ((long)(bounds.size.x / cell + 4) * (long)(bounds.size.y / cell + 4) * (long)(bounds.size.z / cell + 4) > 4_000_000) cell *= 1.25f;
            var origin = bounds.min - Vector3.one * cell * 2f;
            int nx = Mathf.CeilToInt(bounds.size.x / cell) + 4, ny = Mathf.CeilToInt(bounds.size.y / cell) + 4, nz = Mathf.CeilToInt(bounds.size.z / cell) + 4;
            int Index(int x, int y, int z) => (z * ny + y) * nx + x;
            var touched = new bool[nx * ny * nz];
            var size = cell;
            void Mark(Vector3 p)
            {
                var q = (p - origin) / size;
                int x = (int)q.x, y = (int)q.y, z = (int)q.z;
                if (x >= 0 && y >= 0 && z >= 0 && x < nx && y < ny && z < nz) touched[Index(x, y, z)] = true;
            }
            for (var t = 0; t < triangles.Length; t += 3)
            {
                Vector3 a = positions[triangles[t]], b = positions[triangles[t + 1]], c = positions[triangles[t + 2]];
                var longest = Mathf.Max((b - a).magnitude, (c - a).magnitude, (c - b).magnitude);
                var steps = Mathf.Max(1, Mathf.CeilToInt(longest / (cell * 0.5f)));
                for (var i = 0; i <= steps; i++)
                    for (var j = 0; j <= steps - i; j++)
                        Mark(a + (b - a) * ((float)i / steps) + (c - a) * ((float)j / steps));
            }
            // Outside: everything reachable from the corner without crossing the mesh. The rest is solid.
            var outside = new bool[touched.Length];
            var queue = new Queue<int>();
            outside[0] = true;
            queue.Enqueue(0);
            while (queue.Count > 0)
            {
                var i = queue.Dequeue();
                int x = i % nx, y = i / nx % ny, z = i / (nx * ny);
                void Visit(int vx, int vy, int vz)
                {
                    if (vx < 0 || vy < 0 || vz < 0 || vx >= nx || vy >= ny || vz >= nz) return;
                    var n = Index(vx, vy, vz);
                    if (outside[n] || touched[n]) return;
                    outside[n] = true;
                    queue.Enqueue(n);
                }
                Visit(x - 1, y, z); Visit(x + 1, y, z); Visit(x, y - 1, z); Visit(x, y + 1, z); Visit(x, y, z - 1); Visit(x, y, z + 1);
            }
            bool Solid(int x, int y, int z) => !outside[Index(x, y, z)];

            // Surface nets: a vertex in each cube of voxel centres the surface passes, a quad across each solid/empty pair.
            int cx = nx - 1, cy = ny - 1, cz = nz - 1;
            var vertexOf = new int[cx * cy * cz];
            for (var i = 0; i < vertexOf.Length; i++) vertexOf[i] = -1;
            var shellPositions = new List<Vector3>();
            int CubeVertex(int x, int y, int z)
            {
                var key = (z * cy + y) * cx + x;
                if (vertexOf[key] >= 0) return vertexOf[key];
                var sum = Vector3.zero;
                var crossings = 0;
                for (var e = 0; e < 12; e++)
                {
                    // The cube's 12 edges: 4 along each axis.
                    var axis = e / 4;
                    int u = e & 1, w = (e >> 1) & 1;
                    int x0 = x, y0 = y, z0 = z;
                    if (axis == 0) { y0 += u; z0 += w; } else if (axis == 1) { x0 += u; z0 += w; } else { x0 += u; y0 += w; }
                    int x1 = x0 + (axis == 0 ? 1 : 0), y1 = y0 + (axis == 1 ? 1 : 0), z1 = z0 + (axis == 2 ? 1 : 0);
                    if (Solid(x0, y0, z0) == Solid(x1, y1, z1)) continue;
                    sum += new Vector3(x0 + x1 + 1, y0 + y1 + 1, z0 + z1 + 1) * 0.5f;
                    crossings++;
                }
                vertexOf[key] = shellPositions.Count;
                shellPositions.Add(origin + sum / Mathf.Max(1, crossings) * size);
                return vertexOf[key];
            }
            var shellTriangles = new List<int>();
            for (var z = 1; z < nz - 1; z++)
                for (var y = 1; y < ny - 1; y++)
                    for (var x = 1; x < nx - 1; x++)
                    {
                        var here = Solid(x, y, z);
                        for (var axis = 0; axis < 3; axis++)
                        {
                            int x1 = x + (axis == 0 ? 1 : 0), y1 = y + (axis == 1 ? 1 : 0), z1 = z + (axis == 2 ? 1 : 0);
                            if (x1 >= nx - 1 || y1 >= ny - 1 || z1 >= nz - 1 || here == Solid(x1, y1, z1)) continue;
                            // The four cubes around this edge.
                            int a, b, c, d;
                            if (axis == 0) { a = CubeVertex(x, y - 1, z - 1); b = CubeVertex(x, y, z - 1); c = CubeVertex(x, y, z); d = CubeVertex(x, y - 1, z); }
                            else if (axis == 1) { a = CubeVertex(x - 1, y, z - 1); b = CubeVertex(x - 1, y, z); c = CubeVertex(x, y, z); d = CubeVertex(x, y, z - 1); }
                            else { a = CubeVertex(x - 1, y - 1, z); b = CubeVertex(x, y - 1, z); c = CubeVertex(x, y, z); d = CubeVertex(x - 1, y, z); }
                            // Facing out of the solid side.
                            var outward = (axis == 0 ? Vector3.right : axis == 1 ? Vector3.up : Vector3.forward) * (here ? 1f : -1f);
                            var normal = Vector3.Cross(shellPositions[b] - shellPositions[a], shellPositions[c] - shellPositions[a]);
                            if (Vector3.Dot(normal, outward) < 0f) { var swap = b; b = d; d = swap; }
                            shellTriangles.AddRange(new[] { a, b, c, a, c, d });
                        }
                    }

            // A few rounds of smoothing take off the voxel steps.
            var neighbours = new List<int>[shellPositions.Count];
            for (var t = 0; t < shellTriangles.Count; t += 3)
                for (var k = 0; k < 3; k++)
                {
                    var v = shellTriangles[t + k];
                    (neighbours[v] ??= new List<int>()).Add(shellTriangles[t + (k + 1) % 3]);
                }
            var smooth = shellPositions.ToArray();
            for (var round = 0; round < 3; round++)
            {
                var next = (Vector3[])smooth.Clone();
                for (var v = 0; v < smooth.Length; v++)
                {
                    if (neighbours[v] == null) continue;
                    var sum = Vector3.zero;
                    foreach (var n in neighbours[v]) sum += smooth[n];
                    next[v] = Vector3.Lerp(smooth[v], sum / neighbours[v].Count, 0.6f);
                }
                smooth = next;
            }
            return (smooth, shellTriangles.ToArray());
        }

        /// <summary>
        /// Edge-collapse reduction by quadric error (Garland and Heckbert): each vertex sums its faces' planes; the cheapest edge
        /// collapses to the point that best keeps them, never folding a face over or pinching the surface.
        /// </summary>
        static class Quadrics
        {
            struct Quadric
            {
                internal double a, b, c, d, e, f, g, h, i, j; // the symmetric 4×4: aa ab ac ad, bb bc bd, cc cd, dd

                internal static Quadric Plane(Vector3 n, float offset, double weight)
                {
                    double x = n.x, y = n.y, z = n.z, w = offset;
                    return new Quadric { a = x * x * weight, b = x * y * weight, c = x * z * weight, d = x * w * weight, e = y * y * weight, f = y * z * weight, g = y * w * weight, h = z * z * weight, i = z * w * weight, j = w * w * weight };
                }

                public static Quadric operator +(Quadric p, Quadric q) => new Quadric
                {
                    a = p.a + q.a, b = p.b + q.b, c = p.c + q.c, d = p.d + q.d, e = p.e + q.e, f = p.f + q.f, g = p.g + q.g, h = p.h + q.h, i = p.i + q.i, j = p.j + q.j,
                };

                internal double Error(Vector3 v)
                {
                    double x = v.x, y = v.y, z = v.z;
                    return a * x * x + 2 * b * x * y + 2 * c * x * z + 2 * d * x + e * y * y + 2 * f * y * z + 2 * g * y + h * z * z + 2 * i * z + j;
                }

                /// <summary>The point of least error, when the 3×3 part can be solved.</summary>
                internal bool Best(out Vector3 v)
                {
                    var det = a * (e * h - f * f) - b * (b * h - f * c) + c * (b * f - e * c);
                    v = default;
                    if (Math.Abs(det) < 1e-12) return false;
                    var x = -(d * (e * h - f * f) - b * (g * h - f * i) + c * (g * f - e * i)) / det;
                    var y = -(a * (g * h - f * i) - d * (b * h - f * c) + c * (b * i - g * c)) / det;
                    var z = -(a * (e * i - g * f) - b * (b * i - g * c) + d * (b * f - e * c)) / det;
                    v = new Vector3((float)x, (float)y, (float)z);
                    return true;
                }
            }

            /// <summary>The surface at each of <paramref name="targets"/> triangles (most first): positions and triangles.</summary>
            internal static List<(Vector3[] positions, int[] triangles)> Reduce(Vector3[] start, int[] triangles, int[] targets)
            {
                var positions = (Vector3[])start.Clone();
                var faces = (int[])triangles.Clone();
                var faceCount = faces.Length / 3;
                var alive = Enumerable.Repeat(true, faceCount).ToArray();
                var living = faceCount;
                var quadrics = new Quadric[positions.Length];
                var facesOf = new List<int>[positions.Length];
                for (var v = 0; v < positions.Length; v++) facesOf[v] = new List<int>();
                for (var t = 0; t < faceCount; t++)
                {
                    Vector3 p0 = positions[faces[t * 3]], p1 = positions[faces[t * 3 + 1]], p2 = positions[faces[t * 3 + 2]];
                    var cross = Vector3.Cross(p1 - p0, p2 - p0);
                    var area = cross.magnitude;
                    if (area < 1e-12f) continue;
                    var n = cross / area;
                    var q = Quadric.Plane(n, -Vector3.Dot(n, p0), area);
                    for (var k = 0; k < 3; k++)
                    {
                        quadrics[faces[t * 3 + k]] += q;
                        facesOf[faces[t * 3 + k]].Add(t);
                    }
                }
                var stamp = new int[positions.Length];
                var removed = new bool[positions.Length];
                var heap = new SortedSet<(double cost, int u, int v, int su, int sv, Vector3 to)>(Comparer<(double cost, int u, int v, int su, int sv, Vector3 to)>.Create((x, y) =>
                {
                    var c = x.cost.CompareTo(y.cost);
                    if (c != 0) return c;
                    c = x.u.CompareTo(y.u);
                    if (c != 0) return c;
                    c = x.v.CompareTo(y.v);
                    if (c != 0) return c;
                    c = x.su.CompareTo(y.su);
                    return c != 0 ? c : x.sv.CompareTo(y.sv);
                }));
                void Push(int u, int v)
                {
                    if (u == v) return;
                    if (u > v) { var s = u; u = v; v = s; }
                    var q = quadrics[u] + quadrics[v];
                    var mid = (positions[u] + positions[v]) * 0.5f;
                    var to = q.Best(out var best) && (best - mid).sqrMagnitude < (positions[u] - positions[v]).sqrMagnitude * 4f ? best : mid;
                    foreach (var candidate in new[] { positions[u], positions[v] })
                        if (q.Error(candidate) < q.Error(to)) to = candidate;
                    heap.Add((Math.Max(0, q.Error(to)), u, v, stamp[u], stamp[v], to));
                }
                IEnumerable<int> Ring(int v) => facesOf[v].Where(t => alive[t]).SelectMany(t => new[] { faces[t * 3], faces[t * 3 + 1], faces[t * 3 + 2] }).Where(w => w != v).Distinct();
                void Seed()
                {
                    heap.Clear();
                    for (var t = 0; t < faceCount; t++)
                        if (alive[t])
                            for (var k = 0; k < 3; k++)
                            {
                                int u = faces[t * 3 + k], v = faces[t * 3 + (k + 1) % 3];
                                if (u < v) Push(u, v);
                            }
                }
                Seed();

                // Whether collapsing u and v onto p flips or squashes a face that stays.
                bool Folds(int u, int v, Vector3 p)
                {
                    foreach (var w in new[] { u, v })
                        foreach (var t in facesOf[w])
                        {
                            if (!alive[t]) continue;
                            int a = faces[t * 3], b = faces[t * 3 + 1], c = faces[t * 3 + 2];
                            if ((a == u || b == u || c == u) && (a == v || b == v || c == v)) continue;
                            Vector3 pa = positions[a], pb = positions[b], pc = positions[c];
                            var before = Vector3.Cross(pb - pa, pc - pa);
                            if (a == w) pa = p; else if (b == w) pb = p; else pc = p;
                            var after = Vector3.Cross(pb - pa, pc - pa);
                            if (after.sqrMagnitude < 1e-14f || Vector3.Dot(before.normalized, after.normalized) < 0f) return true;
                            // No slivers: area against the edges' squares (1 for an even triangle).
                            var edges = (pb - pa).sqrMagnitude + (pc - pb).sqrMagnitude + (pa - pc).sqrMagnitude;
                            if (2f * Mathf.Sqrt(3f) * after.magnitude / Mathf.Max(edges, 1e-12f) < 0.02f) return true;
                        }
                    return false;
                }

                var results = new List<(Vector3[], int[])>();
                var next = 0;
                void Snapshot()
                {
                    while (next < targets.Length && living <= targets[next])
                    {
                        var tris = new List<int>();
                        for (var t = 0; t < faceCount; t++)
                            if (alive[t]) tris.AddRange(new[] { faces[t * 3], faces[t * 3 + 1], faces[t * 3 + 2] });
                        results.Add(((Vector3[])positions.Clone(), tris.ToArray()));
                        next++;
                    }
                }
                Snapshot();
                // Edges turned down earlier may collapse once their neighbours have: seed again while that still helps.
                var collapsed = 0;
                while (next < targets.Length)
                {
                    if (heap.Count == 0)
                    {
                        if (collapsed == 0) break;
                        collapsed = 0;
                        Seed();
                        continue;
                    }
                    var top = heap.Min;
                    heap.Remove(top);
                    var (_, u, v, su, sv, to) = top;
                    if (removed[u] || removed[v] || stamp[u] != su || stamp[v] != sv) continue;
                    // Only two shared neighbours (the two faces on the edge), else the surface would pinch.
                    var ringU = new HashSet<int>(Ring(u));
                    if (!ringU.Contains(v)) continue;
                    if (Ring(v).Count(w => ringU.Contains(w)) != 2) continue;
                    if (Folds(u, v, to)) continue;
                    collapsed++;
                    positions[u] = to;
                    quadrics[u] += quadrics[v];
                    removed[v] = true;
                    foreach (var t in facesOf[v])
                    {
                        if (!alive[t]) continue;
                        bool hasU = faces[t * 3] == u || faces[t * 3 + 1] == u || faces[t * 3 + 2] == u;
                        if (hasU) { alive[t] = false; living--; continue; }
                        for (var k = 0; k < 3; k++) if (faces[t * 3 + k] == v) faces[t * 3 + k] = u;
                        facesOf[u].Add(t);
                    }
                    facesOf[v].Clear();
                    facesOf[u].RemoveAll(t => !alive[t]);
                    // Only u's edges change: the old ones go stale with its stamp.
                    stamp[u]++;
                    foreach (var w in Ring(u)) Push(u, w);
                    Snapshot();
                }
                // Out of collapses: whatever is left for the rest.
                while (results.Count < targets.Length)
                {
                    var tris = new List<int>();
                    for (var t = 0; t < faceCount; t++)
                        if (alive[t]) tris.AddRange(new[] { faces[t * 3], faces[t * 3 + 1], faces[t * 3 + 2] });
                    results.Add(((Vector3[])positions.Clone(), tris.ToArray()));
                }
                return results;
            }
        }

        /// <summary>The closest point on a set of triangles, found through a grid of bins.</summary>
        sealed class TriangleFinder
        {
            readonly Vector3[] positions;
            readonly int[] triangles;
            readonly float bin;
            readonly Dictionary<long, List<int>> bins = new Dictionary<long, List<int>>();

            internal TriangleFinder(Vector3[] positions, int[] triangles, float bin)
            {
                this.positions = positions;
                this.triangles = triangles;
                this.bin = bin;
                for (var t = 0; t < triangles.Length / 3; t++)
                {
                    Vector3 a = positions[triangles[t * 3]], b = positions[triangles[t * 3 + 1]], c = positions[triangles[t * 3 + 2]];
                    var min = Vector3.Min(a, Vector3.Min(b, c));
                    var max = Vector3.Max(a, Vector3.Max(b, c));
                    for (var z = Cell(min.z); z <= Cell(max.z); z++)
                        for (var y = Cell(min.y); y <= Cell(max.y); y++)
                            for (var x = Cell(min.x); x <= Cell(max.x); x++)
                            {
                                var key = Key(x, y, z);
                                if (!bins.TryGetValue(key, out var list)) bins[key] = list = new List<int>();
                                list.Add(t);
                            }
                }
            }

            int Cell(float v) => Mathf.FloorToInt(v / bin);
            static long Key(int x, int y, int z) => ((long)(x & 0x1FFFFF) << 42) | ((long)(y & 0x1FFFFF) << 21) | (uint)(z & 0x1FFFFF);

            internal bool Closest(Vector3 p, float radius, out Vector3 at, out int triangle, out Vector3 bary)
            {
                at = p;
                triangle = -1;
                bary = Vector3.zero;
                var best = radius * radius;
                var reach = Mathf.CeilToInt(radius / bin);
                int px = Cell(p.x), py = Cell(p.y), pz = Cell(p.z);
                for (var z = pz - reach; z <= pz + reach; z++)
                    for (var y = py - reach; y <= py + reach; y++)
                        for (var x = px - reach; x <= px + reach; x++)
                        {
                            if (!bins.TryGetValue(Key(x, y, z), out var list)) continue;
                            foreach (var t in list)
                            {
                                var q = OnTriangle(p, positions[triangles[t * 3]], positions[triangles[t * 3 + 1]], positions[triangles[t * 3 + 2]], out var b);
                                var d = (q - p).sqrMagnitude;
                                if (d >= best) continue;
                                best = d;
                                at = q;
                                triangle = t;
                                bary = b;
                            }
                        }
                return triangle >= 0;
            }

            /// <summary>The closest point on triangle abc (Ericson, Real-Time Collision Detection 5.1.5), and its barycentric weights.</summary>
            static Vector3 OnTriangle(Vector3 p, Vector3 a, Vector3 b, Vector3 c, out Vector3 bary)
            {
                Vector3 ab = b - a, ac = c - a, ap = p - a;
                float d1 = Vector3.Dot(ab, ap), d2 = Vector3.Dot(ac, ap);
                if (d1 <= 0f && d2 <= 0f) { bary = new Vector3(1, 0, 0); return a; }
                var bp = p - b;
                float d3 = Vector3.Dot(ab, bp), d4 = Vector3.Dot(ac, bp);
                if (d3 >= 0f && d4 <= d3) { bary = new Vector3(0, 1, 0); return b; }
                float vc = d1 * d4 - d3 * d2;
                if (vc <= 0f && d1 >= 0f && d3 <= 0f) { var v = d1 / (d1 - d3); bary = new Vector3(1 - v, v, 0); return a + v * ab; }
                var cp = p - c;
                float d5 = Vector3.Dot(ab, cp), d6 = Vector3.Dot(ac, cp);
                if (d6 >= 0f && d5 <= d6) { bary = new Vector3(0, 0, 1); return c; }
                float vb = d5 * d2 - d1 * d6;
                if (vb <= 0f && d2 >= 0f && d6 <= 0f) { var w = d2 / (d2 - d6); bary = new Vector3(1 - w, 0, w); return a + w * ac; }
                float va = d3 * d6 - d5 * d4;
                if (va <= 0f && d4 - d3 >= 0f && d5 - d6 >= 0f)
                {
                    var w = (d4 - d3) / ((d4 - d3) + (d5 - d6));
                    bary = new Vector3(0, 1 - w, w);
                    return b + w * (c - b);
                }
                var denom = 1f / (va + vb + vc);
                float bv = vb * denom, cw = vc * denom;
                bary = new Vector3(1 - bv - cw, bv, cw);
                return a + ab * bv + ac * cw;
            }
        }
    }
}
