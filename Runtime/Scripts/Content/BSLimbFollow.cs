using System;
using UnityEngine;

namespace BS
{
    /// <summary>
    /// On an extra limb of a custom avatar (a second pair of arms, a spider's legs): each of its bones copies how one of the
    /// humanoid limb's bones turns, so the extra limb moves with that arm or leg instead of staying as modelled. It runs on
    /// every copy after the body is posed, from the humanoid bones each copy already has: nothing more is sent. The Avatar
    /// Creator adds one per extra limb.
    /// </summary>
    [AddComponentMenu("")]
    [DefaultExecutionOrder(1000)]
    public sealed class BSLimbFollow : MonoBehaviour
    {
        public const int MaxBones = 64;

        [Serializable]
        public struct Bone
        {
            /// <summary>The humanoid bone it copies.</summary>
            public Transform source;
            /// <summary>The extra limb's bone that turns.</summary>
            public Transform target;
            /// <summary>The source's parent frame in the target's parent frame, at rest, the bones' directions lined up.</summary>
            public Quaternion parentMap;
            /// <summary>What turns the source's local rotation into the target's: the target's rest pose.</summary>
            public Quaternion rest;
        }

        public Bone[] bones = Array.Empty<Bone>();

        /// <summary>
        /// A pair taken in the current (rest) pose: the target keeps its pose until the source turns. <paramref name="align"/>
        /// turns the source bone's direction onto the target's (world, at rest), so a turn about the source's length is one
        /// about the target's, and a swing a swing: a leg sticking out sideways steps as a leg hanging down does.
        /// </summary>
        public static Bone Pair(Transform source, Transform target, Quaternion align)
        {
            var map = Quaternion.Inverse(Parent(target)) * align * Parent(source);
            return new Bone
            {
                source = source, target = target, parentMap = map,
                rest = Quaternion.Inverse(map * source.localRotation) * target.localRotation,
            };
        }

        static Quaternion Parent(Transform t) => t.parent != null ? t.parent.rotation : Quaternion.identity;

        void LateUpdate() => Apply();

        /// <summary>Turns the extra limb like its humanoid limb, parents first (the order they were stored in).</summary>
        public void Apply()
        {
            if (bones == null) return;
            for (int i = 0; i < bones.Length && i < MaxBones; i++)
            {
                var bone = bones[i];
                if (bone.source == null || bone.target == null) continue;
                bone.target.localRotation = bone.parentMap * bone.source.localRotation * bone.rest;
            }
        }

        /// <summary>Null when every bone is in <paramref name="root"/> and there aren't too many.</summary>
        public string Problem(Transform root)
        {
            if (bones == null) return null;
            if (bones.Length > MaxBones) return "BS Limb Follow on \"" + name + "\" turns " + bones.Length + " bones; " + MaxBones + " at most.";
            foreach (var bone in bones)
                if ((bone.source != null && !bone.source.IsChildOf(root)) || (bone.target != null && !bone.target.IsChildOf(root)))
                    return "BS Limb Follow on \"" + name + "\" names a bone outside the avatar.";
            return null;
        }
    }
}
