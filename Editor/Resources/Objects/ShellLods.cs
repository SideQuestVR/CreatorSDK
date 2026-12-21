using System;
using System.Collections.Generic;
using System.Linq;
using BS.MeshShell;
using Unity.Collections;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace BS.SDKEditor.Objects
{
    /// <summary>
    /// Far LODs from one closed shell instead of the reduced parts (<see cref="ShellSource"/>, shared with the runtime bake), about
    /// half the triangles. Each shell triangle draws one colour: all its corners take the atlas UV under its middle. Skin weights come
    /// from the nearest part of the mesh; blend shapes leave it be.
    /// </summary>
    internal static class ShellLods
    {
        /// <summary>
        /// Gives <paramref name="mesh"/> its shell levels: <see cref="ShellLevels.StandardLevels"/> on, up to <see cref="ShellLevels.Levels"/>,
        /// each at half the triangles the reduced level had (half the one before, past the mesh's own levels). Returns how many.
        /// </summary>
        /// <param name="pose">
        /// Optional, per bone: bind space to the avatar's T-pose (the renderer's space). The shell is built there, with the
        /// arms clear of the body, and each of its vertices posed back by the weights it takes. Null builds it as bound.
        /// </param>
        /// <param name="body">Optional: front and back photos (<see cref="BodyPhotos"/>); with <paramref name="pose"/> and an atlas
        /// that keeps their strip, the shell's front and back are mapped onto them. <paramref name="toRoot"/>: the renderer's space
        /// to the avatar root's.</param>
        internal static int Apply(Mesh mesh, Matrix4x4[] pose = null, BodyPhotos.Pair body = null, Matrix4x4 toRoot = default)
        {
            if (mesh == null || mesh.lodCount < 2) return 0;
            var have = mesh.lodCount;
            var levels = ShellLevels.Levels;
            var lodTriangles = Enumerable.Range(0, have).Select(l => Enumerable.Range(0, mesh.subMeshCount).Sum(s => (int)mesh.GetLod(s, l).indexCount / 3)).ToList();
            // A small mesh stops reducing early: the levels it lacks are half the one before.
            while (lodTriangles.Count < levels) lodTriangles.Add(lodTriangles[lodTriangles.Count - 1] / 2);
            var first = Math.Min(ShellLevels.StandardLevels, have);

            // Every part's index ranges, as absolute vertex indices.
            int[] all;
            using (var data = Mesh.AcquireReadOnlyMeshData(mesh))
                all = mesh.indexFormat == IndexFormat.UInt32 ? data[0].GetIndexData<int>().ToArray() : data[0].GetIndexData<ushort>().Select(i => (int)i).ToArray();
            int[] Range(int sub, int lod)
            {
                var range = mesh.GetLod(sub, Math.Min(lod, have - 1));
                var start = (int)mesh.GetIndexStart(sub) + (int)range.indexStart;
                var baseVertex = (int)mesh.GetBaseVertex(sub);
                var result = new int[range.indexCount];
                for (var i = 0; i < result.Length; i++) result[i] = all[start + i] + baseVertex;
                return result;
            }
            // The shell goes in the part with the most detail (the solid one after a full bake); its atlas gives the colours.
            var main = Enumerable.Range(0, mesh.subMeshCount).OrderByDescending(s => mesh.GetLod(s, 0).indexCount).First();

            var positions = mesh.vertices;
            var posed = pose != null ? Posed(mesh, pose) : null;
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

            // Built once, every level from it; their colours come from the main part's atlas uvs.
            var shellSource = new ShellSource(posed != null ? posed.Value.positions : positions, source.ToArray(), mainSource.ToArray());
            var hasUvs = uvs.Count == positions.Length;
            var photographed = body != null && posed != null && hasUvs && BodyPhotos.HasStrip(uvs, mainSource.ToArray());
            var oldCount = positions.Length;
            var addPositions = new List<Vector3>();
            var addNormals = new List<Vector3>();
            var addUvs = new List<Vector2>();
            var addWeightsFrom = new List<int>();
            // A side's flat colour is its atlas colour times its vertex colours (vrcfox paints with them); a photo has them in it.
            var colours = mesh.HasVertexAttribute(VertexAttribute.Color) ? mesh.colors32 : null;
            var addColours = colours != null ? new List<Color32>() : null;
            var levelIndices = new List<int[]>();
            // One shell, voxelled for the first far level; the farther ones are it reduced (the same surface and photos).
            var built = shellSource.Build(Enumerable.Range(first, levels - first).Select(l => ShellLevels.Target(lodTriangles[l])).ToArray());
            if (built == null) return 0;
            foreach (var level in built)
            {
                var indices = new int[level.Positions.Length];
                for (var t = 0; t < level.TriangleCount; t++)
                {
                    var uv = Vector2.zero;
                    var tri = level.SampleTriangle[t];
                    if (hasUvs && tri >= 0)
                    {
                        var b = level.SampleBary[t];
                        uv = uvs[mainSource[tri * 3]] * b.x + uvs[mainSource[tri * 3 + 1]] * b.y + uvs[mainSource[tri * 3 + 2]] * b.z;
                    }
                    // Facing front or back: the photo; a side keeps the flat colour under it.
                    var pictured = photographed
                        ? BodyPhotos.Project(body, toRoot.MultiplyPoint3x4(level.Positions[t * 3]), toRoot.MultiplyPoint3x4(level.Positions[t * 3 + 1]), toRoot.MultiplyPoint3x4(level.Positions[t * 3 + 2]))
                        : null;
                    for (var c = 0; c < 3; c++)
                    {
                        var v = t * 3 + c;
                        indices[v] = oldCount + addPositions.Count;
                        var from = level.WeightsFrom[v];
                        if (posed != null && from >= 0)
                        {
                            var back = posed.Value.matrices[from].inverse;
                            addPositions.Add(back.MultiplyPoint3x4(level.Positions[v]));
                            addNormals.Add(back.MultiplyVector(level.Normals[v]).normalized);
                        }
                        else
                        {
                            addPositions.Add(level.Positions[v]);
                            addNormals.Add(level.Normals[v]);
                        }
                        addUvs.Add(pictured != null ? pictured[c] : uv);
                        addWeightsFrom.Add(level.WeightsFrom[v]);
                        if (addColours != null)
                            addColours.Add(pictured == null && tri >= 0 ? Blend(colours, mainSource, tri, level.SampleBary[t]) : new Color32(255, 255, 255, 255));
                    }
                }
                levelIndices.Add(indices);
            }

            Append(mesh, addPositions, addNormals, addUvs, addWeightsFrom, colours: addColours);

            // The index buffer again: each part's levels in order, the main part's far ones now the shell's.
            var parts = new List<List<int[]>>();
            for (var s = 0; s < mesh.subMeshCount; s++)
                parts.Add(Enumerable.Range(0, levels).Select(l => s == main && l >= first ? levelIndices[l - first] : Range(s, l)).ToList());
            SetLevels(mesh, parts);
            return levels - first;
        }

        /// <summary>The vertex colour at <paramref name="bary"/> in source triangle <paramref name="tri"/>.</summary>
        static Color32 Blend(Color32[] colours, List<int> source, int tri, Vector3 bary)
        {
            Color a = colours[source[tri * 3]], b = colours[source[tri * 3 + 1]], c = colours[source[tri * 3 + 2]];
            return a * bary.x + b * bary.y + c * bary.z;
        }

        /// <summary>Each vertex skinned by <paramref name="pose"/>: where it is, and its blended bind-to-pose matrix.</summary>
        static (Vector3[] positions, Matrix4x4[] matrices)? Posed(Mesh mesh, Matrix4x4[] pose)
        {
            var perVertex = mesh.GetBonesPerVertex();
            var weights = mesh.GetAllBoneWeights();
            if (perVertex.Length != mesh.vertexCount) return null;
            var bind = mesh.vertices;
            var positions = new Vector3[bind.Length];
            var matrices = new Matrix4x4[bind.Length];
            var w = 0;
            for (var v = 0; v < bind.Length; v++)
            {
                var m = new Matrix4x4();
                var total = 0f;
                var strongest = Matrix4x4.identity;
                var most = 0f;
                for (var k = 0; k < perVertex[v]; k++, w++)
                {
                    var bone = weights[w].boneIndex;
                    if (bone < 0 || bone >= pose.Length) continue;
                    var p = pose[bone];
                    for (var e = 0; e < 16; e++) m[e] += p[e] * weights[w].weight;
                    total += weights[w].weight;
                    if (weights[w].weight > most) { most = weights[w].weight; strongest = p; }
                }
                if (total <= 0f) m = Matrix4x4.identity;
                else if (Mathf.Abs(total - 1f) > 1e-4f) for (var e = 0; e < 16; e++) m[e] /= total;
                // Bones blended at opposing angles (a shoulder, a hip) can squash the blend flat: it can't be posed back from.
                if (Mathf.Abs(m.determinant) < 0.1f * Mathf.Abs(strongest.determinant)) m = strongest;
                matrices[v] = m;
                positions[v] = m.MultiplyPoint3x4(bind[v]);
            }
            return (positions, matrices);
        }

        /// <summary>
        /// The reduced levels before the shell (1 up to <see cref="ShellLevels.StandardLevels"/>): a reduction can stretch a
        /// surface's rim (a leaf's edge, its normals pointing down) over a new, front-facing triangle, which then shows as a grey,
        /// wrongly lit patch. Such a new triangle's corners that point well away from it get a copy of their vertex with the
        /// normal of the triangles they stretched over. Triangles LOD 0 has too are left as made. Returns how many vertices it added.
        /// </summary>
        internal static int KeepNormals(Mesh mesh)
        {
            if (mesh.lodCount < 2 || !mesh.HasVertexAttribute(VertexAttribute.Normal)) return 0;
            var levels = Levels(mesh);
            var positions = mesh.vertices;
            var normals = mesh.normals;
            var uvs = new List<Vector2>();
            mesh.GetUVs(0, uvs);
            if (uvs.Count != positions.Length) uvs = Enumerable.Repeat(Vector2.zero, positions.Length).ToList();
            var atLod0 = new HashSet<(int, int, int)>();
            foreach (var part in levels)
                for (var t = 0; t < part[0].Length; t += 3) atLod0.Add(Sorted(part[0][t], part[0][t + 1], part[0][t + 2]));
            const float Agrees = 0.3f;
            var addPositions = new List<Vector3>();
            var addNormals = new List<Vector3>();
            var addUvs = new List<Vector2>();
            var addFrom = new List<int>();
            for (var l = 1; l < Math.Min(ShellLevels.StandardLevels, levels[0].Count); l++)
            {
                // Per vertex, the (area-weighted) faces of the new triangles it points away from.
                var away = new Dictionary<int, Vector3>();
                var corners = new List<(int part, int index)>();
                for (var s = 0; s < levels.Count; s++)
                {
                    var tris = levels[s][l];
                    for (var t = 0; t < tris.Length; t += 3)
                    {
                        if (atLod0.Contains(Sorted(tris[t], tris[t + 1], tris[t + 2]))) continue;
                        var face = Vector3.Cross(positions[tris[t + 1]] - positions[tris[t]], positions[tris[t + 2]] - positions[tris[t]]);
                        var facing = face.normalized;
                        if (facing == Vector3.zero) continue;
                        for (var c = 0; c < 3; c++)
                        {
                            var v = tris[t + c];
                            if (Vector3.Dot(normals[v], facing) >= Agrees) continue;
                            away[v] = (away.TryGetValue(v, out var sum) ? sum : Vector3.zero) + face;
                            corners.Add((s, t + c));
                        }
                    }
                }
                var copy = new Dictionary<int, int>();
                foreach (var pair in away)
                {
                    var surface = pair.Value.normalized;
                    if (surface == Vector3.zero) continue;
                    copy[pair.Key] = positions.Length + addPositions.Count;
                    addPositions.Add(positions[pair.Key]);
                    addNormals.Add(surface);
                    addUvs.Add(uvs[pair.Key]);
                    addFrom.Add(pair.Key);
                }
                foreach (var (part, index) in corners)
                    if (copy.TryGetValue(levels[part][l][index], out var to)) levels[part][l][index] = to;
            }
            if (addPositions.Count == 0) return 0;
            Append(mesh, addPositions, addNormals, addUvs, addFrom, copies: true);
            SetLevels(mesh, levels);
            return addPositions.Count;
        }

        static (int, int, int) Sorted(int a, int b, int c)
        {
            if (a > b) (a, b) = (b, a);
            if (b > c) (b, c) = (c, b);
            if (a > b) (a, b) = (b, a);
            return (a, b, c);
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

        /// <summary>
        /// Adds vertices to every attribute the mesh has; blend shapes and other UV sets get zeros, colours white. With
        /// <paramref name="copies"/> they are copies of their <paramref name="weightsFrom"/> vertex but for position, normal and UV:
        /// its blend shapes, colour, other UV sets and tangent (turned to the new normal) too.
        /// </summary>
        internal static void Append(Mesh mesh, List<Vector3> positions, List<Vector3> normals, List<Vector2> uvs, List<int> weightsFrom, bool copies = false,
            List<Color32> colours = null)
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
                    if (copies)
                        for (var i = 0; i < weightsFrom.Count; i++)
                            if (weightsFrom[i] >= 0) { dv[oldCount + i] = dv[weightsFrom[i]]; dn[oldCount + i] = dn[weightsFrom[i]]; dt[oldCount + i] = dt[weightsFrom[i]]; }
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
                mesh.tangents = oldTangents.Concat(normals.Select((n, i) =>
                {
                    var from = copies ? weightsFrom[i] : -1;
                    var t = from >= 0 ? Vector3.ProjectOnPlane(oldTangents[from], n).normalized : Vector3.zero;
                    if (t == Vector3.zero) t = Vector3.Cross(n, Mathf.Abs(n.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
                    return new Vector4(t.x, t.y, t.z, from >= 0 && oldTangents[from].w < 0f ? -1f : 1f);
                })).ToArray();
            if (hasColors) mesh.colors32 = oldColors.Concat(colours ?? weightsFrom.Select(f => copies && f >= 0 ? oldColors[f] : new Color32(255, 255, 255, 255))).ToArray();
            foreach (var (channel, dimension, values) in uvSets)
            {
                var old = values.ToArray();
                values.AddRange(channel == 0 ? uvs.Select(u => (Vector4)u) : weightsFrom.Select(f => copies && f >= 0 ? old[f] : Vector4.zero));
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
    }
}
