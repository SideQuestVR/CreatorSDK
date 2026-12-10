using UnityEngine;

namespace BS
{
    /// <summary>Bakes evenly spaced manual keys into the same closed, fixed-rate frames as imported seat clips.</summary>
    internal static class SeatPoseKeyBaker
    {
        private const float BakeRate = 30f;

        internal static SeatPose[] Bake(SeatPose[] keys, float duration)
        {
            var playback = WithRestTargets(keys);
            int steps = Mathf.RoundToInt(duration * BakeRate / keys.Length);
            var frames = new SeatPose[keys.Length * steps + 1];
            var controls = keys.Length > 2 ? BuildControls(playback) : null;
            for (int i = 0; i < keys.Length; i++)
            {
                int next = (i + 1) % keys.Length;
                SeatPose start = playback[i], end = playback[next];
                frames[i * steps] = start;
                bool hold = start.Equals(end);
                for (int sample = 1; sample < steps; sample++)
                {
                    float t = (float)sample / steps;
                    frames[i * steps + sample] = hold ? start : controls == null
                        ? Interpolate(start, end, t * t * (3f - 2f * t))
                        : Cubic(start, controls[i].Outgoing, controls[next].Incoming, end, t);
                }
            }
            frames[frames.Length - 1] = frames[0];
            return frames;
        }

        internal static SeatPose Reanchor(SeatPose pose, Vector3 pelvis)
        {
            var shift = pelvis - pose.pelvisPosition;
            if (shift.Equals(Vector3.zero)) return pose;
            pose.pelvisPosition = pelvis;
            pose.leftFootPosition += shift;
            pose.rightFootPosition += shift;
            pose.leftKneeHint += shift;
            pose.rightKneeHint += shift;
            if (pose.HasChestHint) pose.chestHint = ExplicitTarget(pose.chestHint + shift);
            if (pose.HasLeftHand) pose.leftHandPosition = ExplicitTarget(pose.leftHandPosition + shift);
            if (pose.HasRightHand) pose.rightHandPosition = ExplicitTarget(pose.rightHandPosition + shift);
            if (pose.leftElbowHint != Vector3.zero) pose.leftElbowHint = ExplicitTarget(pose.leftElbowHint + shift);
            if (pose.rightElbowHint != Vector3.zero) pose.rightElbowHint = ExplicitTarget(pose.rightElbowHint + shift);
            return pose;
        }

        internal static SeatPose Interpolate(SeatPose start, SeatPose end, float t) =>
            start.Equals(end) ? start : PreserveTargets(SeatPose.Lerp(start, end, t), start);

        private static SeatPose[] WithRestTargets(SeatPose[] keys)
        {
            bool chest = false, leftHand = false, rightHand = false, leftElbow = false, rightElbow = false;
            foreach (var key in keys)
            {
                chest |= key.HasChestHint;
                leftHand |= key.HasLeftHand;
                rightHand |= key.HasRightHand;
                leftElbow |= key.leftElbowHint != Vector3.zero;
                rightElbow |= key.rightElbowHint != Vector3.zero;
            }
            // Both the preview rig and runtime read an elbow hint only for a posed wrist.
            leftHand |= leftElbow;
            rightHand |= rightElbow;
            var playback = new SeatPose[keys.Length];
            for (int i = 0; i < keys.Length; i++)
            {
                var pose = keys[i];
                // Match the neutral chest and elbow handles and the preview puppet's resting wrists.
                if (chest && !pose.HasChestHint)
                    pose.chestHint = ExplicitTarget(pose.pelvisPosition + Vector3.up * .45f);
                if (leftHand && !pose.HasLeftHand)
                {
                    pose.leftHandPosition = RestingWrist(pose, -1f);
                    pose.leftHandRotation = pose.pelvisRotation * Quaternion.Euler(80f, 0f, 0f);
                }
                if (rightHand && !pose.HasRightHand)
                {
                    pose.rightHandPosition = RestingWrist(pose, 1f);
                    pose.rightHandRotation = pose.pelvisRotation * Quaternion.Euler(80f, 0f, 0f);
                }
                if (leftElbow && pose.leftElbowHint == Vector3.zero)
                    pose.leftElbowHint = ExplicitTarget(pose.pelvisPosition + new Vector3(-.27f, .30f, .05f));
                if (rightElbow && pose.rightElbowHint == Vector3.zero)
                    pose.rightElbowHint = ExplicitTarget(pose.pelvisPosition + new Vector3(.27f, .30f, .05f));
                playback[i] = pose;
            }
            return playback;
        }

        private static Vector3 RestingWrist(SeatPose pose, float side) =>
            ExplicitTarget(pose.pelvisPosition + pose.pelvisRotation * new Vector3(.20f * side, 0f, .25f));

        private static (SeatPose Incoming, SeatPose Outgoing)[] BuildControls(SeatPose[] keys)
        {
            var controls = new (SeatPose, SeatPose)[keys.Length];
            for (int i = 0; i < keys.Length; i++)
            {
                var previous = keys[(i + keys.Length - 1) % keys.Length];
                var next = keys[(i + 1) % keys.Length];
                controls[i] = (Control(previous, keys[i], next, -1f), Control(previous, keys[i], next, 1f));
            }
            return controls;
        }

        private static SeatPose Control(SeatPose previous, SeatPose key, SeatPose next, float direction)
        {
            // Share a tangent on both sides of each key. A duplicate span has zero tangent so it remains still.
            Vector3 Point(Vector3 before, Vector3 centre, Vector3 after)
            {
                float limit = Mathf.Min(Vector3.Distance(before, centre), Vector3.Distance(centre, after)) / 3f;
                return centre + direction * Vector3.ClampMagnitude((after - before) / 6f, limit);
            }

            Quaternion Turn(Quaternion before, Quaternion centre, Quaternion after)
            {
                var inverse = Quaternion.Inverse(centre);
                var from = RotationVector(inverse * before);
                var to = RotationVector(inverse * after);
                float fromAngle = from.magnitude, toAngle = to.magnitude;
                // Keep each control in the same quaternion hemisphere as a near half-turn segment.
                float arcLimit = Mathf.Max(0f, (179.5f - Mathf.Max(fromAngle, toAngle)) * .5f);
                float limit = Mathf.Min(Mathf.Min(fromAngle, toAngle) / 3f, arcLimit);
                var tangent = Vector3.ClampMagnitude((to - from) / 6f, limit);
                float degrees = tangent.magnitude;
                return degrees > 1e-5f ? centre * Quaternion.AngleAxis(direction * degrees, tangent) : centre;
            }

            return new SeatPose
            {
                pelvisPosition = key.pelvisPosition,
                pelvisRotation = Turn(previous.pelvisRotation, key.pelvisRotation, next.pelvisRotation),
                leftFootPosition = Point(previous.leftFootPosition, key.leftFootPosition, next.leftFootPosition),
                leftFootRotation = Turn(previous.leftFootRotation, key.leftFootRotation, next.leftFootRotation),
                rightFootPosition = Point(previous.rightFootPosition, key.rightFootPosition, next.rightFootPosition),
                rightFootRotation = Turn(previous.rightFootRotation, key.rightFootRotation, next.rightFootRotation),
                leftKneeHint = Point(previous.leftKneeHint, key.leftKneeHint, next.leftKneeHint),
                rightKneeHint = Point(previous.rightKneeHint, key.rightKneeHint, next.rightKneeHint),
                chestHint = Point(previous.chestHint, key.chestHint, next.chestHint),
                leftHandPosition = Point(previous.leftHandPosition, key.leftHandPosition, next.leftHandPosition),
                leftHandRotation = key.HasLeftHand ? Turn(previous.LeftHandRotation, key.LeftHandRotation, next.LeftHandRotation) : key.leftHandRotation,
                rightHandPosition = Point(previous.rightHandPosition, key.rightHandPosition, next.rightHandPosition),
                rightHandRotation = key.HasRightHand ? Turn(previous.RightHandRotation, key.RightHandRotation, next.RightHandRotation) : key.rightHandRotation,
                leftElbowHint = Point(previous.leftElbowHint, key.leftElbowHint, next.leftElbowHint),
                rightElbowHint = Point(previous.rightElbowHint, key.rightElbowHint, next.rightElbowHint)
            };
        }

        private static Vector3 RotationVector(Quaternion rotation)
        {
            var axis = new Vector3(rotation.x, rotation.y, rotation.z);
            if (rotation.w < 0f) axis = -axis;
            float length = axis.magnitude;
            return length > 1e-6f ? axis * (2f * Mathf.Atan2(length, Mathf.Abs(rotation.w)) * Mathf.Rad2Deg / length) : Vector3.zero;
        }

        private static SeatPose Cubic(SeatPose a, SeatPose b, SeatPose c, SeatPose d, float t)
        {
            float u = 1f - t;
            float wa = u * u * u, wb = 3f * u * u * t, wc = 3f * u * t * t, wd = t * t * t;
            Vector3 Point(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3) =>
                p0.Equals(p3) ? p0 : wa * p0 + wb * p1 + wc * p2 + wd * p3;
            Quaternion Turn(Quaternion q0, Quaternion q1, Quaternion q2, Quaternion q3)
            {
                if (q0.Equals(q3)) return q0;
                var first = Quaternion.Slerp(q0, q1, t);
                var middle = Quaternion.Slerp(q1, q2, t);
                var last = Quaternion.Slerp(q2, q3, t);
                return Quaternion.Slerp(Quaternion.Slerp(first, middle, t), Quaternion.Slerp(middle, last, t), t);
            }

            return PreserveTargets(new SeatPose
            {
                pelvisPosition = a.pelvisPosition,
                pelvisRotation = Turn(a.pelvisRotation, b.pelvisRotation, c.pelvisRotation, d.pelvisRotation),
                leftFootPosition = Point(a.leftFootPosition, b.leftFootPosition, c.leftFootPosition, d.leftFootPosition),
                leftFootRotation = Turn(a.leftFootRotation, b.leftFootRotation, c.leftFootRotation, d.leftFootRotation),
                rightFootPosition = Point(a.rightFootPosition, b.rightFootPosition, c.rightFootPosition, d.rightFootPosition),
                rightFootRotation = Turn(a.rightFootRotation, b.rightFootRotation, c.rightFootRotation, d.rightFootRotation),
                leftKneeHint = Point(a.leftKneeHint, b.leftKneeHint, c.leftKneeHint, d.leftKneeHint),
                rightKneeHint = Point(a.rightKneeHint, b.rightKneeHint, c.rightKneeHint, d.rightKneeHint),
                chestHint = Point(a.chestHint, b.chestHint, c.chestHint, d.chestHint),
                leftHandPosition = Point(a.leftHandPosition, b.leftHandPosition, c.leftHandPosition, d.leftHandPosition),
                leftHandRotation = a.HasLeftHand ? Turn(a.leftHandRotation, b.leftHandRotation, c.leftHandRotation, d.leftHandRotation) : a.leftHandRotation,
                rightHandPosition = Point(a.rightHandPosition, b.rightHandPosition, c.rightHandPosition, d.rightHandPosition),
                rightHandRotation = a.HasRightHand ? Turn(a.rightHandRotation, b.rightHandRotation, c.rightHandRotation, d.rightHandRotation) : a.rightHandRotation,
                leftElbowHint = Point(a.leftElbowHint, b.leftElbowHint, c.leftElbowHint, d.leftElbowHint),
                rightElbowHint = Point(a.rightElbowHint, b.rightElbowHint, c.rightElbowHint, d.rightElbowHint)
            }, a);
        }

        private static SeatPose PreserveTargets(SeatPose pose, SeatPose start)
        {
            if (start.HasChestHint) pose.chestHint = ExplicitTarget(pose.chestHint);
            if (start.HasLeftHand) pose.leftHandPosition = ExplicitTarget(pose.leftHandPosition);
            if (start.HasRightHand) pose.rightHandPosition = ExplicitTarget(pose.rightHandPosition);
            if (start.leftElbowHint != Vector3.zero) pose.leftElbowHint = ExplicitTarget(pose.leftElbowHint);
            if (start.rightElbowHint != Vector3.zero) pose.rightElbowHint = ExplicitTarget(pose.rightElbowHint);
            return pose;
        }

        // Zero marks an unset optional target. Keep the point active when a curve crosses the origin.
        private static Vector3 ExplicitTarget(Vector3 point) => point == Vector3.zero ? Vector3.up * .00002f : point;
    }
}
