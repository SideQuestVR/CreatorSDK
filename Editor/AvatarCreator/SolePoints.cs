using SideQuest.FlexaBody;
using UnityEngine;

namespace BS.AvatarCreator
{
    /// <summary>
    /// The feet's sole points (<see cref="HumanoidAvatarBinder.SolePointName"/> under each foot bone), measured from the
    /// skinned mesh. FlexaBody can't measure a mesh without Read/Write at runtime and would guess from the renderer bounds,
    /// which floats or sinks the avatar by centimetres.
    /// </summary>
    internal static class SolePoints
    {
        static readonly HumanBodyBones[] Feet = { HumanBodyBones.LeftFoot, HumanBodyBones.RightFoot };

        /// <summary>Both feet have a stored sole point.</summary>
        internal static bool Stored(GameObject root)
        {
            var animator = root != null ? root.GetComponentInChildren<Animator>() : null;
            if (animator == null || !animator.isHuman) return false;
            foreach (var f in Feet)
                if (HumanoidAvatarBinder.SolePoint(animator.GetBoneTransform(f)) == null) return false;
            return true;
        }

        /// <summary>Measures the soles in the current (bind) pose and stores them; false when the feet have no geometry.</summary>
        internal static bool Write(GameObject root)
        {
            var animator = root.GetComponentInChildren<Animator>();
            if (animator == null || !animator.isHuman) return false;
            var feet = new[] { animator.GetBoneTransform(Feet[0]), animator.GetBoneTransform(Feet[1]) };
            if (feet[0] == null || feet[1] == null) return false;
            // Old markers would ride along in the measure (they have no mesh), but drop them so a re-measure starts clean.
            foreach (var foot in feet)
                for (var old = HumanoidAvatarBinder.SolePoint(foot); old != null; old = HumanoidAvatarBinder.SolePoint(foot))
                    Object.DestroyImmediate(old.gameObject);
            var up = root.transform.up;
            if (!HumanoidAvatarBinder.MeasureSoles(root.transform, feet, new[] { up, up }, out var depth, anyMesh: true)) return false;
            for (int s = 0; s < 2; s++)
            {
                if (float.IsInfinity(depth[s])) continue;
                var marker = new GameObject(HumanoidAvatarBinder.SolePointName).transform;
                marker.SetParent(feet[s], false);
                marker.position = feet[s].position + up * depth[s];
                marker.rotation = feet[s].rotation;
                marker.localScale = Vector3.one;
            }
            return Stored(root);
        }
    }
}
