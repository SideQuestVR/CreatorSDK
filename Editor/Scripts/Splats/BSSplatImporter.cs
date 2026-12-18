using System;
using System.IO;
using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BS.SDKEditor
{
    /// <summary>
    /// Imports a .rigs Gaussian splat file as a <see cref="BSSplatAsset"/> that carries the file's bytes, so a bundle
    /// holds the splat itself.
    /// <para>
    /// An override importer, not the default: a .rigs file only uses it once a BSSplat picks it (<see cref="Adopt"/>) or
    /// it is chosen in the file's Importer dropdown, so a large archive kept in a project for streaming isn't copied into
    /// the Library. The choice is kept in the file's .meta.
    /// </para>
    /// </summary>
    [ScriptedImporter(2, new string[0], new[] { "rigs" })]
    internal sealed class BSSplatImporter : ScriptedImporter
    {
        public override void OnImportAsset(AssetImportContext ctx)
        {
            string format = Path.GetExtension(ctx.assetPath).TrimStart('.').ToLowerInvariant();
            if (!BSSplatAsset.IsKnownFormat(format))
            {
                ctx.LogImportError($"A Gaussian splat must be a .rigs file, not .{format}. Convert a .ply, .spz or .sog at https://rigs-convert.bonto.page.");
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
                error = "Pick a Gaussian splat file: a .rigs in your project. Convert a .ply, .spz or .sog at https://rigs-convert.bonto.page.";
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
