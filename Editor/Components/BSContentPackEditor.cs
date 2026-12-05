using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using BS;

namespace BS.SDKEditor
{
    // editorForChildClasses so the deprecated Banter-prefixed subclasses get this inspector too.
    [CustomEditor(typeof(BSContentPack), true)]
    public class BSContentPackEditor : Editor
    {
        void OnEnable()
        {
            if (target is BSContentPack)
            {
                var script = (BSContentPack)target;
                var path = AssetDatabase.GetAssetPath(script);
            }
        }
        public override bool UseDefaultMargins() => false;
        public override VisualElement CreateInspectorGUI()
        {
            var script = (BSContentPack)target;
            Editor editor = Editor.CreateEditor(script);

            return BSComponentInspector.Build(
                editor,
                new string[] { "windowsUrl", "androidUrl", "prefabPath", "loadWhen", "distance", "unloadWhen", "unloadDelay", "state" },
                new string[] { });
        }
    }
}
