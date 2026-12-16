using System;
using System.IO;
using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BS.SDKEditor
{
    /// <summary>
    /// Imports a Gaussian splat file as a <see cref="BSSplatAsset"/> that carries the file's bytes, so a bundle holds the
    /// splat itself (Gracia's own importer keeps only its name and size, and Gracia's model only a path).
    /// <para>
    /// An override importer: Gracia's stays the default for these extensions, and a file only uses this one once a BS
    /// Gaussian Splat picks it (<see cref="Adopt"/>) or it is chosen in the file's Importer dropdown. The choice is kept in
    /// the file's .meta.
    /// </para>
    /// </summary>
    [ScriptedImporter(1, new string[0], new[] { "ply", "sog", "mint", "guf" })]
    internal sealed class BSSplatImporter : ScriptedImporter
    {
        public override void OnImportAsset(AssetImportContext ctx)
        {
            string format = Path.GetExtension(ctx.assetPath).TrimStart('.').ToLowerInvariant();
            if (!BSSplatAsset.IsKnownFormat(format))
            {
                ctx.LogImportError($"A Gaussian splat must be a .ply, .sog, .mint or .guf file, not .{format}.");
                return;
            }

            byte[] bytes = File.ReadAllBytes(ctx.assetPath);
            string name = Path.GetFileNameWithoutExtension(ctx.assetPath);
            var data = new TextAsset(new ReadOnlySpan<byte>(bytes)) { name = name + " (bytes)" };
            var asset = ScriptableObject.CreateInstance<BSSplatAsset>();
            asset.name = name;
            asset.format = format;
            asset.sizeBytes = bytes.LongLength;
            asset.data = data;

            ctx.AddObjectToAsset("splat", asset);
            ctx.AddObjectToAsset("bytes", data);
            ctx.SetMainObject(asset);
        }

        /// <summary>True for a path with one of the extensions this importer reads.</summary>
        internal static bool IsSplatPath(string assetPath) =>
            !string.IsNullOrEmpty(assetPath)
            && BSSplatAsset.IsKnownFormat(Path.GetExtension(assetPath).TrimStart('.').ToLowerInvariant());

        /// <summary>
        /// The <see cref="BSSplatAsset"/> for a picked splat file (or the asset itself), switching the file to this importer
        /// first if it uses another. Null, with <paramref name="error"/> set, for anything else.
        /// </summary>
        internal static BSSplatAsset Adopt(Object picked, out string error)
        {
            error = null;
            if (picked is BSSplatAsset ready)
                return ready;
            string path = AssetDatabase.GetAssetPath(picked);
            if (!IsSplatPath(path))
            {
                error = "Pick a Gaussian splat file: a .ply, .sog, .mint or .guf in your project.";
                return null;
            }
            if (AssetDatabase.GetImporterOverride(path) != typeof(BSSplatImporter))
            {
                // Setting the override imports the file with this importer; import again only if that didn't happen, as a
                // second import of a large splat costs seconds.
                AssetDatabase.SetImporterOverride<BSSplatImporter>(path);
                if (AssetDatabase.LoadAssetAtPath<BSSplatAsset>(path) == null)
                    AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            }
            var asset = AssetDatabase.LoadAssetAtPath<BSSplatAsset>(path);
            if (asset == null)
                error = $"Unity couldn't import {path} as a Gaussian splat: see the Console.";
            return asset;
        }
    }
}
