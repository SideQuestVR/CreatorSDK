// <mirror source="Assets/Systems/Attachments/AttachmentsSystem.cs" sha256="09150bde1e0c4a8f4ac82f215becd7a949851d4a534d413b576488b344aa36ae" mode="port" />
// LocalAttachmentTargets is the switch of GetAttachmentTransform (:411-470), lifted out so it is testable. The parts are
// the Play-mode player's own FlexaBody ones, read through the rig.
using BS;
using UnityEngine;

namespace BS.LocalMultiplayer.Attachments
{
    /// <summary>The local body part an attachment goes to: production's physics hands, camera, or the body.</summary>
    internal enum LocalAnchor
    {
        /// <summary>
        /// The body: every bone without a hand or head equivalent, and the fallback. Body-driven: the local avatar's
        /// humanoid bone for the point (the ghost robot's, as production uses its local avatar's), else the rig's torso.
        /// </summary>
        Torso,
        /// <summary>The rig's left hand anchor (PhysHands[0]).</summary>
        LeftHand,
        /// <summary>The rig's right hand anchor (PhysHands[1]).</summary>
        RightHand,
        /// <summary>Camera.main: the player's head camera.</summary>
        Head,
    }

    internal static class LocalAttachmentTargets
    {
        /// <summary>
        /// Which body part GetAttachmentTransform picks for a bone: hands, lower arms and fingers to the hands, head and
        /// neck to the camera. Everything else, hips, spine, chest, shoulders, upper arms and legs included, is
        /// body-driven (<see cref="LocalAnchor.Torso"/>). When the picked part is missing at runtime (no hand, no main
        /// camera) production makes the attachment body-driven as well.
        /// </summary>
        public static LocalAnchor Resolve(AvatarBoneName avatarAttachmentPoint)
        {
            switch (avatarAttachmentPoint)
            {
                case AvatarBoneName.LEFTARM_HAND:
                case AvatarBoneName.LEFTARM_LOWER:
                case AvatarBoneName.LEFTARM_HAND_INDEX1:
                case AvatarBoneName.LEFTARM_HAND_INDEX2:
                case AvatarBoneName.LEFTARM_HAND_INDEX3:
                case AvatarBoneName.LEFTARM_HAND_MIDDLE1:
                case AvatarBoneName.LEFTARM_HAND_MIDDLE2:
                case AvatarBoneName.LEFTARM_HAND_MIDDLE3:
                case AvatarBoneName.LEFTARM_HAND_RING1:
                case AvatarBoneName.LEFTARM_HAND_RING2:
                case AvatarBoneName.LEFTARM_HAND_RING3:
                case AvatarBoneName.LEFTARM_HAND_PINKY1:
                case AvatarBoneName.LEFTARM_HAND_PINKY2:
                case AvatarBoneName.LEFTARM_HAND_PINKY3:
                case AvatarBoneName.LEFTARM_HAND_THUMB1:
                case AvatarBoneName.LEFTARM_HAND_THUMB2:
                case AvatarBoneName.LEFTARM_HAND_THUMB3:
                    return LocalAnchor.LeftHand;

                case AvatarBoneName.RIGHTARM_HAND:
                case AvatarBoneName.RIGHTARM_LOWER:
                case AvatarBoneName.RIGHTARM_HAND_INDEX1:
                case AvatarBoneName.RIGHTARM_HAND_INDEX2:
                case AvatarBoneName.RIGHTARM_HAND_INDEX3:
                case AvatarBoneName.RIGHTARM_HAND_MIDDLE1:
                case AvatarBoneName.RIGHTARM_HAND_MIDDLE2:
                case AvatarBoneName.RIGHTARM_HAND_MIDDLE3:
                case AvatarBoneName.RIGHTARM_HAND_RING1:
                case AvatarBoneName.RIGHTARM_HAND_RING2:
                case AvatarBoneName.RIGHTARM_HAND_RING3:
                case AvatarBoneName.RIGHTARM_HAND_PINKY1:
                case AvatarBoneName.RIGHTARM_HAND_PINKY2:
                case AvatarBoneName.RIGHTARM_HAND_PINKY3:
                case AvatarBoneName.RIGHTARM_HAND_THUMB1:
                case AvatarBoneName.RIGHTARM_HAND_THUMB2:
                case AvatarBoneName.RIGHTARM_HAND_THUMB3:
                    return LocalAnchor.RightHand;

                case AvatarBoneName.HEAD:
                case AvatarBoneName.NECK:
                    return LocalAnchor.Head;
            }

            // Body-driven
            return LocalAnchor.Torso;
        }
    }
}
