using UnityEditor;
using UnityEngine;

namespace BS.SDKEditor
{
    /// <summary>
    /// The splat field takes the splat file itself (a .ply dropped from the Project window, whatever imports it) and
    /// switches it to the BS Gaussian Splat importer, so its bytes go into the bundle.
    /// </summary>
    [CustomEditor(typeof(BSSplat))]
    [CanEditMultipleObjects]
    internal class BSSplatEditor : Editor
    {
        static readonly GUIContent SplatLabel = new GUIContent("Splat File",
            "The splat file: a .ply, .sog, .mint or .guf in your project. Its bytes go into your world's bundle.");

        string _error;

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
            serializedObject.ApplyModifiedProperties();

            if (_error != null)
                EditorGUILayout.HelpBox(_error, MessageType.Error);

            if (!splat.hasMultipleDifferentValues && splat.objectReferenceValue is BSSplatAsset current)
                EditorGUILayout.HelpBox($"{current.Format.ToUpperInvariant()}, {EditorUtility.FormatBytes(current.SizeBytes)}: "
                    + "players download this with your world.", MessageType.None);

            if (BSSplat.Renderer == null)
                EditorGUILayout.HelpBox("Install the Gracia SDK (ai.gracia.sdk 0.6.8 or later) to see the splat in the Scene view. "
                    + "Without it the splat still goes into your build.", MessageType.Info);
        }
    }

    /// <summary>
    /// Clicking a splat in the Scene view selects it through Gracia, which picks the model's own object: for a BS
    /// Gaussian Splat that's the hidden preview child. Select the BS Gaussian Splat's object instead.
    /// </summary>
    [InitializeOnLoad]
    internal static class BSSplatSelection
    {
        static GameObject s_Owner;
        static bool s_Queued;

        static BSSplatSelection() => Selection.selectionChanged += SelectOwner;

        static void SelectOwner()
        {
            var picked = Selection.activeGameObject;
            if (picked == null || (picked.hideFlags & HideFlags.HideInHierarchy) == 0)
                return;
            var parent = picked.transform.parent;
            if (parent == null || parent.GetComponent<BSSplat>() == null)
                return;
            // On the next update: a selection set from inside its own change event doesn't stick.
            s_Owner = parent.gameObject;
            if (!s_Queued)
            {
                s_Queued = true;
                EditorApplication.update += ApplyOwner;
            }
        }

        static void ApplyOwner()
        {
            EditorApplication.update -= ApplyOwner;
            s_Queued = false;
            var picked = Selection.activeGameObject;
            if (s_Owner != null && picked != null && picked.transform.parent == s_Owner.transform)
                Selection.activeGameObject = s_Owner;
            s_Owner = null;
        }
    }
}
