using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using UnityEngine.SceneManagement;

namespace BS
{
    /// <summary>
    /// Plays one <see cref="BSAvatarMenu.Emote"/> on a humanoid avatar over whatever posed it this frame (FlexaBody, a
    /// clip): the clip runs on a hidden copy of the avatar's bones (transforms only, its own Animator), and the emote's part
    /// of the body is turned towards that copy's pose by a weight. The avatar's own Animator is never touched. Call
    /// <see cref="Apply"/> once a frame after everything else posed the body.
    /// </summary>
    public sealed class AvatarEmoteLayer : IDisposable
    {
        public readonly BSAvatarMenu.Emote Emote;
        /// <summary>Seconds into the clip.</summary>
        public float Time;

        readonly Animator target;
        readonly GameObject shadow;
        PlayableGraph graph;
        AnimationClipPlayable playable;
        readonly List<(Transform real, Transform copy)> bones = new List<(Transform, Transform)>();
        readonly Transform realHips, copyHips, spine;

        /// <summary>A one-off emote has played to its end.</summary>
        public bool Finished => !Emote.loop && Emote.clip != null && Time >= Emote.clip.length;

        /// <summary>The layer for <paramref name="emote"/> on <paramref name="avatar"/>; null when the avatar isn't humanoid or the emote can't play.</summary>
        public static AvatarEmoteLayer Create(Animator avatar, BSAvatarMenu.Emote emote)
        {
            if (avatar == null || avatar.avatar == null || !avatar.avatar.isValid || !avatar.avatar.isHuman) return null;
            if (BSAvatarMenu.Problem(emote, avatar.transform) != null) return null;
            return new AvatarEmoteLayer(avatar, emote);
        }

        AvatarEmoteLayer(Animator avatar, BSAvatarMenu.Emote emote)
        {
            target = avatar;
            Emote = emote;
            shadow = new GameObject(avatar.name + " (emote)") { hideFlags = HideFlags.HideAndDontSave };
            if (avatar.gameObject.scene.IsValid()) SceneManager.MoveGameObjectToScene(shadow, avatar.gameObject.scene);
            var pairs = new Dictionary<Transform, Transform> { [avatar.transform] = shadow.transform };
            Mirror(avatar.transform, shadow.transform, pairs);
            var animator = shadow.AddComponent<Animator>();
            animator.avatar = avatar.avatar;
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;

            var real = BSAvatarFit.HumanBones(avatar.gameObject);
            for (int i = 0; i < real.Length; i++)
            {
                if (real[i] == null || real[i] == avatar.transform || !pairs.TryGetValue(real[i], out var copy)) continue;
                if (!Moves(emote.part, (HumanBodyBones)i)) continue;
                // Nothing may pose these again after the emote: the face and toes keep what the body gives them.
                var human = (HumanBodyBones)i;
                if (human == HumanBodyBones.Jaw || human == HumanBodyBones.LeftEye || human == HumanBodyBones.RightEye
                    || human == HumanBodyBones.LeftToes || human == HumanBodyBones.RightToes) continue;
                if ((HumanBodyBones)i == HumanBodyBones.Hips)
                {
                    realHips = real[i];
                    copyHips = copy;
                }
                bones.Add((real[i], copy));
            }
            // The legs move the hips, which would swing the tracked upper body with them: the spine keeps its turn.
            if (emote.part == BSAvatarMenu.Part.Legs) spine = real[(int)HumanBodyBones.Spine];

            graph = PlayableGraph.Create("Avatar emote");
            graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            playable = AnimationClipPlayable.Create(graph, emote.clip);
            playable.SetApplyFootIK(true);
            AnimationPlayableOutput.Create(graph, "Emote", animator).SetSourcePlayable(playable);
        }

        static void Mirror(Transform from, Transform to, Dictionary<Transform, Transform> pairs)
        {
            for (int i = 0; i < from.childCount; i++)
            {
                var child = from.GetChild(i);
                var copy = new GameObject(child.name) { hideFlags = HideFlags.HideAndDontSave }.transform;
                copy.SetParent(to, false);
                copy.localPosition = child.localPosition;
                copy.localRotation = child.localRotation;
                copy.localScale = child.localScale;
                pairs[child] = copy;
                Mirror(child, copy, pairs);
            }
        }

        /// <summary>Whether an emote of <paramref name="part"/> moves <paramref name="bone"/>.</summary>
        public static bool Moves(BSAvatarMenu.Part part, HumanBodyBones bone)
        {
            if (part == BSAvatarMenu.Part.FullBody) return true;
            bool legs = bone == HumanBodyBones.Hips || bone == HumanBodyBones.LeftUpperLeg || bone == HumanBodyBones.RightUpperLeg
                        || bone == HumanBodyBones.LeftLowerLeg || bone == HumanBodyBones.RightLowerLeg || bone == HumanBodyBones.LeftFoot
                        || bone == HumanBodyBones.RightFoot || bone == HumanBodyBones.LeftToes || bone == HumanBodyBones.RightToes;
            return part == BSAvatarMenu.Part.Legs ? legs : !legs;
        }

        /// <summary>Moves the clip on by <paramref name="seconds"/> and turns the emote's part towards it by <paramref name="weight"/> (0..1).</summary>
        public void Apply(float seconds, float weight)
        {
            if (!graph.IsValid() || target == null || Emote.clip == null) return;
            var length = Mathf.Max(0.01f, Emote.clip.length);
            Time += Mathf.Max(0f, seconds);
            var at = Emote.loop ? Time % length : Mathf.Min(Time, length);
            playable.SetTime(at);
            graph.Evaluate();
            weight = Mathf.Clamp01(weight);
            if (weight <= 0f) return;
            var spineTurn = spine != null ? spine.rotation : Quaternion.identity;
            foreach (var (real, copy) in bones)
            {
                if (!Finite(copy.localRotation)) continue;
                real.localRotation = Quaternion.Slerp(real.localRotation, copy.localRotation, weight);
            }
            // Legs: the hips stay where the body put them, so the tracked head and hands keep their place.
            if (Emote.part != BSAvatarMenu.Part.Legs && realHips != null && copyHips != null && Finite(copyHips.localPosition))
                realHips.localPosition = Vector3.Lerp(realHips.localPosition, copyHips.localPosition, weight);
            if (spine != null) spine.rotation = spineTurn;
        }

        static bool Finite(Quaternion q) => !(float.IsNaN(q.x) || float.IsNaN(q.y) || float.IsNaN(q.z) || float.IsNaN(q.w));
        static bool Finite(Vector3 v) => !(float.IsNaN(v.x) || float.IsNaN(v.y) || float.IsNaN(v.z) || float.IsInfinity(v.x) || float.IsInfinity(v.y) || float.IsInfinity(v.z));

        public void Dispose()
        {
            if (graph.IsValid()) graph.Destroy();
            if (shadow == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(shadow);
            else UnityEngine.Object.DestroyImmediate(shadow);
        }
    }
}
