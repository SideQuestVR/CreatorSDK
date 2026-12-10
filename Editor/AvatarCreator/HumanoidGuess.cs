using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEngine;

namespace BS.AvatarCreator
{
    /// <summary>
    /// Our own humanoid mapping, for when Unity's guess fails (extra arms, odd proportions) or picks the wrong bones (finger
    /// metacarpals). Reads bone names the common rigs use (Mixamo, Unreal, Blender, plain "upper_leg_L") and follows the
    /// hierarchy: legs under the hips, the spine up to the head, the arm set nearest the head, fingers under each hand.
    /// </summary>
    internal static class HumanoidGuess
    {
        static readonly string[] HipsNames = { "hips", "hip", "pelvis" };
        static readonly string[] ShoulderNames = { "shoulder", "clavicle", "collar", "collarbone" };
        static readonly string[] UpperArmNames = { "upperarm", "arm", "uparm", "humerus" };
        static readonly string[] LowerArmNames = { "forearm", "lowerarm", "lowarm", "elbow" };
        static readonly string[] HandNames = { "hand", "wrist" };
        static readonly string[] UpperLegNames = { "upleg", "upperleg", "thigh", "femur" };
        static readonly string[] LowerLegNames = { "leg", "lowerleg", "lowleg", "calf", "shin", "knee" };
        static readonly string[] FootNames = { "foot", "ankle" };
        static readonly string[] ToeNames = { "toebase", "toe", "toes", "ball" };
        static readonly (string human, string[] words)[] Fingers =
        {
            ("Thumb", new[] { "thumb" }), ("Index", new[] { "index" }), ("Middle", new[] { "middle" }),
            ("Ring", new[] { "ring" }), ("Little", new[] { "pinky", "little", "pinkie" }),
        };
        /// <summary>Helper bones that sit beside the real ones: never mapped.</summary>
        static readonly string[] Helpers = { "twist", "ik", "retarget", "dyn", "offset", "corrective", "helper", "roll", "end", "nub", "tip", "pole", "target", "attach", "socket", "weapon", "prop" };

        /// <summary>A human bone name ("LeftUpperArm", "Left Index Proximal", …) to the model's bone name; null when the required bones aren't all found.</summary>
        internal static Dictionary<string, string> Map(GameObject model) => Map(model, out _);

        /// <summary>As <see cref="Map(GameObject)"/>; <paramref name="why"/> says what's missing when it fails, and the partial mapping found.</summary>
        internal static Dictionary<string, string> Map(GameObject model, out string why) => Map(model, out why, out _);

        /// <summary>As <see cref="Map(GameObject, out string)"/>; <paramref name="byShape"/> is true when the bone names gave nothing and the skeleton's shape did.</summary>
        internal static Dictionary<string, string> Map(GameObject model, out string why, out bool byShape)
        {
            byShape = false;
            var named = ByName(model, out why);
            if (named != null) return named;
            var shaped = ByShape(model, out var shapeWhy);
            if (shaped == null) return null;
            byShape = true;
            why = shapeWhy;
            return shaped;
        }

        static Dictionary<string, string> ByName(GameObject model, out string why)
        {
            why = null;
            var all = model.GetComponentsInChildren<Transform>(true).Where(t => t != model.transform && t.GetComponent<Renderer>() == null).ToList();
            var info = all.ToDictionary(t => t, Read);
            var map = new Dictionary<string, Transform>();

            IEnumerable<Transform> Named(IEnumerable<Transform> pool, string[] names, int side) =>
                pool.Where(t => !info[t].helper && names.Contains(info[t].core) && (side == 0 || info[t].side == side));
            Transform Best(IEnumerable<Transform> found) =>
                found.OrderBy(t => info[t].copy).ThenBy(Depth).ThenByDescending(t => t.position.y).FirstOrDefault();

            // Hips: by name, else where the legs part.
            var hips = Best(Named(all, HipsNames, 0));
            if (hips == null)
            {
                var thighs = Named(all, UpperLegNames, 0).ToList();
                if (thighs.Count >= 2) hips = Common(thighs[0], thighs[1]);
            }
            if (hips == null) { why = "no hips"; return null; }
            map["Hips"] = hips;
            var under = all.Where(t => t.IsChildOf(hips) && t != hips).ToList();

            // Legs.
            foreach (var (side, s) in new[] { (1, "Left"), (2, "Right") })
            {
                var upper = Best(Named(under, UpperLegNames, side));
                if (upper == null) continue;
                var lower = Best(Named(Below(upper, all), LowerLegNames, side)) ?? LongestChild(upper);
                var foot = lower != null ? Best(Named(Below(lower, all), FootNames, side)) ?? LongestChild(lower) : null;
                var toes = foot != null ? Best(Named(Below(foot, all), ToeNames, side)) : null;
                Put(map, s + "UpperLeg", upper);
                Put(map, s + "LowerLeg", lower);
                Put(map, s + "Foot", foot);
                Put(map, s + "Toes", toes);
            }

            // Head, neck and the spine between.
            var legs = map.Where(p => p.Key.EndsWith("UpperLeg")).Select(p => p.Value).ToList();
            var body = under.Where(t => !legs.Any(t.IsChildOf)).ToList();
            var head = Best(Named(body, new[] { "head" }, 0));
            // No bone called just "head" (Unreal's "head_offset"): one that starts so.
            head ??= Best(body.Where(t => info[t].core.StartsWith("head") && !info[t].core.EndsWith("end")));
            if (head == null) { why = "no head"; return null; }
            var neck = Best(Named(body.Where(head.IsChildOf), new[] { "neck" }, 0));
            map["Head"] = head;
            if (neck != null && neck != head) map["Neck"] = neck;
            var spine = new List<Transform>();
            for (var t = (neck != null ? neck : head).parent; t != null && t != hips; t = t.parent) spine.Insert(0, t);
            if (spine.Count == 0) { why = "no spine between hips and neck"; return null; }
            map["Spine"] = spine[0];
            if (spine.Count >= 3) { map["Chest"] = spine[1]; map["UpperChest"] = spine[spine.Count - 1]; }
            else if (spine.Count == 2) map["Chest"] = spine[1];

            // Arms: the set off the spine nearest the head (extra arm pairs stay out).
            var spineSet = new HashSet<Transform>(spine);
            foreach (var (side, s) in new[] { (1, "Left"), (2, "Right") })
            {
                var arms = Named(body, UpperArmNames, side).Where(t => !t.IsChildOf(head) && Ancestors(t).Any(spineSet.Contains)).ToList();
                var upper = arms.OrderBy(t => info[t].copy).ThenByDescending(t => t.position.y).ThenBy(Depth).FirstOrDefault();
                if (upper == null) continue;
                var hand = Best(Named(Below(upper, all), HandNames, side));
                var lower = Best(Named(Below(upper, all).Where(t => hand == null || hand.IsChildOf(t)), LowerArmNames, side));
                if (lower == null && hand != null && hand.parent != upper) lower = hand.parent;
                if (hand == null && lower != null) hand = LongestChild(lower);
                if (upper.parent != null && ShoulderNames.Contains(info[upper.parent].core) && !spineSet.Contains(upper.parent)) Put(map, s + "Shoulder", upper.parent);
                Put(map, s + "UpperArm", upper);
                Put(map, s + "LowerArm", lower);
                Put(map, s + "Hand", hand);
                if (hand != null) MapFingers(map, hand, all, info, s);
            }

            // Eyes and jaw, when named so.
            foreach (var (side, s) in new[] { (1, "Left"), (2, "Right") })
                Put(map, s + "Eye", Best(Named(Below(head, all), new[] { "eye", "eyeball" }, side)));
            Put(map, "Jaw", Best(Named(Below(head, all), new[] { "jaw" }, 0)));

            string[] required = { "Hips", "Spine", "Head", "LeftUpperArm", "LeftLowerArm", "LeftHand", "RightUpperArm", "RightLowerArm", "RightHand",
                "LeftUpperLeg", "LeftLowerLeg", "LeftFoot", "RightUpperLeg", "RightLowerLeg", "RightFoot" };
            var partial = string.Join(", ", map.Select(p => p.Key + "=" + p.Value.name));
            if (!required.All(map.ContainsKey)) { why = "missing " + string.Join(", ", required.Where(r => !map.ContainsKey(r))) + " | " + partial; return null; }
            if (AvatarRigCheck.WrongMapping(map) is string wrong) { why = wrong + " | " + partial; return null; }
            why = partial;
            return map.ToDictionary(p => p.Key, p => p.Value.name);
        }

        /// <summary>
        /// For bones with no usable names ("joint_3", "Bone.012"): the hips are where two chains go down and one goes up, the
        /// legs follow those down, the spine goes up to where two chains go out sideways (the arms), the rest above is neck and head.
        /// An arm of three bones is upper arm, forearm and hand; one of four or more starts with a shoulder.
        /// </summary>
        static Dictionary<string, string> ByShape(GameObject model, out string why)
        {
            why = null;
            var all = model.GetComponentsInChildren<Transform>(true).Where(t => t != model.transform && t.GetComponent<Renderer>() == null && !Read(t).helper).ToList();
            var set = new HashSet<Transform>(all);
            List<Transform> Kids(Transform t) => t.Cast<Transform>().Where(set.Contains).ToList();
            // A chain from a bone down its longest branch, as far as it goes.
            List<Transform> Chain(Transform from)
            {
                var chain = new List<Transform>();
                for (var t = from; t != null; t = Kids(t).OrderByDescending(c => c.GetComponentsInChildren<Transform>(true).Length).FirstOrDefault()) chain.Add(t);
                return chain;
            }
            Vector3 Tip(Transform t) => Chain(t).Last().position;
            // How high and how low anything under a bone reaches (a spine's longest branch can be an arm hanging down).
            float Top(Transform t) => t.GetComponentsInChildren<Transform>(true).Where(set.Contains).Max(b => b.position.y);
            float Bottom(Transform t) => t.GetComponentsInChildren<Transform>(true).Where(set.Contains).Min(b => b.position.y);
            float height = all.Count > 0 ? all.Max(t => t.position.y) - all.Min(t => t.position.y) : 0f;
            if (height < 1e-4f) { why = "no skeleton"; return null; }
            float drop = height * 0.2f;

            Transform hips = null;
            List<Transform> down = null;
            Transform up = null;
            foreach (var t in all.OrderBy(Depth))
            {
                var kids = Kids(t);
                var legs = kids.Where(k => t.position.y - Top(k) > -drop * 0.5f && t.position.y - Bottom(k) > drop).OrderBy(k => Bottom(k)).Take(2).ToList();
                var spine = kids.Where(k => !legs.Contains(k) && Top(k) - t.position.y > drop).OrderByDescending(k => k.GetComponentsInChildren<Transform>(true).Length).FirstOrDefault();
                if (legs.Count == 2 && spine != null) { hips = t; down = legs; up = spine; break; }
            }
            if (hips == null) { why = "no bone where two legs and a spine part"; return null; }

            int SideOf(Transform t, Transform centre)
            {
                for (var b = t; b != null && b != centre; b = b.parent)
                    if (Read(b).side != 0) return Read(b).side;
                // No L/R in the names: Unity's left is -X on a model facing +Z.
                return t.position.x - centre.position.x < 0f ? 1 : 2;
            }

            var map = new Dictionary<string, Transform> { ["Hips"] = hips };
            if (SideOf(down[0], hips) == SideOf(down[1], hips)) { why = "the legs aren't one left, one right"; return null; }
            foreach (var leg in down)
            {
                var s = SideOf(leg, hips) == 1 ? "Left" : "Right";
                var chain = Chain(leg);
                if (chain.Count < 3) { why = $"{s.ToLowerInvariant()} leg has {chain.Count} bones"; return null; }
                Put(map, s + "UpperLeg", chain[0]);
                Put(map, s + "LowerLeg", chain[1]);
                Put(map, s + "Foot", chain[2]);
                if (chain.Count > 3) Put(map, s + "Toes", chain[3]);
            }

            // Up the spine to the first bone two chains leave sideways from: the arms.
            var spineBones = new List<Transform>();
            Transform split = null;
            List<Transform> armRoots = null;
            for (var t = up; t != null;)
            {
                spineBones.Add(t);
                var kids = Kids(t);
                // Off to one side on average (the spine going on carries both arms, so it averages out to the middle).
                var side = kids.Where(k => Mathf.Abs(k.GetComponentsInChildren<Transform>(true).Where(set.Contains).Average(b => b.position.x) - t.position.x) > height * 0.07f).ToList();
                if (side.Count >= 2)
                {
                    var l = side.Where(k => SideOf(k, t) == 1).OrderByDescending(k => k.GetComponentsInChildren<Transform>(true).Length).FirstOrDefault();
                    var r = side.Where(k => SideOf(k, t) == 2).OrderByDescending(k => k.GetComponentsInChildren<Transform>(true).Length).FirstOrDefault();
                    if (l != null && r != null) { split = t; armRoots = new List<Transform> { l, r }; break; }
                }
                t = kids.Where(k => !side.Contains(k)).OrderByDescending(Top).FirstOrDefault();
            }
            if (split == null) { why = "no arms off the spine"; return null; }
            var neckChain = Kids(split).Where(k => !armRoots.Contains(k)).OrderByDescending(Top).Select(Chain).FirstOrDefault();
            if (neckChain == null || neckChain.Count == 0) { why = "nothing above the arms for a head"; return null; }
            // Spine: up to three bones from the hips to the arms (the top one carries the arms).
            map["Spine"] = spineBones[0];
            if (spineBones.Count >= 3) { map["Chest"] = spineBones[1]; map["UpperChest"] = spineBones[spineBones.Count - 1]; }
            else if (spineBones.Count == 2) map["Chest"] = spineBones[1];
            if (neckChain.Count >= 2) { map["Neck"] = neckChain[0]; map["Head"] = neckChain[1]; }
            else map["Head"] = neckChain[0];

            foreach (var root in armRoots)
            {
                var s = SideOf(root, split) == 1 ? "Left" : "Right";
                var chain = Chain(root);
                if (chain.Count < 3) { why = $"{s.ToLowerInvariant()} arm has {chain.Count} bones"; return null; }
                var i = 0;
                // A short first bone ahead of a long one is a shoulder.
                if (chain.Count >= 4 && (chain[1].position - chain[0].position).magnitude < 0.6f * (chain[2].position - chain[1].position).magnitude)
                    Put(map, s + "Shoulder", chain[i++]);
                Put(map, s + "UpperArm", chain[i]);
                Put(map, s + "LowerArm", chain[i + 1]);
                Put(map, s + "Hand", chain[i + 2]);
            }
            if (AvatarRigCheck.WrongMapping(map) is string wrong) { why = wrong; return null; }
            why = string.Join(", ", map.Select(p => p.Key + "=" + p.Value.name));
            return map.ToDictionary(p => p.Key, p => p.Value.name);
        }

        static void MapFingers(Dictionary<string, Transform> map, Transform hand, List<Transform> all, Dictionary<Transform, (string core, int side, bool helper, bool copy)> info, string s)
        {
            string[] joints = { "Proximal", "Intermediate", "Distal" };
            foreach (var (finger, words) in Fingers)
            {
                var chain = Below(hand, all)
                    .Where(t => words.Any(w => info[t].core.Contains(w)) && !info[t].core.Contains("metacarpal") && !info[t].helper)
                    .OrderBy(Depth).ToList();
                if (chain.Count == 0) continue;
                // Follow one chain from the first bone down.
                var first = chain[0];
                var bones = new List<Transform> { first };
                for (var t = first; bones.Count < 3;)
                {
                    var next = chain.FirstOrDefault(c => c.parent == t);
                    if (next == null) break;
                    bones.Add(next);
                    t = next;
                }
                for (var j = 0; j < bones.Count; j++) map[$"{s} {finger} {joints[j]}"] = bones[j];
            }
        }

        static void Put(Dictionary<string, Transform> map, string human, Transform bone)
        {
            if (bone != null && !map.ContainsValue(bone)) map[human] = bone;
        }

        /// <summary>A twist, IK, retarget or other helper bone by its name: never a humanoid bone.</summary>
        internal static bool IsHelper(string boneName) => Read(boneName).helper;

        /// <summary>The name without rig prefix, side or numbers ("mixamorig:LeftForeArm" → "forearm", "thigh_l" → "thigh"), its side (1 left, 2 right), and flags.</summary>
        static (string core, int side, bool helper, bool copy) Read(Transform t) => Read(t.name);

        static (string core, int side, bool helper, bool copy) Read(string boneName)
        {
            var name = boneName.Substring(boneName.LastIndexOf(':') + 1);
            // ".001" and the like: Blender's copies (a second arm set).
            var copy = Regex.IsMatch(name, @"\.\d{3}$");
            name = Regex.Replace(name, @"\.\d{3}$", "");
            var spaced = Regex.Replace(name, "([a-z0-9])([A-Z])", "$1 $2");
            var tokens = Regex.Split(spaced.ToLowerInvariant(), "[^a-z0-9]+").Where(x => x.Length > 0).ToList();
            var side = 0;
            foreach (var token in tokens)
            {
                if (token == "l" || token == "left" || token == "lf") side = 1;
                else if (token == "r" || token == "right" || token == "rt") side = 2;
            }
            var words = tokens.Where(x => x != "l" && x != "left" && x != "lf" && x != "r" && x != "right" && x != "rt" && x != "def" && x != "bip" && x != "bip01").ToList();
            var helper = words.Any(w => Helpers.Contains(Regex.Replace(w, @"\d+$", "")));
            var core = Regex.Replace(string.Concat(words), @"\d+", "");
            return (core, side, helper, copy);
        }

        static int Depth(Transform t)
        {
            var d = 0;
            for (; t.parent != null; t = t.parent) d++;
            return d;
        }

        static IEnumerable<Transform> Ancestors(Transform t)
        {
            for (t = t.parent; t != null; t = t.parent) yield return t;
        }

        static IEnumerable<Transform> Below(Transform root, List<Transform> all) => all.Where(t => t != root && t.IsChildOf(root));

        static Transform Common(Transform a, Transform b) => Ancestors(a).FirstOrDefault(b.IsChildOf);

        /// <summary>The child with the most bones under it: where a limb goes on when the names don't say.</summary>
        static Transform LongestChild(Transform t) =>
            t.Cast<Transform>().Where(c => c.GetComponent<Renderer>() == null).OrderByDescending(c => c.GetComponentsInChildren<Transform>(true).Length).FirstOrDefault();
    }
}
