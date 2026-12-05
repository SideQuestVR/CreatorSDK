using System;
using System.Linq;
using UnityEditor;
using UnityEngine;
using BS;

namespace BS.SDKEditor
{
    /// <summary>A Settings Zone's change as a list of the settings that can change in play, and a toggle or a number.</summary>
    [CustomPropertyDrawer(typeof(BSSettingsZone.Change))]
    public class BSSettingsZoneChangeDrawer : PropertyDrawer
    {
        static readonly string[] Keys = BSPhysicsSetting.All.Select(s => s.Key).ToArray();
        static readonly GUIContent[] Labels = BSPhysicsSetting.All.Select(s => new GUIContent(s.Label, s.Key)).ToArray();

        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            var key = property.FindPropertyRelative("key");
            var value = property.FindPropertyRelative("value");
            EditorGUI.BeginProperty(position, label, property);
            float half = position.width * 0.6f;
            var keyRect = new Rect(position.x, position.y, half - 4f, EditorGUIUtility.singleLineHeight);
            var valueRect = new Rect(position.x + half, position.y, position.width - half, EditorGUIUtility.singleLineHeight);

            int index = Array.IndexOf(Keys, key.stringValue);
            int chosen = EditorGUI.Popup(keyRect, index, Labels);
            if (chosen != index && chosen >= 0)
            {
                key.stringValue = Keys[chosen];
                value.floatValue = BSPhysicsSetting.All[chosen].Default;
                index = chosen;
            }
            if (index < 0)
            {
                EditorGUI.LabelField(valueRect, string.IsNullOrEmpty(key.stringValue) ? "Choose a setting" : $"\"{key.stringValue}\"?");
            }
            else
            {
                var setting = BSPhysicsSetting.All[index];
                if (setting.IsSwitch)
                {
                    value.floatValue = EditorGUI.ToggleLeft(valueRect, "On", value.floatValue > 0.5f) ? 1f : 0f;
                }
                else
                {
                    float v = EditorGUI.FloatField(valueRect, value.floatValue);
                    value.floatValue = Mathf.Clamp(v, setting.Min, setting.Max);
                }
            }
            EditorGUI.EndProperty();
        }

        public override float GetPropertyHeight(SerializedProperty property, GUIContent label) => EditorGUIUtility.singleLineHeight;
    }
}
