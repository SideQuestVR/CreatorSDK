using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using BS.SDKEditor.Objects;
using LongBunnyLabs;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BS.SDKEditor
{
    /// <summary>
    /// Builds each content pack's source prefab into one Basis bundle (.bee, Windows and Android in one file), in
    /// ContentPacks/ beside Assets, with the Inventory Builder's build. One prefab per bundle. The creator hosts the file and
    /// puts its address in the pack; until then SDK Play mode can load the local build.
    /// </summary>
    internal static class ContentPackBuilder
    {
        internal const string FolderName = "ContentPacks";
        internal const string UseLocalPref = "BanterBuilder_ContentPacksUseLocal";
        internal const string Extension = ".bee";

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

        /// <summary>A build is running: nothing else may start one.</summary>
        internal static bool Building { get; private set; }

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

        /// <summary>The bundle's file name: the prefab's name and the start of its GUID, lower case.</summary>
        internal static string FileName(string prefabPath)
        {
            var name = Regex.Replace(Path.GetFileNameWithoutExtension(prefabPath).ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-');
            var guid = AssetDatabase.AssetPathToGUID(prefabPath);
            return $"{(name.Length == 0 ? "pack" : name)}-{guid.Substring(0, Math.Min(8, guid.Length))}{Extension}";
        }

        internal static string LocalFile(string prefabPath) => Path.Combine(Folder, FileName(prefabPath));

        internal static bool IsBuilt(string prefabPath) => prefabPath != null && File.Exists(LocalFile(prefabPath));

        /// <summary>Built before the prefab file last changed. Its materials and textures aren't compared.</summary>
        internal static bool IsOutOfDate(string prefabPath) =>
            IsBuilt(prefabPath)
            // The physical path also finds a prefab in a package's cache.
            && File.GetLastWriteTimeUtc(LocalFile(prefabPath)) < File.GetLastWriteTimeUtc(Path.GetFullPath(FileUtil.GetPhysicalPath(prefabPath)));

        /// <summary>Not built, or older than its prefab: needs building again.</summary>
        internal static bool NeedsRebuild(string prefabPath) => prefabPath != null && (!IsBuilt(prefabPath) || IsOutOfDate(prefabPath));

        static string builtKey;
        static List<string> builtPrefabs = new List<string>();

        /// <summary>
        /// Every prefab with a build in ContentPacks, matched by the GUID start in the file name. Its file name stays the same
        /// when it's built again, so its hosted address doesn't change.
        /// </summary>
        internal static List<string> BuiltPrefabs()
        {
            var files = Directory.Exists(Folder) ? Directory.GetFiles(Folder, "*" + Extension) : Array.Empty<string>();
            var key = string.Join("|", files.Select(f => f + File.GetLastWriteTimeUtc(f).Ticks));
            if (key == builtKey) return builtPrefabs;
            var prefixes = new HashSet<string>(files
                .Select(f => Regex.Match(Path.GetFileName(f), @"-([0-9a-f]{1,8})\.bee$"))
                .Where(m => m.Success).Select(m => m.Groups[1].Value));
            builtPrefabs = prefixes.Count == 0
                ? new List<string>()
                : AssetDatabase.FindAssets("t:Prefab")
                    .Where(g => prefixes.Contains(g.Substring(0, Math.Min(8, g.Length))))
                    .Select(AssetDatabase.GUIDToAssetPath)
                    .Where(p => File.Exists(LocalFile(p)))
                    .Distinct().OrderBy(p => p, StringComparer.Ordinal).ToList();
            builtKey = key;
            return builtPrefabs;
        }

        /// <summary>SDK Play mode: the local build's address, while the Builder's setting is on and the file exists.</summary>
        internal static string LocalBuildFor(BSContentPack pack)
        {
            if (!UseLocalBuilds) return null;
            var path = PrefabPathOf(pack);
            if (!IsBuilt(path)) return null;
            if (IsOutOfDate(path))
                Debug.LogWarning($"[ContentPack] '{pack.name}': its local build is older than {Path.GetFileName(path)}. Build content packs again to see the changes.");
            return new Uri(LocalFile(path)).AbsoluteUri;
        }

        /// <summary>
        /// Builds every prefab, one at a time, with the Inventory Builder's Basis build: one .bee each, for Windows and
        /// Android. Basis switches the editor's platform while it builds and puts it back. A prefab's file is replaced only
        /// once its build worked. Returns the files, or throws with what went wrong (the ones built before it are kept).
        /// </summary>
        internal static async Task<List<Built>> Build(IReadOnlyCollection<string> prefabPaths, Action<string> progress)
        {
            var paths = prefabPaths.Where(p => !string.IsNullOrEmpty(p)).Distinct().OrderBy(p => p, StringComparer.Ordinal).ToList();
            if (paths.Count == 0) throw new InvalidOperationException("No content pack has a source prefab.");
            if (Building || ObjectBundleBuilder.Running) throw new InvalidOperationException("Content packs or an object are already building.");
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling)
                throw new InvalidOperationException("Leave Play mode and let scripts finish compiling first.");
            var missing = ObjectBundleBuilder.MissingBuildSupport();
            if (missing != null) throw new InvalidOperationException(missing);

            Building = true;
            // Basis switches platforms, which schedules a script reload; this code has to outlive it.
            EditorApplication.LockReloadAssemblies();
            try
            {
                var built = new List<Built>();
                foreach (var p in paths)
                {
                    var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(p);
                    if (prefab == null) throw new InvalidOperationException(p + " isn't a prefab any more.");
                    // The build reads the prefab from disk.
                    AssetDatabase.SaveAssetIfDirty(prefab);
                    progress?.Invoke($"Building {prefab.name} for Windows and Quest…");
                    using (var result = await ObjectBundleBuilder.Build(prefab, prefab.name))
                    {
                        if (result.Error != null) throw new InvalidOperationException(prefab.name + ": " + result.Error);
                        Directory.CreateDirectory(Folder);
                        var to = LocalFile(p);
                        File.Copy(result.FilePath, to, true);
                        var bytes = new FileInfo(to).Length;
                        built.Add(new Built { PrefabPath = p, File = to, Bytes = bytes });
                        progress?.Invoke($"Built {Path.GetFileName(to)} ({ObjectUploadLogic.FormatBytes(bytes)}).");
                    }
                }
                return built;
            }
            finally
            {
                EditorApplication.UnlockReloadAssemblies();
                Building = false;
            }
        }
    }

    [InitializeOnLoad]
    static class ContentPackLocalBuilds
    {
        static ContentPackLocalBuilds() => BSContentPack.LocalBuildFor = ContentPackBuilder.LocalBuildFor;
    }
}
