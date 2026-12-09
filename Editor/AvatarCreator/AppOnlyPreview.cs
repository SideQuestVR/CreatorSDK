using System;
using System.Linq;
using System.Reflection;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BS.AvatarCreator
{
    /// <summary>
    /// What the Creator reads from the app when the app is in the project, by reflection (no assembly reference):
    /// <list type="bullet">
    /// <item>Controller hand gestures: Greenfield.AvatarUI.AvatarControllerHands (+ AvatarFingerRest, AvatarHandRig). Without
    /// the app there are none, until that code moves into FlexaBody.</item>
    /// <item>The synced bone list: Greenfield.Avatar.BonePoseCodec.Bones; without the app, a copy of it.</item>
    /// <item>The remote pose delay: Greenfield.Avatar.RemoteBonePoseApplier.InterpolationDelayMs; without the app, 100 ms.</item>
    /// </list>
    /// </summary>
    internal static class AppOnlyPreview
    {
        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly Type Hands = Type.GetType("Greenfield.AvatarUI.AvatarControllerHands, Greenfield.AvatarUI");
        static readonly Type Codec = Type.GetType("Greenfield.Avatar.BonePoseCodec, Greenfield.Avatar");
        static readonly Type Remote = Type.GetType("Greenfield.Avatar.RemoteBonePoseApplier, Greenfield.Avatar");

        internal sealed class HandPoses
        {
            /// <summary>Per side (0 left), 15 finger bones: thumb..little × proximal, intermediate, distal.</summary>
            internal Transform[,] Bones;
            /// <summary>Per side, gesture, bone: local rotations.</summary>
            internal Quaternion[,,] Poses;

            internal void Apply(int side, int gesture)
            {
                for (int b = 0; b < Bones.GetLength(1); b++)
                    if (Bones[side, b] != null) Bones[side, b].localRotation = Poses[side, gesture, b];
            }
        }

        /// <summary>The app's controller gestures, in its order (Neutral, OK sign, Victory, …); empty without the app.</summary>
        internal static string[] GestureNames =>
            Hands?.GetNestedType("Gesture", Any) is Type gesture ? Enum.GetNames(gesture).Select(n => UnityEditor.ObjectNames.NicifyVariableName(n)).ToArray() : Array.Empty<string>();

        /// <summary>
        /// The app builds each gesture from the avatar's own hand at setup: the same code, run once on
        /// <paramref name="avatar"/> (a preview copy) and taken off again. Null when the avatar has no full finger rig.
        /// </summary>
        internal static HandPoses GesturesFor(GameObject avatar)
        {
            if (Hands == null || avatar == null) return null;
            var component = avatar.AddComponent(Hands);
            try
            {
                if (!(bool)Hands.GetMethod("Setup", Any).Invoke(component, null)) return null;
                return new HandPoses
                {
                    Bones = (Transform[,])Hands.GetField("_bones", Any).GetValue(component),
                    Poses = (Quaternion[,,])((Quaternion[,,])Hands.GetField("_poses", Any).GetValue(component)).Clone(),
                };
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Avatar Creator] Hand gestures can't be built for this avatar: " + (e.InnerException ?? e).Message);
                return null;
            }
            finally
            {
                var rest = avatar.GetComponent(Type.GetType("Greenfield.AvatarUI.AvatarFingerRest, Greenfield.AvatarUI"));
                Object.DestroyImmediate(component);
                if (rest != null) Object.DestroyImmediate(rest);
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
