using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace BS.AvatarCreator
{
    /// <summary>
    /// Skin weighted to a second copy of a limb: rigs exported for retargeting often carry a parallel arm or leg chain
    /// ("upperarm_retarget_rt" beside "upperarm_r") that the mesh follows while the humanoid map names the other one.
    /// FlexaBody moves only the mapped bones, so that skin stays behind and tears. The fix gives each such bone a follower
    /// under the mapped bone it lies on, at the same rest pose, and points the renderers at the followers: the mesh looks
    /// the same at rest and moves with the real limb, for the wearer and (from the sent humanoid bones) for everyone else.
    /// </summary>
    internal static class SkinFollow
    {
        internal const string Mark = " (follows ";

        /// <summary>The skinned bones lying on a humanoid bone they don't hang under (two or more in one chain), and that bone.</summary>
        internal static List<(Transform bone, Transform human)> Find(GameObject root)
        {
            var found = new List<(Transform, Transform)>();
            var humanoid = AvatarRigCheck.HumanoidBones(root);
            if (humanoid.Count == 0) return found;
            var near = Mathf.Clamp(0.03f * AvatarRigCheck.MeshBounds(root).size.y, 0.02f, 0.08f);
            var matched = new Dictionary<Transform, Transform>();
            // Parents first, so a bone can prefer the humanoid bone that hangs where its own parent lies (the hand under the
            // forearm, not the thumb that happens to sit closer).
            foreach (var bone in Weighted(root).OrderBy(Depth))
            {
                if (humanoid.Contains(bone) || bone.name.Contains(Mark)) continue;
                var parent = bone.parent == null ? null : matched.TryGetValue(bone.parent, out var p) ? p : humanoid.Contains(bone.parent) ? bone.parent : null;
                Transform best = null;
                var bestScore = float.MaxValue;
                foreach (var human in humanoid)
                {
                    var d = Vector3.Distance(bone.position, human.position);
                    if (d > near || bone.IsChildOf(human) || human.IsChildOf(bone)) continue;
                    var score = human.parent == parent ? d - near : d;
                    if (score >= bestScore) continue;
                    best = human;
                    bestScore = score;
                }
                if (best != null) matched[bone] = best;
            }
            // A lone bone near a joint is a pad or a twist helper; a copy of a limb is a chain lying on the limb's chain:
            // its child lies on the humanoid bone's child, or its parent on the humanoid bone's parent.
            foreach (var pair in matched)
                if (matched.Any(o => (o.Key.parent == pair.Key && o.Value.parent == pair.Value) || (pair.Key.parent == o.Key && pair.Value.parent == o.Value)))
                    found.Add((pair.Key, pair.Value));
            return found;
        }

        /// <summary>Puts the skin of every bone <see cref="Find"/> names on the real bones; how many bones moved over.</summary>
        internal static int Apply(GameObject root)
        {
            var pairs = Find(root);
            if (pairs.Count == 0) return 0;
            var followers = new Dictionary<Transform, Transform>();
            foreach (var (bone, human) in pairs) followers[bone] = Follower(bone, human, human.name);
            // Skinned bones under a moved one (a copied hand's fingers) ride on its follower.
            var weighted = Weighted(root);
            bool added;
            do
            {
                added = false;
                foreach (var bone in weighted)
                    if (!followers.ContainsKey(bone) && bone.parent != null && followers.TryGetValue(bone.parent, out var parent))
                    {
                        followers[bone] = Follower(bone, parent, bone.parent.name);
                        added = true;
                    }
            } while (added);
            foreach (var skinned in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var bones = skinned.bones;
                var changed = false;
                for (int i = 0; i < bones.Length; i++)
                    if (bones[i] != null && followers.TryGetValue(bones[i], out var f))
                    {
                        bones[i] = f;
                        changed = true;
                    }
                if (changed) skinned.bones = bones;
                if (skinned.rootBone != null && followers.TryGetValue(skinned.rootBone, out var r)) skinned.rootBone = r;
            }
            return followers.Count;
        }

        static int Depth(Transform t)
        {
            var depth = 0;
            for (; t != null; t = t.parent) depth++;
            return depth;
        }

        static Transform Follower(Transform bone, Transform under, string follows)
        {
            var follower = new GameObject(bone.name + Mark + follows + ")").transform;
            follower.SetParent(under, false);
            follower.SetPositionAndRotation(bone.position, bone.rotation);
            var a = bone.lossyScale;
            var b = under.lossyScale;
            follower.localScale = new Vector3(a.x / b.x, a.y / b.y, a.z / b.z);
            return follower;
        }

        static HashSet<Transform> Weighted(GameObject root)
        {
            var weighted = new HashSet<Transform>();
            foreach (var skinned in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var mesh = skinned.sharedMesh;
                if (mesh == null) continue;
                var bones = skinned.bones;
                foreach (var weight in mesh.GetAllBoneWeights())
                    if (weight.weight > 0f && weight.boneIndex < bones.Length && bones[weight.boneIndex] != null)
                        weighted.Add(bones[weight.boneIndex]);
            }
            return weighted;
        }
    }
}
