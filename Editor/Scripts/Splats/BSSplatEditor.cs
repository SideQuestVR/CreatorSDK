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
                EditorGUILayout.HelpBox("Install the Gracia SDK (ai.gracia.sdk) to see the splat in the Scene view. "
                    + "Without it the splat still goes into your build.", MessageType.Info);
        }
    }
}
