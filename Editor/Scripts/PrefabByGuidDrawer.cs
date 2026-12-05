using UnityEditor;
using UnityEngine;

namespace BS.SDKEditor
{
    /// <summary>Draws a <see cref="PrefabByGuidAttribute"/> string as a prefab picker that stores the prefab's GUID.</summary>
    [CustomPropertyDrawer(typeof(PrefabByGuidAttribute))]
    public class PrefabByGuidDrawer : PropertyDrawer
    {
        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            if (property.propertyType != SerializedPropertyType.String)
            {
                EditorGUI.PropertyField(position, property, label);
                return;
            }
            var path = string.IsNullOrEmpty(property.stringValue) ? null : AssetDatabase.GUIDToAssetPath(property.stringValue);
            var current = string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadAssetAtPath<GameObject>(path);
            EditorGUI.BeginProperty(position, label, property);
            EditorGUI.showMixedValue = property.hasMultipleDifferentValues;
            EditorGUI.BeginChangeCheck();
            var picked = (GameObject)EditorGUI.ObjectField(position, label, current, typeof(GameObject), false);
            if (EditorGUI.EndChangeCheck())
            {
                // Prefab assets only: a scene object has no GUID of its own.
                var guid = picked == null ? "" : AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(picked));
                if (picked != null && (string.IsNullOrEmpty(guid) || !PrefabUtility.IsPartOfPrefabAsset(picked)))
                    Debug.LogWarning("[Content Pack] Pick a prefab from the Project window.");
                else
                    property.stringValue = guid;
            }
            EditorGUI.showMixedValue = false;
            EditorGUI.EndProperty();
        }
    }
}
