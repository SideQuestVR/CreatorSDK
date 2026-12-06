using UnityEditor;
using UnityEngine;

namespace BS.SDKEditor
{
    /// <summary>Draws a <see cref="ShowAsColorAttribute"/> hex string field as a colour picker.</summary>
    [CustomPropertyDrawer(typeof(ShowAsColorAttribute))]
    public class ShowAsColorDrawer : PropertyDrawer
    {
        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            if (property.propertyType != SerializedPropertyType.String)
            {
                EditorGUI.PropertyField(position, property, label, true);
                return;
            }
            EditorGUI.BeginProperty(position, label, property);
            EditorGUI.showMixedValue = property.hasMultipleDifferentValues;
            if (!ColorUtility.TryParseHtmlString(property.stringValue, out var current)) current = Color.black;
            EditorGUI.BeginChangeCheck();
            var chosen = EditorGUI.ColorField(position, label, current, true, true, false);
            if (EditorGUI.EndChangeCheck())
                property.stringValue = "#" + (chosen.a < 1f ? ColorUtility.ToHtmlStringRGBA(chosen) : ColorUtility.ToHtmlStringRGB(chosen));
            EditorGUI.showMixedValue = false;
            EditorGUI.EndProperty();
        }
    }
}
