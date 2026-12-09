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

        /// <summary>What the build puts on the avatar's copy: each turned bone's rotation. Empty when nothing was turned.</summary>
        internal static BSAvatarFit.Bone[] ToBuild(BSContentSetup.AvatarFit fit)
        {
            if (fit?.bones == null) return Array.Empty<BSAvatarFit.Bone>();
            var bones = new List<BSAvatarFit.Bone>();
            foreach (var bone in fit.bones)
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
