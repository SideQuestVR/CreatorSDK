using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using BS;

namespace BS.SDKEditor
{
    // editorForChildClasses so the deprecated Banter-prefixed subclasses get this inspector too.
    [CustomEditor(typeof(BSStreamingSplat), true)]
    public class BSStreamingSplatEditor : Editor
    {
        void OnEnable()
        {
            if (target is BSStreamingSplat)
            {
                var script = (BSStreamingSplat)target;
                var path = AssetDatabase.GetAssetPath(script);
            }
        }
        public override bool UseDefaultMargins() => false;
        public override VisualElement CreateInspectorGUI()
        {
            var script = (BSStreamingSplat)target;
            Editor editor = Editor.CreateEditor(script);

            return BSComponentInspector.Build(
                editor,
                new string[] { "url", "key" },
                new string[] { });
        }
    }
}
