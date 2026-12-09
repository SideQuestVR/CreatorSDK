using System;
using System.Collections.Generic;
using UnityEngine;

namespace BS
{
    /// <summary>
    /// On the root of a custom avatar's version: the pose its creator lined it up in against the SDK's robot (the Builder's
    /// Align), as the local rotation of each humanoid bone that the alignment changed. The app puts it on the copy's bones
    /// (<see cref="Apply"/>) before FlexaBody binds, and FlexaBody takes the pose it finds as the avatar's rest: the aligned
    /// one instead of the model's import pose. The Builder adds it to the copy it builds; creators don't. It does nothing by
    /// itself.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("")]
    public sealed class BSAvatarFit : MonoBehaviour
    {
        /// <summary>One bone of the pose.</summary>
        [Serializable]
        public struct Bone
        {
            public HumanBodyBones bone;
            /// <summary>Its local rotation in the aligned pose.</summary>
            public Quaternion rotation;
        }

        public Bone[] bones = Array.Empty<Bone>();

        /// <summary>
        /// Puts the pose on this avatar's bones, found through the humanoid Avatar of the Animator on this object. A bone the
        /// avatar doesn't have, one out of range, and a rotation that isn't one (not finite, or not of unit length) are left
        /// out. Works on a copy that hasn't woken. Returns how many bones it set.
        /// </summary>
        public int Apply()
        {
            if (bones == null || bones.Length == 0) return 0;
            var map = HumanBones(gameObject);
            if (map == null) return 0;
            var set = 0;
            foreach (var entry in bones)
            {
                var index = (int)entry.bone;
                if (index < 0 || index >= map.Length) continue;
                var bone = map[index];
                // Never the root: the body places that.
                if (bone == null || bone == transform) continue;
                if (!TryRotation(entry.rotation, out var rotation)) continue;
                bone.localRotation = rotation;
                set++;
            }
            return set;
        }

        /// <summary>
        /// The transform of each <see cref="HumanBodyBones"/> (indexed by it, up to <see cref="HumanBodyBones.LastBone"/>) in
        /// <paramref name="root"/>'s humanoid rig: the bones its Animator's Avatar names, found by name under the root (the
        /// first at the shallowest depth), as Unity binds them. Unlike Animator.GetBoneTransform this works on a copy that is
        /// inactive or hasn't woken; an initialised Animator fills in any the names miss. Null when the root has no humanoid
        /// Animator.
        /// </summary>
        public static Transform[] HumanBones(GameObject root)
        {
            if (root == null || !root.TryGetComponent<Animator>(out var animator)) return null;
            var avatar = animator.avatar;
            if (avatar == null || !avatar.isValid || !avatar.isHuman) return null;

            var bones = new Transform[(int)HumanBodyBones.LastBone];
            var byName = new Dictionary<string, Transform>(StringComparer.Ordinal);
            var queue = new Queue<Transform>();
            for (var i = 0; i < root.transform.childCount; i++) queue.Enqueue(root.transform.GetChild(i));
            while (queue.Count > 0)
            {
                var transform = queue.Dequeue();
                if (!byName.ContainsKey(transform.name)) byName.Add(transform.name, transform);
                for (var i = 0; i < transform.childCount; i++) queue.Enqueue(transform.GetChild(i));
            }

            var human = avatar.humanDescription.human;
            if (human != null)
            {
                foreach (var mapped in human)
                {
                    if (string.IsNullOrEmpty(mapped.humanName) || string.IsNullOrEmpty(mapped.boneName)) continue;
                    var index = Array.IndexOf(HumanTrait.BoneName, mapped.humanName);
                    if (index < 0 || index >= bones.Length) continue;
                    if (byName.TryGetValue(mapped.boneName, out var transform)) bones[index] = transform;
                }
            }
            if (animator.isInitialized)
            {
                for (var i = 0; i < bones.Length; i++)
                {
                    if (bones[i] == null) bones[i] = animator.GetBoneTransform((HumanBodyBones)i);
                }
            }
            return bones;
        }

        /// <summary>
        /// <paramref name="value"/> as a rotation: finite, and of unit length within rounding (then made exactly so). False for
        /// anything else, which is not a rotation and is never put on a bone.
        /// </summary>
        public static bool TryRotation(Quaternion value, out Quaternion rotation)
        {
            rotation = Quaternion.identity;
            if (!IsFinite(value.x) || !IsFinite(value.y) || !IsFinite(value.z) || !IsFinite(value.w)) return false;
            var length = Mathf.Sqrt(value.x * value.x + value.y * value.y + value.z * value.z + value.w * value.w);
            if (Mathf.Abs(length - 1f) > 0.001f) return false;
            rotation = new Quaternion(value.x / length, value.y / length, value.z / length, value.w / length);
            return true;
        }

        static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    }
}
