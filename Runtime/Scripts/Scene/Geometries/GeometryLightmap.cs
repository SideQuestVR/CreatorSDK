using System;
using System.Collections.Generic;
using UnityEngine;

namespace BS
{
    /// <summary>
    /// The lightmap layout (second UV set) of the shapes <see cref="BSGeometry"/> makes. Every builder in this folder
    /// names the charts it is made of from its own construction: a grid of rows (a box face, a sphere, a torus, a
    /// parametric surface) or a flat patch (a cap, a disc, a polyhedron face). <see cref="Write"/> lays each chart out
    /// at its true size, packs them and writes <see cref="Geometry.uv2"/>.
    ///
    /// The rules are the ones the kit's offline unwrap is judged by: 10 texels per metre at the layout's own grid,
    /// grid sides multiples of 4 up to 1020 with the longer one at least 16, two empty texels between charts, no chart
    /// thinner than two texels, no overlap, nothing outside 0..1. A grid row keeps its own length, so a sphere or a cone comes out at
    /// the right density from the poles to the equator; the cuts are the ones the builders already make (wraps and
    /// hard edges), so no vertex is added or moved.
    /// </summary>
    public static class GeometryLightmap
    {
        public const float TexelsPerMetre = 10f;
        // 1020 and not 1024: a 1024 atlas keeps 4 texels of gutter beside a rect, so a larger grid would be shrunk.
        public const int MinGrid = 16, MaxGrid = 1020, GapTexels = 2, MinChartTexels = 2;
        /// <summary>The shorter side may go down to this: a thin ring or a pole needs no square of texels.</summary>
        public const int MinSide = 4;

        struct Layout
        {
            public Vector2Int Grid;
            public float TexelsPerMetre;
        }

        static readonly Dictionary<Mesh, Layout> layouts = new Dictionary<Mesh, Layout>();

        /// <summary>
        /// The grid a shape's second UV set is laid out for and its texels per metre at scale 1, for a mesh
        /// <see cref="BSGeometry"/> made. False for every other mesh, and for a shape that could not be laid out.
        /// </summary>
        public static bool TryGetLayout(Mesh mesh, out Vector2Int grid, out float texelsPerMetre)
        {
            if (mesh != null && layouts.TryGetValue(mesh, out var layout))
            {
                grid = layout.Grid;
                texelsPerMetre = layout.TexelsPerMetre;
                return true;
            }
            grid = default;
            texelsPerMetre = 0;
            return false;
        }

        internal static void Register(Mesh mesh, Geometry geometry)
        {
            if (mesh == null || geometry == null || geometry.lightmapGrid.x <= 0 || geometry.lightmapGrid.y <= 0)
            {
                return;
            }
            layouts[mesh] = new Layout { Grid = geometry.lightmapGrid, TexelsPerMetre = geometry.lightmapTexelsPerMetre };
        }

        internal static void Clear()
        {
            layouts.Clear();
        }

        /// <summary>
        /// Lays out <paramref name="g"/>'s charts in its <see cref="Geometry.uv2"/> and sets its grid and density.
        /// False, with no uv2, when the builder named no charts or charts that do not hold its triangles exactly.
        /// </summary>
        public static bool Write(Geometry g, out string problem)
        {
            g.uv2 = null;
            g.lightmapGrid = Vector2Int.zero;
            g.lightmapTexelsPerMetre = 0;
            problem = null;

            var charts = g.lightmapCharts;
            var pos = g.vertices;
            var idx = g.indices;
            if (charts == null || charts.Count == 0)
            {
                problem = "the builder names no charts";
                return false;
            }
            if (pos == null || idx == null || idx.Count < 3)
            {
                problem = "no triangles";
                return false;
            }

            int n = pos.Count;
            var chartOf = new int[n];
            for (int i = 0; i < n; i++)
            {
                chartOf[i] = -1;
            }
            var members = new List<int>[charts.Count];
            for (int k = 0; k < charts.Count; k++)
            {
                var list = members[k] = new List<int>();
                var c = charts[k];
                if (c.IsGrid)
                {
                    for (int r = 0; r < c.AcrossCount; r++)
                    {
                        for (int a = 0; a < c.AlongCount; a++)
                        {
                            list.Add(c.First + a * c.AlongStride + r * c.AcrossStride);
                        }
                    }
                }
                else if (c.Vertices != null)
                {
                    list.AddRange(c.Vertices);
                }
                foreach (int v in list)
                {
                    if (v < 0 || v >= n)
                    {
                        problem = $"chart {k} names vertex {v} of {n}";
                        return false;
                    }
                    if (chartOf[v] >= 0)
                    {
                        problem = $"vertex {v} is in charts {chartOf[v]} and {k}";
                        return false;
                    }
                    chartOf[v] = k;
                }
            }

            var tris = new List<int>[charts.Count];
            for (int k = 0; k < charts.Count; k++)
            {
                tris[k] = new List<int>();
            }
            int triCount = idx.Count / 3;
            for (int t = 0; t < triCount; t++)
            {
                int a = idx[t * 3], b = idx[t * 3 + 1], c = idx[t * 3 + 2];
                if ((uint)a >= (uint)n || (uint)b >= (uint)n || (uint)c >= (uint)n)
                {
                    problem = $"triangle {t} names a vertex past the end";
                    return false;
                }
                int k = chartOf[a];
                if (k < 0 || chartOf[b] != k || chartOf[c] != k)
                {
                    problem = $"triangle {t} is not inside one chart";
                    return false;
                }
                tris[k].Add(t);
            }

            // Each chart flat at its true size, its corner at the origin, wider than tall.
            var x = new double[n];
            var y = new double[n];
            var x2 = new double[n];
            var y2 = new double[n];
            var live = new List<int>();
            var w = new double[charts.Count];
            var h = new double[charts.Count];
            for (int k = 0; k < charts.Count; k++)
            {
                if (tris[k].Count == 0)
                {
                    continue;
                }
                if (charts[k].IsGrid)
                {
                    LayGrid(pos, idx, charts[k], tris[k], members[k], x, y, x2, y2);
                }
                else
                {
                    LayFlat(pos, idx, members[k], tris[k], x, y);
                }
                Settle(pos, idx, members[k], tris[k], x, y, out w[k], out h[k]);
                live.Add(k);
            }
            if (live.Count == 0)
            {
                problem = "no chart holds a triangle";
                return false;
            }
            // A shape of no size (a radius of 0) has nothing to light; the search for a density below would
            // run away.
            double total = 0;
            for (int t = 0; t < triCount; t++)
            {
                total += Area3(pos, idx, t);
            }
            if (!(total > 1e-10))
            {
                problem = "the shape has no area";
                return false;
            }

            // 10 texels per metre; fewer when that would not fit the largest grid, more when the shape is so small that
            // its longer side would not reach the smallest one.
            double density = TexelsPerMetre;
            var packing = Pack(density, live, w, h);
            if (Math.Max(packing.UsedW, packing.UsedH) > MaxGrid)
            {
                double lo = 0, hi = density;
                Packing found = null;
                for (int i = 0; i < 24; i++)
                {
                    double mid = (lo + hi) * 0.5;
                    var p = Pack(mid, live, w, h);
                    if (Math.Max(p.UsedW, p.UsedH) <= MaxGrid)
                    {
                        lo = mid;
                        found = p;
                    }
                    else
                    {
                        hi = mid;
                    }
                }
                if (found == null)
                {
                    problem = $"{live.Count} charts do not fit a {MaxGrid} grid";
                    return false;
                }
                density = lo;
                packing = found;
            }
            else if (Math.Max(packing.UsedW, packing.UsedH) < MinGrid)
            {
                double lo = density, hi = density;
                for (int i = 0; i < 30; i++)
                {
                    hi *= 2;
                    var p = Pack(hi, live, w, h);
                    if (Math.Max(p.UsedW, p.UsedH) > MinGrid)
                    {
                        break;
                    }
                    lo = hi;
                    packing = p;
                }
                for (int i = 0; i < 16; i++)
                {
                    double mid = (lo + hi) * 0.5;
                    var p = Pack(mid, live, w, h);
                    if (Math.Max(p.UsedW, p.UsedH) <= MinGrid)
                    {
                        lo = mid;
                        packing = p;
                    }
                    else
                    {
                        hi = mid;
                    }
                }
                density = lo;
            }

            var uv2 = new List<Vector2>(n);
            for (int i = 0; i < n; i++)
            {
                uv2.Add(Vector2.zero);
            }
            for (int i = 0; i < live.Count; i++)
            {
                int k = live[i];
                double sx = density * packing.Sx[i], sy = density * packing.Sy[i];
                foreach (int v in members[k])
                {
                    double tx = packing.Px[i] + 0.5 + x[v] * sx;
                    double ty = packing.Py[i] + 0.5 + y[v] * sy;
                    uv2[v] = new Vector2((float)(tx / packing.W), (float)(ty / packing.H));
                }
            }

            g.uv2 = uv2;
            g.lightmapGrid = new Vector2Int(packing.W, packing.H);
            g.lightmapTexelsPerMetre = (float)density;
            return true;
        }

        /// <summary>
        /// A grid laid out row by row: each row keeps its own length (centred), rows stand apart by the mean
        /// length of the edges between them. Rows of any lengths over each other can not overlap, since every quad
        /// between two rows is a trapezoid. Both ways round are tried; the second is kept only when it is clearly
        /// the truer one, so a near tie cannot come out differently on another device.
        /// </summary>
        static void LayGrid(List<Vector3> pos, List<int> idx, LightmapChart c, List<int> tris, List<int> members,
            double[] x, double[] y, double[] x2, double[] y2)
        {
            Rows(pos, c.First, c.AlongCount, c.AlongStride, c.AcrossCount, c.AcrossStride, x, y);
            Rows(pos, c.First, c.AcrossCount, c.AcrossStride, c.AlongCount, c.AlongStride, x2, y2);
            double first = Distortion(pos, idx, tris, x, y);
            double second = Distortion(pos, idx, tris, x2, y2);
            if (second < 0.8 * first - 1e-6)
            {
                foreach (int v in members)
                {
                    x[v] = x2[v];
                    y[v] = y2[v];
                }
            }
        }

        static void Rows(List<Vector3> pos, int first, int alongCount, int alongStride, int acrossCount, int acrossStride,
            double[] x, double[] y)
        {
            double v = 0;
            for (int r = 0; r < acrossCount; r++)
            {
                int row = first + r * acrossStride;
                if (r > 0)
                {
                    int before = row - acrossStride;
                    double sum = 0;
                    for (int a = 0; a < alongCount; a++)
                    {
                        sum += Distance(pos[before + a * alongStride], pos[row + a * alongStride]);
                    }
                    v += sum / alongCount;
                }
                double length = 0;
                for (int a = 1; a < alongCount; a++)
                {
                    length += Distance(pos[row + (a - 1) * alongStride], pos[row + a * alongStride]);
                }
                double u = -length * 0.5;
                for (int a = 0; a < alongCount; a++)
                {
                    int vertex = row + a * alongStride;
                    if (a > 0)
                    {
                        u += Distance(pos[vertex - alongStride], pos[vertex]);
                    }
                    x[vertex] = u;
                    y[vertex] = v;
                }
            }
        }

        /// <summary>How far, area-weighted, the triangles' sizes on the layout stray from their sizes on the shape.</summary>
        static double Distortion(List<Vector3> pos, List<int> idx, List<int> tris, double[] x, double[] y)
        {
            double sum3 = 0, sumUv = 0;
            foreach (int t in tris)
            {
                sum3 += Area3(pos, idx, t);
                sumUv += Math.Abs(Area2(idx, t, x, y));
            }
            if (!(sum3 > 0) || !(sumUv > 0))
            {
                return sum3 > 0 ? double.MaxValue : 0;
            }
            double scale = sum3 / sumUv, total = 0, tiny = sum3 * 1e-12;
            foreach (int t in tris)
            {
                double a3 = Area3(pos, idx, t);
                if (!(a3 > tiny))
                {
                    continue;
                }
                double ratio = scale * Math.Abs(Area2(idx, t, x, y)) / a3;
                total += a3 * Math.Min(5, Math.Abs(Math.Log(Math.Max(ratio, 1e-6))));
            }
            return total / sum3;
        }

        /// <summary>
        /// A flat patch (or a nearly flat one, a polyhedron face bulged onto its sphere) projected on its own plane,
        /// turned so its bounding rectangle is the smallest one.
        /// </summary>
        static void LayFlat(List<Vector3> pos, List<int> idx, List<int> members, List<int> tris, double[] x, double[] y)
        {
            double nx = 0, ny = 0, nz = 0;
            foreach (int t in tris)
            {
                Vector3 a = pos[idx[t * 3]], b = pos[idx[t * 3 + 1]], c = pos[idx[t * 3 + 2]];
                double ux = (double)b.x - a.x, uy = (double)b.y - a.y, uz = (double)b.z - a.z;
                double vx = (double)c.x - a.x, vy = (double)c.y - a.y, vz = (double)c.z - a.z;
                double cx = uy * vz - uz * vy, cy = uz * vx - ux * vz, cz = ux * vy - uy * vx;
                if (Finite(cx) && Finite(cy) && Finite(cz))
                {
                    nx += cx;
                    ny += cy;
                    nz += cz;
                }
            }
            double len = Math.Sqrt(nx * nx + ny * ny + nz * nz);
            if (!(len > 0))
            {
                nx = 0;
                ny = 0;
                nz = 1;
                len = 1;
            }
            nx /= len;
            ny /= len;
            nz /= len;

            // A first axis across the normal, from the world axis the normal leans on least.
            double ax = 0, ay = 0, az = 0;
            double anx = Math.Abs(nx), any = Math.Abs(ny), anz = Math.Abs(nz);
            if (anx <= any && anx <= anz) ax = 1;
            else if (any <= anz) ay = 1;
            else az = 1;
            double t1x = ny * az - nz * ay, t1y = nz * ax - nx * az, t1z = nx * ay - ny * ax;
            double t1 = Math.Sqrt(t1x * t1x + t1y * t1y + t1z * t1z);
            t1x /= t1;
            t1y /= t1;
            t1z /= t1;
            double t2x = ny * t1z - nz * t1y, t2y = nz * t1x - nx * t1z, t2z = nx * t1y - ny * t1x;

            Vector3 o = pos[members[0]];
            if (!Finite(o.x) || !Finite(o.y) || !Finite(o.z))
            {
                o = Vector3.zero;
            }
            foreach (int v in members)
            {
                Vector3 p = pos[v];
                double px = (double)p.x - o.x, py = (double)p.y - o.y, pz = (double)p.z - o.z;
                double u = px * t1x + py * t1y + pz * t1z, w = px * t2x + py * t2y + pz * t2z;
                x[v] = Finite(u) ? u : 0;
                y[v] = Finite(w) ? w : 0;
            }

            // The smallest bounding rectangle has a side along an edge of the convex hull.
            var hull = Hull(members, x, y);
            if (hull.Count < 3)
            {
                return;
            }
            double bestArea = double.MaxValue, bestCos = 1, bestSin = 0;
            for (int i = 0; i < hull.Count; i++)
            {
                int a = hull[i], b = hull[(i + 1) % hull.Count];
                double dx = x[b] - x[a], dy = y[b] - y[a];
                double d = Math.Sqrt(dx * dx + dy * dy);
                if (!(d > 0))
                {
                    continue;
                }
                double cos = dx / d, sin = dy / d;
                double minU = double.MaxValue, maxU = double.MinValue, minV = double.MaxValue, maxV = double.MinValue;
                foreach (int v in hull)
                {
                    double u = x[v] * cos + y[v] * sin, w = -x[v] * sin + y[v] * cos;
                    minU = Math.Min(minU, u);
                    maxU = Math.Max(maxU, u);
                    minV = Math.Min(minV, w);
                    maxV = Math.Max(maxV, w);
                }
                double area = (maxU - minU) * (maxV - minV);
                if (area < bestArea * (1 - 1e-6))
                {
                    bestArea = area;
                    bestCos = cos;
                    bestSin = sin;
                }
            }
            foreach (int v in members)
            {
                double u = x[v] * bestCos + y[v] * bestSin, w = -x[v] * bestSin + y[v] * bestCos;
                x[v] = u;
                y[v] = w;
            }
        }

        /// <summary>Convex hull (Andrew's monotone chain), counter-clockwise, without collinear points.</summary>
        static List<int> Hull(List<int> members, double[] x, double[] y)
        {
            var pts = new List<int>(members);
            pts.Sort((a, b) =>
            {
                int c = x[a].CompareTo(x[b]);
                if (c != 0) return c;
                c = y[a].CompareTo(y[b]);
                return c != 0 ? c : a.CompareTo(b);
            });
            var hull = new List<int>(pts.Count + 1);
            for (int pass = 0; pass < 2; pass++)
            {
                int start = hull.Count;
                for (int i = 0; i < pts.Count; i++)
                {
                    int p = pass == 0 ? pts[i] : pts[pts.Count - 1 - i];
                    while (hull.Count >= start + 2)
                    {
                        int a = hull[hull.Count - 2], b = hull[hull.Count - 1];
                        double cross = (x[b] - x[a]) * (y[p] - y[a]) - (y[b] - y[a]) * (x[p] - x[a]);
                        if (cross > 0)
                        {
                            break;
                        }
                        hull.RemoveAt(hull.Count - 1);
                    }
                    hull.Add(p);
                }
                hull.RemoveAt(hull.Count - 1);
            }
            return hull;
        }

        /// <summary>
        /// Scales the chart so its area on the layout is its area on the shape, moves its corner to the origin and
        /// turns it on its side when it is taller than wide.
        /// </summary>
        static void Settle(List<Vector3> pos, List<int> idx, List<int> members, List<int> tris, double[] x, double[] y,
            out double width, out double height)
        {
            double a3 = 0, auv = 0;
            foreach (int t in tris)
            {
                a3 += Area3(pos, idx, t);
                auv += Math.Abs(Area2(idx, t, x, y));
            }
            double s = a3 > 0 && auv > 0 ? Math.Sqrt(a3 / auv) : 1;
            if (!Finite(s))
            {
                s = 1;
            }
            double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
            foreach (int v in members)
            {
                minX = Math.Min(minX, x[v]);
                maxX = Math.Max(maxX, x[v]);
                minY = Math.Min(minY, y[v]);
                maxY = Math.Max(maxY, y[v]);
            }
            width = (maxX - minX) * s;
            height = (maxY - minY) * s;
            bool turn = height > width * (1 + 1e-9);
            foreach (int v in members)
            {
                double u = (x[v] - minX) * s, w = (y[v] - minY) * s;
                x[v] = turn ? w : u;
                y[v] = turn ? u : w;
            }
            if (turn)
            {
                double swap = width;
                width = height;
                height = swap;
            }
        }

        sealed class Packing
        {
            public int W, H, UsedW, UsedH;
            public int[] Px, Py;
            public double[] Sx, Sy;
        }

        /// <summary>
        /// Shelf-packs the charts at <paramref name="density"/> texels per metre: each takes whole texels with half a
        /// texel to spare on every side, two empty texels lie between neighbours, and a chart thinner than two texels
        /// is stretched to two. The shelf width that gives the smallest grid wins, square ones a little favoured.
        /// </summary>
        static Packing Pack(double density, List<int> live, double[] w, double[] h)
        {
            int m = live.Count;
            var p = new Packing { Px = new int[m], Py = new int[m], Sx = new double[m], Sy = new double[m] };
            var rw = new int[m];
            var rh = new int[m];
            int widest = 1;
            long row = -GapTexels;
            for (int i = 0; i < m; i++)
            {
                int k = live[i];
                double cw = w[k] * density, ch = h[k] * density;
                p.Sx[i] = cw > 0 && cw < MinChartTexels ? MinChartTexels / cw : 1;
                p.Sy[i] = ch > 0 && ch < MinChartTexels ? MinChartTexels / ch : 1;
                rw[i] = Math.Max(1, (int)Math.Min(1 << 24, Math.Ceiling(cw * p.Sx[i] + 1 - 1e-4)));
                rh[i] = Math.Max(1, (int)Math.Min(1 << 24, Math.Ceiling(ch * p.Sy[i] + 1 - 1e-4)));
                widest = Math.Max(widest, rw[i]);
                row += rw[i] + GapTexels;
            }
            var order = new int[m];
            for (int i = 0; i < m; i++)
            {
                order[i] = i;
            }
            Array.Sort(order, (a, b) =>
            {
                int c = rh[b].CompareTo(rh[a]);
                if (c != 0) return c;
                c = rw[b].CompareTo(rw[a]);
                return c != 0 ? c : a.CompareTo(b);
            });

            int longest = (int)Math.Min(int.MaxValue / 2, Math.Max(widest, row));
            int step = Math.Max(1, (longest - widest) / 128);
            int bestWidth = longest;
            double bestCost = double.MaxValue;
            int bestW = int.MaxValue;
            for (int shelf = widest; ; shelf += step)
            {
                if (shelf > longest)
                {
                    shelf = longest;
                }
                Shelve(order, rw, rh, shelf, p.Px, p.Py, out int usedW, out int usedH);
                int gw = Math.Max(MinSide, RoundUp4(usedW)), gh = Math.Max(MinSide, RoundUp4(usedH));
                // Texels, with a little held against long thin grids: they fit an atlas worse than square ones.
                double cost = (double)gw * gh * (1 + 0.02 * ((double)Math.Max(gw, gh) / Math.Min(gw, gh) - 1));
                if (cost < bestCost || (cost == bestCost && gw < bestW))
                {
                    bestCost = cost;
                    bestW = gw;
                    bestWidth = shelf;
                }
                if (shelf == longest)
                {
                    break;
                }
            }
            Shelve(order, rw, rh, bestWidth, p.Px, p.Py, out p.UsedW, out p.UsedH);
            p.W = Math.Max(MinSide, RoundUp4(p.UsedW));
            p.H = Math.Max(MinSide, RoundUp4(p.UsedH));
            return p;
        }

        static void Shelve(int[] order, int[] rw, int[] rh, int width, int[] px, int[] py, out int usedW, out int usedH)
        {
            int x = 0, y = 0, shelfH = 0;
            usedW = 0;
            foreach (int i in order)
            {
                if (x > 0 && x + rw[i] > width)
                {
                    y += shelfH + GapTexels;
                    x = 0;
                    shelfH = 0;
                }
                px[i] = x;
                py[i] = y;
                usedW = Math.Max(usedW, x + rw[i]);
                shelfH = Math.Max(shelfH, rh[i]);
                x += rw[i] + GapTexels;
            }
            usedH = y + shelfH;
        }

        static int RoundUp4(int v)
        {
            return (v + 3) & ~3;
        }

        static double Area3(List<Vector3> pos, List<int> idx, int t)
        {
            Vector3 a = pos[idx[t * 3]], b = pos[idx[t * 3 + 1]], c = pos[idx[t * 3 + 2]];
            double ux = (double)b.x - a.x, uy = (double)b.y - a.y, uz = (double)b.z - a.z;
            double vx = (double)c.x - a.x, vy = (double)c.y - a.y, vz = (double)c.z - a.z;
            double cx = uy * vz - uz * vy, cy = uz * vx - ux * vz, cz = ux * vy - uy * vx;
            double area = 0.5 * Math.Sqrt(cx * cx + cy * cy + cz * cz);
            return Finite(area) ? area : 0;
        }

        static double Area2(List<int> idx, int t, double[] x, double[] y)
        {
            int a = idx[t * 3], b = idx[t * 3 + 1], c = idx[t * 3 + 2];
            return 0.5 * ((x[b] - x[a]) * (y[c] - y[a]) - (y[b] - y[a]) * (x[c] - x[a]));
        }

        static double Distance(Vector3 a, Vector3 b)
        {
            double dx = (double)b.x - a.x, dy = (double)b.y - a.y, dz = (double)b.z - a.z;
            double d = Math.Sqrt(dx * dx + dy * dy + dz * dz);
            return Finite(d) ? d : 0;
        }

        static bool Finite(double v)
        {
            return !double.IsNaN(v) && !double.IsInfinity(v);
        }

        static bool Finite(float v)
        {
            return !float.IsNaN(v) && !float.IsInfinity(v);
        }
    }

    /// <summary>One piece of a shape's lightmap layout, named by its builder.</summary>
    public sealed class LightmapChart
    {
        /// <summary>A grid: vertex (row r, column c) is First + c * AlongStride + r * AcrossStride.</summary>
        public bool IsGrid;
        public int First, AlongCount, AlongStride, AcrossCount, AcrossStride;
        /// <summary>A flat patch: these vertices, laid on their own plane.</summary>
        public List<int> Vertices;
    }
}
