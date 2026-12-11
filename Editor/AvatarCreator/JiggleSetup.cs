using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using GatorDragonGames.JigglePhysics;
using UnityEditor;
using UnityEngine;

namespace BS.AvatarCreator
{
    /// <summary>Jiggle step: suggested chains, per-bone stiffness, and JiggleRigs written onto the avatar prefab.</summary>
    internal static class JiggleSetup
    {
        internal sealed class Preset
        {
            internal string Name;
            internal float Stiffness, Drag, AngleLimit, Gravity, AirDrag;
        }

        /// <summary>Feel by what the chain looks like (drag, gravity, swing); hair matches the app's own hair rigs (AvatarJiggleImport).</summary>
        internal static readonly Preset[] Presets =
        {
            new Preset { Name = "Hair", Stiffness = 0.3f, Drag = 0.6f, AngleLimit = 0.25f, Gravity = 0.08f, AirDrag = 0.2f },
            new Preset { Name = "Tail", Stiffness = 0.55f, Drag = 0.3f, AngleLimit = 0.5f, Gravity = 0.3f, AirDrag = 0.05f },
            new Preset { Name = "Ears", Stiffness = 0.75f, Drag = 0.4f, AngleLimit = 0.3f, Gravity = 0.05f, AirDrag = 0.1f },
            new Preset { Name = "Skirt / cloth", Stiffness = 0.4f, Drag = 0.5f, AngleLimit = 0.35f, Gravity = 0.5f, AirDrag = 0.1f },
            new Preset { Name = "Soft body", Stiffness = 0.85f, Drag = 0.7f, AngleLimit = 0.15f, Gravity = 0.05f, AirDrag = 0f },
            new Preset { Name = "Accessory", Stiffness = 0.5f, Drag = 0.2f, AngleLimit = 0.6f, Gravity = 1f, AirDrag = 0f },
        };

        static readonly string[] Words = { "hair", "tail", "ear", "skirt", "breast", "boob", "belly", "cape", "tie", "ribbon", "wing", "antenna", "pony", "braid", "jiggle", "dynamic" };
        static readonly FieldInfo DataField = typeof(JiggleRig).GetField("jiggleRigData", BindingFlags.Instance | BindingFlags.NonPublic);

        internal struct Candidate
        {
            internal Transform Root;
            internal int Bones;
            internal string Why;
        }

        /// <summary>Bones worth a jiggle rig: skinned chains outside the skeleton, and bones named like hair, tails, ears.</summary>
        internal static List<Candidate> Candidates(GameObject target)
        {
            var humanoid = AvatarRigCheck.HumanoidBones(target);
            var found = new List<Candidate>();
            var seen = new HashSet<Transform>();
            foreach (var (root, depth) in AvatarRigCheck.ExtraChains(target, humanoid))
            {
                if (HoldsSkeleton(root, humanoid)) continue;
                if (seen.Add(root)) found.Add(new Candidate { Root = root, Bones = depth, Why = "chain outside the skeleton" });
            }
            foreach (var t in target.GetComponentsInChildren<Transform>(true))
            {
                if (humanoid.Contains(t) || t.childCount == 0 || t.GetComponent<Renderer>() != null || seen.Contains(t) || HoldsSkeleton(t, humanoid)) continue;
                if (seen.Any(root => t.IsChildOf(root))) continue;
                if (!Named(t.name, Words)) continue;
                if (t.parent != null && Named(t.parent.name, Words) && !humanoid.Contains(t.parent)) continue;
                seen.Add(t);
                found.Add(new Candidate { Root = t, Bones = AvatarRigCheck.Depth(t, humanoid), Why = "named like one" });
            }
            return found;
        }

        /// <summary>
        /// A word of <paramref name="name"/> (split at case changes and symbols) starts with one of <paramref name="words"/>, or ends
        /// with one of four letters or more: "LeftEar", "ear.L" and "Sidehair" count, "forearm" and "rear" don't.
        /// </summary>
        static bool Named(string name, string[] words) =>
            System.Text.RegularExpressions.Regex.Split(System.Text.RegularExpressions.Regex.Replace(name, "([a-z0-9])([A-Z])", "$1 $2").ToLowerInvariant(), "[^a-z]+")
                .Any(token => token.Length > 0 && words.Any(w => token.StartsWith(w) || (w.Length >= 4 && token.EndsWith(w))));

        /// <summary>The preset its name suggests (the chain's own bones too); Accessory when nothing matches.</summary>
        internal static Preset PresetFor(Transform root) => Presets[Suggest(root) is var i && i >= 0 ? i : Presets.Length - 1];

        static int Suggest(Transform root)
        {
            var names = root.GetComponentsInChildren<Transform>(true).Select(t => t.name).ToList();
            string[][] words =
            {
                new[] { "hair", "pony", "braid", "bang" }, new[] { "tail" }, new[] { "ear" }, new[] { "skirt", "cape", "cloth", "dress", "coat" },
                new[] { "breast", "boob", "belly", "butt", "chest" }, Array.Empty<string>(),
            };
            for (var i = 0; i < words.Length; i++)
                if (words[i].Length > 0 && names.Any(n => Named(n, words[i]))) return i;
            return -1;
        }

        /// <summary>Every bone that could root a rig: outside the skeleton, with children.</summary>
        internal static List<Transform> AnyBones(GameObject target)
        {
            var humanoid = AvatarRigCheck.HumanoidBones(target);
            return target.GetComponentsInChildren<Transform>(true)
                .Where(t => t != target.transform && !humanoid.Contains(t) && t.childCount > 0 && t.GetComponent<Renderer>() == null && !HoldsSkeleton(t, humanoid))
                .ToList();
        }

        internal struct BoneEntry
        {
            /// <summary>The bone, the skeleton bone it hangs from, how far below that it sits (0: right under it).</summary>
            internal Transform Bone, Group;
            internal int Depth;
            /// <summary>Bones in its longest chain, itself included (1: a single bone, like a breast or a cheek).</summary>
            internal int Longest;
            internal bool Suggested;
            /// <summary>A rig moves it already.</summary>
            internal bool Jiggles;
        }

        /// <summary>
        /// Every bone that can jiggle: not a skeleton bone, no mesh on it, nothing of the skeleton under it, not jiggling yet,
        /// and moving some of the mesh (it or a bone under it has skin weights; end bones and finger tips don't).
        /// In hierarchy order, grouped by the skeleton bone above.
        /// </summary>
        internal static List<BoneEntry> Bones(GameObject prefab)
        {
            var humanoid = AvatarRigCheck.HumanoidBones(prefab);
            var suggested = new HashSet<Transform>(Candidates(prefab).Select(c => c.Root));
            var weighted = Weighted(prefab);
            var list = new List<BoneEntry>();
            foreach (var t in prefab.GetComponentsInChildren<Transform>(true))
            {
                if (!Movable(t, prefab, humanoid)) continue;
                if (!t.GetComponentsInChildren<Transform>(true).Any(weighted.Contains)) continue;
                var longest = Longest(t, prefab, humanoid, weighted);
                if (longest == 1 && Continuation(t, humanoid)) continue;
                var group = t.parent;
                var depth = 0;
                while (group != null && !humanoid.Contains(group) && group != prefab.transform) { group = group.parent; depth++; }
                list.Add(new BoneEntry { Bone = t, Group = group, Depth = depth, Longest = longest, Suggested = suggested.Contains(t), Jiggles = Jiggled(prefab, t) });
            }
            return list.GroupBy(e => e.Group).SelectMany(g => g).ToList();
        }

        /// <summary>
        /// A single bone carrying a skeleton bone straight on (a fingertip, a toe end, the top of the head): it bends with
        /// its parent, there is nothing to jiggle.
        /// </summary>
        static bool Continuation(Transform t, HashSet<Transform> humanoid)
        {
            var parent = t.parent;
            if (parent == null || parent.parent == null || !humanoid.Contains(parent)) return false;
            var along = parent.position - parent.parent.position;
            var on = t.position - parent.position;
            return along.sqrMagnitude > 1e-8f && on.sqrMagnitude > 1e-8f && Vector3.Angle(along, on) < 25f;
        }

        /// <summary>Bones some vertex of the avatar's skinned meshes follows.</summary>
        static HashSet<Transform> Weighted(GameObject prefab)
        {
            var weighted = new HashSet<Transform>();
            foreach (var skinned in prefab.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var mesh = skinned.sharedMesh;
                var bones = skinned.bones;
                if (mesh == null || bones == null) continue;
                var used = new bool[bones.Length];
                foreach (var w in mesh.GetAllBoneWeights())
                    if (w.weight > 0f && w.boneIndex < used.Length) used[w.boneIndex] = true;
                for (int i = 0; i < bones.Length; i++)
                    if (used[i] && bones[i] != null) weighted.Add(bones[i]);
            }
            return weighted;
        }

        static bool Movable(Transform t, GameObject prefab, HashSet<Transform> humanoid) =>
            t != prefab.transform && !humanoid.Contains(t) && t.GetComponent<Renderer>() == null && !HoldsSkeleton(t, humanoid);

        /// <summary>A child the chain goes on into: it can move and it moves some of the mesh.</summary>
        static bool Continues(Transform child, GameObject prefab, HashSet<Transform> humanoid, HashSet<Transform> weighted) =>
            Movable(child, prefab, humanoid) && child.GetComponentsInChildren<Transform>(true).Any(weighted.Contains);

        static bool IsEnd(Transform t, GameObject prefab, HashSet<Transform> humanoid, HashSet<Transform> weighted) =>
            Movable(t, prefab, humanoid) && t.GetComponentsInChildren<Renderer>(true).Length == 0 && !t.GetComponentsInChildren<Transform>(true).Any(weighted.Contains);

        static int Longest(Transform t, GameObject prefab, HashSet<Transform> humanoid, HashSet<Transform> weighted)
        {
            var most = 0;
            foreach (Transform child in t)
                if (Continues(child, prefab, humanoid, weighted)) most = Mathf.Max(most, Longest(child, prefab, humanoid, weighted));
            return most + 1;
        }

        /// <summary>The bones a new rig from <paramref name="root"/> would swing: down to the chain's end, stopping at other rigs.</summary>
        internal static List<Transform> NewChain(Transform root, GameObject prefab)
        {
            var humanoid = AvatarRigCheck.HumanoidBones(prefab);
            var weighted = Weighted(prefab);
            return Chain(root, Longest(root, prefab, humanoid, weighted), prefab).moving.Where(t => t.GetComponentsInChildren<Transform>(true).Any(weighted.Contains)).ToList();
        }

        /// <summary>The bones a chain of <paramref name="length"/> from <paramref name="root"/> moves, and its first bones past that.</summary>
        internal static (List<Transform> moving, List<Transform> cut) Chain(Transform root, int length, GameObject prefab)
        {
            var humanoid = AvatarRigCheck.HumanoidBones(prefab);
            var weighted = Weighted(prefab);
            // A rig never reaches into another: that one's bones would be moved twice.
            var rigRoots = new HashSet<Transform>(prefab.GetComponentsInChildren<JiggleRig>(true).Select(r => ((JiggleRigData)DataField.GetValue(r)).rootBone).Where(b => b != null));
            var moving = new List<Transform>();
            var cut = new List<Transform>();
            void Walk(Transform t, int depth)
            {
                moving.Add(t);
                foreach (Transform child in t)
                {
                    if (depth + 1 < length && !rigRoots.Contains(child) && Continues(child, prefab, humanoid, weighted)) Walk(child, depth + 1);
                    // An end bone (no skin on it or below): the tip the last bone swings on, so its length and direction are right.
                    else if (!rigRoots.Contains(child) && IsEnd(child, prefab, humanoid, weighted)) moving.AddRange(child.GetComponentsInChildren<Transform>(true));
                    else cut.Add(child);
                }
            }
            Walk(root, 0);
            return (moving, cut);
        }

        static bool HoldsSkeleton(Transform t, HashSet<Transform> humanoid) =>
            t.GetComponentsInChildren<Transform>(true).Any(c => c != t && humanoid.Contains(c));

        /// <summary>True when <paramref name="bone"/> already sits in one of the prefab's jiggle rigs, or is one's root.</summary>
        internal static bool Jiggled(GameObject prefab, Transform bone) =>
            prefab.GetComponentsInChildren<JiggleRig>(true).Select(r => (JiggleRigData)DataField.GetValue(r)).Any(d => d.rootBone == bone || Moves(d, bone));

        /// <summary>The rig moves <paramref name="bone"/>: it sits under the rig's root, and not past a bone the rig leaves out.</summary>
        static bool Moves(JiggleRigData data, Transform bone)
        {
            if (data.rootBone == null || !bone.IsChildOf(data.rootBone)) return false;
            if (data.excludeRoot && bone == data.rootBone) return false;
            var excluded = data.excludedTransforms ?? Array.Empty<Transform>();
            for (var t = bone; t != null && t != data.rootBone.parent; t = t.parent)
                if (Array.IndexOf(excluded, t) >= 0) return false;
            return true;
        }

        internal static string PathOf(Transform t, GameObject root) => AnimationUtility.CalculateTransformPath(t, root.transform);

        /// <summary>
        /// Adds a rig moving the prefab's bone <paramref name="bonePath"/> and every bone below it down to the chain's end (a bone
        /// alone swings on its own end), at <paramref name="stiffness"/> (0..1).
        /// </summary>
        internal static void AddRig(GameObject prefab, string bonePath, float stiffness) =>
            EditPrefab(prefab, root =>
            {
                var bone = bonePath.Length == 0 ? root.transform : root.transform.Find(bonePath);
                if (bone == null) throw new InvalidOperationException($"No bone {bonePath} in the prefab.");
                if (Jiggled(root, bone)) throw new InvalidOperationException($"{bone.name} already jiggles.");
                // Down to the chain's end; a bone whose chain runs straight into another rig swings alone, on its own tip.
                var length = NewChain(bone, root).Count <= 1 ? 1 : Longest(bone, root, AvatarRigCheck.HumanoidBones(root), Weighted(root));
                var (_, cut) = Chain(bone, length, root);
                if (length <= 1)
                {
                    // A lone bone needs a tip to swing on: without one, JigglePhysics hangs it as a 25 cm upright stick.
                    var tip = TipOf(bone);
                    cut.Remove(tip);
                    cut.AddRange(tip.Cast<Transform>());
                }
                var rig = bone.gameObject.AddComponent<JiggleRig>();
                var data = JiggleRigData.Default();
                data.excludeRoot = false;
                data.excludedTransforms = cut.ToArray();
                DataField.SetValue(rig, Data(bone, PresetFor(bone), stiffness, data));
            });

        const string TipSuffix = "_JiggleTip";

        /// <summary>The bone's end: its child furthest on along the bone, or a new one there (named <c>…_JiggleTip</c>).</summary>
        static Transform TipOf(Transform bone)
        {
            var along = bone.parent != null ? bone.position - bone.parent.position : bone.up;
            var tip = bone.Cast<Transform>().OrderByDescending(c => Vector3.Dot(c.position - bone.position, along.normalized)).FirstOrDefault();
            if (tip != null && Vector3.Dot(tip.position - bone.position, along) > 0f) return tip;
            var made = new GameObject(bone.name + TipSuffix).transform;
            made.SetParent(bone, false);
            made.position = bone.position + along.normalized * Mathf.Clamp(along.magnitude * 0.5f, 0.03f, 0.15f);
            return made;
        }

        /// <summary>
        /// Each bone's stiffness (0..1), keyed by its path from the prefab root. JigglePhysics reads stiffness per point along the
        /// chain (by distance from the root), so a bone's value goes on the point it swings: its end.
        /// </summary>
        internal static void SetStiffness(GameObject prefab, JiggleRig rigInAsset, Dictionary<string, float> bones)
        {
            var path = PathOf(rigInAsset.transform, prefab);
            var index = Array.IndexOf(rigInAsset.GetComponents<JiggleRig>(), rigInAsset);
            EditPrefab(prefab, root =>
            {
                var rig = (path.Length == 0 ? root.transform : root.transform.Find(path))?.GetComponents<JiggleRig>().ElementAtOrDefault(index);
                if (rig == null || !ApplyStiffness(rig, root.transform, bones)) return;
                if (PrefabUtility.IsPartOfPrefabInstance(rig)) PrefabUtility.RecordPrefabInstancePropertyModifications(rig);
            });
        }

        /// <summary>
        /// Sets the stiffness on the matching rig of a running copy of the prefab (the preview's), so a slider shows its feel
        /// as it moves, before anything is saved.
        /// </summary>
        internal static void LiveStiffness(GameObject prefab, JiggleRig rigInAsset, GameObject copy, Dictionary<string, float> bones)
        {
            if (copy == null || rigInAsset == null) return;
            var path = PathOf(rigInAsset.transform, prefab);
            var index = Array.IndexOf(rigInAsset.GetComponents<JiggleRig>(), rigInAsset);
            var rig = (path.Length == 0 ? copy.transform : copy.transform.Find(path))?.GetComponents<JiggleRig>().ElementAtOrDefault(index);
            if (rig == null || !ApplyStiffness(rig, copy.transform, bones)) return;
            try { rig.UpdateParameters(); }
            catch (Exception) { }
        }

        /// <summary>Writes per-bone stiffness (bone paths under <paramref name="root"/>) into the rig as a curve along it.</summary>
        static bool ApplyStiffness(JiggleRig rig, Transform root, Dictionary<string, float> bones)
        {
            {
                var data = (JiggleRigData)DataField.GetValue(rig);
                data.BuildNormalizedDistanceFromRootList();
                float Of(Transform point)
                {
                    // The bone ending at this point; the root point takes the root bone's own value.
                    for (var t = point == data.rootBone ? point : point.parent; t != null; t = t.parent)
                    {
                        if (bones.TryGetValue(PathOf(t, root.gameObject), out var v)) return Mathf.Clamp01(v);
                        if (t == data.rootBone) break;
                    }
                    return data.jiggleTreeInputParameters.stiffness.Evaluate(0f);
                }
                var keys = (data.transformCachedData ?? Array.Empty<JiggleTransformCachedData>())
                    .Where(c => c.bone != null)
                    .GroupBy(c => Mathf.Round(c.normalizedDistanceFromRoot * 1000f) / 1000f)
                    .OrderBy(g => g.Key)
                    .Select(g => new Keyframe(g.Key, g.Average(c => Of(c.bone))))
                    .ToList();
                if (keys.Count == 0) return false;
                if (keys.Count == 1) keys.Add(new Keyframe(1f, keys[0].value));
                var curve = new AnimationCurve(keys.ToArray());
                for (int i = 0; i < curve.length; i++)
                {
                    AnimationUtility.SetKeyLeftTangentMode(curve, i, AnimationUtility.TangentMode.Linear);
                    AnimationUtility.SetKeyRightTangentMode(curve, i, AnimationUtility.TangentMode.Linear);
                }
                var p = data.jiggleTreeInputParameters;
                p.stiffness.value = 1f;
                p.stiffness.curveEnabled = true;
                p.stiffness.curve = curve;
                data.jiggleTreeInputParameters = p;
                data.OnValidate();
                DataField.SetValue(rig, data);
                return true;
            }
        }

        /// <summary>The bones a rig swings (each moved bone with a moved bone below it), with the stiffness each has now.</summary>
        internal static List<(Transform bone, float stiffness)> BoneStiffness(JiggleRig rig)
        {
            var data = (JiggleRigData)DataField.GetValue(rig);
            if (data.rootBone == null) return new List<(Transform, float)>();
            var moved = new HashSet<Transform>(MovedBy(rig));
            var cached = (data.transformCachedData ?? Array.Empty<JiggleTransformCachedData>()).Where(c => c.bone != null).ToDictionary(c => c.bone, c => c.normalizedDistanceFromRoot);
            var stiffness = data.jiggleTreeInputParameters.stiffness;
            var list = new List<(Transform, float)>();
            foreach (var bone in data.rootBone.GetComponentsInChildren<Transform>(true))
            {
                if (!moved.Contains(bone)) continue;
                var end = bone.Cast<Transform>().FirstOrDefault(moved.Contains);
                if (end == null) continue;
                var t = cached.TryGetValue(end, out var d) ? d : 1f;
                list.Add((bone, stiffness.Evaluate(Mathf.Clamp01(t))));
            }
            return list;
        }

        internal static void RemoveRig(GameObject prefab, JiggleRig rigInAsset)
        {
            var path = PathOf(rigInAsset.transform, prefab);
            var index = Array.IndexOf(rigInAsset.GetComponents<JiggleRig>(), rigInAsset);
            EditPrefab(prefab, root =>
            {
                var rig = (path.Length == 0 ? root.transform : root.transform.Find(path))?.GetComponents<JiggleRig>().ElementAtOrDefault(index);
                if (rig == null) return;
                // In a level's version (a variant) a rig from the saved prefab is taken off as a removed-component override.
                var rootBone = ((JiggleRigData)DataField.GetValue(rig)).rootBone;
                UnityEngine.Object.DestroyImmediate(rig);
                var tip = rootBone != null ? rootBone.Find(rootBone.name + TipSuffix) : null;
                if (tip != null && (!PrefabUtility.IsPartOfPrefabInstance(tip.gameObject) || PrefabUtility.IsAddedGameObjectOverride(tip.gameObject)))
                    UnityEngine.Object.DestroyImmediate(tip.gameObject);
            });
        }

        /// <summary>The bones <paramref name="rig"/> moves.</summary>
        internal static List<Transform> MovedBy(JiggleRig rig)
        {
            var data = (JiggleRigData)DataField.GetValue(rig);
            return data.rootBone == null ? new List<Transform>() : data.rootBone.GetComponentsInChildren<Transform>(true).Where(b => Moves(data, b)).ToList();
        }

        internal static Transform RootOf(JiggleRig rig) => ((JiggleRigData)DataField.GetValue(rig)).rootBone;

        static JiggleRigData Data(Transform bone, Preset preset, float stiffness, JiggleRigData? keep = null)
        {
            var data = keep ?? JiggleRigData.Default();
            data.rootBone = bone;
            var p = data.jiggleTreeInputParameters;
            p.stiffness.value = Mathf.Clamp01(stiffness);
            p.stiffness.curveEnabled = false;
            p.drag.value = preset.Drag;
            p.angleLimitToggle = true;
            p.angleLimit.value = preset.AngleLimit;
            p.gravity.value = preset.Gravity;
            p.airDrag.value = preset.AirDrag;
            data.jiggleTreeInputParameters = p;
            data.OnValidate();
            return data;
        }

        internal static void EditPrefab(GameObject prefab, Action<GameObject> edit)
        {
            var path = AssetDatabase.GetAssetPath(prefab);
            var root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                edit(root);
                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }
    }
}
