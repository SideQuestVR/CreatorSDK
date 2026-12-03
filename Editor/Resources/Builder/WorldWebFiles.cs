using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace BS.SDKEditor
{
    /// <summary>
    /// The files in Assets/WebRoot that are published beside the page: stylesheets, images, sounds, data, and more scripts
    /// and pages. Each is uploaded as a named file (<see cref="UploadAssetType.Extra"/>) and served at the world's address
    /// by that name. index.html, the script and asset.world have slots of their own and aren't in here.
    /// </summary>
    internal sealed class WorldWebFiles
    {
        internal sealed class LeftOut
        {
            internal readonly string Name;
            internal readonly string Why;

            internal LeftOut(string name, string why)
            {
                Name = name;
                Why = why;
            }
        }

        /// <summary>The server's limit on a named file.</summary>
        internal const long MaxBytes = 50L * 1024 * 1024;

        /// <summary>Where the in-app editor keeps a world's saved data. Never uploaded from a project: it would replace it.</summary>
        internal const string SavedDataPrefix = BSScene.PERSIST_FILE_PREFIX;

        /// <summary>The extensions the server accepts for a named file; it refuses every other.</summary>
        static readonly HashSet<string> Served = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".html", ".js", ".css", ".json", ".png", ".jpg", ".jpeg", ".webp", ".ico", ".mp3", ".ogg", ".wav",
        };

        static readonly HashSet<string> Slots = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "index.html", "script.js", "bullshcript.js", "asset.world", "world.asset",
        };

        /// <summary>The files to upload, by name.</summary>
        internal readonly List<string> Names = new List<string>();

        /// <summary>What's in the folder but can't be published, and why.</summary>
        internal readonly List<LeftOut> NotUploaded = new List<LeftOut>();

        internal static WorldWebFiles Find(string webRoot)
        {
            var found = new WorldWebFiles();
            if (!Directory.Exists(webRoot))
                return found;
            foreach (var file in new DirectoryInfo(webRoot).EnumerateFiles().OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase))
            {
                if (IsIgnored(file.Name) || Slots.Contains(file.Name))
                    continue;
                var why = WhyNot(file);
                if (why == null)
                    found.Names.Add(file.Name);
                else
                    found.NotUploaded.Add(new LeftOut(file.Name, why));
            }
            foreach (var name in found.Names.ToList())
            {
                // Two names that differ only in case can sit side by side on some disks, but are one file to the server.
                var other = found.Names.FirstOrDefault(n => Clashes(name, n)
                    || (n != name && string.Equals(n, name, StringComparison.OrdinalIgnoreCase)));
                if (other == null)
                    continue;
                found.Names.Remove(name);
                found.NotUploaded.Add(new LeftOut(name, CantTellFrom + other + "; rename one of them"));
            }
            foreach (var folder in new DirectoryInfo(webRoot).EnumerateDirectories().OrderBy(d => d.Name, StringComparer.OrdinalIgnoreCase))
            {
                if (!IsIgnored(folder.Name) && HoldsFiles(folder))
                    found.NotUploaded.Add(new LeftOut(folder.Name + "/", "files in folders aren't uploaded; move them next to index.html"));
            }
            return found;
        }

        /// <summary>Files that are never part of a world's page, so not worth mentioning.</summary>
        static bool IsIgnored(string name) =>
            name.StartsWith(".", StringComparison.Ordinal)
            || name.EndsWith("~", StringComparison.Ordinal)
            || name.EndsWith(".meta", StringComparison.OrdinalIgnoreCase)
            || name.EndsWith(".d.ts", StringComparison.OrdinalIgnoreCase)
            || name.EndsWith(".banter", StringComparison.OrdinalIgnoreCase);

        static bool HoldsFiles(DirectoryInfo folder)
        {
            try
            {
                return folder.EnumerateFiles("*", SearchOption.AllDirectories).Any(f => !IsIgnored(f.Name));
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                return true;
            }
        }

        static string WhyNot(FileInfo file)
        {
            if (!Served.Contains(file.Extension))
                return "worlds can't serve this kind of file";
            if (file.Name.StartsWith(SavedDataPrefix, StringComparison.OrdinalIgnoreCase))
                return "names starting with " + SavedDataPrefix + " are for data saved in the world";
            // Both mean something else to the server's name matching (see Clashes).
            if (file.Name.IndexOfAny(new[] { '%', '\\' }) >= 0)
                return "its name has a % or a \\; rename it";
            try
            {
                if (file.Length == 0)
                    return "it's empty";
                return file.Length > MaxBytes ? "it's larger than 50 MB" : null;
            }
            catch (IOException)
            {
                // A link to a file that's gone.
                return "it can't be read";
            }
        }

        /// <summary>
        /// Whether the server would take <paramref name="other"/> for <paramref name="name"/>. It finds a file by name with
        /// SQL's ILIKE, in which an underscore stands for any character, so uploading tile_1.png where there is only a
        /// tile-1.png replaces tile-1.png (and deletes its file). Names that differ only in case are the same file.
        /// </summary>
        internal static bool Clashes(string name, string other)
        {
            if (other == null || name.Length != other.Length || string.Equals(name, other, StringComparison.OrdinalIgnoreCase))
                return false;
            for (var i = 0; i < name.Length; i++)
            {
                if (name[i] != '_' && char.ToLowerInvariant(name[i]) != char.ToLowerInvariant(other[i]))
                    return false;
            }
            return true;
        }

        const string CantTellFrom = "the server can't tell its name from ";

        /// <summary>
        /// Uploads one file to the world, unless the world already has exactly it. Sending an unchanged file again isn't
        /// harmless: each upload gets a new CDN address and deletes the old one, and pictures put on objects in the world
        /// are saved by that address.
        /// </summary>
        /// <param name="onDone">True when it was sent, false when the world already had it.</param>
        internal static IEnumerator Upload(SqEditorAppApi api, WorldWebFileRecords records, string worldsId, string worldSlug, string name,
                                           byte[] data, Action<bool> onDone, Action<Exception> onError, Action<float> onProgress = null)
        {
            List<SqEditorWorldAsset> there = null;
            Exception failure = null;
            yield return api.FindWorldAssets(worldsId, name, a => there = a, e => failure = e);
            if (there == null)
            {
                // Without the answer this could replace another file, so nothing is sent.
                onError(failure ?? new SqEditorApiException("The world's files could not be looked up"));
                yield break;
            }

            var clash = there.FirstOrDefault(a => Clashes(name, a.Name));
            if (clash != null)
            {
                onError(new SqEditorApiException(CantTellFrom + clash.Name + ", which is already in the world. Rename this one, or delete " +
                                                 clash.Name + " on altvr.app (Edit world > Assets)"));
                yield break;
            }

            var hash = Hash(data);
            var current = there.FirstOrDefault(a => string.Equals(a.Name, name, StringComparison.OrdinalIgnoreCase));
            if (current != null && records.Matches(worldsId, name, current.FilesId, hash))
            {
                onDone(false);
                yield break;
            }

            SqEditorCreateUpload uploaded = null;
            yield return api.UploadFileToWorld(name, data, worldsId, worldSlug, u => uploaded = u, onError,
                UploadAssetType.Extra, UploadAssetTypePlatform.Any, onProgress);
            if (uploaded == null)
                yield break;
            records.Set(worldsId, name, uploaded.FileId, hash);
            onDone(true);
        }

        static string Hash(byte[] data)
        {
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(data)).Replace("-", "").ToLowerInvariant();
        }

        /// <summary>One line for the confirmation.</summary>
        internal string Summary()
        {
            var text = Names.Count == 0 ? "page and script" : "page, script and " + Names.Count + (Names.Count == 1 ? " other file" : " other files");
            if (NotUploaded.Count > 0)
                text += "; " + NotUploaded.Count + " not uploaded";
            return text;
        }

        /// <summary>Every file, for the confirmation's tooltip; null when there's nothing beyond the page and script.</summary>
        internal string Details()
        {
            var lines = new List<string>();
            if (Names.Count > 0)
                lines.Add("Also uploaded: " + string.Join(", ", Names));
            lines.AddRange(NotUploaded.Select(f => "Not uploaded: " + f.Name + ": " + f.Why));
            return lines.Count == 0 ? null : string.Join("\n", lines);
        }
    }

    /// <summary>
    /// What was last uploaded to each world under each name: the server's file and the content's hash, so an unchanged file
    /// isn't sent again. Kept in the project, like the Inventory Builder's record; a missing or unreadable file only means
    /// everything is sent once more.
    /// </summary>
    internal sealed class WorldWebFileRecords
    {
        internal const string DefaultPath = "ProjectSettings/BSWorldWebFiles.json";

        // World id, then file name, then "<files_id> <sha256>".
        SortedDictionary<string, SortedDictionary<string, string>> _worlds = Empty();
        readonly string _path;

        WorldWebFileRecords(string path)
        {
            _path = path;
        }

        static SortedDictionary<string, SortedDictionary<string, string>> Empty() =>
            new SortedDictionary<string, SortedDictionary<string, string>>(StringComparer.Ordinal);

        internal static WorldWebFileRecords Load(string path = DefaultPath)
        {
            var records = new WorldWebFileRecords(path);
            try
            {
                if (File.Exists(path) && JToken.Parse(File.ReadAllText(path)) is JObject file && file["worlds"] is JObject worlds)
                {
                    foreach (var world in worlds)
                    {
                        if (!(world.Value is JObject files))
                            continue;
                        foreach (var entry in files)
                        {
                            if (entry.Value.Type == JTokenType.String)
                                records.World(world.Key)[entry.Key] = (string)entry.Value;
                        }
                    }
                }
            }
            catch (Exception e) when (e is JsonException || e is IOException || e is UnauthorizedAccessException)
            {
                records._worlds = Empty();
            }
            return records;
        }

        SortedDictionary<string, string> World(string worldsId)
        {
            if (!_worlds.TryGetValue(worldsId, out var files))
                _worlds[worldsId] = files = new SortedDictionary<string, string>(StringComparer.Ordinal);
            return files;
        }

        internal bool Matches(string worldsId, string name, long filesId, string hash) =>
            _worlds.TryGetValue(worldsId, out var files) && files.TryGetValue(name, out var entry) && entry == Entry(filesId, hash);

        internal void Set(string worldsId, string name, long filesId, string hash)
        {
            World(worldsId)[name] = Entry(filesId, hash);
            try
            {
                File.WriteAllText(_path, JsonConvert.SerializeObject(new { worlds = _worlds }, Formatting.Indented) + "\n");
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                // A read-only project: the upload itself worked, and the file is sent again next time.
            }
        }

        static string Entry(long filesId, string hash) => filesId + " " + hash;
    }
}
