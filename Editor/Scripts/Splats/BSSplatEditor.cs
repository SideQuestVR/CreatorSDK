using UnityEditor;
using UnityEngine;

namespace BS.SDKEditor
{
    /// <summary>
    /// Laid out like Unity's Video Player: Source, then the file or the URL. The splat field takes the splat file itself (a
    /// .rigs dropped from the Project window) and switches it to the BSSplat importer, so its bytes go into the bundle.
    /// </summary>
    [CustomEditor(typeof(BSSplat))]
    [CanEditMultipleObjects]
    internal class BSSplatEditor : Editor
    {
        static readonly GUIContent SplatLabel = new GUIContent("Splat File",
            "The splat file: a .rigs in your project. Its bytes go into your world's bundle.");
        static readonly GUIContent UrlLabel = new GUIContent("URL",
            "The .rigs file's https address. A path to a file on this computer works too, but only in the editor.");

        string _error;
        static bool s_Advanced;

        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            var source = serializedObject.FindProperty(nameof(BSSplat.source));
            EditorGUILayout.PropertyField(source);
            if (!source.hasMultipleDifferentValues)
            {
                if (source.enumValueIndex == (int)BSSplatSource.Url)
                    DrawUrl();
                else
                    DrawFile();
            }
            DrawOptions();
            serializedObject.ApplyModifiedProperties();
            DrawRenderer();
        }

        void DrawUrl()
        {
            var url = serializedObject.FindProperty(nameof(BSSplat.url));
            // Delayed: every change opens the address for the Scene view.
            EditorGUILayout.DelayedTextField(url, UrlLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("Browse...", GUILayout.Width(80)))
                {
                    var picked = EditorUtility.OpenFilePanel("Select a splat", Application.dataPath, "rigs");
                    if (!string.IsNullOrEmpty(picked))
                    {
                        url.stringValue = picked;
                        serializedObject.ApplyModifiedProperties();
                    }
                    // The panel ran its own loop, so this layout is over.
                    GUIUtility.ExitGUI();
                }
            }
            if (url.hasMultipleDifferentValues)
                return;
            string address = url.stringValue.Trim();
            if (address.Length == 0)
                EditorGUILayout.HelpBox("Enter the .rigs file's https address.", MessageType.Info);
            else if (BSSplat.AddressProblem(address) is string problem)
                EditorGUILayout.HelpBox(problem + ".", MessageType.Warning);
            else
                EditorGUILayout.HelpBox("Streamed: players download only the parts they need. The server must answer byte-range requests, "
                    + "without compression. Redirects that stay on https are fine.", MessageType.None);
        }

        void DrawFile()
        {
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
            if (_error != null)
                EditorGUILayout.HelpBox(_error, MessageType.Error);

            if (!splat.hasMultipleDifferentValues && splat.objectReferenceValue is BSSplatAsset current)
                EditorGUILayout.HelpBox($"{current.Format.ToUpperInvariant()}, {EditorUtility.FormatBytes(current.SizeBytes)}: "
                    + "players download this with your world.", MessageType.None);
        }

        void DrawRenderer()
        {
            var renderer = BSSplat.Renderer;
            if (renderer == null)
            {
                EditorGUILayout.HelpBox("Gaussian splats need the RIGS Player (com.sidequest.creator-sdk.rigs-player), which comes with "
                    + "the SDK: update the SDK in the Package Manager. Without it the splat still works in the app.", MessageType.Warning);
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
