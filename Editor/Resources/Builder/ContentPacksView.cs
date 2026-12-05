using System;
using System.Linq;
using BS.SDKEditor.Objects;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UIElements;

namespace BS.SDKEditor
{
    /// <summary>
    /// The Builder's Content Packs section: what the scene's packs hold, a button that builds them, and whether SDK Play
    /// mode loads those builds.
    /// </summary>
    internal sealed class ContentPacksView
    {
        readonly Label summary;
        readonly Label list;
        readonly Button build;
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
                tooltip = "Builds each pack's Source Prefab for Windows and Android into the ContentPacks folder beside Assets. " +
                          "Doesn't build or upload the world.",
            };
            row.Add(build);
            row.Add(new Button(() => EditorUtility.RevealInFinder(ContentPackBuilder.Folder + "/"))
            {
                text = "Show folder",
                tooltip = "Opens the ContentPacks folder. Put these files on a web host and paste their addresses into each pack.",
            });
            host.Add(row);

            var useLocal = new Toggle("Use local builds in Play mode")
            {
                value = ContentPackBuilder.UseLocalBuilds,
                tooltip = "In SDK Play mode, a pack whose prefab is built here loads that build instead of its addresses.",
            };
            useLocal.AddToClassList("alt-toggle");
            useLocal.RegisterValueChangedCallback(e => ContentPackBuilder.UseLocalBuilds = e.newValue);
            host.Add(useLocal);
            Refresh();
        }

        UnityEngine.SceneManagement.Scene Scene() => EditorSceneManager.GetSceneByPath(scenePath() ?? "");

        internal void Refresh()
        {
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
            build.SetEnabled(withPrefab.Count > 0 && !EditorApplication.isPlaying);
        }

        static string Line(BSContentPack pack)
        {
            var path = ContentPackBuilder.PrefabPathOf(pack);
            if (path == null) return $"{pack.name}: no Source Prefab";
            var state = !ContentPackBuilder.IsBuilt(path) ? "not built"
                : ContentPackBuilder.IsOutOfDate(path) ? "built, older than the prefab"
                : "built";
            return $"{pack.name}: {System.IO.Path.GetFileNameWithoutExtension(path)}, {state}";
        }

        void Build()
        {
            var scene = Scene();
            var paths = ContentPackBuilder.PacksIn(scene).Select(ContentPackBuilder.PrefabPathOf).Where(p => p != null).Distinct().ToList();
            if (paths.Count == 0)
            {
                Refresh();
                return;
            }
            if (BuilderWindow.SceneBundleBuildInProgress)
            {
                log("Wait for the world build to finish, then build content packs.");
                return;
            }
            log($"Building {paths.Count} content pack(s) for Windows and Android. The first build for a platform can take a few minutes.");
            try
            {
                var built = ContentPackBuilder.Build(paths);
                foreach (var file in built)
                    log($"Built {System.IO.Path.GetFileName(file.File)} ({ObjectUploadLogic.FormatBytes(file.Bytes)}).");
                log("Content packs built in " + ContentPackBuilder.Folder + ". Host the files and paste their addresses into each pack.");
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
