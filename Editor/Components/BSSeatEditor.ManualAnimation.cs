using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace BS.SDKEditor
{
    public partial class BSSeatEditor
    {
        const int MinManualKeys = 2, MaxManualKeys = 6;
        const float MinManualDuration = 1f, MaxManualDuration = 12f, DefaultManualDuration = 4f;
        static readonly string[] ManualKeyLabels = { "1", "2", "3", "4", "5", "6" };

        int manualKey;
        bool manualPlaying, manualScrubbing;
        float manualTime;
        double manualPlayStarted;
        string manualAnimationError;

        void DrawSeatAnimation(BSSeat seat)
        {
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Seated Animation", EditorStyles.boldLabel);
            if (seat.PoseAnimationKeyCount > 0)
            {
                DrawManualLoop(seat);
            }
            else if (seat.HasPoseAnimation)
            {
                DrawImportedPoseAnimation(seat);
            }
            else
            {
                EditorGUILayout.LabelField("Create a loop from this pose or load a humanoid clip through Load Preset.",
                    EditorStyles.wordWrappedMiniLabel);
                if (GUILayout.Button("Create Manual Loop")) CreateManualLoop(seat);
            }

            if (!string.IsNullOrEmpty(manualAnimationError)) EditorGUILayout.HelpBox(manualAnimationError, MessageType.Warning);
        }

        void DrawManualLoop(BSSeat seat)
        {
            int count = seat.PoseAnimationKeyCount;
            int key = ManualKeyIndex(seat);
            float duration = seat.PoseAnimationLength;
            bool playing = manualPlaying;
            bool scrubbing = manualScrubbing;
            var labels = new string[count];
            System.Array.Copy(ManualKeyLabels, labels, count);
            EditorGUILayout.LabelField("Keyframes", EditorStyles.boldLabel);
            var selected = GUILayout.Toolbar(key, labels);
            if (selected != key) SelectManualKey(seat, selected);

            using (new EditorGUI.DisabledScope(playing || scrubbing))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    using (new EditorGUI.DisabledScope(count >= MaxManualKeys))
                        if (GUILayout.Button("Duplicate Key")) DuplicateManualKey(seat);
                    using (new EditorGUI.DisabledScope(count <= MinManualKeys))
                        if (GUILayout.Button("Delete Key")) DeleteManualKey(seat);
                }

                EditorGUI.BeginChangeCheck();
                var newDuration = EditorGUILayout.DelayedFloatField(new GUIContent("Loop Duration (s)", "The keys are spaced evenly across the loop."), duration);
                if (EditorGUI.EndChangeCheck()) SetManualDuration(seat, newDuration);
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(playing ? "Pause" : "Play", GUILayout.Width(68))) ToggleManualPlayback(seat);
                EditorGUI.BeginChangeCheck();
                var time = EditorGUILayout.Slider("Preview Time", ManualPreviewTime(seat), 0f, duration);
                if (EditorGUI.EndChangeCheck()) ScrubManualLoop(seat, time);
            }

            if (scrubbing && GUILayout.Button("Edit Selected Key")) SelectManualKey(seat, ManualKeyIndex(seat));
            if (GUILayout.Button("Remove Animation"))
                EditorApplication.delayCall += () =>
                {
                    if (!seat || seat.PoseAnimationKeyCount == 0) return;
                    ClearManualPreview();
                    BSSeatPoseAnimationBaker.Apply(seat, null);
                    Repaint();
                };
        }

        int ManualKeyIndex(BSSeat seat) => Mathf.Clamp(manualKey, 0, Mathf.Max(0, seat.PoseAnimationKeyCount - 1));

        SeatPose EditPose(BSSeat seat) => seat.PoseAnimationKeyCount > 0
            ? seat.GetPoseAnimationKey(ManualKeyIndex(seat)) : seat.Pose;

        float ManualPreviewTime(BSSeat seat)
        {
            if (manualPlaying)
                return Mathf.Repeat(manualTime + (float)(EditorApplication.timeSinceStartup - manualPlayStarted), seat.PoseAnimationLength);
            if (manualScrubbing) return Mathf.Clamp(manualTime, 0f, seat.PoseAnimationLength);
            return seat.PoseAnimationLength * ManualKeyIndex(seat) / seat.PoseAnimationKeyCount;
        }

        void CreateManualLoop(BSSeat seat)
        {
            if (!seat || seat.HasPoseAnimation || seat.PoseAnimationKeyCount > 0) return;
            var pose = seat.Pose;
            if (SaveManualKeys(seat, new[] { pose, pose }, DefaultManualDuration, "Create manual seat loop"))
                SelectManualKey(seat, 0);
        }

        void SelectManualKey(BSSeat seat, int key)
        {
            if (!seat || key < 0 || key >= seat.PoseAnimationKeyCount) return;
            ClearManualPreview();
            manualKey = key;
            showPreview = true;
            BeginEditingPose(seat);
            Repaint();
            SceneView.RepaintAll();
        }

        void ToggleManualPlayback(BSSeat seat)
        {
            if (!seat || seat.PoseAnimationKeyCount <= 0) return;
            var time = ManualPreviewTime(seat);
            if (manualPlaying)
            {
                ScrubManualLoop(seat, time);
                return;
            }

            manualTime = time;
            manualPlayStarted = EditorApplication.timeSinceStartup;
            manualPlaying = true;
            manualScrubbing = false;
            showPreview = true;
            Repaint();
            SceneView.RepaintAll();
        }

        void ScrubManualLoop(BSSeat seat, float time)
        {
            if (!seat || seat.PoseAnimationKeyCount == 0) return;
            manualPlaying = false;
            manualScrubbing = true;
            manualTime = Mathf.Clamp(time, 0f, seat.PoseAnimationLength);
            showPreview = true;
            Repaint();
            SceneView.RepaintAll();
        }

        void ClearManualPreview()
        {
            manualPlaying = false;
            manualScrubbing = false;
            manualTime = 0f;
            manualAnimationError = null;
        }

        void DuplicateManualKey(BSSeat seat)
        {
            if (!seat || manualPlaying || manualScrubbing || seat.PoseAnimationKeyCount < MinManualKeys || seat.PoseAnimationKeyCount >= MaxManualKeys) return;
            var keys = new List<SeatPose>(GetManualKeys(seat));
            int index = ManualKeyIndex(seat);
            keys.Insert(index + 1, keys[index]);
            if (SaveManualKeys(seat, keys.ToArray(), seat.PoseAnimationLength, "Duplicate seat keyframe"))
                SelectManualKey(seat, index + 1);
        }

        void DeleteManualKey(BSSeat seat)
        {
            if (!seat || manualPlaying || manualScrubbing || seat.PoseAnimationKeyCount <= MinManualKeys) return;
            var keys = new List<SeatPose>(GetManualKeys(seat));
            int index = ManualKeyIndex(seat);
            keys.RemoveAt(index);
            if (SaveManualKeys(seat, keys.ToArray(), seat.PoseAnimationLength, "Delete seat keyframe"))
                SelectManualKey(seat, Mathf.Min(index, keys.Count - 1));
        }

        void SetManualDuration(BSSeat seat, float duration)
        {
            if (!seat || seat.PoseAnimationKeyCount < MinManualKeys || manualPlaying || manualScrubbing || float.IsNaN(duration) || float.IsInfinity(duration)) return;
            duration = Mathf.Clamp(duration, MinManualDuration, MaxManualDuration);
            if (!Mathf.Approximately(duration, seat.PoseAnimationLength))
                SaveManualKeys(seat, GetManualKeys(seat), duration, "Change seat loop duration");
        }

        static SeatPose[] GetManualKeys(BSSeat seat)
        {
            var keys = new SeatPose[seat.PoseAnimationKeyCount];
            for (int i = 0; i < keys.Length; i++) keys[i] = seat.GetPoseAnimationKey(i);
            return keys;
        }

        void SaveManualKey(BSSeat seat, int index, SeatPose pose, string undoName)
        {
            if (manualPlaying || manualScrubbing || index < 0 || index >= seat.PoseAnimationKeyCount) return;
            var keys = GetManualKeys(seat);
            if (keys[index].Equals(pose)) return;
            keys[index] = pose;
            SaveManualKeys(seat, keys, seat.PoseAnimationLength, undoName);
        }

        bool SaveManualKeys(BSSeat seat, SeatPose[] keys, float duration, string undoName)
        {
            Undo.RecordObject(seat, undoName);
            bool saved = seat.SetPoseAnimationKeys(keys, duration);
            if (saved)
            {
                PrefabUtility.RecordPrefabInstancePropertyModifications(seat);
                EditorUtility.SetDirty(seat);
            }
            manualAnimationError = saved ? null : "Could not save this seat animation. Check the key poses and duration.";
            Repaint();
            SceneView.RepaintAll();
            return saved;
        }

        void SaveInspectorPose(BSSeat seat, SeatPose pose, string undoName)
        {
            if (seat.PoseAnimationKeyCount == 0)
            {
                WritePose(serializedObject.FindProperty("pose"), pose);
                return;
            }

            serializedObject.ApplyModifiedProperties();
            SaveManualKey(seat, ManualKeyIndex(seat), pose, undoName);
            serializedObject.Update();
        }

        static SeatPose NeutralKeyPose(BSSeat seat)
        {
            var pose = SeatPose.Default;
            var shift = seat.Pose.pelvisPosition - pose.pelvisPosition;
            pose.pelvisPosition += shift;
            pose.leftFootPosition += shift;
            pose.rightFootPosition += shift;
            pose.leftKneeHint += shift;
            pose.rightKneeHint += shift;
            return pose;
        }

        void PlaceManualFeetOnFloor(BSSeat seat, int key)
        {
            if (!seat || target != seat || key >= seat.PoseAnimationKeyCount || manualPlaying || manualScrubbing) return;
            var pose = BSSeatFloorPlacement.Place(seat, seat.GetPoseAnimationKey(key), out var left, out var right);
            floorMessage = BSSeatFloorPlacement.Describe(left, right);
            SaveManualKey(seat, key, pose, "Place seat keyframe feet on floor");
            Repaint();
        }
    }
}
