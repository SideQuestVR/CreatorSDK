using System;
using System.Linq;
using System.Reflection;
using SideQuest.FlexaBody;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BS.AvatarCreator
{
    /// <summary>
    /// What the Creator reads from the app when the app is in the project, by reflection (no assembly reference):
    /// <list type="bullet">
    /// <item>The synced bone list: Greenfield.Avatar.BonePoseCodec.Bones; without the app, a copy of it.</item>
    /// <item>The remote pose delay: Greenfield.Avatar.RemoteBonePoseApplier.InterpolationDelayMs; without the app, 100 ms.</item>
    /// </list>
    /// </summary>
    internal static class AppOnlyPreview
    {
        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly Type Codec = Type.GetType("Greenfield.Avatar.BonePoseCodec, Greenfield.Avatar");
        static readonly Type Remote = Type.GetType("Greenfield.Avatar.RemoteBonePoseApplier, Greenfield.Avatar");

        /// <summary>The controller gestures (FlexaBody's <see cref="HandGesture"/>), in their order: Neutral, OK sign, Victory, ….</summary>
        internal static string[] GestureNames =>
            Enum.GetNames(typeof(HandGesture)).Select(n => UnityEditor.ObjectNames.NicifyVariableName(n)).ToArray();

        /// <summary>The app's controller gestures built for <paramref name="avatar"/>'s hands; null without a full finger rig.</summary>
        internal static HandGesturePoses GesturesFor(GameObject avatar)
        {
            if (avatar == null) return null;
            var animator = avatar.GetComponentsInChildren<Animator>(true).FirstOrDefault(a => a.avatar && a.avatar.isValid && a.avatar.isHuman);
            try
            {
                return HandGesturePoses.Build(animator);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Avatar Creator] Hand gestures can't be built for this avatar: " + e.Message);
                return null;
            }
        }

        /// <summary>The bones sent to other players; the first (hips) is sent in world space, the rest local.</summary>
        internal static HumanBodyBones[] SyncedBones =>
            Codec?.GetField("Bones", Any)?.GetValue(null) as HumanBodyBones[] ?? Sent;

        /// <summary>The app's sent bones (BonePoseCodec.Bones), for projects without the app.</summary>
        static readonly HumanBodyBones[] Sent =
        {
            HumanBodyBones.Hips,
            HumanBodyBones.Spine, HumanBodyBones.Chest, HumanBodyBones.UpperChest,
            HumanBodyBones.Neck, HumanBodyBones.Head,
            HumanBodyBones.LeftShoulder, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand,
            HumanBodyBones.RightShoulder, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand,
            HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, HumanBodyBones.LeftToes,
            HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, HumanBodyBones.RightToes,
            HumanBodyBones.LeftThumbProximal, HumanBodyBones.LeftThumbIntermediate, HumanBodyBones.LeftThumbDistal,
            HumanBodyBones.LeftIndexProximal, HumanBodyBones.LeftIndexIntermediate, HumanBodyBones.LeftIndexDistal,
            HumanBodyBones.LeftMiddleProximal, HumanBodyBones.LeftMiddleIntermediate, HumanBodyBones.LeftMiddleDistal,
            HumanBodyBones.LeftRingProximal, HumanBodyBones.LeftRingIntermediate, HumanBodyBones.LeftRingDistal,
            HumanBodyBones.LeftLittleProximal, HumanBodyBones.LeftLittleIntermediate, HumanBodyBones.LeftLittleDistal,
            HumanBodyBones.RightThumbProximal, HumanBodyBones.RightThumbIntermediate, HumanBodyBones.RightThumbDistal,
            HumanBodyBones.RightIndexProximal, HumanBodyBones.RightIndexIntermediate, HumanBodyBones.RightIndexDistal,
            HumanBodyBones.RightMiddleProximal, HumanBodyBones.RightMiddleIntermediate, HumanBodyBones.RightMiddleDistal,
            HumanBodyBones.RightRingProximal, HumanBodyBones.RightRingIntermediate, HumanBodyBones.RightRingDistal,
            HumanBodyBones.RightLittleProximal, HumanBodyBones.RightLittleIntermediate, HumanBodyBones.RightLittleDistal,
        };

        /// <summary>How late other players see a pose, seconds.</summary>
        internal static float RemoteDelay => Remote?.GetField("InterpolationDelayMs", Any)?.GetValue(null) is double ms ? (float)(ms / 1000.0) : 0.1f;
    }
}
