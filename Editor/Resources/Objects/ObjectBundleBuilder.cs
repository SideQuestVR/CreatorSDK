using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Basis.Scripts.BasisSdk;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BS.SDKEditor.Objects
{
    /// <summary>
    /// Builds one prefab, or the versions of an object or avatar, into one bundle file, for Windows and Quest together. The
    /// creator's prefabs are never touched: a temporary copy is built, and everything the build changes in the project is put
    /// back.
    /// </summary>
    internal static class ObjectBundleBuilder
    {
        /// <summary>A build's file, or why there is none. Dispose deletes the file.</summary>
        internal sealed class Result : IDisposable
        {
            internal string Error;
            internal string Note;
            internal string FilePath;
            internal long Bytes;
            internal string Folder;

            public void Dispose() => DeleteFolder(Folder);
        }

        internal static readonly BuildTarget[] Targets = { BuildTarget.Android, BuildTarget.StandaloneWindows64 };

        // Unity empties this folder when it closes, so nothing is left behind even if it crashes.
        const string OutputRoot = "Temp/BSInventoryObjects";

        /// <summary>What a link tag may be, in plain words.</summary>
        internal static readonly string LinkTagRule = "A link tag is 1 to " + ContentLinks.MaxTagLength + " letters, digits, '_' or '-', with no spaces.";

        /// <summary>Which build support is missing, in plain words; null when none is.</summary>
        internal static string MissingBuildSupport()
        {
            var missing = new List<string>();
            if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Android, BuildTarget.Android)) missing.Add("Android");
            if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Standalone, BuildTarget.StandaloneWindows64)) missing.Add("Windows");
            return missing.Count == 0 ? null : string.Join(" and ", missing) + " Build Support isn't installed. Add it to this Unity version in Unity Hub.";
        }

        /// <summary>A build is running (an inventory object's or a snippet bundle's): nothing else may build with Basis.</summary>
        internal static bool Running { get; private set; }

        /// <summary>One prefab as it is, at the root of the bundle: a snippet bundle's.</summary>
        internal static Task<Result> Build(GameObject prefab, string name) =>
            Build((scene, folderName) => Copy(prefab, scene, folderName, name), content => new[] { (prefab, content.gameObject) });

        /// <summary>
        /// An inventory object's or custom avatar's three versions in one bundle: a root holding one copy of each different
        /// prefab, and a <see cref="BSContentVariants"/> saying which is the Safe, Balanced and Full Trust one (any may be
        /// missing) and the built-in shaders picked for the Safe one's. Meshes and textures the versions share are stored once.
        /// <paramref name="fits"/>: an avatar's alignment with the robot, by prefab, put on that version's copy.
        /// <paramref name="avatar"/>: each version's head is split off for its wearer's first-person view (<see cref="FirstPersonHeadSplit"/>).
        /// <paramref name="linkTag"/>: an object's link tag (<see cref="BSContentVariants.linkTag"/>), never an avatar's.
        /// </summary>
        internal static Task<Result> Build(GameObject safe, GameObject balanced, GameObject fullTrust,
            IReadOnlyList<BSContentVariants.ShaderChoice> safeShaders, string name, IReadOnlyDictionary<GameObject, BSAvatarFit.Bone[]> fits = null,
            bool avatar = false, string linkTag = null)
        {
            if (safe == null && balanced == null && fullTrust == null)
                return Task.FromResult(new Result { Error = "There is no prefab in any of the three slots." });
            if (!avatar && !string.IsNullOrEmpty(linkTag) && !ContentLinks.IsValidTag(linkTag))
                return Task.FromResult(new Result { Error = LinkTagRule });
            var tag = avatar ? "" : linkTag ?? "";
            return Build((scene, folderName) => AddBasis(CopyVersions(safe, balanced, fullTrust, safeShaders, scene, fits, tag), folderName, name), content =>
            {
                var variants = content.GetComponent<BSContentVariants>();
                return new[] { (safe, variants.safe), (balanced, variants.balanced), (fullTrust, variants.fullTrust) }
                    .Where(pair => pair.Item1 != null).Distinct().ToArray();
            }, avatar ? FirstPersonHeadSplit.Run : null);
        }

        /// <summary>
        /// Builds what <paramref name="copy"/> makes in a preview scene. Switches between the two platforms, which schedules a
        /// script reload: the caller holds the reload lock until it is done with the result. <paramref name="copies"/> pairs
        /// each prefab with its copy in the content, for the baked lighting each may carry.
        /// </summary>
        static async Task<Result> Build(Func<Scene, string, BasisProp> copy, Func<BasisProp, (GameObject prefab, GameObject copy)[]> copies,
            BasisAssetBundlePipeline.BeforeBuildGameobjectHandler beforeBuild = null)
        {
            var settings = AssetDatabase.LoadAssetAtPath<BasisAssetBundleObject>(BasisAssetBundleObject.AssetBundleObject);
            if (settings == null) return new Result { Error = "The Basis build settings weren't found. Is the Basis SDK package installed?" };
            // Two builds would each put back the other's settings and platform.
            if (Running) return new Result { Error = "Another inventory object or snippet bundle is building. Wait for it to finish." };
            Running = true;

            // Basis deletes a folder of this name before it builds, so it is never one that could hold anything.
            var folderName = "BSObject" + Guid.NewGuid().ToString("N");
            var projectRoot = Path.GetDirectoryName(Application.dataPath);
            var outputRoot = Path.Combine(projectRoot, OutputRoot);
            var folder = Path.Combine(outputRoot, folderName);
            // Where it lands if Basis reads its settings again during the build and so misses the folder set below.
            var settingsFolder = Path.Combine(projectRoot, settings.AssetBundleDirectory, folderName);
            var staging = Path.Combine(BasisBundleBuild.PathConversion(settings.AssetBundleUnCombined), folderName);

            var result = new Result { Folder = folder };
            var previousDirectory = settings.AssetBundleDirectory;
            var previousOpen = settings.OpenFolderOnDisc;
            var previousFlags = settings.hideFlags;
            var activeTarget = EditorUserBuildSettings.activeBuildTarget;
            var backends = new[] { NamedBuildTarget.Android, NamedBuildTarget.Standalone }
                .Select(target => (target, backend: PlayerSettings.GetScriptingBackend(target))).ToList();
            // Mono can't build ARM64, so Basis' switch to Mono drops it, and putting IL2CPP back doesn't return it.
            var androidArchitectures = PlayerSettings.Android.targetArchitectures;
            var scene = default(Scene);
            try
            {
                // A building player must not unload and reload the settings changed here.
                settings.hideFlags |= HideFlags.DontUnloadUnusedAsset;
                settings.AssetBundleDirectory = outputRoot;
                settings.OpenFolderOnDisc = false;

                scene = EditorSceneManager.NewPreviewScene();
                var content = copy(scene, folderName);
                var captured = new List<BSBakedLighting>();
                var notes = new List<string>();
                foreach (var (source, made) in copies(content))
                {
                    if (!BakedLightingCapture.Wanted(source)) continue;
                    var problem = BakedLightingCapture.Capture(source, made, out var found);
                    if (problem != null)
                    {
                        result.Error = problem;
                        return result;
                    }
                    captured.Add(made.GetComponent<BSBakedLighting>());
                    notes.Add($"Baked lighting from {found.Instance.scene.name}: {found.Lightmaps} lightmap(s).");
                }
                if (notes.Count > 0) result.Note = string.Join(" ", notes);
                BasisAssetBundlePipeline.OnBeforeBuildPrefab += StripBasis;
                if (beforeBuild != null) BasisAssetBundlePipeline.OnBeforeBuildPrefab += beforeBuild;
                bool built;
                string message;
                using (captured.Count > 0 ? new BakedLightingCapture.KeepLightmapVariants(captured) : null)
                {
                    (built, message) = await BasisBundleBuild.GameObjectBundleBuild(
                        Image: "",
                        BasisContentBase: content,
                        Targets: Targets.ToList(),
                        useProvidedPassword: true,
                        OverriddenPassword: GreenfieldBundleCrypto.Password);
                }
                if (!built)
                {
                    result.Error = "The build failed: " + message;
                    return result;
                }

                var from = Directory.Exists(folder) ? folder : settingsFolder;
                var file = Directory.Exists(from) ? Directory.GetFiles(from, "*" + settings.BasisEncryptedExtension).FirstOrDefault() : null;
                if (file == null)
                {
                    result.Error = "The build made no file.";
                    return result;
                }
                Directory.CreateDirectory(folder);
                result.FilePath = Path.Combine(folder, "object.bee");
                File.Move(file, result.FilePath);
                result.Bytes = new FileInfo(result.FilePath).Length;
                return result;
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                result.Error = "The build failed: " + e.Message;
                return result;
            }
            finally
            {
                Running = false;
                BasisAssetBundlePipeline.OnBeforeBuildPrefab -= StripBasis;
                if (beforeBuild != null) BasisAssetBundlePipeline.OnBeforeBuildPrefab -= beforeBuild;
                settings.AssetBundleDirectory = previousDirectory;
                settings.OpenFolderOnDisc = previousOpen;
                settings.hideFlags = previousFlags;
                if (scene.IsValid()) EditorSceneManager.ClosePreviewScene(scene);
                // The password Basis leaves in a text file beside the bundle.
                DeleteTextFiles(folder);
                DeleteFolder(settingsFolder);
                DeleteFolder(staging);
                // Basis puts the target back only after a build that worked, and leaves the backend on Mono.
                if (EditorUserBuildSettings.activeBuildTarget != activeTarget)
                    EditorUserBuildSettings.SwitchActiveBuildTarget(BuildPipeline.GetBuildTargetGroup(activeTarget), activeTarget);
                foreach (var (target, backend) in backends)
                {
                    if (PlayerSettings.GetScriptingBackend(target) != backend) PlayerSettings.SetScriptingBackend(target, backend);
                }
                if (PlayerSettings.Android.targetArchitectures != androidArchitectures) PlayerSettings.Android.targetArchitectures = androidArchitectures;
                EditorUtility.ClearProgressBar();
            }
        }

        /// <summary>An unpacked copy in a scene of its own, with what Basis needs to build it.</summary>
        static BasisProp Copy(GameObject prefab, Scene scene, string folderName, string name)
        {
            // Made under an inactive parent so nothing on it wakes, and straight in the preview scene so no open scene changes.
            var holder = new GameObject("Holder");
            SceneManager.MoveGameObjectToScene(holder, scene);
            holder.SetActive(false);
            var copy = UnityEngine.Object.Instantiate(prefab, holder.transform);
            copy.name = prefab.name;
            copy.transform.SetParent(null, false);
            UnityEngine.Object.DestroyImmediate(holder);
            return AddBasis(copy, folderName, name);
        }

        /// <summary>
        /// The versions' root in <paramref name="scene"/>, named after the first slot's prefab: one unpacked copy of each
        /// different prefab under it, and the <see cref="BSContentVariants"/> that says which is which. A copy whose prefab
        /// has an alignment in <paramref name="fits"/> gets a <see cref="BSAvatarFit"/> holding it, on the copy's root; the
        /// prefab itself never does.
        /// </summary>
        internal static GameObject CopyVersions(GameObject safe, GameObject balanced, GameObject fullTrust,
            IReadOnlyList<BSContentVariants.ShaderChoice> safeShaders, Scene scene, IReadOnlyDictionary<GameObject, BSAvatarFit.Bone[]> fits = null,
            string linkTag = "")
        {
            var first = safe != null ? safe : balanced != null ? balanced : fullTrust;
            // Made under an inactive parent so nothing on them wakes, and straight in the preview scene so no open scene changes.
            var holder = new GameObject("Holder");
            SceneManager.MoveGameObjectToScene(holder, scene);
            holder.SetActive(false);
            var root = new GameObject(first.name);
            root.transform.SetParent(holder.transform, false);
            var copies = new Dictionary<GameObject, GameObject>();

            var variants = root.AddComponent<BSContentVariants>();
            variants.safe = CopyOf(safe);
            variants.balanced = CopyOf(balanced);
            variants.fullTrust = CopyOf(fullTrust);
            variants.safeShaders = safe != null && safeShaders != null ? safeShaders.ToArray() : Array.Empty<BSContentVariants.ShaderChoice>();
            variants.linkTag = ContentLinks.IsValidTag(linkTag) ? linkTag : "";

            root.transform.SetParent(null, false);
            UnityEngine.Object.DestroyImmediate(holder);
            return root;

            // The same prefab in several slots is one child.
            GameObject CopyOf(GameObject prefab)
            {
                if (prefab == null) return null;
                if (copies.TryGetValue(prefab, out var made)) return made;
                made = UnityEngine.Object.Instantiate(prefab, root.transform);
                made.name = prefab.name;
                if (fits != null && fits.TryGetValue(prefab, out var bones) && bones != null && bones.Length > 0)
                {
                    if (!made.TryGetComponent<BSAvatarFit>(out var fit)) fit = made.AddComponent<BSAvatarFit>();
                    fit.bones = (BSAvatarFit.Bone[])bones.Clone();
                }
                copies[prefab] = made;
                return made;
            }
        }

        static BasisProp AddBasis(GameObject copy, string folderName, string name)
        {
            var content = copy.AddComponent<BasisProp>();
            content.BasisBundleDescription = new BasisBundleDescription
            {
                AssetBundleName = folderName,
                AssetBundleDescription = name,
                // Set, so Basis doesn't make one up and mark the scene as changed.
                ContentGroupId = folderName,
            };
            return content;
        }

        /// <summary>
        /// Runs on the copy Basis makes for each platform, just before it is saved and built: an object holds none of Basis'
        /// own scripts.
        /// </summary>
        internal static void StripBasis(GameObject prefab, BasisAssetBundleObject settings)
        {
            foreach (var script in prefab.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (script != null && script.GetType().Name.StartsWith("Basis", StringComparison.Ordinal)) UnityEngine.Object.DestroyImmediate(script);
            }
        }

        static void DeleteTextFiles(string folder)
        {
            if (!Directory.Exists(folder)) return;
            foreach (var file in Directory.GetFiles(folder, "*.txt")) TryDelete(() => File.Delete(file));
        }

        static void DeleteFolder(string folder)
        {
            if (!string.IsNullOrEmpty(folder) && Directory.Exists(folder)) TryDelete(() => Directory.Delete(folder, true));
        }

        static void TryDelete(Action delete)
        {
            try
            {
                delete();
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Debug.LogWarning("[Creator SDK] Couldn't delete a temporary build file: " + e.Message);
            }
        }
    }
}
