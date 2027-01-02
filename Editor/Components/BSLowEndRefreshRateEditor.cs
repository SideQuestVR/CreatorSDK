using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using BS;

namespace BS.SDKEditor
{
    // editorForChildClasses so the deprecated Banter-prefixed subclasses get this inspector too.
    [CustomEditor(typeof(BSLowEndRefreshRate), true)]
    public class BSLowEndRefreshRateEditor : Editor
    {
        void OnEnable()
        {
            if (target is BSLowEndRefreshRate)
            {
                var script = (BSLowEndRefreshRate)target;
                var path = AssetDatabase.GetAssetPath(script);
            }
        }
        public override bool UseDefaultMargins() => false;
        public override VisualElement CreateInspectorGUI()
        {
            var script = (BSLowEndRefreshRate)target;
            Editor editor = Editor.CreateEditor(script);

            return BSComponentInspector.Build(
                editor,
                new string[] { "refreshRate" },
                new string[] { });
        }
    }
}
