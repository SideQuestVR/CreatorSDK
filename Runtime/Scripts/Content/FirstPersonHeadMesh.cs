using System.Collections.Generic;
using UnityEngine;

namespace BS
{
    /// <summary>
    /// The head of a custom avatar, for hiding it from its wearer's own camera. Head = what the humanoid Head bone carries:
    /// a triangle with a vertex whose dominant bone is the Head bone or under it (the built-in human's live-head rule).
    /// <para>The Builder moves each skin's head triangles into sub-meshes of their own on the copy it builds, and names the
    /// mesh "&lt;name&gt; [fp-head k]": sub-meshes k and up are head, the material of sub-mesh k + i is that of sub-mesh i, and
    /// k 0 means the whole mesh is head. The app then only swaps materials for the own camera; it never needs to read the
    /// mesh, which a build usually leaves unreadable.</para>
    /// </summary>
    internal static class FirstPersonHeadMesh
    {
        const string Open = " [fp-head ";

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
                    if (counts[v] > 0)
                    {
                        // Unity sorts influences by weight: the first is the dominant bone.
                        var index = weights[offset].boneIndex;
                        var bone = index < bones.Length ? bones[index] : null;
                        headVertices[v] = bone != null && bone.IsChildOf(head);
                    }
                    offset += counts[v];
                }
            }
            var triangles = new List<bool>();
            for (var s = 0; s < mesh.subMeshCount; s++)
            {
                var indices = mesh.GetIndices(s);
                for (var i = 0; i + 2 < indices.Length; i += 3)
                {
                    var isHead = headVertices[indices[i]] || headVertices[indices[i + 1]] || headVertices[indices[i + 2]];
                    triangles.Add(isHead);
                    if (isHead) headCount++;
                }
            }
            return triangles.ToArray();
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
