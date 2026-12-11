using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BS.Security;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BS.SDKEditor.Objects
{
    /// <summary>
    /// A level's own version of a prefab: a prefab variant beside it, "&lt;name&gt; &lt;Level&gt;.prefab", so the level can
    /// differ (fewer jiggle chains, smaller textures) while the rest follows the original. And making a version fit its
    /// level's data limit by giving it smaller copies of its largest textures.
    /// </summary>
    internal static class LevelVersions
    {
        static string LevelWord(SafetyLevel level) => level == SafetyLevel.FullTrust ? "Full Trust" : level.ToString();

        /// <summary>Where <paramref name="original"/>'s version for <paramref name="level"/> is kept.</summary>
        internal static string PathFor(GameObject original, SafetyLevel level)
        {
            var path = AssetDatabase.GetAssetPath(original);
            return $"{Path.GetDirectoryName(path).Replace('\\', '/')}/{original.name} {LevelWord(level)}.prefab";
        }

        /// <summary>Whether <paramref name="prefab"/> is a level's own version (a variant saved as "&lt;name&gt; &lt;Level&gt;").</summary>
        internal static bool IsVersion(GameObject prefab, SafetyLevel level) =>
            prefab != null && PrefabUtility.IsPartOfVariantPrefab(prefab)
            && Path.GetFileNameWithoutExtension(AssetDatabase.GetAssetPath(prefab)).EndsWith(" " + LevelWord(level));

        /// <summary>
        /// A new version for <paramref name="level"/> made from <paramref name="from"/>: a variant of it, or (when
        /// <paramref name="from"/> is itself a variant of <paramref name="original"/>) a copy with its changes, so both follow
        /// the original. Replaces the level's old version. Null when it couldn't be saved.
        /// </summary>
        internal static GameObject Make(GameObject original, SafetyLevel level, GameObject from)
        {
            if (original == null || from == null) return null;
            var path = PathFor(original, level);
            if (AssetDatabase.LoadMainAssetAtPath(path) != null) AssetDatabase.DeleteAsset(path);
            if (from != original && PrefabUtility.GetCorrespondingObjectFromSource(from) == original)
            {
                if (!AssetDatabase.CopyAsset(AssetDatabase.GetAssetPath(from), path)) return null;
                return AssetDatabase.LoadAssetAtPath<GameObject>(path);
            }
            var scene = EditorSceneManager.NewPreviewScene();
            try
            {
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(from, scene);
                var saved = PrefabUtility.SaveAsPrefabAsset(instance, path, out var ok);
                return ok ? saved : null;
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scene);
            }
        }

        /// <summary>Moves a level's own version, and the texture and material copies only it used, to the trash.</summary>
        internal static void Delete(GameObject version)
        {
            if (version == null) return;
            var path = AssetDatabase.GetAssetPath(version);
            var copies = CopiesFolder(version);
            AssetDatabase.MoveAssetToTrash(path);
            if (AssetDatabase.IsValidFolder(copies)) AssetDatabase.MoveAssetToTrash(copies);
        }

        static string CopiesFolder(GameObject version)
        {
            var path = AssetDatabase.GetAssetPath(version);
            return $"{Path.GetDirectoryName(path).Replace('\\', '/')}/{version.name} Textures";
        }

        /// <summary>The first LOD whose face is the picture instead of its own (reduced) eyes and mouth.</summary>
        const int FacePhotoFrom = 2;

        /// <summary>
        /// Makes <paramref name="version"/> (a level's own copy, never the original) fit <paramref name="level"/>: merges its
        /// materials when over the limit (always for <paramref name="full"/>), and for <paramref name="full"/> its meshes too,
        /// with LODs under the triangle limit; then smaller textures to fit the data limit. Returns what it did, and whether it
        /// still doesn't fit.
        /// </summary>

        internal static (List<string> notes, bool failed) Optimize(GameObject version, PlayerContentKind kind, SafetyLevel level, bool full,
            IReadOnlyList<BSContentVariants.ShaderChoice> picks)
        {
            var limits = ContentSafety.LimitsFor(kind, level);
            var notes = new List<string>();
            var failed = false;
            try
            {
                EditorUtility.DisplayProgressBar("Optimize", "Merging materials", 0.3f);
                if (full || ContentSafety.MeasureOf(version).Materials > limits.Materials)
                    notes.Add(MaterialCombiner.Combine(version, 2048, full, picks, out _));
                if (full)
                {
                    // The face's picture, taken while it still has every detail; the reduced levels show it.
                    EditorUtility.DisplayProgressBar("Optimize", "Taking the face's picture", 0.5f);
                    var face = FacePhoto.Take(version);
                    // The whole avatar's front and back, arms out: the far LODs' colours.
                    var body = BodyPhotos.Take(version);
                    EditorUtility.DisplayProgressBar("Optimize", "Merging meshes", 0.55f);
                    notes.Add(MeshMerger.Merge(version));
                    EditorUtility.DisplayProgressBar("Optimize", "Making LODs", 0.65f);
                    notes.Add(MeshMerger.AddLods(version, limits.Triangles, body: body));
                    if (face != null) notes.Add(FacePhoto.Apply(version, face, FacePhotoFrom));
                    if (body != null) notes.Add(BodyPhotos.Write(version, body));
                }
                EditorUtility.DisplayProgressBar("Optimize", "Shrinking textures", 0.7f);
                var problem = FitData(version, kind, level);
                if (problem != null) { notes.Add(problem); failed = true; }
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                notes.Add("Failed: " + e.Message);
                failed = true;
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
            var have = ContentSafety.MeasureOf(version);
            if (have.Materials > limits.Materials) { notes.Add($"still {have.Materials} of {limits.Materials} materials"); failed = true; }
            if (have.Triangles > limits.Triangles) { notes.Add("triangles: reduce in Blender"); failed = true; }
            notes.Add($"{ContentSafety.Megabytes(have.DataBytes)} MB");
            return (notes, failed);
        }

        /// <summary>Whether <paramref name="version"/> is over <paramref name="level"/>'s data limit for <paramref name="kind"/>.</summary>
        internal static bool OverData(GameObject version, PlayerContentKind kind, SafetyLevel level) =>
            version != null && ContentSafety.MeasureOf(version).DataBytes > ContentSafety.LimitsFor(kind, level).DataBytes;

        /// <summary>
        /// Brings <paramref name="version"/> under <paramref name="level"/>'s data limit: its largest textures get smaller copies
        /// (compressed, then halved, largest first) in "&lt;version&gt; Textures", its materials copies that use them. Its
        /// meshes are left as they are. Null when it fits; else why it couldn't.
        /// </summary>
        internal static string FitData(GameObject version, PlayerContentKind kind, SafetyLevel level)
        {
            var limit = ContentSafety.LimitsFor(kind, level).DataBytes;
            for (var round = 0; round < 4; round++)
            {
                var have = ContentSafety.MeasureOf(version).DataBytes;
                if (have <= limit) return null;
                var textures = TexturesOf(version);
                var textureBytes = textures.Sum(t => BundleObjectRules.LevelBytesOf(t));
                var meshBytes = have - textureBytes;
                if (meshBytes >= limit)
                    return $"Its meshes alone take {ContentSafety.Megabytes(meshBytes)} MB of {ContentSafety.Name(level)}'s {limit / (1024 * 1024)} MB: smaller textures can't make it fit.";
                // Aim a little under, so it still fits after the importer rounds.
                var plan = Plan(textures, have - (long)(limit * 0.95));
                if (plan.Count == 0) return "Its textures are as small as they go.";
                Apply(version, plan);
            }
            return OverData(version, kind, level) ? "It is still over after four tries: lower its textures by hand." : null;
        }

        static List<Texture> TexturesOf(GameObject root)
        {
            var seen = new HashSet<Texture>();
            foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
            foreach (var material in renderer.sharedMaterials)
            {
                if (material == null) continue;
                foreach (var id in material.GetTexturePropertyNameIDs())
                    if (material.GetTexture(id) is Texture texture && texture != null) seen.Add(texture);
            }
            return seen.ToList();
        }

        /// <summary>The new size and compression for each texture to change, so the total drops by at least <paramref name="cut"/> bytes.</summary>
        static Dictionary<Texture, (int size, bool compress)> Plan(List<Texture> textures, long cut)
        {
            var plan = new Dictionary<Texture, (int size, bool compress)>();
            var bytes = textures.ToDictionary(t => t, t => (double)BundleObjectRules.LevelBytesOf(t));
            var state = textures.ToDictionary(t => t, t => (size: Mathf.Max(t.width, t.height), compress: false));
            var saved = 0d;
            // Uncompressed ones first: compressed, they take an eighth.
            foreach (var t in textures)
            {
                if (saved >= cut) break;
                if (UnityEngine.Experimental.Rendering.GraphicsFormatUtility.IsCompressedFormat(t.graphicsFormat) || !(AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(t)) is TextureImporter)) continue;
                var after = bytes[t] / 8d;
                saved += bytes[t] - after;
                bytes[t] = after;
                state[t] = (state[t].size, true);
                plan[t] = state[t];
            }
            // Then the largest halved, again and again, none under 256.
            while (saved < cut)
            {
                var largest = textures.Where(t => state[t].size > 256 && AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(t)) is TextureImporter)
                    .OrderByDescending(t => bytes[t]).FirstOrDefault();
                if (largest == null) break;
                saved += bytes[largest] * 0.75;
                bytes[largest] *= 0.25;
                state[largest] = (state[largest].size / 2, state[largest].compress);
                plan[largest] = state[largest];
            }
            return plan;
        }

        static void Apply(GameObject version, Dictionary<Texture, (int size, bool compress)> plan)
        {
            var folder = CopiesFolder(version);
            if (!AssetDatabase.IsValidFolder(folder))
                AssetDatabase.CreateFolder(Path.GetDirectoryName(folder).Replace('\\', '/'), Path.GetFileName(folder));
            var swaps = new Dictionary<Texture, Texture>();
            foreach (var pair in plan)
            {
                var path = AssetDatabase.GetAssetPath(pair.Key);
                // A copy this version made already is changed in place.
                var copyPath = path.StartsWith(folder + "/") ? path : AssetDatabase.GenerateUniqueAssetPath($"{folder}/{Path.GetFileName(path)}");
                if (copyPath != path && !AssetDatabase.CopyAsset(path, copyPath)) continue;
                var importer = (TextureImporter)AssetImporter.GetAtPath(copyPath);
                importer.maxTextureSize = Mathf.Min(importer.maxTextureSize, pair.Value.size);
                if (pair.Value.compress) importer.textureCompression = TextureImporterCompression.Compressed;
                foreach (var platform in new[] { "Standalone", "Android" })
                {
                    var settings = importer.GetPlatformTextureSettings(platform);
                    if (!settings.overridden) continue;
                    settings.maxTextureSize = Mathf.Min(settings.maxTextureSize, pair.Value.size);
                    if (pair.Value.compress) settings.format = TextureImporterFormat.Automatic;
                    importer.SetPlatformTextureSettings(settings);
                }
                importer.SaveAndReimport();
                swaps[pair.Key] = AssetDatabase.LoadAssetAtPath<Texture>(copyPath);
            }
            SwapTextures(version, swaps, folder);
        }

        /// <summary>
        /// Gives <paramref name="material"/>'s PNG maps copies of the version's own (in its textures folder) before anything is
        /// drawn into them: a map it still shares with the original (or another avatar) is never changed. Whether it swapped any
        /// (the version's renderers then hold a copy of the material).
        /// </summary>
        internal static bool OwnTextures(GameObject version, Material material)
        {
            if (version == null || material == null) return false;
            var folder = CopiesFolder(version);
            var swaps = new Dictionary<Texture, Texture>();
            foreach (var id in material.GetTexturePropertyNameIDs())
            {
                if (!(material.GetTexture(id) is Texture2D map) || swaps.ContainsKey(map)) continue;
                var path = AssetDatabase.GetAssetPath(map);
                if (string.IsNullOrEmpty(path) || !path.EndsWith(".png", StringComparison.OrdinalIgnoreCase) || path.StartsWith(folder + "/")) continue;
                if (!AssetDatabase.IsValidFolder(folder))
                    AssetDatabase.CreateFolder(Path.GetDirectoryName(folder).Replace('\\', '/'), Path.GetFileName(folder));
                var copyPath = AssetDatabase.GenerateUniqueAssetPath($"{folder}/{Path.GetFileName(path)}");
                if (!AssetDatabase.CopyAsset(path, copyPath)) continue;
                swaps[map] = AssetDatabase.LoadAssetAtPath<Texture>(copyPath);
            }
            if (swaps.Count == 0) return false;
            SwapTextures(version, swaps, folder);
            return true;
        }

        /// <summary>The version's materials that use a swapped texture get copies (in <paramref name="folder"/>) that use the smaller one.</summary>
        static void SwapTextures(GameObject version, Dictionary<Texture, Texture> swaps, string folder)
        {
            var path = AssetDatabase.GetAssetPath(version);
            var root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                var copies = new Dictionary<Material, Material>();
                Material CopyOf(Material material)
                {
                    if (material == null) return null;
                    if (copies.TryGetValue(material, out var copy)) return copy;
                    var ids = material.GetTexturePropertyNameIDs();
                    if (!ids.Any(id => material.GetTexture(id) is Texture t && t != null && swaps.ContainsKey(t))) return copies[material] = material;
                    var at = AssetDatabase.GetAssetPath(material);
                    if (at.StartsWith(folder + "/")) copy = material;
                    else
                    {
                        copy = new Material(material) { name = material.name };
                        AssetDatabase.CreateAsset(copy, AssetDatabase.GenerateUniqueAssetPath($"{folder}/{material.name}.mat"));
                    }
                    foreach (var id in ids)
                        if (copy.GetTexture(id) is Texture t && t != null && swaps.TryGetValue(t, out var smaller) && smaller != null) copy.SetTexture(id, smaller);
                    EditorUtility.SetDirty(copy);
                    return copies[material] = copy;
                }
                foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
                {
                    var materials = renderer.sharedMaterials;
                    var changed = materials.Select(CopyOf).ToArray();
                    if (!changed.SequenceEqual(materials)) renderer.sharedMaterials = changed;
                }
                PrefabUtility.SaveAsPrefabAsset(root, path);
                AssetDatabase.SaveAssets();
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }
    }
}
