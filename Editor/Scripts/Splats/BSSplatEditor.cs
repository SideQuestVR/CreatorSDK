using UnityEditor;
using UnityEngine;

namespace BS.SDKEditor
{
    /// <summary>
    /// The splat field takes the splat file itself (a .rigs dropped from the Project window) and switches it to the
    /// BSSplat importer, so its bytes go into the bundle.
    /// </summary>
    [CustomEditor(typeof(BSSplat))]
    [CanEditMultipleObjects]
    internal class BSSplatEditor : Editor
    {
        static readonly GUIContent SplatLabel = new GUIContent("Splat File",
            "The splat file: a .rigs in your project. Its bytes go into your world's bundle.");

        string _error;
        static bool s_Advanced;

        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            var splat = serializedObject.FindProperty(nameof(BSSplat.splat));

            EditorGUI.showMixedValue = splat.hasMultipleDifferentValues;
            EditorGUI.BeginChangeCheck();
            var picked = EditorGUILayout.ObjectField(SplatLabel, splat.objectReferenceValue, typeof(Object), false);
            EditorGUI.showMixedValue = false;
            if (EditorGUI.EndChangeCheck())
            {
                _error = null;
                if (picked == null)
                {
                    splat.objectReferenceValue = null;
                }
                else
                {
                    var asset = BSSplatImporter.Adopt(picked, out _error);
                    if (asset != null)
                        splat.objectReferenceValue = asset;
                }
            }
            DrawOptions();
            serializedObject.ApplyModifiedProperties();

            if (_error != null)
                EditorGUILayout.HelpBox(_error, MessageType.Error);

            if (!splat.hasMultipleDifferentValues && splat.objectReferenceValue is BSSplatAsset current)
                EditorGUILayout.HelpBox($"{current.Format.ToUpperInvariant()}, {EditorUtility.FormatBytes(current.SizeBytes)}: "
                    + "players download this with your world.", MessageType.None);

            var renderer = BSSplat.Renderer;
            if (renderer == null)
            {
                EditorGUILayout.HelpBox("Gaussian splats need the RIGS Player (com.sidequest.creator-sdk.rigs-player), which comes with "
                    + "the SDK: update the SDK in the Package Manager. Without it the splat still goes into your build.", MessageType.Warning);
            }
            else if (renderer.RenderProblem() is string problem)
            {
                EditorGUILayout.HelpBox(problem, MessageType.Warning);
                if (GUILayout.Button("Add RIGS to the URP renderer"))
                    EditorApplication.ExecuteMenuItem("RIGS/Add to URP renderer");
            }
            else
            {
                if (!serializedObject.FindProperty(nameof(BSSplat.showInSceneView)).boolValue)
                    return;
                EditorGUILayout.HelpBox("The splat shows in the Scene view while you edit, and in Play mode.", MessageType.None);
            }
        }

        void DrawOptions()
        {
            Option(nameof(BSSplat.showInSceneView));

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Movies", EditorStyles.boldLabel);
            Option(nameof(BSSplat.playing));
            Option(nameof(BSSplat.loop));
            Option(nameof(BSSplat.speed));

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Detail", EditorStyles.boldLabel);
            Option(nameof(BSSplat.quality));
            var quality = serializedObject.FindProperty(nameof(BSSplat.quality));
            using (new EditorGUI.DisabledScope(!quality.hasMultipleDifferentValues && quality.enumValueIndex != (int)BSSplatQuality.Fixed))
                Option(nameof(BSSplat.visibleBudget));
            Option(nameof(BSSplat.importance));
            Option(nameof(BSSplat.detailPriority));

            EditorGUILayout.Space();
            Option(nameof(BSSplat.createCollider));
            s_Advanced = EditorGUILayout.Foldout(s_Advanced, "Advanced", true);
            if (s_Advanced)
            {
                using (new EditorGUI.IndentLevelScope())
                {
                    Option(nameof(BSSplat.loadFineDetail));
                    Option(nameof(BSSplat.detailSlots));
                }
            }
        }

        void Option(string field) => EditorGUILayout.PropertyField(serializedObject.FindProperty(field));
    }
}
