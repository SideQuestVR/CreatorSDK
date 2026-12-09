#if !GREENFIELD_PROJECT || UNITY_EDITOR
// Creator Play mode and the Builder's avatar alignment only: kept in the editor, never in the game.
using System.Collections.Generic;
using UnityEngine;

namespace BS
{
    /// <summary>
    /// The SDK's ghost robot: the isolated Robot (<see cref="SeatPosePreview.ResourcePath"/>) drawn as a hologram, with a
    /// humanoid Animator built from its bone names (each is named after its <see cref="HumanBodyBones"/>). A creator's Play mode
    /// wears it as the FlexaBody avatar; the Builder's avatar alignment shows it in a T-pose to line an avatar up against.
    /// </summary>
    public static class GhostRobot
    {
        public const string DepthMaterialPath = "CreatorConveniences/Materials/GripHologramDepth";
        public const string ColourMaterialPath = "CreatorConveniences/Materials/GripHologram";

        static Avatar s_avatar;

        /// <summary>
        /// A new ghost robot under <paramref name="parent"/>, in its rest pose, active as asked. Null when the SDK's robot
        /// asset is missing. The caller owns it (and destroys it).
        /// </summary>
        public static GameObject Create(Transform parent = null, bool active = true)
        {
            var source = Resources.Load<GameObject>(SeatPosePreview.ResourcePath);
            if (source == null)
            {
                Debug.LogError("[GhostRobot] The SDK's robot is missing (Resources/" + SeatPosePreview.ResourcePath + ").");
                return null;
            }
            // Made under an inactive parent, so nothing on it wakes before it is a ghost (and the asset isn't touched).
            var holder = new GameObject("Ghost Robot (making)");
            holder.SetActive(false);
            var robot = Object.Instantiate(source, holder.transform, false);
            robot.SetActive(false);
            robot.transform.SetParent(parent, false);
            Object.DestroyImmediate(holder);
            robot.name = "Ghost Robot";
            var data = robot.GetComponent<SeatPoseRobot>();
            if (data != null) Object.DestroyImmediate(data);

            var depth = Resources.Load<Material>(DepthMaterialPath);
            var colour = Resources.Load<Material>(ColourMaterialPath);
            foreach (var renderer in robot.GetComponentsInChildren<Renderer>(true))
            {
                // Depth first (Transparent+100), then the colour (+101): the ghost never shows its own inside.
                renderer.sharedMaterials = depth != null ? new[] { depth, colour } : new[] { colour };
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                if (renderer is SkinnedMeshRenderer skinned) skinned.updateWhenOffscreen = true;
            }

            var animator = robot.GetComponent<Animator>();
            if (animator == null) animator = robot.AddComponent<Animator>();
            animator.avatar = HumanAvatar(robot);
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            robot.SetActive(active);
            return robot;
        }

        /// <summary>The transform of <paramref name="bone"/> in a ghost robot made by <see cref="Create"/>; null when it has none.</summary>
        public static Transform Bone(GameObject robot, HumanBodyBones bone)
        {
            if (robot == null || bone < 0 || bone >= HumanBodyBones.LastBone) return null;
            var animator = robot.GetComponent<Animator>();
            if (animator != null && animator.avatar != null && animator.avatar.isHuman) return animator.GetBoneTransform(bone);
            return Find(robot.transform, bone.ToString());
        }

        /// <summary>
        /// The humanoid Avatar of the robot, built once from <paramref name="robot"/>'s rest pose: every transform named after a
        /// <see cref="HumanBodyBones"/> is that bone.
        /// </summary>
        static Avatar HumanAvatar(GameObject robot)
        {
            if (s_avatar != null) return s_avatar;
            var human = new List<HumanBone>();
            for (var bone = HumanBodyBones.Hips; bone < HumanBodyBones.LastBone; bone++)
            {
                var transform = Find(robot.transform, bone.ToString());
                if (transform == null) continue;
                var mapped = new HumanBone { boneName = transform.name, humanName = HumanTrait.BoneName[(int)bone] };
                mapped.limit.useDefaultValues = true;
                human.Add(mapped);
            }
            var skeleton = new List<SkeletonBone>();
            foreach (var transform in robot.GetComponentsInChildren<Transform>(true))
            {
                skeleton.Add(new SkeletonBone
                {
                    name = transform.name,
                    position = transform.localPosition,
                    rotation = transform.localRotation,
                    scale = transform.localScale,
                });
            }
            var description = new HumanDescription
            {
                human = human.ToArray(),
                skeleton = skeleton.ToArray(),
                upperArmTwist = 0.5f,
                lowerArmTwist = 0.5f,
                upperLegTwist = 0.5f,
                lowerLegTwist = 0.5f,
                armStretch = 0.05f,
                legStretch = 0.05f,
                feetSpacing = 0f,
                hasTranslationDoF = false,
            };
            var avatar = AvatarBuilder.BuildHumanAvatar(robot, description);
            if (avatar == null || !avatar.isValid || !avatar.isHuman)
            {
                Debug.LogError("[GhostRobot] Its humanoid avatar couldn't be built from the robot's bones.");
                return null;
            }
            avatar.name = "Ghost Robot";
            avatar.hideFlags = HideFlags.DontSave;
            return s_avatar = avatar;
        }

        static Transform Find(Transform root, string name)
        {
            if (root.name == name) return root;
            for (var i = 0; i < root.childCount; i++)
            {
                var found = Find(root.GetChild(i), name);
                if (found != null) return found;
            }
            return null;
        }
    }
}
#endif
