using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using BS.Security;
using Unity.Collections;
using UnityEngine;

namespace BS
{
    /// <summary>
    /// Writes a bundle's splat bytes (<see cref="BSSplatAsset"/>) to a file, because the RIGS Player reads splats only
    /// from a file path or an https stream.
    /// <para>
    /// The files live in <c>bs-splats/&lt;process id&gt;</c> under the app's cache: on Android the app's internal cache
    /// (getCacheDir), which adb can't read on a release build, since temporaryCachePath is external storage there;
    /// elsewhere temporaryCachePath. The first use in a session deletes folders that no running process owns.
    /// </para>
    /// <para>
    /// One file per asset, shared by every component that shows it, written a chunk per frame from the asset's native
    /// bytes through one reused 1 MiB buffer. The bundle's copy is unloaded once the file is written. The last release
    /// deletes the file; one that can't be deleted yet (Windows, still open) is tried again at the next acquire or
    /// release, and the next session's sweep takes whatever is left.
    /// </para>
    /// </summary>
    internal static class BSSplatFiles
    {
        const string Tag = "[BSSplat]";
        const string FolderName = "bs-splats";
        internal const int ChunkBytes = 8 << 20;
        const int PieceBytes = 1 << 20;
        const int UnknownOwnerDays = 2;

        /// <summary>One component's hold on an asset's file. <see cref="Path"/> is set once the file is written.</summary>
        internal sealed class Lease
        {
            internal Entry entry;

            /// <summary>True once the file is written, or has failed (then <see cref="Path"/> is null).</summary>
            internal bool IsDone => entry == null || entry.writing.IsCompleted;

            /// <summary>The file's absolute path, or null while it's being written or when it couldn't be.</summary>
            internal string Path => entry != null && entry.writing.Status == TaskStatus.RanToCompletion ? entry.writing.Result : null;
        }

        internal sealed class Entry
        {
            internal BSSplatAsset asset;
            internal int holders;
            internal bool released;
            internal Task<string> writing;
        }

        static readonly List<Entry> s_Entries = new List<Entry>();
        static readonly List<string> s_Undeleted = new List<string>();
        static string s_Folder;
        static byte[] s_Piece;

        /// <summary>The last file number used. A domain reload starts it again, so a name already taken is skipped.</summary>
        internal static int s_NextFile;

        // Editor sessions without a domain reload keep statics between plays.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetSession()
        {
            s_Entries.Clear();
            s_Undeleted.Clear();
            s_Folder = null;
        }

        /// <summary>Holds <paramref name="asset"/>'s file, writing it first if no one holds it yet.</summary>
        internal static Lease Acquire(BSSplatAsset asset)
        {
            RetryDeletes();
            Entry entry = null;
            foreach (var candidate in s_Entries)
            {
                if (ReferenceEquals(candidate.asset, asset))
                {
                    entry = candidate;
                    break;
                }
            }
            if (entry == null)
            {
                entry = new Entry { asset = asset };
                s_Entries.Add(entry);
                entry.writing = Write(entry);
            }
            entry.holders++;
            return new Lease { entry = entry };
        }

        /// <summary>Lets go of a lease; the last one deletes the file (or stops it being written).</summary>
        internal static void Release(Lease lease)
        {
            var entry = lease?.entry;
            if (entry == null)
                return;
            lease.entry = null;
            if (--entry.holders > 0)
                return;
            entry.released = true;
            s_Entries.Remove(entry);
            if (entry.writing.Status == TaskStatus.RanToCompletion && entry.writing.Result != null)
                TryDelete(entry.writing.Result);
            RetryDeletes();
        }

        /// <summary>The file name for a format: <c>&lt;n&gt;.&lt;format&gt;</c>, or null for a format RIGS doesn't read.</summary>
        internal static string FileName(int number, string format)
        {
            if (!BSSplatAsset.IsKnownFormat(format))
                return null;
            return number.ToString(CultureInfo.InvariantCulture) + "." + format;
        }

        static async Task<string> Write(Entry entry)
        {
            // Names from the bundle go into the error overlay: clipped.
            var asset = entry.asset;
            string name = asset != null ? BundleNames.Clean(asset.name, 60) : "(missing)";
            if (asset == null || !BSSplatAsset.IsKnownFormat(asset.format))
            {
                Debug.LogError($"{Tag} '{name}': not a splat format this app reads ({BundleNames.Clean(asset?.format, 12)}; splats are .rigs files now), so it isn't shown.");
                return null;
            }
            var data = asset.data;
            if (data == null)
            {
                Debug.LogError($"{Tag} '{name}': its bytes are missing from the bundle (unloaded with it?), so it isn't shown.");
                return null;
            }

            string path, temp = null;
            try
            {
                string folder = Folder();
                do
                {
                    path = System.IO.Path.Combine(folder, FileName(++s_NextFile, asset.format));
                    temp = path + ".tmp";
                }
                while (File.Exists(path) || File.Exists(temp));

                // FileStream has no span Write here: the base one copies through a pooled array of the span's size,
                // which past 1 MiB is a new array every time. So one reused 1 MiB array, ChunkBytes a frame.
                if (s_Piece == null)
                    s_Piece = new byte[PieceBytes];
                using (var file = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16))
                {
                    for (int offset = 0; ; )
                    {
                        // Fetched again every frame: a view kept across frames would outlive an unloaded bundle.
                        if (entry.released || data == null)
                            break;
                        var bytes = data.GetData<byte>();
                        int end = Math.Min(offset + ChunkBytes, bytes.Length);
                        if (end <= offset)
                            break;
                        for (; offset < end; )
                        {
                            int count = Math.Min(PieceBytes, end - offset);
                            NativeArray<byte>.Copy(bytes, offset, s_Piece, 0, count);
                            file.Write(s_Piece, 0, count);
                            offset += count;
                        }
                        if (offset < bytes.Length)
                            await Task.Yield();
                    }
                }
                if (entry.released || data == null)
                {
                    TryDelete(temp);
                    return null;
                }
                File.Move(temp, path);
            }
            catch (Exception e)
            {
                Debug.LogError($"{Tag} '{name}': couldn't write its file ({e.GetType().Name}: {e.Message}), so it isn't shown.");
                if (temp != null)
                    TryDelete(temp);
                return null;
            }

            // The file has the bytes now; the bundle's copy would only sit in memory. Unity loads it again from the
            // bundle if this asset is ever written again.
            if (IsPersistent(data))
                Resources.UnloadAsset(data);
            return path;
        }

        static bool IsPersistent(TextAsset data)
        {
#if UNITY_EDITOR
            return UnityEditor.EditorUtility.IsPersistent(data);
#else
            return true;
#endif
        }

        /// <summary>
        /// This process's folder, made on first use in a session. That first use also sweeps the folders of processes
        /// that no longer run, and empties this one of files from before (an earlier Play in this editor, or a crashed
        /// app whose process id this one got).
        /// </summary>
        static string Folder()
        {
            if (s_Folder != null && Directory.Exists(s_Folder))
                return s_Folder;
            string root = System.IO.Path.Combine(CacheRoot(), FolderName);
            int self = CurrentProcessId();
            Sweep(root, self);
            string folder = System.IO.Path.Combine(root, self.ToString(CultureInfo.InvariantCulture));
            if (s_Folder == null && Directory.Exists(folder))
            {
                foreach (var leftover in Directory.GetFiles(folder))
                    TryDelete(leftover);
            }
            s_Folder = folder;
            Directory.CreateDirectory(s_Folder);
            return s_Folder;
        }

        static string CacheRoot()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var dir = activity.Call<AndroidJavaObject>("getCacheDir"))
                {
                    string internalCache = dir.Call<string>("getAbsolutePath");
                    if (!string.IsNullOrEmpty(internalCache))
                        return internalCache;
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"{Tag} no internal cache folder ({e.Message}); using {Application.temporaryCachePath}");
            }
#endif
            return Application.temporaryCachePath;
        }

        static int CurrentProcessId()
        {
            try
            {
                return System.Diagnostics.Process.GetCurrentProcess().Id;
            }
            catch (Exception)
            {
                return 0;
            }
        }

        /// <summary>Deletes the folders of processes that no longer run (and their splat files).</summary>
        static void Sweep(string root, int self)
        {
            if (!Directory.Exists(root))
                return;
            foreach (var folder in Directory.GetDirectories(root))
            {
                if (!int.TryParse(System.IO.Path.GetFileName(folder), NumberStyles.None, CultureInfo.InvariantCulture, out int owner)
                    || owner == self)
                    continue;
                bool? running = IsRunning(owner);
                // Can't tell (no process API here): an old folder is taken as stale.
                if (running == true || (running == null && Directory.GetLastWriteTimeUtc(folder) > DateTime.UtcNow.AddDays(-UnknownOwnerDays)))
                    continue;
                try
                {
                    Directory.Delete(folder, true);
                }
                catch (Exception)
                {
                    // Still open somewhere: the next session tries again.
                }
            }
        }

        /// <summary>Whether a process runs; null when this platform can't tell.</summary>
        static bool? IsRunning(int processId)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            // One app process: another folder is an earlier run's.
            return false;
#else
            try
            {
                using (System.Diagnostics.Process.GetProcessById(processId))
                    return true;
            }
            catch (ArgumentException)
            {
                return false;
            }
            catch (Exception)
            {
                return null;
            }
#endif
        }

        static void TryDelete(string path)
        {
            try
            {
                if (File.Exists(path))
                    File.Delete(path);
            }
            catch (Exception)
            {
                // Still open (Windows): tried again shortly and at the next acquire or release; the next session's sweep is
                // the last resort.
                if (!s_Undeleted.Contains(path))
                    s_Undeleted.Add(path);
                RetrySoon();
            }
        }

        static bool s_Retrying;

        /// <summary>
        /// RIGS opens files with delete sharing (since 0.1.9), but on Windows another program, such as a virus scanner, can
        /// hold a new file open for a moment. Tries again on the main thread every quarter second for five seconds.
        /// </summary>
        static async void RetrySoon()
        {
            if (s_Retrying)
                return;
            s_Retrying = true;
            try
            {
                for (int i = 0; i < 20 && s_Undeleted.Count > 0; i++)
                {
                    await Task.Delay(250);
                    RetryDeletes();
                }
            }
            finally
            {
                s_Retrying = false;
            }
        }

        static void RetryDeletes()
        {
            for (int i = s_Undeleted.Count - 1; i >= 0; i--)
            {
                string path = s_Undeleted[i];
                try
                {
                    if (File.Exists(path))
                        File.Delete(path);
                    s_Undeleted.RemoveAt(i);
                }
                catch (Exception)
                {
                    // Still open.
                }
            }
        }
    }
}
