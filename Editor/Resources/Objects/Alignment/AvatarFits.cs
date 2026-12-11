using System;
using System.Collections.Generic;
using UnityEngine;

namespace BS.SDKEditor.Objects
{
    /// <summary>
    /// An avatar's alignment with the robot, as the Builder keeps it (<see cref="BSContentSetup.AvatarFit"/>): read off a copy
    /// that was lined up, put back on one, checked against the prefab's own pose, and turned into what the build puts on the
    /// avatar's copy (<see cref="BSAvatarFit"/>).
    /// </summary>
    internal static class AvatarFits
    {
        /// <summary>Degrees under which a bone counts as not turned from the prefab's pose.</summary>
        internal const double Unturned = 0.01;

        /// <summary>Degrees a prefab's bone may have moved since it was aligned before the alignment counts as out of date.</summary>
        internal const double Moved = 0.5;

        /// <summary>The local rotation of each humanoid bone (indexed by <see cref="HumanBodyBones"/>) of <paramref name="root"/>; null where it has none. Null when it isn't humanoid.</summary>
        internal static Quaternion?[] PoseOf(GameObject root)
        {
            var bones = BSAvatarFit.HumanBones(root);
            return bones == null ? null : PoseOf(root.transform, bones);
        }

        internal static Quaternion?[] PoseOf(Transform root, Transform[] bones)
        {
            var pose = new Quaternion?[bones.Length];
            for (var i = 0; i < bones.Length; i++)
            {
                if (bones[i] != null && bones[i] != root) pose[i] = bones[i].localRotation;
            }
            return pose;
        }

        /// <summary>The bones of a copy (<paramref name="bones"/> of <paramref name="root"/>) turned away from <paramref name="before"/>, the prefab's own pose.</summary>
        internal static List<BSContentSetup.FitBone> Capture(Transform root, Transform[] bones, Quaternion?[] before)
        {
            var fit = new List<BSContentSetup.FitBone>();
            if (bones == null || before == null) return fit;
            for (var i = 0; i < bones.Length && i < before.Length; i++)
            {
                var bone = bones[i];
                if (bone == null || bone == root || !before[i].HasValue) continue;
                if (Degrees(bone.localRotation, before[i].Value) < Unturned) continue;
                fit.Add(new BSContentSetup.FitBone { bone = (HumanBodyBones)i, rotation = bone.localRotation, before = before[i].Value });
            }
            return fit;
        }

        /// <summary>Puts <paramref name="fit"/> on a copy's bones; a bone the copy lacks and a rotation that isn't one are left out.</summary>
        internal static void Apply(Transform root, Transform[] bones, IEnumerable<BSContentSetup.FitBone> fit)
        {
            if (bones == null || fit == null) return;
            foreach (var entry in fit)
            {
                var index = (int)entry.bone;
                if (index < 0 || index >= bones.Length || bones[index] == null || bones[index] == root) continue;
                if (BSAvatarFit.TryRotation(entry.rotation, out var rotation)) bones[index].localRotation = rotation;
            }
        }

        /// <summary>
        /// True when <paramref name="prefab"/>'s own pose has changed since <paramref name="fit"/> was saved (a bone it turned is
        /// gone, or was moved in the model): the alignment was made for another pose, so it should be done again.
        /// </summary>
        internal static bool IsOutOfDate(BSContentSetup.AvatarFit fit, GameObject prefab)
        {
            if (fit?.bones == null || fit.bones.Count == 0 || prefab == null) return false;
            var pose = PoseOf(prefab);
            if (pose == null) return true;
            foreach (var bone in fit.bones)
            {
                var index = (int)bone.bone;
                if (index < 0 || index >= pose.Length || !pose[index].HasValue) return true;
                if (BSAvatarFit.TryRotation(bone.before, out var before) && Degrees(pose[index].Value, before) > Moved) return true;
            }
            return false;
        }

        static readonly Dictionary<GameObject, (Hash128 hash, List<BSContentSetup.FitBone> fit, string kept)> AutoCache =
            new Dictionary<GameObject, (Hash128, List<BSContentSetup.FitBone>, string)>();

        // Past these, a limb isn't a human one (a spider's legs, say): it keeps its own pose.
        const double MostLegTurn = 45, MostArmTurn = 100;

        /// <summary>The limbs <see cref="Auto"/> left as they were modelled ("legs", "arms" or both); null when none.</summary>
        internal static string AutoKept(GameObject prefab)
        {
            Auto(prefab);
            return prefab != null && AutoCache.TryGetValue(prefab, out var cached) ? cached.kept : null;
        }

        /// <summary>
        /// <paramref name="prefab"/> lined up with the T-pose on its own (as Auto Align does it), worked out on a copy in a
        /// scene of its own; the prefab never changes. Null when it isn't humanoid. Kept until the prefab changes.
        /// </summary>
        internal static List<BSContentSetup.FitBone> Auto(GameObject prefab)
        {
            if (prefab == null) return null;
            var path = UnityEditor.AssetDatabase.GetAssetPath(prefab);
            var hash = string.IsNullOrEmpty(path) ? default : UnityEditor.AssetDatabase.GetAssetDependencyHash(path);
            if (hash.isValid && AutoCache.TryGetValue(prefab, out var cached) && cached.hash == hash) return cached.fit;

            List<BSContentSetup.FitBone> fit = null;
            string kept = null;
            var scene = UnityEditor.SceneManagement.EditorSceneManager.NewPreviewScene();
            try
            {
                // Made under an inactive parent, so nothing on it wakes.
                var holder = new GameObject("Holder");
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(holder, scene);
                holder.SetActive(false);
                var copy = UnityEngine.Object.Instantiate(prefab, holder.transform);
                var bones = BSAvatarFit.HumanBones(copy);
                if (bones != null && bones.Length == (int)HumanBodyBones.LastBone)
                {
                    var before = PoseOf(copy.transform, bones);
                    var aims = AvatarAlignment.TPose();
                    AvatarAlignment.Align(copy.transform, bones, aims);
                    var legs = TooFar(bones, before, MostLegTurn, "UpperLeg", "LowerLeg", "Foot");
                    var arms = TooFar(bones, before, MostArmTurn, "UpperArm", "LowerArm", "Hand");
                    if (legs || arms)
                    {
                        for (var i = 0; i < bones.Length; i++)
                            if (bones[i] != null && before[i].HasValue) bones[i].localRotation = before[i].Value;
                        for (var i = 0; i < aims.Length; i++)
                        {
                            var name = ((HumanBodyBones)i).ToString();
                            var leg = name.Contains("Leg") || name.EndsWith("Foot") || name.EndsWith("Toes");
                            var arm = name.Contains("Arm") || name.EndsWith("Hand") || name.Contains("Thumb") || name.Contains("Index")
                                      || name.Contains("Middle") || name.Contains("Ring") || name.Contains("Little");
                            if ((legs && leg) || (arms && arm)) aims[i] = default;
                        }
                        AvatarAlignment.Align(copy.transform, bones, aims);
                        kept = legs && arms ? "arms and legs" : legs ? "legs" : "arms";
                    }
                    fit = Capture(copy.transform, bones, before);
                }
            }
            finally
            {
                UnityEditor.SceneManagement.EditorSceneManager.ClosePreviewScene(scene);
            }
            if (hash.isValid) AutoCache[prefab] = (hash, fit, kept);
            return fit;
        }

        static bool TooFar(Transform[] bones, Quaternion?[] before, double most, params string[] parts)
        {
            foreach (var side in new[] { "Left", "Right" })
                foreach (var part in parts)
                {
                    var i = (int)Enum.Parse(typeof(HumanBodyBones), side + part);
                    if (bones[i] != null && before[i].HasValue && Degrees(bones[i].localRotation, before[i].Value) > most) return true;
                }
            return false;
        }

        /// <summary>The alignment <paramref name="prefab"/> is worn in: the saved one, else the automatic one. Null when neither.</summary>
        internal static List<BSContentSetup.FitBone> Worn(BSContentSetup setup, GameObject prefab) =>
            setup?.FitFor(prefab)?.bones ?? Auto(prefab);

        /// <summary>What the build puts on the avatar's copy: each turned bone's rotation. Empty when nothing was turned.</summary>
        internal static BSAvatarFit.Bone[] ToBuild(BSContentSetup.AvatarFit fit) => ToBuild(fit?.bones);

        internal static BSAvatarFit.Bone[] ToBuild(IEnumerable<BSContentSetup.FitBone> fit)
        {
            if (fit == null) return Array.Empty<BSAvatarFit.Bone>();
            var bones = new List<BSAvatarFit.Bone>();
            foreach (var bone in fit)
            {
                if (BSAvatarFit.TryRotation(bone.rotation, out var rotation)) bones.Add(new BSAvatarFit.Bone { bone = bone.bone, rotation = rotation });
            }
            return bones.ToArray();
        }

        /// <summary>
        /// The angle between two rotations, in degrees, exact for small ones too: from the sine and cosine of the half angle of
        /// a × b⁻¹ (Quaternion.Angle rounds anything under about 0.16 degrees to nothing, and an arccosine of floats is noisy there).
        /// </summary>
        internal static double Degrees(Quaternion a, Quaternion b)
        {
            double aw = a.w, ax = a.x, ay = a.y, az = a.z;
            double cw = b.w, cx = -b.x, cy = -b.y, cz = -b.z;
            var w = aw * cw - ax * cx - ay * cy - az * cz;
            var x = aw * cx + ax * cw + ay * cz - az * cy;
            var y = aw * cy - ax * cz + ay * cw + az * cx;
            var z = aw * cz + ax * cy - ay * cx + az * cw;
            var sine = Math.Sqrt(x * x + y * y + z * z);
            return 2 * Math.Atan2(sine, Math.Abs(w)) * 180 / Math.PI;
        }
    }
}
