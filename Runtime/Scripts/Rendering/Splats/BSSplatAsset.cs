using System;
using UnityEngine;

namespace BS
{
    /// <summary>
    /// A Gaussian splat file carried inside a bundle: the file's own bytes and its format. The SDK's BSSplat
    /// importer makes one from a .rigs file; <see cref="BSSplat"/> shows it.
    /// <para>
    /// The bytes are a <see cref="TextAsset"/> sub-asset, so they stay in native memory and the app can let them go once
    /// it has written them out. No OnEnable or OnAfterDeserialize on purpose: a ScriptableObject's callbacks run while its
    /// bundle loads, before the bundle check has a say.
    /// </para>
    /// </summary>
    public sealed class BSSplatAsset : ScriptableObject
    {
        /// <summary>The file formats the RIGS Player reads, as lower-case extensions without the dot.</summary>
        internal static readonly string[] Formats = { "rigs" };

        [SerializeField] internal string format = "";
        [SerializeField] internal long sizeBytes;
        [SerializeField] internal TextAsset data;

        /// <summary>The file's format: rigs.</summary>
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
