using System;
using UnityEngine;

namespace BS.AvatarCreator
{
    internal sealed partial class AvatarPreviewStage
    {
        /// <summary>Where a player holds a hand to show a gesture: the controller pose (side, gesture) about the eye, null for none.</summary>
        internal Func<int, int, Pose?> GestureArm;

        /// <summary>2D: the arms lift to show the picked gesture (else only the fingers change, as in the app's 2D play).</summary>
        internal bool ShowGestureArms = true;

        const float GestureEase = 0.25f;     // seconds the arm takes to come up or go back
        const float PlayerArmReach = 0.6f;   // shoulder to wrist of the 1.75 m player the arm poses are made for

        readonly float[] gestureLift = new float[2];

        /// <summary>2D: an arm shows a gesture and no key moves the avatar.</summary>
        bool ShowsGestureFront => (gestureLift[0] > 0f || gestureLift[1] > 0f) && keys.Count == 0;
        readonly Pose[] gestureAt = new Pose[2];

        /// <summary>
        /// 2D: after the clip, an arm whose hand has a gesture reaches to where a player shows it, by two-bone IK from the
        /// clip's pose, eased in and out (the app's 2D gestures move the arms the same way).
        /// </summary>
        void ShowGestures(float dt)
        {
            if (animator == null || animator.avatar == null || !animator.avatar.isHuman) return;
            var head = animator.GetBoneTransform(HumanBodyBones.Head);
            if (head == null) return;
            var turn = instance.transform.rotation;
            for (int side = 0; side < 2; side++)
            {
                int gesture = Gesture[side];
                Pose? target = ShowGestureArms && gesture >= 0 && GestureArm != null ? GestureArm(side, gesture) : null;
                if (target != null) gestureAt[side] = target.Value;
                gestureLift[side] = Mathf.MoveTowards(gestureLift[side], target != null ? 1f : 0f, dt / GestureEase);
                if (gestureLift[side] <= 0f) continue;
                var upper = animator.GetBoneTransform(side == 0 ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm);
                var lower = animator.GetBoneTransform(side == 0 ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
                var hand = animator.GetBoneTransform(side == 0 ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
                if (upper == null || lower == null || hand == null) continue;
                float reach = Vector3.Distance(upper.position, lower.position) + Vector3.Distance(lower.position, hand.position);
                float k = reach / PlayerArmReach;
                var pose = gestureAt[side];
                var wrist = head.position + turn * (pose.position * k);
                var rotation = turn * pose.rotation;
                float sign = side == 0 ? -1f : 1f;
                var pole = upper.position + turn * (new Vector3(sign * 0.35f, -0.6f, -0.25f) * k);

                var fromUpper = upper.rotation;
                var fromLower = lower.rotation;
                var fromHand = hand.rotation;
                TwoBone(upper, lower, hand, wrist, pole);
                var handTo = HandFacing(side, hand, rotation);
                float w = Mathf.SmoothStep(0f, 1f, gestureLift[side]);
                upper.rotation = Quaternion.Slerp(fromUpper, upper.rotation, w);
                lower.rotation = Quaternion.Slerp(fromLower, lower.rotation, w);
                hand.rotation = Quaternion.Slerp(fromHand, handTo, w);
                ShareWristRoll(lower, hand, Quaternion.Inverse(fromLower) * fromHand);
            }
        }

        /// <summary>Of the hand's roll against its forearm, the part the forearm takes (as FlexaBody shares it in VR).</summary>
        const float ForearmRollShare = 0.5f;

        /// <summary>
        /// Hands part of the wrist's roll to the forearm, keeping the hand where it is: all of it at the wrist pinches the skin
        /// there on rigs without twist bones. The roll is measured from <paramref name="restLocal"/> (the hand against the
        /// forearm before the gesture), so a hand modelled rolled against its forearm isn't turned back.
        /// </summary>
        static void ShareWristRoll(Transform lower, Transform hand, Quaternion restLocal)
        {
            var axis = hand.position - lower.position;
            if (axis.sqrMagnitude < 1e-8f) return;
            var handWorld = hand.rotation;
            var toLower = Quaternion.Inverse(lower.rotation);
            var localAxis = (toLower * axis).normalized;
            var turn = toLower * handWorld * Quaternion.Inverse(restLocal);
            // The twist part of the turn about the forearm (swing-twist).
            var along = Vector3.Project(new Vector3(turn.x, turn.y, turn.z), localAxis);
            var twist = new Quaternion(along.x, along.y, along.z, turn.w);
            float length = Mathf.Sqrt(twist.x * twist.x + twist.y * twist.y + twist.z * twist.z + twist.w * twist.w);
            if (length < 1e-6f) return;
            twist.ToAngleAxis(out var angle, out var about);
            if (Vector3.Dot(about, localAxis) < 0f) angle = -angle;
            angle = Mathf.DeltaAngle(0f, angle);
            lower.rotation *= Quaternion.AngleAxis(angle * ForearmRollShare, localAxis);
            hand.rotation = handWorld;
        }

        /// <summary>
        /// The hand's rotation for a controller held at <paramref name="controller"/>: the knuckles along its forward, the index
        /// side along its up (the thumb on top, as a held controller sits).
        /// </summary>
        Quaternion HandFacing(int side, Transform hand, Quaternion controller)
        {
            var middle = animator.GetBoneTransform(side == 0 ? HumanBodyBones.LeftMiddleProximal : HumanBodyBones.RightMiddleProximal);
            var index = animator.GetBoneTransform(side == 0 ? HumanBodyBones.LeftIndexProximal : HumanBodyBones.RightIndexProximal);
            var little = animator.GetBoneTransform(side == 0 ? HumanBodyBones.LeftLittleProximal : HumanBodyBones.RightLittleProximal);
            if (middle == null || index == null || little == null) return controller;
            var along = hand.InverseTransformDirection(middle.position - hand.position);
            var across = hand.InverseTransformDirection(index.position - little.position);
            if (along.sqrMagnitude < 1e-8f || across.sqrMagnitude < 1e-8f) return controller;
            var boneFrame = Quaternion.LookRotation(along, across);
            var wanted = Quaternion.LookRotation(controller * Vector3.forward, controller * Vector3.up);
            return wanted * Quaternion.Inverse(boneFrame);
        }

        /// <summary>Two-bone IK: <paramref name="end"/> to <paramref name="target"/> (as near as the arm reaches), the elbow toward <paramref name="pole"/>.</summary>
        static void TwoBone(Transform upper, Transform lower, Transform end, Vector3 target, Vector3 pole)
        {
            float a = Vector3.Distance(upper.position, lower.position), b = Vector3.Distance(lower.position, end.position);
            var root = upper.position;
            var toTarget = target - root;
            if (toTarget.sqrMagnitude < 1e-8f || a < 1e-4f || b < 1e-4f) return;
            float c = Mathf.Clamp(toTarget.magnitude, Mathf.Abs(a - b) + 1e-3f, a + b - 1e-3f);
            var dir = toTarget.normalized;
            var bend = Vector3.ProjectOnPlane(pole - root, dir);
            if (bend.sqrMagnitude < 1e-8f) bend = Vector3.ProjectOnPlane(Vector3.down, dir);
            bend.Normalize();
            float x = (a * a - b * b + c * c) / (2f * c);
            float h = Mathf.Sqrt(Mathf.Max(0f, a * a - x * x));
            var elbow = root + dir * x + bend * h;
            upper.rotation = Quaternion.FromToRotation(lower.position - root, elbow - root) * upper.rotation;
            lower.rotation = Quaternion.FromToRotation(end.position - lower.position, root + dir * c - lower.position) * lower.rotation;
        }
    }
}
