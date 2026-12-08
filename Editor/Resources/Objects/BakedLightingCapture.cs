using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace BS.SDKEditor.Objects
{
    /// <summary>
    /// Reads the baked lighting of a prefab's instance in the open scenes and writes it into <see cref="BSBakedLighting"/> on
    /// the build's copy. Renderers and lights are matched by their place in the hierarchy.
    /// </summary>
    internal static class BakedLightingCapture
    {
        internal sealed class Found
        {
            internal GameObject Instance;
            internal string Error;
            internal int Lightmaps;
            internal long Bytes;
            internal List<int> Indices = new List<int>();
        }

        /// <summary>Whether the prefab asks for baked lighting at all.</summary>
        internal static bool Wanted(GameObject prefab)
        {
            var lighting = prefab != null ? prefab.GetComponent<BSBakedLighting>() : null;
            return lighting != null && lighting.includeLightmaps;
        }

        /// <summary>The baked instance of the prefab in the open scenes, and what it would carry.</summary>
        internal static Found FindBaked(GameObject prefab)
        {
            var found = new Found();
            var path = AssetDatabase.GetAssetPath(prefab);
            var instances = new List<GameObject>();
            for (var s = 0; s < SceneManager.sceneCount; s++)
            {
                var scene = SceneManager.GetSceneAt(s);
                if (!scene.isLoaded) continue;
                foreach (var root in scene.GetRootGameObjects())
                {
                    foreach (var lighting in root.GetComponentsInChildren<BSBakedLighting>(true))
                    {
                        var go = lighting.gameObject;
                        if (PrefabUtility.IsOutermostPrefabInstanceRoot(go) && PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(go) == path)
                            instances.Add(go);
                    }
                }
            }
            if (instances.Count == 0)
            {
                found.Error = $"No copy of {prefab.name} is in an open scene. Place it in a scene, bake the lighting and keep that scene open while you build.";
                return found;
            }

            var lightmaps = LightmapSettings.lightmaps;
            foreach (var instance in instances)
            {
                var indices = UsedLightmaps(instance, lightmaps.Length);
                if (indices.Count == 0) continue;
                found.Instance = instance;
                found.Indices = indices;
                found.Lightmaps = indices.Count;
                foreach (var index in indices) found.Bytes += Size(lightmaps[index]);
                return found;
            }
            found.Error = $"{prefab.name} in {instances[0].scene.name} has no baked lightmaps. Mark its meshes Contribute GI, bake the lighting and save the scene.";
            return found;
        }

        /// <summary>Fills the copy's <see cref="BSBakedLighting"/>; returns why it can't, or null.</summary>
        internal static string Capture(GameObject prefab, GameObject copy, out Found found)
        {
            found = FindBaked(prefab);
            if (found.Error != null) return found.Error;
            var lighting = copy.GetComponent<BSBakedLighting>();
            if (lighting == null) return "The build copy lost its Baked Lighting component.";

            var lightmaps = LightmapSettings.lightmaps;
            var local = new Dictionary<int, int>();
            for (var i = 0; i < found.Indices.Count; i++) local[found.Indices[i]] = i;
            foreach (var index in found.Indices)
            {
                var color = lightmaps[index].lightmapColor;
                if (color == null || !AssetDatabase.Contains(color))
                    return "A lightmap of " + prefab.name + " isn't saved as an asset yet. Let the bake finish and save the scene.";
            }
            var bakeryMode = UnsupportedBakeryMode(found.Instance, found.Indices.Select(i => lightmaps[i].lightmapColor).ToList());
            if (bakeryMode != null)
                return $"{prefab.name} is baked with Bakery's {bakeryMode} mode, which snippets can't show. Bake it with Bakery's Dominant Direction or None mode and build again.";

            var renderers = new List<BSBakedLighting.RendererLightmap>();
            foreach (var source in found.Instance.GetComponentsInChildren<Renderer>(true))
            {
                if (!local.TryGetValue(source.lightmapIndex, out var slot)) continue;
                var target = Match(source, found.Instance, copy);
                if (target == null)
                    return $"{prefab.name} in {found.Instance.scene.name} differs from the prefab at '{PathOf(source.transform, found.Instance.transform)}'. Apply or revert its overrides and bake again.";
                renderers.Add(new BSBakedLighting.RendererLightmap { renderer = target, lightmap = slot, scaleOffset = source.lightmapScaleOffset });
            }

            var lights = new List<BSBakedLighting.LightBake>();
            foreach (var source in found.Instance.GetComponentsInChildren<Light>(true))
            {
                var output = source.bakingOutput;
                if (!output.isBaked) continue;
                var target = Match(source, found.Instance, copy);
                if (target == null) continue;
                lights.Add(new BSBakedLighting.LightBake
                {
                    light = target,
                    bakeType = output.lightmapBakeType,
                    mixedMode = output.mixedLightingMode,
                    occlusionMaskChannel = output.occlusionMaskChannel,
                    probeOcclusionLightIndex = output.probeOcclusionLightIndex,
                });
            }

            lighting.lightmapsMode = LightmapSettings.lightmapsMode;
            lighting.lightmapColor = found.Indices.Select(i => lightmaps[i].lightmapColor).ToArray();
            lighting.lightmapDir = found.Indices.Select(i => lightmaps[i].lightmapDir).ToArray();
            lighting.shadowMask = found.Indices.Select(i => lightmaps[i].shadowMask).ToArray();
            lighting.renderers = renderers.ToArray();
            lighting.lights = lights.ToArray();

            // Bakery's scripts only bake; the client doesn't have them, and the captured data replaces them.
            foreach (var script in copy.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (script != null && IsBakery(script.GetType())) UnityEngine.Object.DestroyImmediate(script);
            }
            return null;
        }

        // Bakery's RNM, SH and MonoSH maps need Bakery's runtime script and shaders, which the client doesn't have.
        // Bakery is read by name: it is only in some creators' projects.
        const int BakeryRnm = 3, BakerySh = 4, BakeryMonoSh = 6, BakeryAuto = 1000;

        static string UnsupportedBakeryMode(GameObject instance, List<Texture2D> colors)
        {
            var storage = instance.scene.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<MonoBehaviour>(true))
                .FirstOrDefault(script => script != null && script.GetType().Name == "ftLightmapsStorage");
            if (storage == null) return null;
            var maps = Member(storage, "maps") as IList;
            var rnm = Member(storage, "rnmMaps0") as IList;
            var modes = Member(storage, "mapsMode") as IList;
            if (maps == null) return null;
            var bakery = new HashSet<Texture2D>();
            foreach (var color in colors)
            {
                var i = maps.IndexOf(color);
                if (i < 0) continue;
                bakery.Add(color);
                if ((rnm != null && i < rnm.Count && rnm[i] != null) || (modes != null && i < modes.Count && Convert.ToInt32(modes[i]) is 2 or 3))
                    return "RNM or SH";
            }
            if (bakery.Count == 0) return null;

            var sceneMode = Convert.ToInt32(Member(storage, "renderSettingsRenderDirMode") ?? 0);
            foreach (var renderer in instance.GetComponentsInChildren<Renderer>(true))
            {
                if (renderer.lightmapIndex < 0 || renderer.lightmapIndex >= LightmapSettings.lightmaps.Length) continue;
                if (!bakery.Contains(LightmapSettings.lightmaps[renderer.lightmapIndex].lightmapColor)) continue;
                var mode = sceneMode;
                var selector = renderer.GetComponentsInParent<MonoBehaviour>(true).FirstOrDefault(s => s != null && s.GetType().Name == "BakeryLightmapGroupSelector");
                var group = selector != null ? Member(selector, "lmgroupAsset") : null;
                var groupMode = group != null ? Member(group, "renderDirMode") : null;
                if (groupMode != null && Convert.ToInt32(groupMode) != BakeryAuto) mode = Convert.ToInt32(groupMode);
                if (mode == BakeryRnm) return "RNM";
                if (mode == BakerySh) return "SH";
                if (mode == BakeryMonoSh) return "MonoSH";
            }
            return null;
        }

        static object Member(object target, string name)
        {
            var type = target.GetType();
            var field = type.GetField(name);
            if (field != null) return field.GetValue(target);
            return type.GetProperty(name)?.GetValue(target);
        }

        static bool IsBakery(Type type) =>
            type.Assembly.GetName().Name.StartsWith("Bakery", StringComparison.Ordinal) || type.Name.StartsWith("Bakery", StringComparison.Ordinal);

        static List<int> UsedLightmaps(GameObject instance, int count)
        {
            var indices = new SortedSet<int>();
            foreach (var renderer in instance.GetComponentsInChildren<Renderer>(true))
            {
                if (renderer.lightmapIndex >= 0 && renderer.lightmapIndex < count) indices.Add(renderer.lightmapIndex);
            }
            return indices.ToList();
        }

        static long Size(LightmapData data)
        {
            long bytes = 0;
            foreach (var texture in new Texture[] { data.lightmapColor, data.lightmapDir, data.shadowMask })
            {
                if (texture == null) continue;
                var file = AssetDatabase.GetAssetPath(texture);
                if (!string.IsNullOrEmpty(file) && File.Exists(file)) bytes += new FileInfo(file).Length;
            }
            return bytes;
        }

        /// <summary>
        /// The copy's component made from the same prefab component: found through the instance's prefab source, so overrides
        /// that move siblings can't pair the wrong objects. Null for components the instance added.
        /// </summary>
        static T Match<T>(T source, GameObject sourceRoot, GameObject copyRoot) where T : Component
        {
            var asset = PrefabUtility.GetCorrespondingObjectFromSource(source);
            var assetRoot = PrefabUtility.GetCorrespondingObjectFromSource(sourceRoot);
            if (asset == null || assetRoot == null || asset.transform.root != assetRoot.transform) return null;
            var match = AtSamePlace(asset, assetRoot, copyRoot);
            if (match == null) return null;
            if (source is MeshRenderer)
            {
                var a = source.GetComponent<MeshFilter>();
                var b = match.GetComponent<MeshFilter>();
                if (a == null || b == null || a.sharedMesh != b.sharedMesh) return null;
            }
            else if (source is SkinnedMeshRenderer skinned && skinned.sharedMesh != ((SkinnedMeshRenderer)(Component)match).sharedMesh)
            {
                return null;
            }
            return match;
        }

        /// <summary>The component at the same place under <paramref name="copyRoot"/>, which was instantiated from the asset.</summary>
        static T AtSamePlace<T>(T source, GameObject sourceRoot, GameObject copyRoot) where T : Component
        {
            var path = new List<int>();
            for (var t = source.transform; t != sourceRoot.transform; t = t.parent) path.Add(t.GetSiblingIndex());
            var target = copyRoot.transform;
            for (var i = path.Count - 1; i >= 0; i--)
            {
                if (path[i] >= target.childCount) return null;
                target = target.GetChild(path[i]);
            }
            var sources = source.GetComponents(source.GetType());
            var targets = target.GetComponents(source.GetType());
            var index = Array.IndexOf(sources, source);
            return index < 0 || index >= targets.Length ? null : (T)targets[index];
        }

        static string PathOf(Transform t, Transform root)
        {
            var names = new List<string>();
            for (; t != null && t != root; t = t.parent) names.Insert(0, t.name);
            return names.Count == 0 ? root.name : string.Join("/", names);
        }

        /// <summary>
        /// Keeps the lightmap shader variants the captured prefab uses, and lightmap UVs, in the bundle: "Automatic" lightmap
        /// stripping judges by the scenes being built, and a prefab bundle has none. Every other lightmap mode is stripped:
        /// each one multiplies the Lit shader's variants. Disposing puts the settings back; if the editor dies first, the
        /// next editor start does (the originals wait in EditorPrefs).
        /// </summary>
        internal sealed class KeepLightmapVariants : IDisposable
        {
            static readonly string[] Keep =
            {
                "m_LightmapKeepPlain", "m_LightmapKeepDirCombined", "m_LightmapKeepDynamicPlain", "m_LightmapKeepDynamicDirCombined",
                "m_LightmapKeepShadowMask", "m_LightmapKeepSubtractive",
            };

            static string PendingKey => "BS.BakedLighting.PendingRestore." + Application.dataPath;

            /// <summary>
            /// Plain is always kept: the world decides the directional mode, and a directional variant missing in a
            /// non-directional world would fall back to no lightmap at all.
            /// </summary>
            internal KeepLightmapVariants(IReadOnlyList<BSBakedLighting> captured)
            {
                var directional = captured.Any(c => c.lightmapsMode == LightmapsMode.CombinedDirectional);
                var shadowMask = captured.Any(c => c.shadowMask.Any(texture => texture != null));
                var subtractive = captured.Any(c => c.lights.Any(light => light.bakeType == LightmapBakeType.Mixed && light.mixedMode == MixedLightingMode.Subtractive));
                var wanted = new[] { true, directional, false, false, shadowMask, subtractive };

                var settings = new SerializedObject(GraphicsSettings.GetGraphicsSettings());
                var saved = settings.FindProperty("m_LightmapStripping").intValue + ";" +
                            string.Join(";", Keep.Select(name => settings.FindProperty(name).boolValue ? "1" : "0")) + ";" +
                            (PlayerSettings.stripUnusedMeshComponents ? "1" : "0");
                if (!EditorPrefs.HasKey(PendingKey)) EditorPrefs.SetString(PendingKey, saved);
                settings.FindProperty("m_LightmapStripping").intValue = 1;
                for (var i = 0; i < Keep.Length; i++) settings.FindProperty(Keep[i]).boolValue = wanted[i];
                settings.ApplyModifiedPropertiesWithoutUndo();
                PlayerSettings.stripUnusedMeshComponents = false;
            }

            public void Dispose() => Restore();

            [InitializeOnLoadMethod]
            static void RestoreAfterCrash()
            {
                if (!EditorPrefs.HasKey(PendingKey) || ObjectBundleBuilder.Running) return;
                EditorApplication.delayCall += Restore;
            }

            static void Restore()
            {
                if (!EditorPrefs.HasKey(PendingKey)) return;
                var saved = EditorPrefs.GetString(PendingKey).Split(';');
                EditorPrefs.DeleteKey(PendingKey);
                if (saved.Length != Keep.Length + 2 || !int.TryParse(saved[0], out var stripping)) return;
                var settings = new SerializedObject(GraphicsSettings.GetGraphicsSettings());
                settings.FindProperty("m_LightmapStripping").intValue = stripping;
                for (var i = 0; i < Keep.Length; i++) settings.FindProperty(Keep[i]).boolValue = saved[i + 1] == "1";
                settings.ApplyModifiedPropertiesWithoutUndo();
                PlayerSettings.stripUnusedMeshComponents = saved[Keep.Length + 1] == "1";
            }
        }
    }
}
