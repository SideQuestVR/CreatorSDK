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
            var forward = turn * Vector3.forward;
            float pull = 0f;
            for (int side = 0; side < 2; side++)
            {
                int gesture = Gesture[side];
                Pose? target = ShowGestureArms && gesture >= 0 && GestureArm != null ? GestureArm(side, gesture) : null;
                if (target != null) gestureAt[side] = target.Value;
                gestureLift[side] = Mathf.MoveTowards(gestureLift[side], target != null ? 1f : 0f, dt / GestureEase);
                gestureArm[side] = null;
                if (gestureLift[side] <= 0f) continue;
                var upper = animator.GetBoneTransform(side == 0 ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm);
                var lower = animator.GetBoneTransform(side == 0 ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
                var hand = animator.GetBoneTransform(side == 0 ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
                if (upper == null || lower == null || hand == null) continue;
                float reach = Vector3.Distance(upper.position, lower.position) + Vector3.Distance(lower.position, hand.position);
                float k = reach / PlayerArmReach;
                var pose = gestureAt[side];
                float sign = side == 0 ? -1f : 1f;
                if (heartFit != null && gesture == heartFit.Value)
                {
                    // This avatar's heart: the hands apart and tipped in as far as its fingers need to meet.
                    pose.position.x += sign * heartSpread;
                    pose.rotation = Quaternion.AngleAxis(sign * heartTilt, Vector3.forward) * pose.rotation;
                }
                var wrist = head.position + turn * (pose.position * k);
                pull = Mathf.Max(pull, PullIntoReach(upper.position, wrist, forward, reach * 0.92f));
                gestureArm[side] = (wrist, turn * pose.rotation, upper.position + turn * (new Vector3(sign * 0.35f, -0.6f, -0.25f) * k));
            }
            for (int side = 0; side < 2; side++)
            {
                if (gestureLift[side] <= 0f)
                {
                    HandOutOfThigh(side);
                    continue;
                }
                if (gestureArm[side] == null) continue;
                var (wrist, rotation, pole) = gestureArm[side].Value;
                var upper = animator.GetBoneTransform(side == 0 ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm);
                var lower = animator.GetBoneTransform(side == 0 ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
                var hand = animator.GetBoneTransform(side == 0 ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);

                var fromUpper = upper.rotation;
                var fromLower = lower.rotation;
                var fromHand = hand.rotation;
                // Both hands back by the same amount, so a body turned a little in its clip keeps them level.
                TwoBone(upper, lower, hand, wrist - forward * pull, pole);
                var handTo = HandFacing(side, hand, rotation);
                float w = Mathf.SmoothStep(0f, 1f, gestureLift[side]);
                upper.rotation = Quaternion.Slerp(fromUpper, upper.rotation, w);
                lower.rotation = Quaternion.Slerp(fromLower, lower.rotation, w);
                hand.rotation = Quaternion.Slerp(fromHand, handTo, w);
                ShareWristRoll(lower, hand, Quaternion.Inverse(fromLower) * fromHand);
            }
        }

        // Each lifted arm's wrist target, hand rotation and elbow pole this frame, before the shared pull back.
        readonly (Vector3 wrist, Quaternion rotation, Vector3 pole)?[] gestureArm = new (Vector3, Quaternion, Vector3)?[2];

        // The heart fitted to this avatar's hands: how much wider apart (in the player's metres) and further tipped in (degrees)
        // the hands are than the heart's arm pose, learnt while both hands show it.
        float heartSpread, heartTilt;
        GameObject heartOf;
        int? heartFit;

        /// <summary>
        /// While both hands show the heart, moves them apart or together until the index tips meet, and tips them in or out
        /// until the thumb tips meet too: one arm pose can't fit every hand's proportions. Runs after the fingers are posed.
        /// </summary>
        void FitHeart(float dt)
        {
            if (heartOf != instance) { heartOf = instance; heartSpread = heartTilt = 0f; }
            int heart = Array.IndexOf(AppOnlyPreview.GestureNames, "Heart");
            heartFit = heart >= 0 ? heart : (int?)null;
            if (heartFit == null || Gesture[0] != heart || Gesture[1] != heart || gestureLift[0] < 1f || gestureLift[1] < 1f) return;
            var right = instance.transform.right;
            float? Gap(HumanBodyBones leftEnd, HumanBodyBones leftBefore, HumanBodyBones rightEnd, HumanBodyBones rightBefore)
            {
                var l = FingerTip(leftEnd, leftBefore);
                var r = FingerTip(rightEnd, rightBefore);
                return l != null && r != null ? Vector3.Dot(r.Value - l.Value, right) : (float?)null;
            }
            var index = Gap(HumanBodyBones.LeftIndexDistal, HumanBodyBones.LeftIndexIntermediate, HumanBodyBones.RightIndexDistal, HumanBodyBones.RightIndexIntermediate);
            var thumb = Gap(HumanBodyBones.LeftThumbDistal, HumanBodyBones.LeftThumbIntermediate, HumanBodyBones.RightThumbDistal, HumanBodyBones.RightThumbIntermediate);
            if (index == null) return;
            // In the player's metres: the arm poses are scaled to the avatar's reach.
            var upper = animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
            var lower = animator.GetBoneTransform(HumanBodyBones.RightLowerArm);
            var hand = animator.GetBoneTransform(HumanBodyBones.RightHand);
            float k = (Vector3.Distance(upper.position, lower.position) + Vector3.Distance(lower.position, hand.position)) / PlayerArmReach;
            if (k < 1e-4f) return;
            float rate = Mathf.Min(1f, 3f * dt);
            // Each hand moves half the gap; tipping in 10° opens the thumbs about 3.5 cm against the index tips.
            heartSpread = Mathf.Clamp(heartSpread - 0.5f * index.Value / k * rate, -0.15f, 0.15f);
            if (thumb != null) heartTilt = Mathf.Clamp(heartTilt + (index.Value - thumb.Value) / k * 280f * rate, -45f, 45f);
        }

        /// <summary>
        /// How far to pull a wrist target back toward the body, keeping its height and spacing, for the arm to reach it: on a
        /// long neck the head-relative poses sit too far out, and an arm stretched straight leaves the hand short of them.
        /// </summary>
        static float PullIntoReach(Vector3 shoulder, Vector3 wrist, Vector3 forward, float reach)
        {
            var d = wrist - shoulder;
            if (d.sqrMagnitude <= reach * reach) return 0f;
            float along = Vector3.Dot(d, forward);
            float room = along * along - (d.sqrMagnitude - reach * reach);
            return room >= 0f ? along - Mathf.Sqrt(room) : Mathf.Max(0f, along);
        }

        /// <summary>
        /// A finger's tip: the end bone's child when it carries on along the finger, else a bit beyond the end bone. Some rigs'
        /// tip bones point elsewhere.
        /// </summary>
        Vector3? FingerTip(HumanBodyBones end, HumanBodyBones before)
        {
            var e = animator.GetBoneTransform(end);
            var b = animator.GetBoneTransform(before);
            if (e == null || b == null) return null;
            var last = e.position - b.position;
            foreach (Transform child in e)
            {
                var on = child.position - e.position;
                if (on.sqrMagnitude > 1e-10f && Vector3.Dot(on.normalized, last.normalized) > 0.7f) return child.position;
            }
            return e.position + last * 0.8f;
        }

        // Each thigh's radius (its skin's distance from the thigh bone, up its top half), measured once per avatar.
        readonly float[] thighRadius = new float[2];
        GameObject thighsOf;

        /// <summary>
        /// A hanging arm (the clip's) swings out until the hand clears its thigh: a clip made for slim legs otherwise puts the
        /// hand inside wide hips or loose trousers.
        /// </summary>
        void HandOutOfThigh(int side)
        {
            if (thighsOf != instance) MeasureThighs();
            float radius = thighRadius[side];
            if (radius <= 0f) return;
            var upper = animator.GetBoneTransform(side == 0 ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm);
            var hand = animator.GetBoneTransform(side == 0 ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
            var middle = animator.GetBoneTransform(side == 0 ? HumanBodyBones.LeftMiddleProximal : HumanBodyBones.RightMiddleProximal);
            var index = animator.GetBoneTransform(side == 0 ? HumanBodyBones.LeftIndexProximal : HumanBodyBones.RightIndexProximal);
            var little = animator.GetBoneTransform(side == 0 ? HumanBodyBones.LeftLittleProximal : HumanBodyBones.RightLittleProximal);
            var hip = animator.GetBoneTransform(side == 0 ? HumanBodyBones.LeftUpperLeg : HumanBodyBones.RightUpperLeg);
            var knee = animator.GetBoneTransform(side == 0 ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg);
            if (upper == null || hand == null || hip == null || knee == null) return;
            // Half the palm's thickness, about a third of its width.
            float palm = index != null && little != null ? 0.35f * Vector3.Distance(index.position, little.position) : 0.15f * radius;
            var forward = instance.transform.forward;
            var outward = (side == 0 ? -1f : 1f) * instance.transform.right;
            float turned = 0f;
            for (int pass = 0; pass < 3; pass++)
            {
                float deficit = 0f;
                foreach (var point in new[] { hand, middle })
                {
                    if (point == null) continue;
                    var on = ClosestOnSegment(hip.position, knee.position, point.position);
                    var away = Vector3.ProjectOnPlane(point.position - on, forward);
                    // Only a hand beside the thigh, on its outer side or inside it: one in front or behind passes.
                    float lateral = Vector3.Dot(away, outward);
                    deficit = Mathf.Max(deficit, radius + palm - lateral);
                }
                if (deficit <= 0.001f) return;
                var arm = hand.position - upper.position;
                float angle = Mathf.Min(deficit / Mathf.Max(0.01f, arm.magnitude) * Mathf.Rad2Deg, 40f - turned);
                if (angle <= 0f) return;
                // Turn about the body's forward axis, the way that takes the hand outward.
                float sign = Vector3.Dot(Vector3.Cross(forward, arm), outward) >= 0f ? 1f : -1f;
                upper.rotation = Quaternion.AngleAxis(sign * angle, forward) * upper.rotation;
                turned += angle;
            }
        }

        static Vector3 ClosestOnSegment(Vector3 a, Vector3 b, Vector3 p)
        {
            var ab = b - a;
            float t = ab.sqrMagnitude < 1e-8f ? 0f : Mathf.Clamp01(Vector3.Dot(p - a, ab) / ab.sqrMagnitude);
            return a + ab * t;
        }

        /// <summary>
        /// Each thigh's radius: how far the skin mostly weighted to the upper leg lies from the bone, on the thigh's top half
        /// (where a hanging hand reaches), taken at the 95th percentile so a stray vertex doesn't widen it.
        /// </summary>
        void MeasureThighs()
        {
            thighsOf = instance;
            thighRadius[0] = thighRadius[1] = 0f;
            for (int side = 0; side < 2; side++)
            {
                var hip = animator.GetBoneTransform(side == 0 ? HumanBodyBones.LeftUpperLeg : HumanBodyBones.RightUpperLeg);
                var knee = animator.GetBoneTransform(side == 0 ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg);
                if (hip == null || knee == null) continue;
                var kneeLocal = hip.InverseTransformPoint(knee.position);
                float scale = hip.lossyScale.x;
                var radii = new System.Collections.Generic.List<float>();
                foreach (var skin in instance.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    var mesh = skin.sharedMesh;
                    if (mesh == null || !mesh.isReadable) continue;
                    int bone = Array.IndexOf(skin.bones, hip);
                    if (bone < 0 || bone >= mesh.bindposes.Length) continue;
                    var bind = mesh.bindposes[bone];
                    var weights = mesh.boneWeights;
                    var vertices = mesh.vertices;
                    for (int v = 0; v < vertices.Length && v < weights.Length; v++)
                    {
                        var w = weights[v];
                        float on = (w.boneIndex0 == bone ? w.weight0 : 0f) + (w.boneIndex1 == bone ? w.weight1 : 0f)
                            + (w.boneIndex2 == bone ? w.weight2 : 0f) + (w.boneIndex3 == bone ? w.weight3 : 0f);
                        if (on < 0.5f) continue;
                        var local = bind.MultiplyPoint3x4(vertices[v]);
                        float t = Vector3.Dot(local, kneeLocal) / kneeLocal.sqrMagnitude;
                        if (t < 0.05f || t > 0.5f) continue;
                        radii.Add(Vector3.Distance(local, kneeLocal * t) * scale);
                    }
                }
                if (radii.Count < 8) continue;
                radii.Sort();
                thighRadius[side] = radii[(int)(0.95f * (radii.Count - 1))];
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
            // The outermost finger the hand has: a three-fingered hand measures its width from index to middle.
            var little = animator.GetBoneTransform(side == 0 ? HumanBodyBones.LeftLittleProximal : HumanBodyBones.RightLittleProximal)
                ?? animator.GetBoneTransform(side == 0 ? HumanBodyBones.LeftRingProximal : HumanBodyBones.RightRingProximal)
                ?? middle;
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
