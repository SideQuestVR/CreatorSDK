using System.Collections.Generic;
using System.Linq;
using BS;
using UnityEngine;

namespace BS.AvatarCreator
{
    /// <summary>
    /// Extra arms and legs (bone trees outside the humanoid skeleton shaped like a limb) and the humanoid limb each one can
    /// copy with a <see cref="BSLimbFollow"/>: an extra arm the arm on its side, an extra leg the leg on its side.
    /// </summary>
    internal static class LimbFollowSetup
    {
        internal sealed class Limb
        {
            internal Transform Root;
            internal bool Arm;
            /// <summary>0 left, 1 right.</summary>
            internal int Side;
            internal List<(Transform source, Transform target)> Pairs = new List<(Transform, Transform)>();
            internal string Copies => (Side == 0 ? "left " : "right ") + (Arm ? "arm" : "leg");
        }

        static readonly string[] Fingers = { "Thumb", "Index", "Middle", "Ring", "Little" };
        static readonly string[] Joints = { "Proximal", "Intermediate", "Distal" };

        /// <summary>The extra limbs of <paramref name="target"/>, each with its bone pairs (rest pose); a limb already following is included.</summary>
        internal static List<Limb> Find(GameObject target)
        {
            var limbs = new List<Limb>();
            var bones = AvatarRigCheck.HumanBones(target);
            if (!bones.TryGetValue("Hips", out var hips)) return limbs;
            var human = new HashSet<Transform>(bones.Values);
            var copies = new HashSet<Transform>(SkinFollow.Find(target).Select(p => p.bone));
            float Length(string a, string b) => bones.TryGetValue(a, out var x) && bones.TryGetValue(b, out var y) ? Vector3.Distance(x.position, y.position) : 0f;
            var arm = Length("LeftUpperArm", "LeftHand");
            var leg = Length("LeftUpperLeg", "LeftFoot");
            var up = target.transform.up;
            var floor = target.transform.position;
            var torso = new HashSet<Transform>(new[] { "Hips", "Spine", "Chest", "UpperChest", "Neck", "LeftShoulder", "RightShoulder" }
                .Select(n => bones.TryGetValue(n, out var b) ? b : null).Where(b => b != null));
            var lowBody = new HashSet<Transform> { hips };
            if (bones.TryGetValue("Spine", out var spine)) lowBody.Add(spine);
            bool Hand(Transform t) => t.childCount >= 3 && t.Cast<Transform>().All(c => (AvatarRigCheck.Farthest(c).position - t.position).magnitude < arm * 0.6f);

            foreach (var (chain, _) in AvatarRigCheck.ExtraChains(target, human))
                foreach (var branch in AvatarRigCheck.FreeBranches(chain, human).Distinct())
                {
                    if (copies.Contains(branch)) continue;
                    // The branch itself, or where it forks (a centaur's horse body into its legs and tail).
                    var taken = new List<Transform>();
                    foreach (var root in Starts(branch, Hand))
                    {
                        if (taken.Any(root.IsChildOf) || AvatarRigCheck.ChainLength(root) < 3) continue;
                        var path = Path(root, Hand);
                        var end = AvatarRigCheck.Farthest(root);
                        var reach = (end.position - root.position).magnitude;
                        var side = target.transform.InverseTransformPoint(root.position).x < 0f ? 0 : 1;
                        var limb = new Limb { Root = root, Side = side };
                        var above = HumanAbove(root, human);
                        if (Hand(path[path.Count - 1]) && arm > 0f && reach >= arm * 0.5f && torso.Contains(above))
                        {
                            limb.Arm = true;
                            ArmPairs(limb, bones, path);
                        }
                        // A leg stands: it reaches down to the floor, as the humanoid feet do.
                        else if (leg > 0f && reach >= leg * 0.5f && (lowBody.Contains(above) || root != branch) && !Forks(root, leg * 0.3f)
                                 && Vector3.Dot(end.position - floor, up) < leg * 0.2f && Vector3.Dot(root.position - end.position, up) >= leg * 0.4f)
                            LegPairs(limb, bones, path);
                        else continue;
                        if (limb.Pairs.Count < 2) continue;
                        // A copied turn only looks right on a leg that hangs like the humanoid one (a centaur's hind legs);
                        // one splayed out sideways (a spider's) would step into itself.
                        if (!limb.Arm && Vector3.Angle(Along(limb.Pairs[0].source), Along(limb.Pairs[0].target)) > 40f) continue;
                        limbs.Add(limb);
                        taken.Add(root);
                    }
                }
            return limbs;
        }

        /// <summary>Adds the <see cref="BSLimbFollow"/> for the limb rooted at <paramref name="rootName"/> under <paramref name="avatar"/> (in its rest pose).</summary>
        internal static bool Follow(GameObject avatar, string rootName)
        {
            var limb = Find(avatar).FirstOrDefault(l => l.Root.name == rootName);
            if (limb == null) return false;
            if (!limb.Root.TryGetComponent<BSLimbFollow>(out var follow)) follow = limb.Root.gameObject.AddComponent<BSLimbFollow>();
            follow.bones = limb.Pairs.Take(BSLimbFollow.MaxBones)
                .Select(p => BSLimbFollow.Pair(p.source, p.target, Quaternion.FromToRotation(Along(p.source), Along(p.target)))).ToArray();
            return true;
        }

        /// <summary>Which way the bone points: to its longest child, else on from its parent.</summary>
        static Vector3 Along(Transform bone)
        {
            Transform next = null;
            foreach (Transform child in bone)
                if (next == null || AvatarRigCheck.ChainLength(child) > AvatarRigCheck.ChainLength(next)) next = child;
            var dir = next != null ? next.position - bone.position : bone.parent != null ? bone.position - bone.parent.position : Vector3.down;
            return dir.sqrMagnitude > 1e-10f ? dir : Vector3.down;
        }

        internal static void Unfollow(GameObject avatar, string rootName)
        {
            foreach (var follow in avatar.GetComponentsInChildren<BSLimbFollow>(true))
                if (follow.name == rootName) Object.DestroyImmediate(follow);
        }

        /// <summary>From the root down its longest chain, stopping at the first bone that branches into three or more (a hand).</summary>
        static List<Transform> Path(Transform root, System.Func<Transform, bool> hand)
        {
            var path = new List<Transform>();
            for (var t = root; t != null;)
            {
                path.Add(t);
                if (t.childCount == 0 || hand(t)) break;
                Transform next = null;
                foreach (Transform child in t)
                    if (next == null || AvatarRigCheck.ChainLength(child) > AvatarRigCheck.ChainLength(next)) next = child;
                t = next;
            }
            return path;
        }

        /// <summary>The branch, then every bone where it forks (not a hand's fingers), parents first.</summary>
        static IEnumerable<Transform> Starts(Transform branch, System.Func<Transform, bool> hand)
        {
            yield return branch;
            foreach (var t in branch.GetComponentsInChildren<Transform>(true))
                if (t.childCount >= 2 && !hand(t))
                    foreach (Transform child in t) yield return child;
        }

        /// <summary>Somewhere under <paramref name="root"/> two long chains part (a body with legs, not one leg).</summary>
        static bool Forks(Transform root, float length) =>
            root.GetComponentsInChildren<Transform>(true).Any(t => t.Cast<Transform>()
                .Count(c => AvatarRigCheck.ChainLength(c) >= 2 && (AvatarRigCheck.Farthest(c).position - t.position).magnitude >= length) >= 2);

        static Transform HumanAbove(Transform t, HashSet<Transform> human)
        {
            for (t = t.parent; t != null; t = t.parent)
                if (human.Contains(t)) return t;
            return null;
        }

        static void ArmPairs(Limb limb, Dictionary<string, Transform> bones, List<Transform> path)
        {
            var s = limb.Side == 0 ? "Left" : "Right";
            var source = new[] { "Shoulder", "UpperArm", "LowerArm", "Hand" }.Select(n => bones.TryGetValue(s + n, out var b) ? b : null).Where(b => b != null).ToList();
            var hand = path[path.Count - 1];
            // From the hand up: shoulders vary, hands don't.
            for (int k = 0; k < Mathf.Min(path.Count, source.Count); k++)
                limb.Pairs.Insert(0, (source[source.Count - 1 - k], path[path.Count - 1 - k]));
            if (!bones.TryGetValue(s + "Hand", out var humanHand)) return;
            // Each finger to the humanoid finger pointing the most alike from its hand.
            var fingers = new List<(Transform proximal, List<Transform> chain)>();
            foreach (var f in Fingers)
            {
                var chain = Joints.Select(j => bones.TryGetValue($"{s} {f} {j}", out var b) ? b : null).TakeWhile(b => b != null).ToList();
                if (chain.Count > 0) fingers.Add((chain[0], chain));
            }
            var taken = new HashSet<int>();
            foreach (Transform child in hand)
            {
                var dir = child.position - hand.position;
                int best = -1;
                float bestAngle = 60f;
                for (int i = 0; i < fingers.Count; i++)
                {
                    if (taken.Contains(i)) continue;
                    var angle = Vector3.Angle(dir, fingers[i].proximal.position - humanHand.position);
                    if (angle < bestAngle) { bestAngle = angle; best = i; }
                }
                if (best < 0) continue;
                taken.Add(best);
                var t = child;
                foreach (var bone in fingers[best].chain)
                {
                    if (t == null) break;
                    limb.Pairs.Add((bone, t));
                    t = t.childCount > 0 ? t.GetChild(0) : null;
                }
            }
        }

        static void LegPairs(Limb limb, Dictionary<string, Transform> bones, List<Transform> path)
        {
            var s = limb.Side == 0 ? "Left" : "Right";
            var source = new[] { "UpperLeg", "LowerLeg", "Foot", "Toes" }.Select(n => bones.TryGetValue(s + n, out var b) ? b : null).Where(b => b != null).ToList();
            // From the hip down.
            for (int k = 0; k < Mathf.Min(path.Count, source.Count); k++)
                limb.Pairs.Add((source[k], path[k]));
        }
    }
}
