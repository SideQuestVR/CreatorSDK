using System.Collections.Generic;
using UnityEngine;

namespace BS
{
    /// <summary>
    /// The head of a custom avatar, for hiding it from its wearer's own camera. Head = what the humanoid Head bone carries:
    /// a triangle with a vertex weighted at least <see cref="MinHeadWeight"/> to the Head bone or bones under it.
    /// <para>The Builder moves each skin's head triangles into sub-meshes of their own on the copy it builds, and names the
    /// mesh "&lt;name&gt; [fp-head k]": sub-meshes k and up are head, the material of sub-mesh k + i is that of sub-mesh i, and
    /// k 0 means the whole mesh is head. The app then only swaps materials for the own camera; it never needs to read the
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

        /// <summary>Where the head sub-meshes of a Builder-split mesh start; false for any other mesh.</summary>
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
            return firstHead == 0 || subMeshes == firstHead * 2;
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
        /// A copy of <paramref name="source"/> with each sub-mesh's head triangles moved to sub-mesh n + i, tagged; null when
        /// it has no head or only head. The caller saves it and doubles the materials.
        /// </summary>
        internal static Mesh Split(Mesh source, bool[] headTriangles, int headCount)
        {
            if (headCount == 0 || headCount == headTriangles.Length) return null;
            var subMeshes = source.subMeshCount;
            var copy = Object.Instantiate(source);
            copy.name = Tag(source.name, subMeshes);
            copy.lodCount = 1;
            copy.subMeshCount = subMeshes * 2;
            var triangle = 0;
            var body = new List<int>();
            var head = new List<int>();
            for (var s = 0; s < subMeshes; s++)
            {
                body.Clear();
                head.Clear();
                var indices = source.GetIndices(s);
                for (var i = 0; i + 2 < indices.Length; i += 3, triangle++)
                {
                    var target = headTriangles[triangle] ? head : body;
                    target.Add(indices[i]); target.Add(indices[i + 1]); target.Add(indices[i + 2]);
                }
                copy.SetIndices(body, MeshTopology.Triangles, s, false);
                copy.SetIndices(head, MeshTopology.Triangles, subMeshes + s, false);
            }
            return copy;
        }
    }
}
