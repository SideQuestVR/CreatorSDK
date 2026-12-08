using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BS.SDKEditor.Objects
{
    /// <summary>
    /// Bakes a prefab's meshes into one lightmap of their own, so its bundle carries no lightmap shared with the rest of
    /// the scene. Unity: a Lightmap Parameters asset with the prefab's own tag and at most one lightmap. Bakery (when
    /// installed): a lightmap group on the prefab's root.
    /// </summary>
    internal static class OwnLightmap
    {
        static Type BakeryGroup => FindType("BakeryLightmapGroup");
        static Type BakerySelector => FindType("BakeryLightmapGroupSelector");

        internal static bool Has(GameObject prefab)
        {
            var parameters = AssetDatabase.LoadAssetAtPath<LightmapParameters>(ParametersPath(prefab));
            if (parameters == null || Lightmapped(prefab).Any(r => ParametersOf(r) != parameters)) return false;
            return BakerySelector == null || prefab.GetComponent(BakerySelector) != null;
        }

        internal static void Give(GameObject prefab)
        {
            var path = ParametersPath(prefab);
            var parameters = AssetDatabase.LoadAssetAtPath<LightmapParameters>(path);
            if (parameters == null)
            {
                parameters = new LightmapParameters();
                AssetDatabase.CreateAsset(parameters, path);
            }
            parameters.bakedLightmapTag = Tag(prefab);
            parameters.limitLightmapCount = true;
            parameters.maxLightmapCount = 1;
            EditorUtility.SetDirty(parameters);

            Undo.SetCurrentGroupName("Give " + prefab.name + " its own lightmap");
            foreach (var renderer in Lightmapped(prefab))
            {
                var so = new SerializedObject(renderer);
                so.FindProperty("m_LightmapParameters").objectReferenceValue = parameters;
                so.ApplyModifiedProperties();
            }

            if (BakerySelector != null && prefab.GetComponent(BakerySelector) == null)
            {
                var groupPath = Path.ChangeExtension(path, null) + " Bakery Group.asset";
                var group = AssetDatabase.LoadAssetAtPath(groupPath, BakeryGroup);
                if (group == null)
                {
                    group = ScriptableObject.CreateInstance(BakeryGroup);
                    AssetDatabase.CreateAsset(group, groupPath);
                }
                var selector = Undo.AddComponent(prefab, BakerySelector);
                var so = new SerializedObject(selector);
                so.FindProperty("lmgroupAsset").objectReferenceValue = group;
                so.ApplyModifiedProperties();
            }
            PrefabUtility.SavePrefabAsset(prefab);
            AssetDatabase.SaveAssets();
        }

        static MeshRenderer[] Lightmapped(GameObject prefab) => prefab.GetComponentsInChildren<MeshRenderer>(true)
            .Where(r => GameObjectUtility.GetStaticEditorFlags(r.gameObject).HasFlag(StaticEditorFlags.ContributeGI)).ToArray();

        static LightmapParameters ParametersOf(Renderer renderer) =>
            new SerializedObject(renderer).FindProperty("m_LightmapParameters").objectReferenceValue as LightmapParameters;

        static string ParametersPath(GameObject prefab) => Path.ChangeExtension(AssetDatabase.GetAssetPath(prefab), null) + " Lightmap.giparams";

        // Stable per prefab, and never the default tag.
        static int Tag(GameObject prefab)
        {
            var guid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(prefab));
            var hash = 17;
            foreach (var c in guid) hash = unchecked(hash * 31 + c);
            return 1000 + (hash & 0x3fffffff) % 1000000;
        }

        static Type FindType(string name) =>
            AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType(name)).FirstOrDefault(t => t != null);
    }
}
