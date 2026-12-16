using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;

namespace BS
{
    /// <summary>
    /// Writes a bundle's splat bytes (<see cref="BSSplatAsset"/>) to a file, because Gracia's native plugin reads splats
    /// only from a file path or an HTTP stream.
    /// <para>
    /// The files live in <c>bs-splats/&lt;process id&gt;</c> under the app's cache: on Android the app's internal cache
    /// (getCacheDir), which adb can't read on a release build, since temporaryCachePath is external storage there;
    /// elsewhere temporaryCachePath. The first use in a session deletes folders that no running process owns.
    /// </para>
    /// <para>
    /// One file per asset, shared by every component that shows it, written a chunk per frame from the asset's native
    /// bytes (no managed copy). The bundle's copy is unloaded once the file is written. The last release deletes the
    /// file; a file Gracia still holds open (Windows) goes with the next session's sweep.
    /// </para>
    /// </summary>
    internal static class BSSplatFiles
    {
        const string Tag = "[BSSplat]";
        const string FolderName = "bs-splats";
        internal const int ChunkBytes = 8 << 20;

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
        static string s_Folder;
        static int s_NextFile;

        // Editor sessions without a domain reload keep statics between plays.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetSession()
        {
            s_Entries.Clear();
            s_Folder = null;
        }

        /// <summary>Holds <paramref name="asset"/>'s file, writing it first if no one holds it yet.</summary>
        internal static Lease Acquire(BSSplatAsset asset)
        {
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
        }

        /// <summary>The file name for a format: <c>&lt;n&gt;.&lt;format&gt;</c>, or null for a format Gracia doesn't read.</summary>
        internal static string FileName(int number, string format)
        {
            if (!BSSplatAsset.IsKnownFormat(format))
                return null;
            return number.ToString(CultureInfo.InvariantCulture) + "." + format;
        }

        static async Task<string> Write(Entry entry)
        {
            var asset = entry.asset;
            string name = asset != null ? asset.name : "(missing)";
            string fileName = asset != null ? FileName(++s_NextFile, asset.format) : null;
            if (fileName == null)
            {
                Debug.LogError($"{Tag} '{name}': not a splat format Gracia reads ({asset?.format}), so it isn't shown.");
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
                path = System.IO.Path.Combine(Folder(), fileName);
                temp = path + ".tmp";
                using (var file = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16))
                {
                    for (int offset = 0; ; )
                    {
                        // Fetched again every chunk: a view kept across frames would outlive an unloaded bundle.
                        if (entry.released || data == null)
                            break;
                        var bytes = data.GetData<byte>();
                        int count = Math.Min(ChunkBytes, bytes.Length - offset);
                        if (count <= 0)
                            break;
                        file.Write(bytes.GetSubArray(offset, count).AsReadOnlySpan());
                        offset += count;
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

        /// <summary>This process's folder, made (and the stale ones swept) on first use.</summary>
        static string Folder()
        {
            if (s_Folder != null && Directory.Exists(s_Folder))
                return s_Folder;
            string root = System.IO.Path.Combine(CacheRoot(), FolderName);
            int self = CurrentProcessId();
            Sweep(root, self);
            s_Folder = System.IO.Path.Combine(root, self.ToString(CultureInfo.InvariantCulture));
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
                    || owner == self || IsRunning(owner))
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

        static bool IsRunning(int processId)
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
                // Can't tell: leave it.
                return true;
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
                // Gracia may still have it open; the next session's sweep deletes it.
            }
        }
    }
}
