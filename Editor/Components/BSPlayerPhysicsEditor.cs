using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using BS;

namespace BS.SDKEditor
{
    // editorForChildClasses so the deprecated Banter-prefixed subclasses get this inspector too.
    [CustomEditor(typeof(BSPlayerPhysics), true)]
    public class BSPlayerPhysicsEditor : Editor
    {
        void OnEnable()
        {
            if (target is BSPlayerPhysics)
            {
                var script = (BSPlayerPhysics)target;
                var path = AssetDatabase.GetAssetPath(script);
            }
        }
        public override bool UseDefaultMargins() => false;
        public override VisualElement CreateInspectorGUI()
        {
            var script = (BSPlayerPhysics)target;
            Editor editor = Editor.CreateEditor(script);

            return BSComponentInspector.Build(
                editor,
                new string[] { "changes" },
                new string[] { });
        }
    }
}
