using System.Collections.Generic;
using UnityEngine;

namespace BS
{
    /// <summary>
    /// The head of a custom avatar, for hiding it from its wearer's own camera. Head = what the humanoid Head bone carries:
    /// a triangle with a vertex weighted at least <see cref="MinHeadWeight"/> to the Head bone or bones under it.
    /// <para>The Builder moves each skin's head triangles into sub-meshes of their own on the copy it builds, and names the
    /// mesh "&lt;name&gt; [fp-head k]": sub-meshes k to 2k are head, sub-meshes 2k to 3k (when there) the wearer's tucked neck,
    /// the material of sub-mesh jk + i is that of sub-mesh i, and k 0 means the whole mesh is head. The app then only swaps materials for the own camera; it never needs to read the
    /// mesh, which a build usually leaves unreadable.</para>
    /// </summary>
    internal static class FirstPersonHeadMesh
    {
        const string Open = " [fp-head ";

        /// <summary>
        /// A vertex this much on the head bones counts as head, also when another bone leads: the hair and collar that hang
        /// from the head would otherwise stand round the wearer's view.
        /// </summary>
        const float MinHeadWeight = 0.05f;

        /// <summary>A separate piece goes whole only if it has at most 1 / this of the mesh's triangles.</summary>
        const int MaxPieceShare = 10;

        /// <summary>The mesh name carrying where its head sub-meshes start.</summary>
        internal static string Tag(string name, int firstHead) => name + Open + firstHead + "]";

        /// <summary>
        /// Where the head sub-meshes of a Builder-split mesh start; false for any other mesh. With 3k sub-meshes, k to 2k are
        /// the head and the band round it as others see them, 2k to 3k the band tucked in for the wearer.
        /// </summary>
        internal static bool TryRead(Mesh mesh, out int firstHead)
        {
            firstHead = -1;
            var name = mesh != null ? mesh.name : null;
            if (string.IsNullOrEmpty(name) || !name.EndsWith("]")) return false;
            var at = name.LastIndexOf(Open, System.StringComparison.Ordinal);
            if (at < 0) return false;
            var start = at + Open.Length;
            if (!int.TryParse(name.Substring(start, name.Length - 1 - start), out firstHead) || firstHead < 0) return false;
            var subMeshes = mesh.subMeshCount;
            return firstHead == 0 || subMeshes == firstHead * 2 || subMeshes == firstHead * 3;
        }

        /// <summary>The humanoid Head bone, also on an inactive or not yet initialised copy (by the avatar's bone map).</summary>
        internal static Transform HeadOf(Animator animator)
        {
            if (animator == null || animator.avatar == null || !animator.avatar.isHuman) return null;
            var head = animator.isInitialized ? animator.GetBoneTransform(HumanBodyBones.Head) : null;
            if (head != null) return head;
            foreach (var bone in animator.avatar.humanDescription.human)
            {
                if (bone.humanName != "Head") continue;
                return Find(animator.transform, bone.boneName);
            }
            return null;
        }

        static Transform Find(Transform root, string name)
        {
            if (root.name == name) return root;
            for (var i = 0; i < root.childCount; i++)
            {
                var found = Find(root.GetChild(i), name);
                if (found != null) return found;
            }
            return null;
        }

        /// <summary>Whether any of the skin's bones is the head or under it (else nothing of it can be head).</summary>
        internal static bool TouchesHead(SkinnedMeshRenderer skin, Transform head, out bool allHead)
        {
            allHead = true;
            var any = false;
            foreach (var bone in skin.bones)
            {
                if (bone == null) continue;
                if (bone.IsChildOf(head)) any = true; else allHead = false;
            }
            if (!any) allHead = false;
            return any;
        }

        /// <summary>
        /// Per triangle, all triangle sub-meshes in order: whether it is head. Reads the mesh: call only where it can be read
        /// (the editor, or a readable mesh). Null when the mesh has a sub-mesh that isn't triangles.
        /// </summary>
        internal static bool[] HeadTriangles(SkinnedMeshRenderer skin, Transform head, out int headCount)
        {
            headCount = 0;
            var mesh = skin.sharedMesh;
            var bones = skin.bones;
            for (var s = 0; s < mesh.subMeshCount; s++)
                if (mesh.GetTopology(s) != MeshTopology.Triangles) return null;
            var headVertices = new bool[mesh.vertexCount];
            using (var counts = mesh.GetBonesPerVertex())
            using (var weights = mesh.GetAllBoneWeights())
            {
                var offset = 0;
                for (var v = 0; v < headVertices.Length && v < counts.Length; v++)
                {
                    var onHead = 0f;
                    for (var k = 0; k < counts[v]; k++)
                    {
                        var influence = weights[offset + k];
                        var bone = influence.boneIndex < bones.Length ? bones[influence.boneIndex] : null;
                        if (bone != null && bone.IsChildOf(head)) onHead += influence.weight;
                    }
                    headVertices[v] = onHead >= MinHeadWeight;
                    offset += counts[v];
                }
            }
            var corners = new List<int>();
            for (var s = 0; s < mesh.subMeshCount; s++) corners.AddRange(mesh.GetIndices(s));
            var triangles = new bool[corners.Count / 3];
            for (var t = 0; t < triangles.Length; t++)
                triangles[t] = headVertices[corners[t * 3]] || headVertices[corners[t * 3 + 1]] || headVertices[corners[t * 3 + 2]];
            HideHeadPieces(mesh.vertices, corners, triangles);
            foreach (var isHead in triangles) if (isHead) headCount++;
            return triangles;
        }

        /// <summary>
        /// A small separate piece (a strand, a braid, a clump of hair) that is partly head goes whole: what hangs below its
        /// head weights would float round the wearer's view. Pieces are joined by shared positions, so UV seams don't split them.
        /// </summary>
        static void HideHeadPieces(Vector3[] positions, List<int> corners, bool[] triangles)
        {
            // Same position, same vertex.
            var weld = new Dictionary<Vector3, int>();
            var root = new int[positions.Length];
            for (var v = 0; v < positions.Length; v++)
            {
                if (!weld.TryGetValue(positions[v], out var first)) weld[positions[v]] = first = v;
                root[v] = first;
            }
            int Find(int v)
            {
                while (root[v] != v) v = root[v] = root[root[v]];
                return v;
            }
            for (var c = 0; c + 2 < corners.Count; c += 3)
            {
                var a = Find(corners[c]);
                root[Find(corners[c + 1])] = a;
                root[Find(corners[c + 2])] = a;
            }
            var size = new Dictionary<int, int>();
            var onHead = new Dictionary<int, int>();
            for (var t = 0; t < triangles.Length; t++)
            {
                var piece = Find(corners[t * 3]);
                size[piece] = size.TryGetValue(piece, out var n) ? n + 1 : 1;
                if (triangles[t]) onHead[piece] = onHead.TryGetValue(piece, out var h) ? h + 1 : 1;
            }
            for (var t = 0; t < triangles.Length; t++)
            {
                if (triangles[t]) continue;
                var piece = Find(corners[t * 3]);
                // A quarter of it head, and small next to the whole mesh (never the body the head grows from).
                if (onHead.TryGetValue(piece, out var h) && h * 4 >= size[piece] && size[piece] * MaxPieceShare <= triangles.Length)
                    triangles[t] = true;
            }
        }

        /// <summary>
        /// A copy of the skin's mesh with each sub-mesh's head triangles moved to sub-mesh n + i, tagged; null when it has no
        /// head or only head. Round the cut, a band of the body is drawn twice: as it is in the head sub-meshes (for every other
        /// camera) and tucked in toward the neck in sub-meshes 2n + i, which only the wearer's camera gives materials, so the
        /// wearer looks down onto a neck, not a hole. The caller saves it and gives it the materials of sub-meshes 0 to 2n.
        /// </summary>
        internal static Mesh Split(SkinnedMeshRenderer skin, Transform head, bool[] headTriangles, int headCount)
        {
            if (headCount == 0 || headCount == headTriangles.Length) return null;
            var source = skin.sharedMesh;
            var subMeshes = source.subMeshCount;
            var corners = new List<int>();
            var subMeshOf = new List<int>();
            for (var s = 0; s < subMeshes; s++)
            {
                var indices = source.GetIndices(s);
                for (var i = 0; i + 2 < indices.Length; i += 3)
                {
                    corners.Add(indices[i]); corners.Add(indices[i + 1]); corners.Add(indices[i + 2]);
                    subMeshOf.Add(s);
                }
            }
            var positions = source.vertices;
            var neck = NeckTuck.Find(skin, head, positions, corners, headTriangles);
            var band = neck.Band;

            Mesh copy;
            var from = new List<int>();
            var at = new List<Vector3>();
            var remap = new Dictionary<int, int>();
            var normalAt = new Dictionary<int, Vector3>();
            if (neck.Moved.Count == 0 && neck.Cap.Count == 0)
            {
                copy = Object.Instantiate(source);
                copy.lodCount = 1;
            }
            else
            {
                foreach (var pair in neck.Moved)
                {
                    remap[pair.Key] = positions.Length + from.Count;
                    from.Add(pair.Key);
                    at.Add(pair.Value);
                }
                if (neck.Cap.Count > 0)
                {
                    normalAt[from.Count] = neck.Up;
                    from.Add(neck.Cap[0].A);
                    at.Add(neck.Centre);
                }
                copy = WithVertices(source, from, at, normalAt);
            }
            var tucked = neck.Moved.Count > 0 || neck.Cap.Count > 0;
            copy.name = Tag(source.name, subMeshes);
            copy.subMeshCount = subMeshes * (tucked ? 3 : 2);
            var lists = new List<int>[copy.subMeshCount];
            for (var s = 0; s < lists.Length; s++) lists[s] = new List<int>();
            int Worn(int v) => remap.TryGetValue(v, out var moved) ? moved : v;
            for (var t = 0; t < subMeshOf.Count; t++)
            {
                var s = subMeshOf[t];
                var hidden = headTriangles[t] || band[t];
                var target = lists[hidden ? subMeshes + s : s];
                for (var c = 0; c < 3; c++) target.Add(corners[t * 3 + c]);
                if (!band[t]) continue;
                // The tucked copy: moved vertices are the new ones, the rest are shared with the body round it.
                var tuck = lists[subMeshes * 2 + s];
                for (var c = 0; c < 3; c++) tuck.Add(Worn(corners[t * 3 + c]));
            }
            // The cap over the neck's end, in the material of the body along its rim, facing the head.
            var centre = positions.Length + from.Count - 1;
            foreach (var edge in neck.Cap)
            {
                var cap = lists[subMeshes * 2 + subMeshOf[edge.Triangle]];
                int a = Worn(edge.A), b = Worn(edge.B);
                var pa = a < positions.Length ? positions[a] : at[a - positions.Length];
                var pb = b < positions.Length ? positions[b] : at[b - positions.Length];
                var faces = Vector3.Dot(Vector3.Cross(pa - neck.Centre, pb - neck.Centre), neck.Up) >= 0f;
                cap.Add(centre); cap.Add(faces ? a : b); cap.Add(faces ? b : a);
            }
            for (var s = 0; s < lists.Length; s++) copy.SetIndices(lists[s], MeshTopology.Triangles, s, false);
            copy.bounds = source.bounds;
            return copy;
        }

        /// <summary>
        /// The source mesh with copies of the vertices <paramref name="extra"/> appended, at <paramref name="at"/> (and, where
        /// given, the normal of <paramref name="normalAt"/>, by place in the list).
        /// </summary>
        static Mesh WithVertices(Mesh source, List<int> extra, List<Vector3> at, Dictionary<int, Vector3> normalAt)
        {
            var count = source.vertexCount + extra.Count;
            var mesh = new Mesh { indexFormat = count > 65535 ? UnityEngine.Rendering.IndexFormat.UInt32 : source.indexFormat };

            var vertices = new List<Vector3>();
            source.GetVertices(vertices);
            vertices.AddRange(at);
            mesh.SetVertices(vertices);
            if (source.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.Normal))
            {
                var normals = new List<Vector3>();
                source.GetNormals(normals);
                for (var e = 0; e < extra.Count; e++) normals.Add(normalAt.TryGetValue(e, out var n) ? n : normals[extra[e]]);
                mesh.SetNormals(normals);
            }
            if (source.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.Tangent))
            {
                var tangents = new List<Vector4>();
                source.GetTangents(tangents);
                foreach (var v in extra) tangents.Add(tangents[v]);
                mesh.SetTangents(tangents);
            }
            if (source.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.Color))
            {
                var colors = new List<Color32>();
                source.GetColors(colors);
                foreach (var v in extra) colors.Add(colors[v]);
                mesh.SetColors(colors);
            }
            for (var channel = 0; channel < 8; channel++)
            {
                var attribute = UnityEngine.Rendering.VertexAttribute.TexCoord0 + channel;
                if (!source.HasVertexAttribute(attribute)) continue;
                switch (source.GetVertexAttributeDimension(attribute))
                {
                    case 2: { var uv = new List<Vector2>(); source.GetUVs(channel, uv); foreach (var v in extra) uv.Add(uv[v]); mesh.SetUVs(channel, uv); break; }
                    case 3: { var uv = new List<Vector3>(); source.GetUVs(channel, uv); foreach (var v in extra) uv.Add(uv[v]); mesh.SetUVs(channel, uv); break; }
                    default: { var uv = new List<Vector4>(); source.GetUVs(channel, uv); foreach (var v in extra) uv.Add(uv[v]); mesh.SetUVs(channel, uv); break; }
                }
            }

            mesh.bindposes = source.bindposes;
            using (var counts = source.GetBonesPerVertex())
            using (var weights = source.GetAllBoneWeights())
            {
                if (counts.Length == source.vertexCount)
                {
                    var starts = new int[counts.Length];
                    for (int v = 0, start = 0; v < counts.Length; start += counts[v], v++) starts[v] = start;
                    var newCounts = new List<byte>(counts);
                    var newWeights = new List<BoneWeight1>(weights);
                    foreach (var v in extra)
                    {
                        newCounts.Add(counts[v]);
                        for (var k = 0; k < counts[v]; k++) newWeights.Add(weights[starts[v] + k]);
                    }
                    using (var c = new Unity.Collections.NativeArray<byte>(newCounts.ToArray(), Unity.Collections.Allocator.Temp))
                    using (var w = new Unity.Collections.NativeArray<BoneWeight1>(newWeights.ToArray(), Unity.Collections.Allocator.Temp))
                        mesh.SetBoneWeights(c, w);
                }
            }

            var deltas = new Vector3[source.vertexCount];
            var normalDeltas = new Vector3[source.vertexCount];
            var tangentDeltas = new Vector3[source.vertexCount];
            var outDeltas = new Vector3[count];
            var outNormals = new Vector3[count];
            var outTangents = new Vector3[count];
            for (var shape = 0; shape < source.blendShapeCount; shape++)
            {
                for (var frame = 0; frame < source.GetBlendShapeFrameCount(shape); frame++)
                {
                    source.GetBlendShapeFrameVertices(shape, frame, deltas, normalDeltas, tangentDeltas);
                    System.Array.Copy(deltas, outDeltas, deltas.Length);
                    System.Array.Copy(normalDeltas, outNormals, normalDeltas.Length);
                    System.Array.Copy(tangentDeltas, outTangents, tangentDeltas.Length);
                    for (var e = 0; e < extra.Count; e++)
                    {
                        outDeltas[source.vertexCount + e] = deltas[extra[e]];
                        outNormals[source.vertexCount + e] = normalDeltas[extra[e]];
                        outTangents[source.vertexCount + e] = tangentDeltas[extra[e]];
                    }
                    mesh.AddBlendShapeFrame(source.GetBlendShapeName(shape), source.GetBlendShapeFrameWeight(shape, frame), outDeltas, outNormals, outTangents);
                }
            }
            return mesh;
        }
    }

    /// <summary>
    /// The wearer's neck round the hidden head: the body near the cut pulled in toward the line from the neck bone to the
    /// head bone, down to a neck's width at the cut and less with distance from it, the way the hat fit tucks hair onto
    /// the head under a brim.
    /// </summary>
    internal static class NeckTuck
    {
        /// <summary>The band reaches this many neck lengths (neck bone to head bone) from the cut.</summary>
        const float Band = 1.5f;
        /// <summary>The neck's radius at the cut, in neck lengths.</summary>
        const float Radius = 0.55f;

        internal struct Edge
        {
            public int A, B, Triangle;
        }

        internal sealed class Result
        {
            /// <summary>Per body vertex in the band, where it goes.</summary>
            public readonly Dictionary<int, Vector3> Moved = new Dictionary<int, Vector3>();
            /// <summary>Per triangle: a body triangle with a moved vertex, drawn tucked for the wearer.</summary>
            public bool[] Band;
            /// <summary>The rim of the neck's end (body triangle edges on the cut, round the neck): the cap fans from Centre.</summary>
            public readonly List<Edge> Cap = new List<Edge>();
            public Vector3 Centre, Up;
        }

        /// <summary>The band round the cut and where it goes, and the rim to cap; nothing when the bones don't give a neck.</summary>
        internal static Result Find(SkinnedMeshRenderer skin, Transform head, Vector3[] positions, List<int> corners, bool[] headTriangles)
        {
            var result = new Result { Band = new bool[headTriangles.Length] };
            var moved = result.Moved;
            var neck = head.parent;
            if (neck == null) return result;
            var top = InMesh(skin, head);
            var bottom = InMesh(skin, neck);
            var length = Vector3.Distance(top, bottom);
            if (length < 1e-4f) return result;
            var axis = (top - bottom) / length;
            result.Up = axis;

            // The cut: positions on both a head and a body triangle.
            var onHead = new HashSet<Vector3>();
            var onBody = new HashSet<Vector3>();
            for (var t = 0; t < headTriangles.Length; t++)
                for (var c = 0; c < 3; c++)
                    (headTriangles[t] ? onHead : onBody).Add(positions[corners[t * 3 + c]]);
            var cut = new List<Vector3>();
            foreach (var p in onBody) if (onHead.Contains(p)) cut.Add(p);
            if (cut.Count == 0) return result;

            var reach = Band * length;
            var radius = Radius * length;
            var seen = new HashSet<int>();
            for (var t = 0; t < headTriangles.Length; t++)
            {
                if (headTriangles[t]) continue;
                for (var c = 0; c < 3; c++)
                {
                    var v = corners[t * 3 + c];
                    if (!seen.Add(v)) continue;
                    var p = positions[v];
                    var nearest = float.MaxValue;
                    foreach (var q in cut) nearest = Mathf.Min(nearest, (p - q).sqrMagnitude);
                    var w = 1f - Mathf.Sqrt(nearest) / reach;
                    if (w <= 0f) continue;
                    w = w * w * (3f - 2f * w);
                    var along = Vector3.Dot(p - bottom, axis);
                    var radial = p - bottom - along * axis;
                    var distance = radial.magnitude;
                    if (distance <= radius) continue;
                    moved[v] = bottom + along * axis + radial * Mathf.Lerp(1f, radius / distance, w);
                }
            }
            for (var t = 0; t < headTriangles.Length; t++)
                if (!headTriangles[t])
                    result.Band[t] = moved.ContainsKey(corners[t * 3]) || moved.ContainsKey(corners[t * 3 + 1]) || moved.ContainsKey(corners[t * 3 + 2]);
            FindRim(positions, corners, headTriangles, result, bottom, axis, radius);
            return result;
        }

        /// <summary>
        /// Body edges that only one body triangle has and a head triangle shares (by position: UV seams don't open it), near
        /// the line through the neck once tucked: the rim the cap closes. Its centre is their middle, raised to the rim's top.
        /// </summary>
        static void FindRim(Vector3[] positions, List<int> corners, bool[] headTriangles, Result result, Vector3 bottom, Vector3 axis, float radius)
        {
            var id = new Dictionary<Vector3, int>();
            int Weld(int v)
            {
                if (!id.TryGetValue(positions[v], out var w)) id[positions[v]] = w = id.Count;
                return w;
            }
            long Key(int a, int b) => a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
            var bodyUses = new Dictionary<long, int>();
            var headEdges = new HashSet<long>();
            for (var t = 0; t < headTriangles.Length; t++)
            {
                for (var c = 0; c < 3; c++)
                {
                    var key = Key(Weld(corners[t * 3 + c]), Weld(corners[t * 3 + (c + 1) % 3]));
                    if (headTriangles[t]) headEdges.Add(key);
                    else bodyUses[key] = bodyUses.TryGetValue(key, out var n) ? n + 1 : 1;
                }
            }
            Vector3 Worn(int v) => result.Moved.TryGetValue(v, out var p) ? p : positions[v];
            var sum = Vector3.zero;
            var highest = float.MinValue;
            for (var t = 0; t < headTriangles.Length; t++)
            {
                if (headTriangles[t]) continue;
                for (var c = 0; c < 3; c++)
                {
                    int a = corners[t * 3 + c], b = corners[t * 3 + (c + 1) % 3];
                    var key = Key(Weld(a), Weld(b));
                    if (bodyUses[key] != 1 || !headEdges.Contains(key)) continue;
                    Vector3 pa = Worn(a), pb = Worn(b);
                    var middle = (pa + pb) * 0.5f;
                    var along = Vector3.Dot(middle - bottom, axis);
                    if ((middle - bottom - along * axis).magnitude > radius * 2f) continue;
                    result.Cap.Add(new Edge { A = a, B = b, Triangle = t });
                    sum += pa + pb;
                    highest = Mathf.Max(highest, Vector3.Dot(pa - bottom, axis), Vector3.Dot(pb - bottom, axis));
                }
            }
            if (result.Cap.Count < 3)
            {
                result.Cap.Clear();
                return;
            }
            var centre = sum / (result.Cap.Count * 2);
            result.Centre = centre + axis * (highest - Vector3.Dot(centre - bottom, axis));
        }

        /// <summary>A bone's place in the mesh's own space as bound (its bind pose), else as it stands now.</summary>
        static Vector3 InMesh(SkinnedMeshRenderer skin, Transform bone)
        {
            var bones = skin.bones;
            var bindposes = skin.sharedMesh.bindposes;
            var index = System.Array.IndexOf(bones, bone);
            if (index >= 0 && index < bindposes.Length) return bindposes[index].inverse.MultiplyPoint3x4(Vector3.zero);
            return skin.transform.InverseTransformPoint(bone.position);
        }
    }
}
