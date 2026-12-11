using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using UnityEngine;

namespace BS.MeshShell
{
    /// <summary>
    /// Far LODs from one closed shell instead of the reduced parts: the mesh is filled as a volume, its outside surface taken
    /// (surface nets), smoothed and snapped back onto the mesh, then reduced by quadric edge collapses. No loose shards or holes.
    /// Pure math on arrays (no Mesh, no Unity objects): safe on a worker thread.
    /// </summary>
    public static class ShellLevels
    {
        /// <summary>Every avatar's LOD levels, internal and custom alike.</summary>
        public const int Levels = 6;

        /// <summary>The first levels, reduced from the mesh itself; the rest (<see cref="StandardLevels"/> on) are the shell.</summary>
        public const int StandardLevels = 3;

        /// <summary>Voxels along the avatar's longest side per square root of the level's triangles: coarser for fewer, so thin parts merge.</summary>
        public const float VoxelsPerRoot = 2.8f;

        /// <summary>The first shell level (<see cref="StandardLevels"/>), or -1 when the mesh has no level that far.</summary>
        public static int FirstLevel(IReadOnlyList<int> lodTriangles) => lodTriangles.Count > StandardLevels ? StandardLevels : -1;

        /// <summary>
        /// The level the face (head, eyes, mouth) takes at a reduced <paramref name="lod"/>: LOD 1 keeps all of it, from LOD 2 on
        /// it is reduced like the body (the face photo carries it there).
        /// </summary>
        public static int FaceLevel(int lod) => lod <= 1 ? 0 : lod;

        /// <summary>The shell's triangles for a level that had <paramref name="levelTriangles"/>: half of them.</summary>
        public static int Target(int levelTriangles) => Math.Max(12, levelTriangles / 2);
    }

    /// <summary>One shell level: three vertices per triangle (flat colour), in source space.</summary>
    public sealed class ShellLevel
    {
        public Vector3[] Positions;
        public Vector3[] Normals;
        /// <summary>Per vertex: the source vertex whose skin weights it takes (-1: none found).</summary>
        public int[] WeightsFrom;
        /// <summary>Per triangle: the main triangle (index into the main list / 3) its colour comes from (-1: none).</summary>
        public int[] SampleTriangle;
        /// <summary>Per triangle: where on <see cref="SampleTriangle"/>, as barycentric weights.</summary>
        public Vector3[] SampleBary;

        public int TriangleCount => SampleTriangle.Length;
    }

    /// <summary>
    /// The source a mesh's shell levels are built from: its positions, every LOD 0 triangle, and the main part's ones (whose
    /// attributes give the colours). Read-only once made: one source may build several levels at once on different threads.
    /// </summary>
    public sealed class ShellSource
    {
        readonly Vector3[] positions;
        readonly int[] triangles;
        readonly int[] main;
        readonly TriangleFinder everything;
        // Work happens at unit size (longest side 1), so the fixed thresholds hold for meshes stored tiny or huge.
        readonly Vector3 centre;
        readonly float extent = 1f;

        /// <param name="positions">Every vertex position.</param>
        /// <param name="triangles">Every LOD 0 triangle, as absolute vertex indices.</param>
        /// <param name="mainTriangles">The part whose attributes colour the shell (the atlas one), absolute vertex indices.</param>
        public ShellSource(Vector3[] positions, int[] triangles, int[] mainTriangles)
        {
            if (positions == null) throw new ArgumentNullException(nameof(positions));
            this.triangles = triangles ?? throw new ArgumentNullException(nameof(triangles));
            main = mainTriangles ?? Array.Empty<int>();
            if (triangles.Length > 0)
            {
                var bounds = new Bounds(positions[triangles[0]], Vector3.zero);
                foreach (var i in triangles) bounds.Encapsulate(positions[i]);
                centre = bounds.center;
                extent = VolumeShell.Extent(bounds);
            }
            this.positions = new Vector3[positions.Length];
            for (var v = 0; v < positions.Length; v++) this.positions[v] = (positions[v] - centre) / extent;
            everything = new TriangleFinder(this.positions, triangles, 1f / 48f);
        }

        /// <summary>A closed shell of about <paramref name="target"/> triangles, or null when the mesh gives none.</summary>
        public ShellLevel Build(int target, CancellationToken cancel = default) => Build(new[] { target }, cancel)?[0];

        /// <summary>
        /// One closed shell, voxelled for the first of <paramref name="targets"/> (most triangles first), then reduced on to each:
        /// the farther levels are the first one reduced, the same surface. Null when the mesh gives none.
        /// </summary>
        public ShellLevel[] Build(int[] targets, CancellationToken cancel = default)
        {
            if (triangles.Length == 0 || targets.Length == 0) return null;
            var resolution = Mathf.Clamp(Mathf.RoundToInt(Mathf.Sqrt(targets[0]) * ShellLevels.VoxelsPerRoot), 16, 128);
            var shell = VolumeShell.Build(positions, triangles, resolution, out var cell, cancel);
            if (shell.triangles.Length == 0) return null;
            var coloured = main.Length > 0 ? new TriangleFinder(positions, main, cell * 2f) : null;

            // Snapped back onto the mesh, so it keeps the shape the voxels rounded off.
            var shellWeights = new int[shell.positions.Length];
            var unsnapped = (Vector3[])shell.positions.Clone();
            for (var v = 0; v < shell.positions.Length; v++)
            {
                if (!everything.Closest(shell.positions[v], cell * 3f, out var on, out var tri, out var bary)) { shellWeights[v] = -1; continue; }
                if ((on - shell.positions[v]).magnitude < cell * 1.5f) shell.positions[v] = on;
                shellWeights[v] = triangles[tri * 3 + Corner(bary)];
            }
            Unfold(shell.positions, unsnapped, shell.triangles);
            cancel.ThrowIfCancellationRequested();

            // Reduced as a clean, closed surface by edge collapses (quadric error, as Blender's Decimate › Collapse).
            return QuadricReduce.Reduce(shell.positions, shell.triangles, targets, cancel)
                .Select(reduced => Level(reduced.positions, reduced.triangles, shellWeights, cell, coloured)).ToArray();
        }

        ShellLevel Level(Vector3[] at, int[] tris, int[] shellWeights, float cell, TriangleFinder coloured)
        {
            // Weights from where each vertex ended up, not where it started: a collapsed vertex can travel to another limb.
            var weightsFrom = new Dictionary<int, int>();
            foreach (var v in tris)
                if (!weightsFrom.ContainsKey(v))
                {
                    var from = shellWeights[v];
                    if (everything.Closest(at[v], cell * 12f, out _, out var near, out var w)) from = triangles[near * 3 + Corner(w)];
                    weightsFrom[v] = from;
                }
            var smooth = new Vector3[at.Length];
            for (var t = 0; t < tris.Length; t += 3)
            {
                var n = Vector3.Cross(at[tris[t + 1]] - at[tris[t]], at[tris[t + 2]] - at[tris[t]]);
                smooth[tris[t]] += n; smooth[tris[t + 1]] += n; smooth[tris[t + 2]] += n;
            }

            var count = tris.Length / 3;
            var level = new ShellLevel
            {
                Positions = new Vector3[tris.Length],
                Normals = new Vector3[tris.Length],
                WeightsFrom = new int[tris.Length],
                SampleTriangle = new int[count],
                SampleBary = new Vector3[count],
            };
            for (var t = 0; t < count; t++)
            {
                // The colour just outside the triangle: the clothes, not the skin under them.
                Vector3 a = at[tris[t * 3]], b = at[tris[t * 3 + 1]], c = at[tris[t * 3 + 2]];
                var face = Vector3.Cross(b - a, c - a).normalized;
                var middle = (a + b + c) / 3f + face * cell;
                level.SampleTriangle[t] = -1;
                if (coloured != null && coloured.Closest(middle, cell * 6f, out _, out var tri, out var bary))
                {
                    level.SampleTriangle[t] = tri;
                    level.SampleBary[t] = bary;
                }
                for (var k = 0; k < 3; k++)
                {
                    var v = tris[t * 3 + k];
                    level.Positions[t * 3 + k] = at[v] * extent + centre;
                    level.Normals[t * 3 + k] = smooth[v].normalized;
                    level.WeightsFrom[t * 3 + k] = weightsFrom[v];
                }
            }
            return level;
        }

        /// <summary>
        /// Snapping can pull a vertex behind its neighbours (onto a face plate under a visor): its triangles then face inwards and
        /// the shell shows holes. Those triangles' corners go back to where the voxels had them.
        /// </summary>
        static void Unfold(Vector3[] positions, Vector3[] unsnapped, int[] tris)
        {
            for (var pass = 0; pass < 4; pass++)
            {
                var reverted = 0;
                for (var t = 0; t < tris.Length; t += 3)
                {
                    int a = tris[t], b = tris[t + 1], c = tris[t + 2];
                    var before = Vector3.Cross(unsnapped[b] - unsnapped[a], unsnapped[c] - unsnapped[a]);
                    var after = Vector3.Cross(positions[b] - positions[a], positions[c] - positions[a]);
                    if (Vector3.Dot(before, after) > 0.2f * before.magnitude * after.magnitude) continue;
                    foreach (var v in new[] { a, b, c })
                        if (positions[v] != unsnapped[v]) { positions[v] = unsnapped[v]; reverted++; }
                }
                if (reverted == 0) return;
            }
        }

        static int Corner(Vector3 bary) => bary.x >= bary.y && bary.x >= bary.z ? 0 : bary.y >= bary.z ? 1 : 2;
    }

    /// <summary>The outside of a mesh as a volume: voxels it touches, filled inside, their surface (surface nets), smoothed.</summary>
    public static class VolumeShell
    {
        /// <summary>The avatar's size: its longest side (its height in any up axis; the robot's bind space is Z-up).</summary>
        public static float Extent(Bounds bounds) => Mathf.Max(bounds.size.x, bounds.size.y, bounds.size.z, 1e-6f);

        public static (Vector3[] positions, int[] triangles) Build(Vector3[] positions, int[] triangles, int resolution, out float cell, CancellationToken cancel = default)
        {
            var used = triangles.Distinct().Select(i => positions[i]).ToList();
            var bounds = new Bounds(used[0], Vector3.zero);
            foreach (var p in used) bounds.Encapsulate(p);
            cell = Extent(bounds) / resolution;
            // Three empty cells round the mesh: one for the fills below, two for the surface.
            while ((long)(bounds.size.x / cell + 6) * (long)(bounds.size.y / cell + 6) * (long)(bounds.size.z / cell + 6) > 4_000_000) cell *= 1.25f;
            var origin = bounds.min - Vector3.one * cell * 3f;
            int nx = Mathf.CeilToInt(bounds.size.x / cell) + 6, ny = Mathf.CeilToInt(bounds.size.y / cell) + 6, nz = Mathf.CeilToInt(bounds.size.z / cell) + 6;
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
            cancel.ThrowIfCancellationRequested();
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
            var solid = new bool[outside.Length];
            for (var i = 0; i < solid.Length; i++) solid[i] = !outside[i];
            WellComposed(solid, nx, ny, nz);
            bool Solid(int x, int y, int z) => solid[Index(x, y, z)];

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
            cancel.ThrowIfCancellationRequested();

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
        /// Fills cells until no two solid (or two empty) cells meet only along an edge or at a corner: the surface nets of such
        /// a volume are a closed 2-manifold (each edge on exactly two faces). Only ever adds solid cells.
        /// </summary>
        static void WellComposed(bool[] solid, int nx, int ny, int nz)
        {
            int cx = nx - 1, cy = ny - 1, cz = nz - 1;
            int Index(int x, int y, int z) => (z * ny + y) * nx + x;
            var corner = new int[8];
            // The cell it filled (to look again at the cubes round it), or -1 when the cube was fine.
            int Fix(int x, int y, int z)
            {
                var count = 0;
                for (var k = 0; k < 8; k++)
                {
                    corner[k] = Index(x + (k & 1), y + ((k >> 1) & 1), z + ((k >> 2) & 1));
                    if (solid[corner[k]]) count++;
                }
                if (count == 0 || count == 8) return -1;
                // The three faces at this cube's low corner (the other three are the next cubes' low faces, or the empty border).
                foreach (var (a, b, c, d) in Faces)
                {
                    bool sa = solid[corner[a]], sd = solid[corner[d]];
                    if (sa != sd || solid[corner[b]] != solid[corner[c]] || sa == solid[corner[b]]) continue;
                    // A checkerboard: join the two solid cells through one of the empty ones.
                    var fill = corner[sa ? b : a];
                    solid[fill] = true;
                    return fill;
                }
                // Two cells on opposite corners, alone (solid or empty) in the cube.
                if (count != 2 && count != 6) return -1;
                var lone = count == 2;
                for (var k = 0; k < 4; k++)
                {
                    if (solid[corner[k]] != lone || solid[corner[7 - k]] != lone) continue;
                    // Solid pair: join them through a neighbour; empty pair: fill one of the two.
                    var fill = lone ? corner[k ^ 1] : corner[k];
                    solid[fill] = true;
                    return fill;
                }
                return -1;
            }
            var queue = new Queue<int>();
            void Around(int cell)
            {
                int x = cell % nx, y = cell / nx % ny, z = cell / (nx * ny);
                for (var k = 0; k < 8; k++)
                {
                    int qx = x - (k & 1), qy = y - ((k >> 1) & 1), qz = z - ((k >> 2) & 1);
                    if (qx >= 0 && qy >= 0 && qz >= 0 && qx < cx && qy < cy && qz < cz) queue.Enqueue((qz * cy + qy) * cx + qx);
                }
            }
            // One pass over every cube, then only the cubes round each filled cell again.
            for (var z = 0; z < cz; z++)
                for (var y = 0; y < cy; y++)
                    for (var x = 0; x < cx; x++)
                        for (int fill; (fill = Fix(x, y, z)) >= 0;) Around(fill);
            while (queue.Count > 0)
            {
                var q = queue.Dequeue();
                var fill = Fix(q % cx, q / cx % cy, q / (cx * cy));
                if (fill >= 0) Around(fill);
            }
        }

        /// <summary>The cube's three low faces as corners (a, b, c, d): a and d diagonal, b and c diagonal.</summary>
        static readonly (int, int, int, int)[] Faces = { (0, 1, 2, 3), (0, 1, 4, 5), (0, 2, 4, 6) };
    }

    /// <summary>
    /// Edge-collapse reduction by quadric error (Garland and Heckbert): each vertex sums its faces' planes; the cheapest edge
    /// collapses to the point that best keeps them, never folding a face over or pinching the surface.
    /// </summary>
    public static class QuadricReduce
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
        public static List<(Vector3[] positions, int[] triangles)> Reduce(Vector3[] start, int[] triangles, int[] targets, CancellationToken cancel = default)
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
                if (q.Error(positions[u]) < q.Error(to)) to = positions[u];
                if (q.Error(positions[v]) < q.Error(to)) to = positions[v];
                heap.Add((Math.Max(0, q.Error(to)), u, v, stamp[u], stamp[v], to));
            }
            // The vertices sharing a living face with v.
            void Ring(int v, HashSet<int> into)
            {
                into.Clear();
                foreach (var t in facesOf[v])
                {
                    if (!alive[t]) continue;
                    for (var k = 0; k < 3; k++)
                        if (faces[t * 3 + k] != v) into.Add(faces[t * 3 + k]);
                }
            }
            var ringU = new HashSet<int>();
            var ringV = new HashSet<int>();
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
                for (var side = 0; side < 2; side++)
                {
                    var w = side == 0 ? u : v;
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
                }
                return false;
            }

            var results = new List<(Vector3[], int[])>();
            var next = 0;
            int[] Living()
            {
                var tris = new List<int>(living * 3);
                for (var t = 0; t < faceCount; t++)
                    if (alive[t]) { tris.Add(faces[t * 3]); tris.Add(faces[t * 3 + 1]); tris.Add(faces[t * 3 + 2]); }
                return tris.ToArray();
            }
            void Snapshot()
            {
                while (next < targets.Length && living <= targets[next])
                {
                    results.Add(((Vector3[])positions.Clone(), Living()));
                    next++;
                }
            }
            Snapshot();
            // Edges turned down earlier may collapse once their neighbours have: seed again while that still helps.
            var collapsed = 0;
            var steps = 0;
            while (next < targets.Length)
            {
                if ((++steps & 1023) == 0) cancel.ThrowIfCancellationRequested();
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
                Ring(u, ringU);
                if (!ringU.Contains(v)) continue;
                Ring(v, ringV);
                var shared = 0;
                foreach (var w in ringV) if (ringU.Contains(w)) shared++;
                if (shared != 2) continue;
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
                Ring(u, ringU);
                foreach (var w in ringU) Push(u, w);
                Snapshot();
            }
            // Out of collapses: whatever is left for the rest.
            while (results.Count < targets.Length) results.Add(((Vector3[])positions.Clone(), Living()));
            return results;
        }
    }

    /// <summary>The closest point on a set of triangles, found through a grid of bins. Read-only once made.</summary>
    public sealed class TriangleFinder
    {
        readonly Vector3[] positions;
        readonly int[] triangles;
        readonly float bin;
        readonly Dictionary<long, List<int>> bins = new Dictionary<long, List<int>>();

        public TriangleFinder(Vector3[] positions, int[] triangles, float bin)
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

        /// <summary>The closest point within <paramref name="radius"/>: where, which triangle (index / 3), and its barycentric weights.</summary>
        public bool Closest(Vector3 p, float radius, out Vector3 at, out int triangle, out Vector3 bary)
        {
            at = p;
            triangle = -1;
            bary = Vector3.zero;
            var best = radius * radius;
            var reach = Mathf.CeilToInt(radius / bin);
            int px = Cell(p.x), py = Cell(p.y), pz = Cell(p.z);
            // Ring by ring outwards: every bin of ring r + 1 lies at least r bins away, so a closer hit ends the search.
            for (var r = 0; r <= reach; r++)
            {
                if (r > 1 && best < (r - 1) * bin * ((r - 1) * bin)) break;
                for (var z = -r; z <= r; z++)
                    for (var y = -r; y <= r; y++)
                    {
                        var face = Math.Abs(z) == r || Math.Abs(y) == r;
                        for (var x = -r; x <= r; x += face ? 1 : 2 * r)
                        {
                            if (!bins.TryGetValue(Key(px + x, py + y, pz + z), out var list)) continue;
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
                            if (r == 0) break;
                        }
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
