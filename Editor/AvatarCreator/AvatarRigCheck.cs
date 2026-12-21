using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BS.AvatarCreator
{
    internal enum Severity { Ok, Tip, Differs, Blocks }

    /// <summary>One line of the checklist: what is wrong in plain words, where, and a fix when one is safe.</summary>
    internal sealed class CheckRow
    {
        internal Severity Severity;
        internal string Text;
        internal UnityEngine.Object Ping;
        internal string FixLabel;
        internal Action Fix;
        /// <summary>A required humanoid bone with nothing mapped to it: the window offers the model's bones to pick from.</summary>
        internal string MissingHumanBone;
        /// <summary>More about the row, shown on hover.</summary>
        internal string Details;

        internal CheckRow(Severity severity, string text) { Severity = severity; Text = text; }
    }

    /// <summary>The rig checks and fixes of the Check step. Reads the model's importer and humanoid mapping; changes only importer settings.</summary>
    internal static class AvatarRigCheck
    {
        internal const float StandardHeight = 1.75f;

        static readonly string[] FingerWords = { "Thumb", "Index", "Middle", "Ring", "Little" };

        /// <summary>The model importer behind <paramref name="asset"/> (an FBX, or a prefab made from one); null when there is none.</summary>
        internal static ModelImporter ImporterOf(GameObject asset)
        {
            if (asset == null) return null;
            var original = PrefabUtility.GetCorrespondingObjectFromOriginalSource(asset);
            return AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(original != null ? original : asset)) as ModelImporter;
        }

        /// <summary>Sets the model's rig to Humanoid, mapped from the model itself. False when it already was.</summary>
        internal static bool MakeHumanoid(ModelImporter importer, out ModelImporterAnimationType before)
        {
            before = importer.animationType;
            if (before == ModelImporterAnimationType.Human) return false;
            importer.animationType = ModelImporterAnimationType.Human;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            importer.SaveAndReimport();
            return true;
        }

        internal static void SetRig(ModelImporter importer, ModelImporterAnimationType type, ModelImporterAvatarSetup setup, Avatar sourceAvatar)
        {
            importer.animationType = type;
            importer.avatarSetup = setup;
            importer.sourceAvatar = sourceAvatar;
            importer.SaveAndReimport();
        }

        /// <summary>Maps <paramref name="humanBone"/> to the model's bone named <paramref name="boneName"/> and reimports.</summary>
        internal static void AssignBone(ModelImporter importer, string humanBone, string boneName)
        {
            var description = importer.humanDescription;
            var human = (description.human ?? Array.Empty<HumanBone>()).Where(b => b.humanName != humanBone).ToList();
            human.Add(new HumanBone { humanName = humanBone, boneName = boneName, limit = new HumanLimit { useDefaultValues = true } });
            description.human = human.ToArray();
            importer.humanDescription = description;
            importer.SaveAndReimport();
        }


        /// <summary>
        /// Replaces the stored humanoid skeleton (the pose Unity reads the mapping in) with the file's own bind pose. A skeleton
        /// stored from an earlier, broken version of the file survives re-exports and keeps the avatar collapsed.
        /// </summary>
        /// <param name="keepPose">Keeps the stored rotations (the pose the mapping was set up in) and takes only the bone
        /// positions and scales from the file: for a skeleton stored at another size than the model.</param>
        internal static void RebuildSkeleton(ModelImporter importer, bool keepPose = false)
        {
            var description = importer.humanDescription;
            var optimized = importer.optimizeGameObjects;
            try
            {
                // Read the file as a generic rig with its full hierarchy: a humanoid import poses it by the very skeleton being replaced.
                importer.animationType = ModelImporterAnimationType.Generic;
                importer.optimizeGameObjects = false;
                importer.SaveAndReimport();
                var model = AssetDatabase.LoadAssetAtPath<GameObject>(importer.assetPath);
                if (model != null)
                {
                    var root = description.skeleton != null && description.skeleton.Length > 0 ? description.skeleton[0].name : model.name;
                    var stored = new Dictionary<string, Quaternion>();
                    if (keepPose && description.skeleton != null)
                        foreach (var bone in description.skeleton) stored[bone.name] = bone.rotation;
                    description.skeleton = model.GetComponentsInChildren<Transform>(true).Select(t =>
                    {
                        var name = t == model.transform ? root : t.name;
                        return new SkeletonBone
                        {
                            name = name, position = t.localPosition, scale = t.localScale,
                            rotation = stored.TryGetValue(name, out var pose) ? pose : t.localRotation,
                        };
                    }).ToArray();
                }
            }
            finally
            {
                importer.humanDescription = description;
                importer.animationType = ModelImporterAnimationType.Human;
                importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                importer.optimizeGameObjects = optimized;
                importer.SaveAndReimport();
            }
        }

        /// <summary>
        /// How much bigger the avatar's stored skeleton is than the model's own bones (the median over the mapped bones), or null
        /// when it can't tell.
        /// </summary>
        internal static float? SkeletonSize(Avatar avatar, Dictionary<string, Transform> bones)
        {
            var skeleton = avatar != null ? avatar.humanDescription.skeleton : null;
            if (skeleton == null || skeleton.Length == 0) return null;
            var byName = new Dictionary<string, SkeletonBone>();
            foreach (var bone in skeleton) byName[bone.name] = bone;
            var ratios = new List<float>();
            foreach (var t in bones.Values)
            {
                if (t == null || !byName.TryGetValue(t.name, out var stored)) continue;
                var own = t.localPosition.magnitude;
                if (own < 1e-5f || stored.position.magnitude < 1e-7f) continue;
                ratios.Add(stored.position.magnitude / own);
            }
            if (ratios.Count < 5) return null;
            ratios.Sort();
            return ratios[ratios.Count / 2];
        }

        /// <summary>Every bone name under the model, in hierarchy order, for picking a missing bone.</summary>
        internal static List<string> BoneNames(GameObject asset) =>
            asset == null ? new List<string>() : asset.GetComponentsInChildren<Transform>(true).Skip(1).Select(t => t.name).Distinct().ToList();

        internal static List<CheckRow> Run(GameObject target, Action changed)
        {
            var rows = new List<CheckRow>();
            if (target == null) return rows;
            VrmSetup.Rows(rows, target);
            VrcSetup.Rows(rows, target);
            var importer = ImporterOf(target);
            var animator = target.GetComponent<Animator>();

            if (importer != null && importer.animationType != ModelImporterAnimationType.Human)
            {
                rows.Add(new CheckRow(Severity.Blocks, $"The model's rig is {importer.animationType}. Avatars need Humanoid.")
                {
                    Ping = AssetDatabase.LoadMainAssetAtPath(importer.assetPath), FixLabel = "Make Humanoid",
                    Fix = () => { MakeHumanoid(importer, out _); changed(); },
                });
                return rows;
            }
            if (animator == null)
            {
                rows.Add(new CheckRow(Severity.Blocks, "There is no Animator on the root. Use the model itself, or a prefab made from it.") { Ping = target });
                return rows;
            }

            var avatar = animator.avatar;
            var mapping = HumanMapping(avatar, importer);
            var rigify = importer != null ? RigifyMap(target) : null;
            // A saved prefab can hold outfit armatures with the same bone names: then the names don't say which bone is meant.
            var wrong = avatar != null && avatar.isValid && avatar.isHuman && Unique(target, mapping) ? WrongMapping(FindBones(target, mapping)) : null;
            if (rigify != null && (wrong != null || avatar == null || !avatar.isValid || !avatar.isHuman))
            {
                if (WrongMapping(FindBones(target, rigify), chainsOnly: true) is string chained)
                {
                    rows.Add(new CheckRow(Severity.Blocks, $"This is Rigify's control rig: its DEF- bones aren't parented to each other ({chained}), so Unity can't make a humanoid of it. "
                        + "In Blender, parent each DEF- bone to the DEF- bone above it (a game rig) and export only the DEF- bones.") { Ping = target });
                    return rows;
                }
                if (!SameMap(mapping, rigify))
                {
                    rows.Add(new CheckRow(Severity.Blocks, "This is a Rigify rig, and Unity's own guess at its skeleton is wrong" + (wrong != null ? $" ({wrong})." : ".")
                        + " Its DEF- bones name every humanoid bone.")
                    {
                        Ping = target, FixLabel = "Use the DEF- bones",
                        Fix = () => { SetMap(importer, rigify); changed(); },
                    });
                    return rows;
                }
            }
            var byShape = false;
            var ours = importer != null ? HumanoidGuess.Map(target, out _, out byShape) : null;
            // Unity sometimes takes a helper bone (Unreal's "hand_retarget_rt") for a body bone; ours may know better.
            if (wrong == null && ours != null
                && mapping.FirstOrDefault(p => !FingerWords.Any(p.Key.Contains) && HumanoidGuess.IsHelper(p.Value) && (!ours.TryGetValue(p.Key, out var o) || o != p.Value)) is var helper
                && helper.Value != null)
                wrong = $"{ObjectNames.NicifyVariableName(helper.Key)} is the helper bone \"{helper.Value}\"";
            // Unity's own guess failed or is wrong: ours reads the bone names and the hierarchy.
            var failed = wrong != null || avatar == null || !avatar.isValid || !avatar.isHuman;
            var guess = failed ? ours : null;
            if (guess != null && !SameMap(mapping, guess))
            {
                rows.Add(new CheckRow(Severity.Blocks, (wrong != null ? $"Unity mapped the skeleton wrongly ({wrong})." : "Unity couldn't find a humanoid skeleton in this model.")
                    + (byShape ? " Its skeleton's shape gives one" : " Its bone names give one") + $": hips \"{guess["Hips"]}\", hands \"{guess["LeftHand"]}\" and \"{guess["RightHand"]}\", feet \"{guess["LeftFoot"]}\" and \"{guess["RightFoot"]}\".")
                {
                    Ping = target, FixLabel = byShape ? "Map it by its shape" : "Map it by the bone names",
                    Fix = () => { SetMap(importer, guess); changed(); },
                });
                return rows;
            }
            if (wrong != null)
                rows.Add(new CheckRow(Severity.Blocks, $"Unity mapped the skeleton wrongly: {wrong}. Fix it in Configure Avatar, or name the bones plainly.")
                    { Ping = importer != null ? AssetDatabase.LoadMainAssetAtPath(importer.assetPath) : target });
            if (avatar == null || !avatar.isValid || !avatar.isHuman)
            {
                rows.Add(new CheckRow(Severity.Blocks, "Unity couldn't find a humanoid skeleton in this model. Pick the missing bones below.") { Ping = target });
                for (var i = 0; i < HumanTrait.BoneCount; i++)
                {
                    var name = HumanTrait.BoneName[i];
                    if (!HumanTrait.RequiredBone(i) || mapping.ContainsKey(name)) continue;
                    rows.Add(new CheckRow(Severity.Blocks, $"No bone for {ObjectNames.NicifyVariableName(name)}.") { MissingHumanBone = importer != null ? name : null });
                }
                return rows;
            }
            if (!(animator.humanScale > 0f))
            {
                // Only the mapped bones and what holds them: hidden props scaled to zero don't collapse the skeleton.
                var flat = FindBones(target, mapping).Values.SelectMany(Ancestry).Distinct().FirstOrDefault(t => t.localScale.sqrMagnitude < 1e-8f);
                var rebuild = flat == null && importer != null && importer.avatarSetup == ModelImporterAvatarSetup.CreateFromThisModel;
                rows.Add(new CheckRow(Severity.Blocks, flat != null
                    ? $"In the file, \"{flat.name}\" has zero scale, so everything under it shrinks to a point. Fix its scale in your 3D app (in Blender, check its constraints) and export again."
                    : "Its humanoid skeleton is empty: every bone sits at one point. The import kept an old skeleton from an earlier version of the file.")
                {
                    Ping = flat != null ? flat : (UnityEngine.Object)avatar,
                    FixLabel = rebuild ? "Rebuild it from the file" : null,
                    Fix = rebuild ? () => { RebuildSkeleton(importer); changed(); } : null,
                });
                return rows;
            }
            if (SkeletonSize(avatar, FindBones(target, mapping)) is float size && (size > 1.5f || size < 0.67f))
            {
                var rebuild = importer != null && importer.avatarSetup == ModelImporterAvatarSetup.CreateFromThisModel;
                rows.Add(new CheckRow(Severity.Blocks, $"Its humanoid skeleton was set up at {size:0.##}× the model's size (usually after the import scale changed), "
                    + "so every animation would throw its parts far away." + (rebuild ? "" : " Set up the avatar again in its model's Rig tab."))
                {
                    Ping = avatar,
                    FixLabel = rebuild ? "Rebuild it at the model's size" : null,
                    Fix = rebuild ? () => { RebuildSkeleton(importer, keepPose: true); changed(); } : null,
                });
                return rows;
            }
            rows.Add(new CheckRow(Severity.Ok, "Humanoid skeleton found.") { Ping = avatar });

            var bones = FindBones(target, mapping);
            HeightRow(rows, target, importer, changed);
            FacingAndPoseRows(rows, bones, importer);
            FingerRows(rows, mapping);
            FaceBoneRows(rows, importer, mapping, changed);
            FingerFixRow(rows, importer, mapping, ours, changed);
            ExtraBoneRows(rows, target, bones, changed);
            SkinFollowRows(rows, target, changed);
            if (animator.runtimeAnimatorController != null)
                rows.Add(new CheckRow(Severity.Differs, "Its Animator Controller runs on each player's copy on its own, so what it plays can differ between players.")
                    { Ping = animator.runtimeAnimatorController });
            return rows;
        }

        static readonly (string human, string bone)[] RigifyBones =
        {
            ("Hips", "DEF-spine"), ("Spine", "DEF-spine.001"), ("Chest", "DEF-spine.002"), ("UpperChest", "DEF-spine.003"),
            ("Neck", "DEF-spine.004"), ("Head", "DEF-spine.006"), ("Jaw", "DEF-jaw"),
            ("LeftShoulder", "DEF-shoulder.L"), ("LeftUpperArm", "DEF-upper_arm.L"), ("LeftLowerArm", "DEF-forearm.L"), ("LeftHand", "DEF-hand.L"),
            ("LeftUpperLeg", "DEF-thigh.L"), ("LeftLowerLeg", "DEF-shin.L"), ("LeftFoot", "DEF-foot.L"), ("LeftToes", "DEF-toe.L"),
        };

        static readonly (string finger, string bone)[] RigifyFingers =
            { ("Thumb", "thumb"), ("Index", "f_index"), ("Middle", "f_middle"), ("Ring", "f_ring"), ("Little", "f_pinky") };

        /// <summary>Rigify's DEF- deform bones as a humanoid mapping; null when the model isn't a Rigify rig.</summary>
        internal static Dictionary<string, string> RigifyMap(GameObject target)
        {
            var names = new HashSet<string>(BoneNames(target));
            if (!names.Contains("DEF-spine") || !names.Contains("DEF-thigh.L")) return null;
            var map = new Dictionary<string, string>();
            void Add(string human, string bone) { if (names.Contains(bone)) map[human] = bone; }
            foreach (var (human, bone) in RigifyBones)
            {
                Add(human, bone);
                if (human.StartsWith("Left")) Add("Right" + human.Substring(4), bone.Substring(0, bone.Length - 1) + "R");
            }
            string[] joints = { "Proximal", "Intermediate", "Distal" };
            foreach (var (finger, bone) in RigifyFingers)
                for (var j = 0; j < 3; j++)
                    foreach (var (side, s) in new[] { ("Left", "L"), ("Right", "R") })
                        Add($"{side} {finger} {joints[j]}", $"DEF-{bone}.0{j + 1}.{s}");
            return map;
        }

        static bool SameMap(Dictionary<string, string> a, Dictionary<string, string> b) =>
            a.Count == b.Count && a.All(p => b.TryGetValue(p.Key, out var v) && v == p.Value);

        /// <summary>Replaces the model's humanoid mapping with <paramref name="map"/> and reimports.</summary>
        internal static void SetMap(ModelImporter importer, Dictionary<string, string> map)
        {
            var description = importer.humanDescription;
            description.human = map.Select(p => new HumanBone { humanName = p.Key, boneName = p.Value, limit = new HumanLimit { useDefaultValues = true } }).ToArray();
            importer.humanDescription = description;
            importer.animationType = ModelImporterAnimationType.Human;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            importer.SaveAndReimport();
        }

        /// <summary>
        /// A mapping that names real bones but the wrong ones: a limb whose bones aren't parent before child, or a leg that isn't
        /// below the hips. Null when it looks right.
        /// </summary>
        static IEnumerable<Transform> Ancestry(Transform t)
        {
            for (; t != null; t = t.parent) yield return t;
        }

        /// <summary>Each mapped bone name names one transform under <paramref name="target"/>.</summary>
        static bool Unique(GameObject target, Dictionary<string, string> mapping)
        {
            var wanted = new HashSet<string>(mapping.Values);
            return target.GetComponentsInChildren<Transform>(true).Where(t => wanted.Contains(t.name)).GroupBy(t => t.name).All(g => g.Count() == 1);
        }

        /// <summary>The first limb bone not under the one before it, or (unless <paramref name="chainsOnly"/>) a foot above the hips.</summary>
        internal static string WrongMapping(Dictionary<string, Transform> bones, bool chainsOnly = false)
        {
            string[][] chains =
            {
                new[] { "Hips", "LeftUpperLeg", "LeftLowerLeg", "LeftFoot" }, new[] { "Hips", "RightUpperLeg", "RightLowerLeg", "RightFoot" },
                new[] { "Hips", "Spine", "Head" }, new[] { "LeftUpperArm", "LeftLowerArm", "LeftHand" }, new[] { "RightUpperArm", "RightLowerArm", "RightHand" },
            };
            foreach (var chain in chains)
                for (var i = 1; i < chain.Length; i++)
                    if (bones.TryGetValue(chain[i - 1], out var parent) && bones.TryGetValue(chain[i], out var child) && !child.IsChildOf(parent))
                        return $"{ObjectNames.NicifyVariableName(chain[i])} \"{child.name}\" isn't under {ObjectNames.NicifyVariableName(chain[i - 1])} \"{parent.name}\"";
            if (!chainsOnly && bones.TryGetValue("Hips", out var hips) && bones.TryGetValue("Head", out var head))
                foreach (var foot in new[] { "LeftFoot", "RightFoot" })
                    if (bones.TryGetValue(foot, out var f) && Vector3.Dot(f.position - hips.position, head.position - hips.position) > 0f)
                        return $"{ObjectNames.NicifyVariableName(foot)} \"{f.name}\" is above the hips";
            return null;
        }

        /// <summary>Humanoid name to model bone name, from the Avatar when it is valid, else from the importer's partial mapping.</summary>
        internal static Dictionary<string, string> HumanMapping(Avatar avatar, ModelImporter importer)
        {
            var human = avatar != null && avatar.isValid && avatar.isHuman ? avatar.humanDescription.human : importer?.humanDescription.human;
            var map = new Dictionary<string, string>();
            foreach (var bone in human ?? Array.Empty<HumanBone>())
                if (!string.IsNullOrEmpty(bone.boneName)) map[bone.humanName] = bone.boneName;
            return map;
        }

        /// <summary>The target's humanoid bones by human name ("Hips", "Spine", …).</summary>
        internal static Dictionary<string, Transform> HumanBones(GameObject target)
        {
            var animator = target != null ? target.GetComponent<Animator>() : null;
            if (animator == null || animator.avatar == null || !animator.avatar.isValid || !animator.avatar.isHuman) return new Dictionary<string, Transform>();
            return FindBones(target, HumanMapping(animator.avatar, null));
        }

        internal static Dictionary<string, Transform> FindBones(GameObject target, Dictionary<string, string> mapping)
        {
            var byName = new Dictionary<string, Transform>();
            foreach (var t in target.GetComponentsInChildren<Transform>(true))
                if (!byName.ContainsKey(t.name)) byName[t.name] = t;
            var bones = new Dictionary<string, Transform>();
            foreach (var pair in mapping)
                if (byName.TryGetValue(pair.Value, out var t)) bones[pair.Key] = t;
            return bones;
        }

        internal static Bounds MeshBounds(GameObject target)
        {
            var bounds = new Bounds();
            var any = false;
            foreach (var renderer in target.GetComponentsInChildren<Renderer>(true))
            {
                var mesh = renderer is SkinnedMeshRenderer skinned ? skinned.sharedMesh : renderer.TryGetComponent<MeshFilter>(out var filter) ? filter.sharedMesh : null;
                if (mesh == null) continue;
                var local = mesh.bounds;
                var matrix = renderer.transform.localToWorldMatrix;
                foreach (var corner in Corners(local))
                {
                    var p = matrix.MultiplyPoint3x4(corner);
                    if (!any) { bounds = new Bounds(p, Vector3.zero); any = true; }
                    else bounds.Encapsulate(p);
                }
            }
            return bounds;
        }

        static IEnumerable<Vector3> Corners(Bounds b)
        {
            for (var i = 0; i < 8; i++)
                yield return b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
        }

        static void HeightRow(List<CheckRow> rows, GameObject target, ModelImporter importer, Action changed)
        {
            var bounds = MeshBounds(target);
            var height = bounds.size.y;
            if (height <= 0f) return;
            var below = target.transform.position.y - bounds.min.y;
            if (Mathf.Abs(below) > Mathf.Max(0.05f, height * 0.05f))
                rows.Add(new CheckRow(Severity.Differs, below > 0f
                    ? $"Its feet are {below:0.##} m below its origin. Avatars stand on their origin, so its feet won't meet the floor. Move it up to the origin in your 3D app."
                    : $"Its feet are {-below:0.##} m above its origin. Avatars stand on their origin, so it floats. Move it down to the origin in your 3D app."));
            Action fix = null;
            if (importer != null)
                fix = () =>
                {
                    importer.globalScale *= StandardHeight / height;
                    importer.SaveAndReimport();
                    // The stored humanoid skeleton keeps the old size: it is rebuilt at the new one.
                    if (importer.animationType == ModelImporterAnimationType.Human && importer.avatarSetup == ModelImporterAvatarSetup.CreateFromThisModel)
                        RebuildSkeleton(importer, keepPose: true);
                    changed();
                };
            if (height > 3f)
                rows.Add(new CheckRow(Severity.Blocks, $"It is {height:0.##} m tall; avatars may be up to 3 m. Probably centimetres.")
                    { FixLabel = fix != null ? "Scale to 1.75 m" : null, Fix = fix });
            else if (height < 0.5f)
                rows.Add(new CheckRow(Severity.Tip, $"It is only {height:0.##} m tall. If that's wrong units, scale it.")
                    { FixLabel = fix != null ? "Scale to 1.75 m" : null, Fix = fix });
            else
                rows.Add(new CheckRow(Severity.Ok, $"{height:0.00} m tall. The app sizes it to each player."));
        }

        static void FacingAndPoseRows(List<CheckRow> rows, Dictionary<string, Transform> bones, ModelImporter importer)
        {
            if (!bones.TryGetValue("LeftUpperArm", out var leftArm) || !bones.TryGetValue("RightUpperArm", out var rightArm)) return;
            var right = rightArm.position - leftArm.position;
            var forward = Vector3.Cross(right, Vector3.up);
            forward.y = 0f;
            var turn = Vector3.SignedAngle(Vector3.forward, forward, Vector3.up);
            if (Mathf.Abs(turn) > 30f)
                rows.Add(new CheckRow(Severity.Tip, $"In the file it faces {(Mathf.Abs(turn) > 135f ? "backwards" : turn > 0 ? "right" : "left")} ({turn:0}°). If it walks sideways in the preview, export it facing +Z."));

            if (!bones.TryGetValue("LeftHand", out var leftHand)) return;
            var arm = leftHand.position - leftArm.position;
            var down = Mathf.Asin(Mathf.Clamp(-arm.normalized.y, -1f, 1f)) * Mathf.Rad2Deg;
            if (down > 30f)
                rows.Add(new CheckRow(Severity.Tip, $"Its arms hang {down:0}° down (A-pose). Humanoid setup works best from a T-pose: Configure Avatar > Pose > Enforce T-Pose.")
                    { Ping = importer != null ? AssetDatabase.LoadMainAssetAtPath(importer.assetPath) : null });
        }

        static void FingerRows(List<CheckRow> rows, Dictionary<string, string> mapping)
        {
            var fingers = mapping.Keys.Count(k => FingerWords.Any(k.Contains));
            if (fingers == 0)
                rows.Add(new CheckRow(Severity.Differs, "It has no finger bones: hands stay flat for everyone, and hand gestures won't show."));
            else if (fingers < 30)
                rows.Add(new CheckRow(Severity.Tip, $"{fingers} of 30 finger bones are mapped. Unmapped fingers stay still."));
            if (mapping.ContainsKey("LeftEye") || mapping.ContainsKey("RightEye") || mapping.ContainsKey("Jaw"))
                rows.Add(new CheckRow(Severity.Tip, "Eyes and jaw move only on your own screen; other players don't get them."));
        }

        /// <summary>
        /// Unity maps eyes and a jaw from any bone under the head that sits where they would (Seed-san's front hair as the jaw):
        /// the mouth and the eye look would then swing that bone. Offers to unmap the ones whose names say something else.
        /// </summary>
        static void FaceBoneRows(List<CheckRow> rows, ModelImporter importer, Dictionary<string, string> mapping, Action changed)
        {
            var words = new Dictionary<string, string[]>
            {
                ["Jaw"] = new[] { "jaw", "chin", "mouth", "mandible" },
                ["LeftEye"] = new[] { "eye" }, ["RightEye"] = new[] { "eye" },
            };
            var off = words.Where(w => mapping.TryGetValue(w.Key, out var bone) && !w.Value.Any(bone.ToLowerInvariant().Contains))
                .Select(w => (human: w.Key, bone: mapping[w.Key])).ToList();
            if (off.Count == 0) return;
            var list = string.Join(", ", off.Select(o => $"\"{o.bone}\" as the {ObjectNames.NicifyVariableName(o.human).ToLowerInvariant()}"));
            rows.Add(new CheckRow(Severity.Differs, $"Unity took {list}: talking and looking around would swing {(off.Count == 1 ? "it" : "them")}.")
            {
                FixLabel = importer != null ? "Unmap " + (off.Count == 1 ? "it" : "them") : null,
                Fix = importer != null ? () =>
                {
                    var description = importer.humanDescription;
                    description.human = description.human.Where(h => !off.Any(o => o.human == h.humanName)).ToArray();
                    importer.humanDescription = description;
                    importer.SaveAndReimport();
                    changed();
                } : null,
            });
        }

        /// <summary>
        /// Unity took finger metacarpals (Unreal rigs) as first joints, so those fingers hardly bend; or it left fingers out that
        /// the bone names give. Offers our fingers on Unity's mapping, when both agree on the hands.
        /// </summary>
        static void FingerFixRow(List<CheckRow> rows, ModelImporter importer, Dictionary<string, string> mapping, Dictionary<string, string> ours, Action changed)
        {
            if (importer == null || ours == null) return;
            if (new[] { "LeftHand", "RightHand" }.Any(h => !mapping.TryGetValue(h, out var a) || !ours.TryGetValue(h, out var b) || a != b)) return;
            bool Finger(string key) => FingerWords.Any(key.Contains);
            var off = mapping.Where(p => Finger(p.Key) && p.Value.ToLowerInvariant().Contains("metacarpal")).Select(p => p.Value).ToList();
            int have = mapping.Keys.Count(Finger), named = ours.Keys.Count(Finger);
            if (off.Count == 0 && named <= have) return;
            rows.Add(new CheckRow(Severity.Differs, off.Count > 0
                ? $"Unity took {off.Count} metacarpal bones (like \"{off[0]}\") as finger joints, so those fingers hardly bend in a fist or a gesture."
                : $"Unity mapped {have} finger bones; their names give {named}.")
            {
                FixLabel = "Map the fingers by their names",
                Fix = () =>
                {
                    var map = mapping.Where(p => !Finger(p.Key)).ToDictionary(p => p.Key, p => p.Value);
                    foreach (var p in ours.Where(p => Finger(p.Key))) map[p.Key] = p.Value;
                    SetMap(importer, map);
                    changed();
                },
            });
        }

        /// <summary>Skinned chains outside the humanoid skeleton (tails, ears, wings, extra arms): not sent to other players.</summary>
        static void ExtraBoneRows(List<CheckRow> rows, GameObject target, Dictionary<string, Transform> bones, Action changed)
        {
            var chains = ExtraChains(target, new HashSet<Transform>(bones.Values));
            LimbRows(rows, target, changed);
            foreach (var (root, depth) in chains.Take(5))
                rows.Add(new CheckRow(Severity.Differs, $"\"{root.name}\" ({depth} bones) isn't sent to other players. For them it follows {root.parent.name} stiffly, unless a jiggle rig moves it.")
                    { Ping = root });
            if (chains.Count > 5) rows.Add(new CheckRow(Severity.Differs, $"{chains.Count - 5} more chains like these."));
        }

        /// <summary>
        /// Extra arms and legs nothing animates: each may copy the humanoid arm or leg on its side (<see cref="BSLimbFollow"/>),
        /// or stay as modelled. The creator picks, limb by limb.
        /// </summary>
        static void LimbRows(List<CheckRow> rows, GameObject target, Action changed)
        {
            var model = PrefabUtility.GetPrefabAssetType(target) == PrefabAssetType.Model;
            foreach (var limb in LimbFollowSetup.Find(target).Take(8))
            {
                var name = limb.Root.name;
                var kind = limb.Arm ? "arm" : "leg";
                if (limb.Root.TryGetComponent<BSLimbFollow>(out _))
                {
                    rows.Add(new CheckRow(Severity.Ok, $"\"{name}\" copies the {limb.Copies}'s moves.")
                    {
                        Ping = limb.Root, FixLabel = "Stop copying",
                        Fix = () => { JiggleSetup.EditPrefab(target, root => LimbFollowSetup.Unfollow(root, name)); changed(); },
                    });
                    continue;
                }
                var still = $"\"{name}\" looks like an extra {kind}. Nothing animates it, so it stays as modelled, unless it copies the {limb.Copies}'s moves.";
                if (model)
                    rows.Add(new CheckRow(Severity.Tip, still + " Save the prefab to choose.") { Ping = limb.Root });
                else
                    rows.Add(new CheckRow(Severity.Tip, still)
                    {
                        Ping = limb.Root, FixLabel = $"Copy the {limb.Copies}",
                        Fix = () => { JiggleSetup.EditPrefab(target, root => LimbFollowSetup.Follow(root, name)); changed(); },
                    });
            }
        }

        /// <summary>The biggest bone trees under <paramref name="root"/> (itself included) with no humanoid bone in them.</summary>
        internal static IEnumerable<Transform> FreeBranches(Transform root, HashSet<Transform> human)
        {
            if (!root.GetComponentsInChildren<Transform>(true).Any(human.Contains)) { yield return root; yield break; }
            foreach (Transform child in root)
                foreach (var branch in FreeBranches(child, human)) yield return branch;
        }

        /// <summary>Bones in the longest chain from <paramref name="root"/> down, itself included.</summary>
        internal static int ChainLength(Transform root)
        {
            var most = 0;
            foreach (Transform child in root) most = Math.Max(most, ChainLength(child));
            return most + 1;
        }

        internal static Transform Farthest(Transform root) =>
            root.GetComponentsInChildren<Transform>(true).OrderByDescending(t => (t.position - root.position).sqrMagnitude).First();

        /// <summary>Skin on a copy of a limb that FlexaBody doesn't move (<see cref="SkinFollow"/>): it tears when the avatar moves.</summary>
        static void SkinFollowRows(List<CheckRow> rows, GameObject target, Action changed)
        {
            var pairs = SkinFollow.Find(target);
            if (pairs.Count == 0) return;
            var first = pairs.OrderBy(p => p.bone.name).First();
            var text = $"The skin on \"{first.bone.name}\"{(pairs.Count > 1 ? $" and {pairs.Count - 1} more bones" : "")} follows a copy of \"{first.human.name}\" that FlexaBody doesn't move: it tears when the avatar moves.";
            if (PrefabUtility.GetPrefabAssetType(target) == PrefabAssetType.Model)
                rows.Add(new CheckRow(Severity.Differs, text + " Saving the prefab puts it on the real bones.") { Ping = first.bone });
            else
                rows.Add(new CheckRow(Severity.Blocks, text)
                {
                    Ping = first.bone, FixLabel = "Follow the real bones",
                    Fix = () => { JiggleSetup.EditPrefab(target, root => SkinFollow.Apply(root)); changed(); },
                });
        }

        /// <summary>The humanoid skeleton's bones in <paramref name="target"/>; empty when it isn't a valid humanoid.</summary>
        internal static HashSet<Transform> HumanoidBones(GameObject target)
        {
            var animator = target != null ? target.GetComponent<Animator>() : null;
            if (animator == null || animator.avatar == null || !animator.avatar.isValid || !animator.avatar.isHuman) return new HashSet<Transform>();
            return new HashSet<Transform>(FindBones(target, HumanMapping(animator.avatar, null)).Values);
        }

        /// <summary>Skinned bone chains three or more deep that start right under a humanoid bone, longest first.</summary>
        internal static List<(Transform root, int depth)> ExtraChains(GameObject target, HashSet<Transform> humanoid)
        {
            var weighted = new HashSet<Transform>();
            foreach (var skinned in target.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var mesh = skinned.sharedMesh;
                if (mesh == null) continue;
                var used = new HashSet<int>();
                foreach (var weight in mesh.GetAllBoneWeights())
                    if (weight.weight > 0f) used.Add(weight.boneIndex);
                var list = skinned.bones;
                foreach (var index in used)
                    if (index < list.Length && list[index] != null) weighted.Add(list[index]);
            }
            return weighted
                .Where(t => !humanoid.Contains(t) && t.parent != null && humanoid.Contains(t.parent))
                .Select(t => (root: t, depth: Depth(t, humanoid)))
                .Where(c => c.depth >= 3)
                .OrderByDescending(c => c.depth)
                .ToList();
        }

        internal static int Depth(Transform t, HashSet<Transform> humanoid)
        {
            var most = 0;
            foreach (Transform child in t)
                if (!humanoid.Contains(child)) most = Math.Max(most, Depth(child, humanoid));
            return most + 1;
        }
    }
}
