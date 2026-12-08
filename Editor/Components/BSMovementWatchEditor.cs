using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using BS;

namespace BS.SDKEditor
{
    // editorForChildClasses so the deprecated Banter-prefixed subclasses get this inspector too.
    [CustomEditor(typeof(BSMovementWatch), true)]
    public class BSMovementWatchEditor : Editor
    {
        void OnEnable()
        {
            if (target is BSMovementWatch)
            {
                var script = (BSMovementWatch)target;
                var path = AssetDatabase.GetAssetPath(script);
            }
        }
        public override bool UseDefaultMargins() => false;
        public override VisualElement CreateInspectorGUI()
        {
            var script = (BSMovementWatch)target;
            Editor editor = Editor.CreateEditor(script);

            return BSComponentInspector.Build(
                editor,
                new string[] { "kinds", "margin", "seconds" },
                new string[] { });
        }
    }
}
