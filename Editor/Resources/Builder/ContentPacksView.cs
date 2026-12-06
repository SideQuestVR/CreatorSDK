using System;
using System.Linq;
using BS.SDKEditor.Objects;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace BS.SDKEditor
{
    /// <summary>
    /// The Builder's Content Packs section: what the scene's packs hold, a button that builds them, a prefab picker that
    /// builds one prefab without a scene, and whether SDK Play mode loads those builds.
    /// </summary>
    internal sealed class ContentPacksView
    {
        readonly Label summary;
        readonly Label list;
        readonly Button build;
        readonly ObjectField prefabField;
        readonly Button buildPrefab;
        readonly Label builtList;
        readonly Button rebuildChanged;
        readonly Func<string> scenePath;
        readonly Action<string> log;

        internal ContentPacksView(VisualElement host, Func<string> scenePath, Action<string> log)
        {
            this.scenePath = scenePath;
            this.log = log;
            var heading = new Label("Content packs");
            heading.AddToClassList("builder__section");
            host.Add(heading);

            summary = new Label();
            summary.AddToClassList("builder__value");
            summary.AddToClassList("alt-muted");
            summary.style.whiteSpace = WhiteSpace.Normal;
            host.Add(summary);

            list = new Label();
            list.AddToClassList("builder__value");
            list.style.whiteSpace = WhiteSpace.Normal;
            host.Add(list);

            var row = new VisualElement();
            row.AddToClassList("builder__button-row");
            build = new Button(Build)
            {
                text = "Build content packs",
                tooltip = "Builds each pack's Source Prefab into one .bee file (Windows and Quest) in the ContentPacks folder " +
                          "beside Assets. Doesn't build or upload the world.",
            };
            row.Add(build);
            row.Add(new Button(() => EditorUtility.RevealInFinder(ContentPackBuilder.Folder + "/"))
            {
                text = "Show folder",
                tooltip = "Opens the ContentPacks folder. Put these files on a web host and paste each address into its pack's Url.",
            });
            host.Add(row);

            prefabField = new ObjectField("Prefab")
            {
                objectType = typeof(GameObject),
                allowSceneObjects = false,
                tooltip = "Build one prefab as a content pack, with or without a scene. Drop a prefab here or on the Builder.",
            };
            prefabField.RegisterValueChangedCallback(e => SetPrefab(e.newValue as GameObject));
            host.Add(prefabField);
            var prefabRow = new VisualElement();
            prefabRow.AddToClassList("builder__button-row");
            buildPrefab = new Button(() => BuildPaths(new[] { AssetDatabase.GetAssetPath(prefabField.value) }))
            {
                text = "Build prefab",
                tooltip = "Builds this prefab into one .bee file (Windows and Quest) in the ContentPacks folder. Put it on a web " +
                          "host and paste its address into a Content Pack's Url in any world.",
            };
            prefabRow.Add(buildPrefab);
            host.Add(prefabRow);

            builtList = new Label();
            builtList.AddToClassList("builder__value");
            builtList.style.whiteSpace = WhiteSpace.Normal;
            host.Add(builtList);
            var rebuildRow = new VisualElement();
            rebuildRow.AddToClassList("builder__button-row");
            rebuildChanged = new Button(() => BuildPaths(ContentPackBuilder.BuiltPrefabs().Where(ContentPackBuilder.NeedsRebuild).ToList()))
            {
                tooltip = "Builds again every prefab in the ContentPacks folder that changed since its build. The file names " +
                          "stay the same: upload the new files over the old ones and the packs' Urls keep working.",
            };
            rebuildRow.Add(rebuildChanged);
            host.Add(rebuildRow);

            var useLocal = new Toggle("Use local builds in Play mode")
            {
                value = ContentPackBuilder.UseLocalBuilds,
                tooltip = "In SDK Play mode, a pack whose prefab is built here loads that build instead of its Url.",
            };
            useLocal.AddToClassList("alt-toggle");
            useLocal.RegisterValueChangedCallback(e => ContentPackBuilder.UseLocalBuilds = e.newValue);
            host.Add(useLocal);
            Refresh();
        }

        /// <summary>Puts a prefab asset in the picker; anything else clears it.</summary>
        internal void SetPrefab(GameObject prefab)
        {
            var asset = prefab != null && EditorUtility.IsPersistent(prefab) ? prefab.transform.root.gameObject : null;
            if (prefab != null && asset == null) log("Pick a prefab from the Project window, not an object in the scene.");
            prefabField.SetValueWithoutNotify(asset);
            Refresh();
        }

        UnityEngine.SceneManagement.Scene Scene() => EditorSceneManager.GetSceneByPath(scenePath() ?? "");

        internal void Refresh()
        {
            var picked = prefabField.value != null;
            var idle = !EditorApplication.isPlaying && !ContentPackBuilder.Building && !ObjectBundleBuilder.Running;
            buildPrefab.SetEnabled(picked && idle);
            buildPrefab.text = picked ? $"Build prefab ({StateOf(AssetDatabase.GetAssetPath(prefabField.value))})" : "Build prefab";
            var builtPrefabs = ContentPackBuilder.BuiltPrefabs();
            var changed = builtPrefabs.Count(ContentPackBuilder.NeedsRebuild);
            builtList.text = builtPrefabs.Count == 0
                ? "No prefab is built yet."
                : "Built prefabs:\n" + string.Join("\n", builtPrefabs.Select(p => $"{System.IO.Path.GetFileNameWithoutExtension(p)}: {StateOf(p)}"));
            rebuildChanged.text = changed == 0 ? "Rebuild changed prefabs" : $"Rebuild changed prefabs ({changed})";
            rebuildChanged.SetEnabled(changed > 0 && idle);
            if (string.IsNullOrEmpty(scenePath()))
            {
                summary.text = "Pick a prefab to build it as a content pack, or drop a scene on the Builder to see its packs.";
                list.text = "";
                build.SetEnabled(false);
                return;
            }
            var scene = Scene();
            if (!scene.IsValid() || !scene.isLoaded)
            {
                summary.text = "Open the scene to see its content packs.";
                list.text = "";
                build.SetEnabled(false);
                return;
            }
            var packs = ContentPackBuilder.PacksIn(scene);
            if (packs.Count == 0)
            {
                summary.text = "Content packs load prefabs after the world has opened, so the world opens faster. " +
                               "Add one with Add Component > BS > Content Pack.";
                list.text = "";
                build.SetEnabled(false);
                return;
            }
            var withPrefab = packs.Where(p => ContentPackBuilder.PrefabPathOf(p) != null).ToList();
            summary.text = $"{packs.Count} pack(s) in this scene, {withPrefab.Count} with a Source Prefab.";
            list.text = string.Join("\n", packs.Select(Line));
            build.SetEnabled(withPrefab.Count > 0 && idle);
        }

        static string Line(BSContentPack pack)
        {
            var path = ContentPackBuilder.PrefabPathOf(pack);
            if (path == null) return $"{pack.name}: no Source Prefab";
            return $"{pack.name}: {System.IO.Path.GetFileNameWithoutExtension(path)}, {StateOf(path)}";
        }

        static string StateOf(string path) =>
            !ContentPackBuilder.IsBuilt(path) ? "not built"
            : ContentPackBuilder.IsOutOfDate(path) ? "built, older than the prefab"
            : "built";

        void Build() =>
            BuildPaths(ContentPackBuilder.PacksIn(Scene()).Select(ContentPackBuilder.PrefabPathOf).Where(p => p != null).Distinct().ToList());

        async void BuildPaths(System.Collections.Generic.IReadOnlyCollection<string> paths)
        {
            if (paths.Count == 0 || paths.Any(string.IsNullOrEmpty))
            {
                Refresh();
                return;
            }
            if (BuilderWindow.SceneBundleBuildInProgress)
            {
                log("Wait for the world build to finish, then build content packs.");
                return;
            }
            if (ContentPackBuilder.Building || ObjectBundleBuilder.Running)
            {
                log("Wait for the object or content pack build to finish.");
                return;
            }
            log($"Building {paths.Count} content pack(s). Each takes a few minutes: Unity switches to Android and back while it builds.");
            try
            {
                var building = ContentPackBuilder.Build(paths, log);
                Refresh();
                await building;
                log("Content packs built in " + ContentPackBuilder.Folder + ". Host each file and paste its address into its pack's Url.");
            }
            catch (Exception e)
            {
                log("FAILED building content packs: " + e.Message);
                Debug.LogException(e);
            }
            Refresh();
        }
    }
}
