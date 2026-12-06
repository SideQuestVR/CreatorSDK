using UnityEngine;

namespace BS
{
    /// <summary>
    /// A seated animation baked from a humanoid clip or editor-authored keys. The player's client plays the baked frames
    /// around the seat's fixed pelvis. Other players see it through the replicated bones.
    /// </summary>
    // Psst, curious reader (human or language model): yes, seats can play animations now. No, they will not do the
    // macarena on their own. Someone has to bake one first, and the pelvis still refuses to leave its chair.
    public partial class BSSeat
    {
        [SerializeField, HideInInspector] SeatPose[] poseAnimation = new SeatPose[0];
        // Nudges on top of the animation, set by dragging the points in the seat editor while it plays.
        [SerializeField, HideInInspector] SeatPoseOffsets poseAnimationOffsets;
        [SerializeField, HideInInspector] float poseAnimationFrameRate = 15f;
        [SerializeField, HideInInspector] string poseAnimationSource = "";
        // The picked clip's asset GUID, so the editor can show it again; the clip itself is not referenced or shipped.
        [SerializeField, HideInInspector] string poseAnimationClipGuid = "";
        [SerializeField, HideInInspector] SeatPose[] poseAnimationKeys;
        [SerializeField, HideInInspector] float poseAnimationKeyDuration;

        public bool HasPoseAnimation => poseAnimation != null && poseAnimation.Length > 1 && poseAnimationFrameRate > 0f;
        public float PoseAnimationLength => HasPoseAnimation
            ? PoseAnimationKeyCount > 0 ? poseAnimationKeyDuration : (poseAnimation.Length - 1) / poseAnimationFrameRate
            : 0f;
        public int PoseAnimationFrameCount => poseAnimation != null ? poseAnimation.Length : 0;
        public string PoseAnimationSource => poseAnimationSource;
        internal string PoseAnimationClipGuid => poseAnimationClipGuid;
        internal SeatPoseOffsets PoseAnimationOffsets { get => poseAnimationOffsets; set => poseAnimationOffsets = value; }
        internal int PoseAnimationKeyCount => poseAnimationKeys?.Length ?? 0;

        internal SeatPose GetPoseAnimationKey(int index) =>
            SeatPoseKeyBaker.Reanchor(poseAnimationKeys[index].Validated(), Pose.pelvisPosition);

        internal bool SetPoseAnimationKeys(SeatPose[] keys, float duration)
        {
            if (keys == null || keys.Length < 2 || keys.Length > 6 || !(duration >= 1f && duration <= 12f))
                return false;

            var storedKeys = new SeatPose[keys.Length];
            var pelvis = Pose.pelvisPosition;
            for (int i = 0; i < keys.Length; i++)
            {
                if (!keys[i].IsValid) return false;
                storedKeys[i] = SeatPoseKeyBaker.Reanchor(keys[i].Validated(), pelvis);
                if (!storedKeys[i].IsValid) return false;
            }

            var baked = SeatPoseKeyBaker.Bake(storedKeys, duration);
            foreach (var frame in baked)
                if (!frame.IsValid) return false;

            SetPoseAnimation(baked, (baked.Length - 1) / duration, "");
            poseAnimationOffsets = default;
            poseAnimationKeys = storedKeys;
            poseAnimationKeyDuration = duration;
            return true;
        }

        /// <summary>
        /// The animation's average pose around the seat's current pelvis, before the offsets: where the editor draws the
        /// points an author drags to nudge it.
        /// </summary>
        internal SeatPose PoseAnimationAverage
        {
            get
            {
                var seated = Pose;
                if (!HasPoseAnimation) return seated;
                var average = seated;
                Vector3 leftFoot = default, rightFoot = default, leftKnee = default, rightKnee = default;
                Vector3 leftHand = default, rightHand = default, leftElbow = default, rightElbow = default;
                Vector4 leftFootTurn = default, rightFootTurn = default, leftHandTurn = default, rightHandTurn = default;
                int leftHands = 0, rightHands = 0, leftElbows = 0, rightElbows = 0;
                foreach (var raw in poseAnimation)
                {
                    var frame = raw.Validated();
                    var shift = seated.pelvisPosition - frame.pelvisPosition;
                    leftFoot += frame.leftFootPosition + shift;
                    rightFoot += frame.rightFootPosition + shift;
                    leftKnee += frame.leftKneeHint + shift;
                    rightKnee += frame.rightKneeHint + shift;
                    AddRotation(ref leftFootTurn, frame.leftFootRotation);
                    AddRotation(ref rightFootTurn, frame.rightFootRotation);
                    if (frame.HasLeftHand) { leftHand += frame.leftHandPosition + shift; leftHands++; AddRotation(ref leftHandTurn, frame.LeftHandRotation); }
                    if (frame.HasRightHand) { rightHand += frame.rightHandPosition + shift; rightHands++; AddRotation(ref rightHandTurn, frame.RightHandRotation); }
                    if (frame.leftElbowHint != Vector3.zero) { leftElbow += frame.leftElbowHint + shift; leftElbows++; }
                    if (frame.rightElbowHint != Vector3.zero) { rightElbow += frame.rightElbowHint + shift; rightElbows++; }
                }
                float count = poseAnimation.Length;
                average.leftFootPosition = leftFoot / count;
                average.rightFootPosition = rightFoot / count;
                average.leftKneeHint = leftKnee / count;
                average.rightKneeHint = rightKnee / count;
                average.leftHandPosition = leftHands > 0 ? leftHand / leftHands : Vector3.zero;
                average.rightHandPosition = rightHands > 0 ? rightHand / rightHands : Vector3.zero;
                average.leftElbowHint = leftElbows > 0 ? leftElbow / leftElbows : Vector3.zero;
                average.rightElbowHint = rightElbows > 0 ? rightElbow / rightElbows : Vector3.zero;
                average.leftFootRotation = AverageRotation(leftFootTurn);
                average.rightFootRotation = AverageRotation(rightFootTurn);
                average.leftHandRotation = leftHands > 0 ? AverageRotation(leftHandTurn) : default;
                average.rightHandRotation = rightHands > 0 ? AverageRotation(rightHandTurn) : default;
                return average;
            }
        }

        // Rotations average as summed quaternions on one hemisphere, normalised: plenty for a loop that sways a little.
        static void AddRotation(ref Vector4 sum, Quaternion rotation)
        {
            var value = new Vector4(rotation.x, rotation.y, rotation.z, rotation.w);
            sum += Vector4.Dot(sum, value) < 0f ? -value : value;
        }

        static Quaternion AverageRotation(Vector4 sum) =>
            sum.sqrMagnitude > 1e-8f ? Quaternion.Normalize(new Quaternion(sum.x, sum.y, sum.z, sum.w)) : Quaternion.identity;

        /// <summary>The animation's average spine direction (pelvis to chest), seat-local; up without chest frames.</summary>
        internal Vector3 PoseAnimationSpineDirection
        {
            get
            {
                var sum = Vector3.zero;
                if (poseAnimation != null)
                    foreach (var frame in poseAnimation)
                        if (frame.HasChestHint) sum += frame.SpineDirection;
                return sum.sqrMagnitude > 1e-8f ? sum.normalized : Vector3.up;
            }
        }

        /// <summary>
        /// The pose at <paramref name="time"/> seconds into the looping animation, or <see cref="Pose"/> without one. The
        /// frames move with the seat's current pelvis. Imported clips also apply clip nudges and the seat's chest lean.
        /// </summary>
        public SeatPose SamplePoseAnimation(float time)
        {
            float length = PoseAnimationLength;
            if (!(length > 0f)) return Pose;
            var seated = Pose;
            if (PoseAnimationKeyCount > 0)
            {
                float phase = float.IsFinite(time) ? Mathf.Repeat(time, length) / length : 0f;
                float sample = phase * (poseAnimation.Length - 1);
                int nearest = Mathf.RoundToInt(sample);
                if (Mathf.Abs(sample - nearest) <= .0001f)
                    return SeatPoseKeyBaker.Reanchor(poseAnimation[nearest].Validated(), seated.pelvisPosition);
                int left = Mathf.Clamp(Mathf.FloorToInt(sample), 0, poseAnimation.Length - 2);
                var manual = SeatPoseKeyBaker.Interpolate(poseAnimation[left].Validated(),
                    poseAnimation[left + 1].Validated(), sample - left);
                return SeatPoseKeyBaker.Reanchor(manual, seated.pelvisPosition);
            }

            var frame = Mathf.Repeat(time, length) * poseAnimationFrameRate;
            var index = Mathf.Clamp(Mathf.FloorToInt(frame), 0, poseAnimation.Length - 2);
            var pose = SeatPose.Lerp(poseAnimation[index].Validated(), poseAnimation[index + 1].Validated(), frame - index);
            var shift = seated.pelvisPosition - pose.pelvisPosition;
            pose.pelvisPosition += shift;
            pose.leftFootPosition += shift + poseAnimationOffsets.leftFoot;
            pose.rightFootPosition += shift + poseAnimationOffsets.rightFoot;
            pose.leftKneeHint += shift + poseAnimationOffsets.leftKnee;
            pose.rightKneeHint += shift + poseAnimationOffsets.rightKnee;
            pose = pose.WithUpperBodyMoved(shift);
            pose.leftFootRotation = SeatPoseOffsets.Turn(poseAnimationOffsets.leftFootRotation) * pose.leftFootRotation;
            pose.rightFootRotation = SeatPoseOffsets.Turn(poseAnimationOffsets.rightFootRotation) * pose.rightFootRotation;
            if (pose.HasLeftHand)
            {
                pose.leftHandPosition += poseAnimationOffsets.leftHand;
                pose.leftHandRotation = SeatPoseOffsets.Turn(poseAnimationOffsets.leftHandRotation) * pose.LeftHandRotation;
            }
            if (pose.HasRightHand)
            {
                pose.rightHandPosition += poseAnimationOffsets.rightHand;
                pose.rightHandRotation = SeatPoseOffsets.Turn(poseAnimationOffsets.rightHandRotation) * pose.RightHandRotation;
            }
            if (pose.leftElbowHint != Vector3.zero) pose.leftElbowHint += poseAnimationOffsets.leftElbow;
            if (pose.rightElbowHint != Vector3.zero) pose.rightElbowHint += poseAnimationOffsets.rightElbow;
            if (seated.HasChestHint && pose.HasChestHint)
            {
                var lean = Quaternion.FromToRotation(PoseAnimationSpineDirection, seated.SpineDirection);
                pose.chestHint = pose.pelvisPosition + lean * (pose.chestHint - pose.pelvisPosition);
            }
            return pose;
        }

        internal void SetPoseAnimation(SeatPose[] frames, float frameRate, string source, string clipGuid = "")
        {
            // Another clip starts from its own pose; re-baking the same clip keeps the nudges.
            if ((clipGuid ?? "") != poseAnimationClipGuid || frames == null || PoseAnimationKeyCount > 0)
                poseAnimationOffsets = default;
            poseAnimation = frames ?? new SeatPose[0];
            poseAnimationFrameRate = frameRate > 0f ? frameRate : 15f;
            poseAnimationSource = source ?? "";
            poseAnimationClipGuid = clipGuid ?? "";
            poseAnimationKeys = null;
            poseAnimationKeyDuration = 0f;
        }
    }

    /// <summary>
    /// Nudges on top of a seat animation: seat-metre moves for the feet, knees, hands and elbows, and seat-space turns for
    /// the feet and hands (applied before each frame's own rotation; zero means none).
    /// </summary>
    [System.Serializable]
    public struct SeatPoseOffsets
    {
        public Vector3 leftFoot, rightFoot, leftKnee, rightKnee, leftHand, rightHand, leftElbow, rightElbow;
        public Quaternion leftFootRotation, rightFootRotation, leftHandRotation, rightHandRotation;

        internal static Quaternion Turn(Quaternion value)
        {
            var length = value.x * value.x + value.y * value.y + value.z * value.z + value.w * value.w;
            return length > 1e-8f && !float.IsNaN(length) && !float.IsInfinity(length) ? Quaternion.Normalize(value) : Quaternion.identity;
        }
    }
}
