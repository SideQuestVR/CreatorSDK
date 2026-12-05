using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using LongBunnyLabs;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BS.SDKEditor
{
    /// <summary>
    /// Builds each content pack's source prefab into one bundle per platform, in ContentPacks/ beside Assets. The creator
    /// hosts the files and puts their addresses in the pack; until then SDK Play mode can load the local build.
    /// </summary>
    internal static class ContentPackBuilder
    {
        internal const string FolderName = "ContentPacks";
        internal const string UseLocalPref = "BanterBuilder_ContentPacksUseLocal";

        internal static readonly (BuildTarget target, string suffix)[] Targets =
        {
            (BuildTarget.StandaloneWindows64, "windows"),
            (BuildTarget.Android, "android"),
        };

        internal sealed class Built
        {
            internal string PrefabPath;
            internal string File;
            internal long Bytes;
        }

        internal static string Folder => Path.Combine(Path.GetDirectoryName(Application.dataPath), FolderName);

        internal static bool UseLocalBuilds
        {
            get => ProjectPrefs.GetBool(UseLocalPref, true);
            set => ProjectPrefs.SetBool(UseLocalPref, value);
        }

        /// <summary>The packs in a loaded scene, inactive ones included.</summary>
        internal static List<BSContentPack> PacksIn(Scene scene) =>
            !scene.IsValid() || !scene.isLoaded
                ? new List<BSContentPack>()
                : scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<BSContentPack>(true)).ToList();

        /// <summary>The pack's source prefab's path, or null when it has none (or the prefab is gone).</summary>
        internal static string PrefabPathOf(BSContentPack pack)
        {
            var guid = pack.SourcePrefabGuid;
            if (string.IsNullOrEmpty(guid)) return null;
            var path = AssetDatabase.GUIDToAssetPath(guid);
            return string.IsNullOrEmpty(path) || AssetDatabase.LoadAssetAtPath<GameObject>(path) == null ? null : path;
        }

        /// <summary>The bundle's file name for one platform: the prefab's name and the start of its GUID, lower case.</summary>
        internal static string FileName(string prefabPath, string suffix)
        {
            var name = Regex.Replace(Path.GetFileNameWithoutExtension(prefabPath).ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-');
            var guid = AssetDatabase.AssetPathToGUID(prefabPath);
            return $"{(name.Length == 0 ? "pack" : name)}-{guid.Substring(0, Math.Min(8, guid.Length))}_{suffix}.banter";
        }

        internal static string LocalFile(string prefabPath, string suffix) => Path.Combine(Folder, FileName(prefabPath, suffix));

        /// <summary>Both platforms' files, when both exist.</summary>
        internal static bool IsBuilt(string prefabPath) =>
            prefabPath != null && Targets.All(t => File.Exists(LocalFile(prefabPath, t.suffix)));

        /// <summary>Built before the prefab file last changed. Its materials and textures aren't compared.</summary>
        internal static bool IsOutOfDate(string prefabPath)
        {
            if (!IsBuilt(prefabPath)) return false;
            // The full path also finds a prefab in a package.
            var changed = File.GetLastWriteTimeUtc(Path.GetFullPath(prefabPath));
            return Targets.Any(t => File.GetLastWriteTimeUtc(LocalFile(prefabPath, t.suffix)) < changed);
        }

        /// <summary>Has a file for one platform but not both, or is older than its prefab: needs building again.</summary>
        internal static bool NeedsRebuild(string prefabPath) =>
            prefabPath != null && (!IsBuilt(prefabPath) || IsOutOfDate(prefabPath));

        static string builtKey;
        static List<string> builtPrefabs = new List<string>();

        /// <summary>
        /// Every prefab with a build in ContentPacks, matched by the GUID start in the file names. Each bundle holds one
        /// prefab, so its file names stay the same when it's built again and its hosted addresses don't change.
        /// </summary>
        internal static List<string> BuiltPrefabs()
        {
            var files = Directory.Exists(Folder) ? Directory.GetFiles(Folder, "*.banter") : Array.Empty<string>();
            var key = string.Join("|", files.Select(f => f + File.GetLastWriteTimeUtc(f).Ticks));
            if (key == builtKey) return builtPrefabs;
            var prefixes = new HashSet<string>(files
                .Select(f => Regex.Match(Path.GetFileName(f), @"-([0-9a-f]{1,8})_[a-z]+\.banter$"))
                .Where(m => m.Success).Select(m => m.Groups[1].Value));
            builtPrefabs = prefixes.Count == 0
                ? new List<string>()
                : AssetDatabase.FindAssets("t:Prefab")
                    .Where(g => prefixes.Contains(g.Substring(0, Math.Min(8, g.Length))))
                    .Select(AssetDatabase.GUIDToAssetPath)
                    .Where(p => Targets.Any(t => File.Exists(LocalFile(p, t.suffix))))
                    .Distinct().OrderBy(p => p, StringComparer.Ordinal).ToList();
            builtKey = key;
            return builtPrefabs;
        }

        static string FileUrl(string path) => new Uri(path).AbsoluteUri;

        /// <summary>SDK Play mode: the local build, while the Builder's setting is on and both files exist.</summary>
        internal static (string windows, string android)? LocalBuildFor(BSContentPack pack)
        {
            if (!UseLocalBuilds) return null;
            var path = PrefabPathOf(pack);
            if (path == null) return null;
            if (!IsBuilt(path))
            {
                if (Targets.Any(t => File.Exists(LocalFile(path, t.suffix))))
                    Debug.LogWarning($"[ContentPack] '{pack.name}': only one platform of its local build is there, so it uses its addresses. Build content packs again.");
                return null;
            }
            if (IsOutOfDate(path))
                Debug.LogWarning($"[ContentPack] '{pack.name}': its local build is older than {Path.GetFileName(path)}. Build content packs again to see the changes.");
            return (FileUrl(LocalFile(path, "windows")), FileUrl(LocalFile(path, "android")));
        }

        /// <summary>
        /// Builds every prefab for both platforms without switching the editor's platform. A platform's first build
        /// compiles its scripts and shaders, which can take minutes. Nothing in ContentPacks changes unless both platforms
        /// built. Returns the files, or throws with what went wrong.
        /// </summary>
        internal static List<Built> Build(IReadOnlyCollection<string> prefabPaths)
        {
            var paths = prefabPaths.Where(p => !string.IsNullOrEmpty(p)).Distinct().OrderBy(p => p, StringComparer.Ordinal).ToList();
            if (paths.Count == 0) throw new InvalidOperationException("No content pack has a source prefab.");
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling)
                throw new InvalidOperationException("Leave Play mode and let scripts finish compiling first.");
            var missing = Targets.Where(t => !BuildPipeline.IsBuildTargetSupported(BuildPipeline.GetBuildTargetGroup(t.target), t.target))
                .Select(t => t.suffix == "android" ? "Android" : "Windows").ToList();
            if (missing.Count > 0)
                throw new InvalidOperationException(string.Join(" and ", missing) + " Build Support isn't installed. Add it to this Unity version in Unity Hub.");

            // The build reads the prefabs from disk.
            foreach (var p in paths) AssetDatabase.SaveAssetIfDirty(AssetDatabase.LoadAssetAtPath<GameObject>(p));
            var staging = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Temp", "BSContentPackBuild");
            try
            {
                if (Directory.Exists(staging)) Directory.Delete(staging, true);
                foreach (var (target, suffix) in Targets)
                    BuildFor(paths, target, Path.Combine(staging, suffix), suffix);

                Directory.CreateDirectory(Folder);
                var built = new List<Built>();
                foreach (var (_, suffix) in Targets)
                {
                    foreach (var p in paths)
                    {
                        var to = LocalFile(p, suffix);
                        File.Copy(Path.Combine(staging, suffix, FileName(p, suffix)), to, true);
                        built.Add(new Built { PrefabPath = p, File = to, Bytes = new FileInfo(to).Length });
                    }
                }
                return built;
            }
            finally
            {
                if (Directory.Exists(staging)) Directory.Delete(staging, true);
            }
        }

        static void BuildFor(List<string> paths, BuildTarget target, string dir, string suffix)
        {
            // One bundle per prefab. Each must hold everything it uses, so a pack loads on its own.
            var manifest = BuildBundles(paths, target, dir, suffix);
            // A prefab that holds another pack's prefab (nested, or a variant of it) would point into that pack's bundle
            // instead: built alone, it gets its own copy.
            foreach (var p in paths.Where(p => manifest.GetAllDependencies(FileName(p, suffix)).Length > 0).ToList())
            {
                var alone = Path.Combine(dir, "alone");
                if (Directory.Exists(alone)) Directory.Delete(alone, true);
                BuildBundles(new List<string> { p }, target, alone, suffix);
                File.Copy(Path.Combine(alone, FileName(p, suffix)), Path.Combine(dir, FileName(p, suffix)), true);
            }
        }

        static AssetBundleManifest BuildBundles(List<string> paths, BuildTarget target, string dir, string suffix)
        {
            Directory.CreateDirectory(dir);
            var builds = paths.Select(p => new AssetBundleBuild { assetBundleName = FileName(p, suffix), assetNames = new[] { p } }).ToArray();
            var manifest = BuildPipeline.BuildAssetBundles(dir, builds,
                BuildAssetBundleOptions.ChunkBasedCompression | BuildAssetBundleOptions.StrictMode, target);
            if (manifest == null) throw new InvalidOperationException($"The {suffix} build failed. The Console says why.");
            return manifest;
        }
    }

    [InitializeOnLoad]
    static class ContentPackLocalBuilds
    {
        static ContentPackLocalBuilds() => BSContentPack.LocalBuildFor = ContentPackBuilder.LocalBuildFor;
    }
}
