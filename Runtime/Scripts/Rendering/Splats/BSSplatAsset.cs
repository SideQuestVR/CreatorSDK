using System;
using UnityEngine;

namespace BS
{
    /// <summary>
    /// A Gaussian splat file carried inside a bundle: the file's own bytes and its format. The SDK's BS Gaussian Splat
    /// importer makes one from a .ply, .sog, .mint or .guf file; <see cref="BSSplat"/> shows it.
    /// <para>
    /// The bytes are a <see cref="TextAsset"/> sub-asset, so they stay in native memory and the app can let them go once
    /// it has written them out. No OnEnable or OnAfterDeserialize on purpose: a ScriptableObject's callbacks run while its
    /// bundle loads, before the bundle check has a say.
    /// </para>
    /// </summary>
    public sealed class BSSplatAsset : ScriptableObject
    {
        /// <summary>The file formats Gracia reads, as lower-case extensions without the dot.</summary>
        internal static readonly string[] Formats = { "ply", "sog", "mint", "guf" };

        [SerializeField] internal string format = "";
        [SerializeField] internal long sizeBytes;
        [SerializeField] internal TextAsset data;

        /// <summary>The file's format: ply, sog, mint or guf.</summary>
        public string Format => format;

        /// <summary>The file's size in bytes.</summary>
        public long SizeBytes => sizeBytes;

        /// <summary>
        /// True for exactly one of <see cref="Formats"/>. A format read from a bundle is the creator's text and becomes a
        /// file extension, so nothing else may through (no other case, no dots, no separators).
        /// </summary>
        internal static bool IsKnownFormat(string format) => format != null && Array.IndexOf(Formats, format) >= 0;
    }
}
