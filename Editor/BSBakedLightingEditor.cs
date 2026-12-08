using BS.SDKEditor.Objects;
using UnityEditor;
using UnityEngine;

namespace BS.SDKEditor
{
    /// <summary>Shows what a bundle build would capture for this prefab's baked lighting.</summary>
    [CustomEditor(typeof(BSBakedLighting))]
    public class BSBakedLightingEditor : Editor
    {
        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            EditorGUILayout.PropertyField(serializedObject.FindProperty("includeLightmaps"));
            serializedObject.ApplyModifiedProperties();

            var lighting = (BSBakedLighting)target;
            if (!lighting.includeLightmaps) return;
            var prefab = PrefabFor(lighting);
            if (prefab == null)
            {
                EditorGUILayout.HelpBox("Put this on the root of a prefab. Bake the prefab in a scene; a snippet or inventory build then carries its lightmaps.", MessageType.Info);
                return;
            }
            var found = BakedLightingCapture.FindBaked(prefab);
            if (found.Error != null)
                EditorGUILayout.HelpBox(found.Error, MessageType.Warning);
            else
                EditorGUILayout.HelpBox($"Builds with the lighting baked in {found.Instance.scene.name}: {found.Lightmaps} lightmap(s), {EditorUtility.FormatBytes(found.Bytes)} before compression.", MessageType.Info);
            if (OwnLightmap.Has(prefab))
                EditorGUILayout.LabelField("Own lightmap", "Bakes into one lightmap of its own.");
            else if (GUILayout.Button(new GUIContent("Give this prefab its own lightmap",
                         "Its meshes bake into one lightmap that nothing else in the scene shares, so the snippet carries only its own lighting. Bake again afterwards.")))
                OwnLightmap.Give(prefab);
            foreach (var light in prefab.GetComponentsInChildren<Light>(true))
            {
                if (light.lightmapBakeType != LightmapBakeType.Baked) continue;
                EditorGUILayout.HelpBox("Baked lights in this prefab light only its lightmaps once it is in a world: avatars and other objects there get no light from them. Use Mixed or Realtime lights for light that should reach them.", MessageType.None);
                break;
            }
        }

        static GameObject PrefabFor(BSBakedLighting lighting)
        {
            var go = lighting.gameObject;
            if (EditorUtility.IsPersistent(go)) return go.transform.root == go.transform ? go : null;
            if (!PrefabUtility.IsOutermostPrefabInstanceRoot(go)) return null;
            var path = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(go);
            return string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadAssetAtPath<GameObject>(path);
        }
    }
}
