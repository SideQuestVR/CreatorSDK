using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using Object = UnityEngine.Object;

namespace BS.SDKEditor.BuildChecks
{
    /// <summary>Quest has little memory to spare: big or uncompressed textures slow or break loading.</summary>
    sealed class AndroidTexturesCheck : BuildCheck
    {
        internal const int MaxAndroidSize = 2048;
        // Uncompressed textures below this long edge aren't worth mentioning.
        const int UncompressedMinSize = 1024;

        static readonly HashSet<TextureImporterFormat> UncompressedFormats = new HashSet<TextureImporterFormat>
        {
            TextureImporterFormat.RGBA32, TextureImporterFormat.ARGB32, TextureImporterFormat.RGB24,
            TextureImporterFormat.RGBA16, TextureImporterFormat.RGB16, TextureImporterFormat.RGBAHalf,
            TextureImporterFormat.RGBAFloat,
        };

        public override string Id => "assets.android-textures";
        public override string Title => "Android textures";
        public override string Description => $"The scene's textures are at most {MaxAndroidSize} px on Android, and the large ones are compressed.";
        public override int Order => 210;

        /// <summary>
        /// In a package the creator can't edit (one from the registry, like the Creator SDK itself): its import settings
        /// can't be changed in the project, so a warning about it is one they can do nothing with (FB-1316).
        /// </summary>
        internal static bool IsReadOnlyPackageAsset(string path)
        {
            if (!path.StartsWith("Packages/", StringComparison.Ordinal))
                return false;
            var package = UnityEditor.PackageManager.PackageInfo.FindForAssetPath(path);
            return package != null && package.source != UnityEditor.PackageManager.PackageSource.Embedded
                && package.source != UnityEditor.PackageManager.PackageSource.Local;
        }

        public override void Run(BuildCheckContext context, List<BuildCheckIssue> issues)
        {
            if (!context.Targets.Contains(BuildTarget.Android))
                return;

            var oversized = new List<string>();
            var uncompressed = new List<(Object asset, long bytes)>();
            foreach (var path in context.Dependencies)
            {
                if (!(AssetImporter.GetAtPath(path) is TextureImporter importer) || IsReadOnlyPackageAsset(path))
                    continue;
                importer.GetSourceTextureWidthAndHeight(out var width, out var height);
                var android = importer.GetPlatformTextureSettings("Android");
                var maxSize = android.overridden ? android.maxTextureSize : importer.maxTextureSize;
                var size = Mathf.Min(Mathf.Max(width, height), maxSize);
                if (size > MaxAndroidSize)
                    oversized.Add(path);
                var isUncompressed = android.overridden
                    ? UncompressedFormats.Contains(android.format)
                    : importer.textureCompression == TextureImporterCompression.Uncompressed;
                if (isUncompressed && size >= UncompressedMinSize)
                {
                    var perPixel = android.overridden && android.format == TextureImporterFormat.RGBAFloat ? 16
                        : android.overridden && android.format == TextureImporterFormat.RGBAHalf ? 8
                        : android.overridden && (android.format == TextureImporterFormat.RGBA16 || android.format == TextureImporterFormat.RGB16) ? 2
                        : 4; // RGB24 too: GPUs keep it as RGBA32
                    var scale = Math.Min(1.0, maxSize / (double)Mathf.Max(width, height));
                    var bytes = (long)(width * scale * height * scale * perPixel * (importer.mipmapEnabled ? 4 / 3.0 : 1));
                    uncompressed.Add((AssetDatabase.LoadMainAssetAtPath(path), bytes));
                }
            }
            // Textures saved as assets by a tool or a script have no import settings: they ship exactly as they are.
            foreach (var texture in WorldAssets.Of(context).OfType<Texture>().Where(t => t is Texture2D || t is Cubemap))
            {
                var path = AssetDatabase.GetAssetPath(texture);
                if (string.IsNullOrEmpty(path) || AssetImporter.GetAtPath(path) is TextureImporter || IsReadOnlyPackageAsset(path)
                    || Mathf.Max(texture.width, texture.height) < UncompressedMinSize
                    || GraphicsFormatUtility.IsCompressedFormat(texture.graphicsFormat))
                    continue;
                uncompressed.Add((texture, (long)(texture.width * (long)texture.height * GraphicsFormatUtility.GetBlockSize(texture.graphicsFormat)
                    * (texture is Cubemap ? 6 : 1) * (texture.mipmapCount > 1 ? 4 / 3.0 : 1))));
            }

            if (oversized.Count > 0)
            {
                issues.Add(new BuildCheckIssue(Id, BuildCheckSeverity.Warning,
                        $"{oversized.Count} texture(s) are bigger than {MaxAndroidSize} px on Android",
                        "Large textures make the space slow to load on Quest and can run it out of memory. Set Max Size to " +
                        $"{MaxAndroidSize} or less in the Android tab of each texture's import settings.")
                    .WithTargets(Assets(oversized)));
            }
            if (uncompressed.Count > 0)
            {
                issues.Add(new BuildCheckIssue(Id, BuildCheckSeverity.Warning,
                        $"{uncompressed.Count} large texture(s) are uncompressed on Android: about {WorldAssets.MB(uncompressed.Sum(t => t.bytes))}",
                        "Uncompressed textures take several times the memory of ASTC. Use Compressed (or an ASTC format) in the " +
                        "Android tab of each texture's import settings. One saved as an .asset has none: compress it in the tool or " +
                        "script that makes it, or save it as a PNG or EXR. Leave a texture alone if a script or shader reads exact values from it.")
                    .WithTargets(uncompressed.OrderByDescending(t => t.bytes)
                        .Select(t => BuildCheckTarget.ForAsset(t.asset, WorldAssets.MB(t.bytes)))));
            }
        }

        static IEnumerable<BuildCheckTarget> Assets(IEnumerable<string> paths) =>
            paths.Select(path => BuildCheckTarget.ForAsset(AssetDatabase.LoadMainAssetAtPath(path)));
    }

    /// <summary>What a world ships, and how it is written in a message.</summary>
    static class WorldAssets
    {
        /// <summary>
        /// Every asset the scene's objects reach. Unlike <see cref="BuildCheckContext.Dependencies"/> these are the objects
        /// themselves, so a model file with a hundred meshes counts only for the ones the world uses.
        /// </summary>
        internal static Object[] Of(BuildCheckContext context) =>
            EditorUtility.CollectDependencies(context.Roots.Where(root => !root.CompareTag("EditorOnly")).ToArray<Object>());

        internal static string MB(long bytes) =>
            (bytes / 1048576.0).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " MB";
    }

    /// <summary>
    /// A mesh with Read/Write on is kept twice on a Quest: once for the graphics chip and once for scripts. Most never need
    /// the second copy. What needs it can't always be seen here (a page or a graph can read any mesh while the world runs),
    /// so nothing is changed without the creator's click.
    /// </summary>
    sealed class ReadableMeshesCheck : BuildCheck
    {
        internal const long WorthMentioning = 10L * 1024 * 1024;

        public override string Id => "assets.readable-meshes";
        public override string Title => "Mesh memory";
        public override string Description => "Meshes that no script reads don't have Read/Write on, which keeps a second copy of them in memory.";
        public override int Order => 215;

        public override void Run(BuildCheckContext context, List<BuildCheckIssue> issues)
        {
            if (!context.Targets.Contains(BuildTarget.Android))
                return;
            var readable = WorldAssets.Of(context).OfType<Mesh>().Where(mesh => mesh.isReadable && CanTurnOff(mesh)).ToList();
            if (readable.Sum(Bytes) < WorthMentioning)
                return;
            // By file: Read/Write is a setting of the whole model.
            var needed = new HashSet<string>(MeshesInUse(context).Select(AssetDatabase.GetAssetPath));
            var batched = OnlyBatched(context);
            var idle = readable.Where(mesh => !needed.Contains(AssetDatabase.GetAssetPath(mesh)) && !batched.Contains(mesh)).ToList();
            var total = idle.Sum(Bytes);
            if (total < WorthMentioning)
                return;
            issues.Add(new BuildCheckIssue(Id, BuildCheckSeverity.Warning,
                    $"{idle.Count} mesh(es) keep a second copy in memory: about {WorldAssets.MB(total)}",
                    "They have Read/Write on in their model's import settings, and nothing in the scene is seen to need it. Worlds " +
                    "that use a lot of memory can close the app on Quest. Leave it on for a mesh that a script, a graph or your page " +
                    "reads or changes, or gives a Mesh Collider to, while the world runs. Meshes with a collider or a script on their " +
                    "object, or used by particles, are not listed.")
                .WithTargets(idle.OrderByDescending(Bytes)
                    .Select(mesh => BuildCheckTarget.ForAsset(mesh, $"{mesh.name}, {WorldAssets.MB(Bytes(mesh))}")))
                .WithFix("Turn Off Read/Write...", AskAndTurnOff, needsLoadedScene: false, interactive: true));
        }

        /// <summary>A saved mesh whose setting the creator can change.</summary>
        static bool CanTurnOff(Mesh mesh)
        {
            var path = AssetDatabase.GetAssetPath(mesh);
            if (string.IsNullOrEmpty(path) || AndroidTexturesCheck.IsReadOnlyPackageAsset(path))
                return false;
            return AssetImporter.GetAtPath(path) is ModelImporter || path.EndsWith(".asset", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Bytes of the copy: every vertex stream and the indices.</summary>
        internal static long Bytes(Mesh mesh)
        {
            long bytes = 0;
            for (var stream = 0; stream < mesh.vertexBufferCount; stream++)
                bytes += (long)mesh.GetVertexBufferStride(stream) * mesh.vertexCount;
            for (var i = 0; i < mesh.subMeshCount; i++)
                bytes += mesh.GetIndexCount(i) * (mesh.indexFormat == UnityEngine.Rendering.IndexFormat.UInt16 ? 2 : 4);
            return bytes;
        }

        /// <summary>
        /// Meshes only static objects show: the build ships them inside its combined meshes, which are never readable. Unity
        /// leaves meshes of 64,000 vertices and more out of those.
        /// </summary>
        static HashSet<Mesh> OnlyBatched(BuildCheckContext context)
        {
            var batched = new HashSet<Mesh>();
            var alone = new HashSet<Mesh>();
            foreach (var filter in context.Roots.SelectMany(root => root.GetComponentsInChildren<MeshFilter>(true)))
            {
                var mesh = filter.sharedMesh;
                if (mesh == null) continue;
                var isStatic = (GameObjectUtility.GetStaticEditorFlags(filter.gameObject) & StaticEditorFlags.BatchingStatic) != 0;
                (isStatic && mesh.vertexCount < 64000 ? batched : alone).Add(mesh);
            }
            batched.ExceptWith(alone);
            return batched;
        }

        /// <summary>Meshes something in the scene may read: colliders, particles, and any script that names one or sits beside one.</summary>
        static IEnumerable<Mesh> MeshesInUse(BuildCheckContext context)
        {
            var found = new HashSet<Mesh>();
            foreach (var root in context.Roots)
            {
                foreach (var component in root.GetComponentsInChildren<Component>(true))
                {
                    switch (component)
                    {
                        case null:
                        case MeshRenderer _:
                        case MeshFilter _:
                        case SkinnedMeshRenderer _:
                        case Transform _:
                            continue;
                        case MonoBehaviour _:
                        case Collider _ when component is MeshCollider:
                            found.Add(component.TryGetComponent<MeshFilter>(out var filter) ? filter.sharedMesh : null);
                            found.Add(component.TryGetComponent<SkinnedMeshRenderer>(out var skinned) ? skinned.sharedMesh : null);
                            break;
                    }
                    // Whatever it names itself: a collider's mesh, a particle system's shape, a graph's variable.
                    if (!(component is MonoBehaviour || component is MeshCollider || component is ParticleSystem || component is ParticleSystemRenderer))
                        continue;
                    using (var data = new SerializedObject(component))
                    {
                        var property = data.GetIterator();
                        while (property.Next(property.propertyType != SerializedPropertyType.String))
                        {
                            if (property.propertyType != SerializedPropertyType.ObjectReference) continue;
                            switch (property.objectReferenceValue)
                            {
                                case Mesh mesh: found.Add(mesh); break;
                                case MeshFilter other: found.Add(other.sharedMesh); break;
                                case SkinnedMeshRenderer other: found.Add(other.sharedMesh); break;
                            }
                        }
                    }
                }
            }
            found.RemoveWhere(mesh => mesh == null);
            return found;
        }

        static bool AskAndTurnOff(BuildCheckIssue issue)
        {
            var meshes = issue.Targets.Select(target => target.Asset).OfType<Mesh>().ToList();
            var files = meshes.Select(AssetDatabase.GetAssetPath).Distinct().Count();
            return EditorUtility.DisplayDialog("Turn Off Read/Write",
                    $"This changes {files} file(s) in your project and imports the models again. If something then can't read a mesh or " +
                    "give it a collider while the world runs, turn Read/Write back on for that model.", "Turn Off", "Cancel")
                && TurnOff(meshes);
        }

        internal static bool TurnOff(IEnumerable<Mesh> meshes)
        {
            var changed = false;
            var models = new HashSet<string>();
            foreach (var mesh in meshes.Where(mesh => mesh != null).ToList())
            {
                var path = AssetDatabase.GetAssetPath(mesh);
                if (AssetImporter.GetAtPath(path) is ModelImporter)
                {
                    models.Add(path);
                    continue;
                }
                using (var data = new SerializedObject(mesh))
                {
                    data.FindProperty("m_IsReadable").boolValue = false;
                    changed |= data.ApplyModifiedPropertiesWithoutUndo();
                }
                AssetDatabase.SaveAssetIfDirty(mesh);
            }
            AssetDatabase.StartAssetEditing();
            try
            {
                foreach (var path in models)
                {
                    var importer = (ModelImporter)AssetImporter.GetAtPath(path);
                    if (!importer.isReadable) continue;
                    importer.isReadable = false;
                    importer.SaveAndReimport();
                    changed = true;
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }
            return changed;
        }
    }

    /// <summary>Long clips kept uncompressed in memory.</summary>
    sealed class AudioCheck : BuildCheck
    {
        internal const float LongClipSeconds = 10f;

        public override string Id => "assets.audio";
        public override string Title => "Audio";
        public override string Description => $"Audio clips over {LongClipSeconds:0} seconds aren't kept in memory uncompressed.";
        public override int Order => 220;

        public override void Run(BuildCheckContext context, List<BuildCheckIssue> issues)
        {
            var heavy = new List<AudioClip>();
            foreach (var path in context.Dependencies)
            {
                if (!(AssetImporter.GetAtPath(path) is AudioImporter importer))
                    continue;
                var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
                if (clip == null || clip.length < LongClipSeconds)
                    continue;
                var settings = context.Targets.Contains(BuildTarget.Android) && importer.ContainsSampleSettingsOverride("Android")
                    ? importer.GetOverrideSampleSettings("Android")
                    : importer.defaultSampleSettings;
                if (settings.loadType == AudioClipLoadType.DecompressOnLoad || settings.compressionFormat == AudioCompressionFormat.PCM)
                    heavy.Add(clip);
            }
            if (heavy.Count == 0)
                return;
            issues.Add(new BuildCheckIssue(Id, BuildCheckSeverity.Warning,
                    $"{heavy.Count} long audio clip(s) are held in memory uncompressed",
                    $"Clips over {LongClipSeconds:0} s set to PCM or Decompress On Load are kept uncompressed in memory (three " +
                    "minutes of stereo music is about 30 MB). Use Vorbis with Compressed In Memory, or Streaming for music.")
                .WithTargets(heavy.Select(clip => BuildCheckTarget.ForAsset(clip))));
        }
    }
}
