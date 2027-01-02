using System;
using System.Collections;
using System.Collections.Concurrent;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine.TestTools;

namespace BS.SDKEditor.Tests
{
    /// <summary>
    /// The list of downloaded bundles (Basis' OnDiscData) and its size limit, on real index files in a folder of the test's own:
    /// which entry a url gets, that an index file already read is not read again, that one another running copy of the app adds is
    /// found, and which bundles go when the cache is over its limit.
    /// </summary>
    public class BundleCacheIndexTests
    {
        static readonly PropertyInfo DataPath = typeof(BasisIOManagement).GetProperty(nameof(BasisIOManagement.PersistentDataPath));

        string root, folder, realPath;
        ConcurrentDictionary<string, BasisBEEExtensionMeta> realData;
        bool realInitialized;
        long realLimit;

        [SetUp]
        public void SetUp()
        {
            realPath = BasisIOManagement.PersistentDataPath;
            realData = BasisLoadHandler.OnDiscData;
            realInitialized = BasisLoadHandler.IsInitialized;
            realLimit = BasisStorageManagement.MaxCacheSizeBytes;

            root = Path.Combine(Path.GetTempPath(), "bee-index-" + Guid.NewGuid().ToString("N"));
            folder = Path.Combine(root, BasisBeeConstants.AssetBundlesFolder);
            Directory.CreateDirectory(folder);
            DataPath.SetValue(null, root);
            BasisLoadHandler.OnDiscData = new ConcurrentDictionary<string, BasisBEEExtensionMeta>();
            BasisLoadHandler.IsInitialized = false;
        }

        [TearDown]
        public void TearDown()
        {
            DataPath.SetValue(null, realPath);
            BasisLoadHandler.OnDiscData = realData;
            BasisLoadHandler.IsInitialized = realInitialized;
            BasisStorageManagement.MaxCacheSizeBytes = realLimit;
            Directory.Delete(root, true);
        }

        static string Current => BasisIOManagement.GetCurrentCachePlatform();

        /// <summary>Files a bundle as a download does: its .BEE (unless <paramref name="payload"/> is false) and its .BME. Returns its id.</summary>
        string AddBundle(string url, string platform, bool payload = true, int size = 100, int minutesOld = 0)
        {
            string id = Guid.NewGuid().ToString("N");
            string stem = Path.Combine(folder, platform.Length == 0 ? id : id + "." + platform);
            if (payload)
            {
                File.WriteAllBytes(stem + BasisBeeConstants.BasisEncryptedExtension, new byte[size]);
                File.SetLastWriteTimeUtc(stem + BasisBeeConstants.BasisEncryptedExtension, DateTime.UtcNow.AddMinutes(-minutesOld));
            }
            WriteIndex(stem + BasisBeeConstants.BasisMetaExtension, url, id, platform);
            return id;
        }

        static void WriteIndex(string path, string url, string id, string platform) => File.WriteAllText(path,
            "{\"Value\":{\"StoredRemote\":{\"RemoteBeeFileLocation\":\"" + url + "\"},\"StoredLocal\":{},\"UniqueVersion\":\"" + id
            + "\",\"DownloadedPlatform\":\"" + platform + "\"}}");

        bool Exists(string id) => Directory.GetFiles(folder, id + "*").Length > 0;

        static IEnumerator Await(Task task)
        {
            var deadline = DateTime.UtcNow.AddSeconds(10);
            while (!task.IsCompleted)
            {
                Assert.That(DateTime.UtcNow, Is.LessThan(deadline), "timed out");
                yield return null;
            }
            task.GetAwaiter().GetResult();
        }

        // The id of the entry a url gets, or null.
        static async Task<string> Lookup(string url)
        {
            var (found, info) = await BasisLoadHandler.IsMetaDataOnDiscAsync(url);
            return found ? info.UniqueVersion : null;
        }

        static IEnumerator Expect(string url, string id, string why)
        {
            var lookup = Lookup(url);
            yield return Await(lookup);
            Assert.That(lookup.Result, Is.EqualTo(id), why);
        }

        [UnityTest]
        public IEnumerator AUrlGetsItsOwnEntry()
        {
            string lamp = AddBundle("https://cdn.example/a%20lamp.bee", Current);
            string tree = AddBundle("https://cdn.example/tree.bee", Current);
            string ios = AddBundle("https://cdn.example/ios.bee", "iOS");
            string old = AddBundle("https://cdn.example/old.bee", "");
            AddBundle("https://cdn.example/both.bee", "");
            string both = AddBundle("https://cdn.example/both.bee", Current);
            string gone = AddBundle("https://cdn.example/gone.bee", Current, payload: false);

            yield return Expect("https://cdn.example/tree.bee", tree, "the first lookup waits for the start-up read");
            Assert.That(BasisLoadHandler.IsInitialized, Is.True);
            yield return Expect("https://CDN.example/a lamp.bee", lamp, "another spelling of the same address");
            yield return Expect("https://cdn.example/tree.bee?v=2", null, "a query is another bundle");
            yield return Expect("https://cdn.example/ree.bee", null, "never downloaded");
            yield return Expect("https://cdn.example/ios.bee", null, "built for another platform: " + ios);
            yield return Expect("https://cdn.example/old.bee", old, "filed before entries named their platform");
            yield return Expect("https://cdn.example/both.bee", both, "this platform's before one without a platform");
            yield return Expect("https://cdn.example/gone.bee", null, "its bundle file is gone: " + gone);

            Assert.That(BasisStorageManagement.DeleteStoredFile("https://cdn.example/tree.bee"), Is.True);
            Assert.That(Exists(tree), Is.False);
            yield return Expect("https://cdn.example/tree.bee", null, "deleted");
        }

        [UnityTest]
        public IEnumerator AMissReadsOnlyIndexFilesNewOrWrittenOver()
        {
            string first = AddBundle("https://cdn.example/first.bee", Current);
            yield return Expect("https://cdn.example/first.bee", first, "read at start-up");

            // The same build downloaded from a second address: one index file for both, naming the later one.
            string index = Path.Combine(folder, first + "." + Current + BasisBeeConstants.BasisMetaExtension);
            var written = File.GetLastWriteTimeUtc(index);
            WriteIndex(index, "https://cdn.example/second.bee", first, Current);
            File.SetLastWriteTimeUtc(index, written);
            yield return Expect("https://cdn.example/second.bee", null, "a file that has not changed since it was read is not read again");
            File.SetLastWriteTimeUtc(index, written.AddSeconds(1));
            yield return Expect("https://cdn.example/second.bee", first, "another running copy of the app wrote over it");

            string other = AddBundle("https://cdn.example/other.bee", Current);
            yield return Expect("https://cdn.example/other.bee", other, "another running copy of the app downloaded it");

            // Deleted here, then downloaded again by the other copy, under the same file names.
            Assert.That(BasisStorageManagement.DeleteStoredFile("https://cdn.example/other.bee"), Is.True);
            string stem = Path.Combine(folder, other + "." + Current);
            File.WriteAllBytes(stem + BasisBeeConstants.BasisEncryptedExtension, new byte[100]);
            WriteIndex(stem + BasisBeeConstants.BasisMetaExtension, "https://cdn.example/other.bee", other, Current);
            yield return Expect("https://cdn.example/other.bee", other, "back under the same name");
        }

        [UnityTest]
        public IEnumerator OnlyOverTheLimitDoTheOldestBundlesGo()
        {
            string oldest = AddBundle("https://cdn.example/1.bee", Current, size: 40000, minutesOld: 30);
            string middle = AddBundle("https://cdn.example/2.bee", Current, size: 40000, minutesOld: 20);
            string newest = AddBundle("https://cdn.example/3.bee", Current, size: 40000, minutesOld: 10);
            yield return Await(BasisLoadHandler.EnsureInitializationComplete());

            BasisStorageManagement.MaxCacheSizeBytes = 200000;
            yield return Await(BasisStorageManagement.EnforceCacheSizeLimitAsync());
            Assert.That(Exists(oldest) && Exists(middle) && Exists(newest), Is.True, "under the limit nothing goes");

            BasisStorageManagement.MaxCacheSizeBytes = 100000;
            yield return Await(BasisStorageManagement.EnforceCacheSizeLimitAsync());
            Assert.That(Exists(oldest), Is.False, "over it the oldest goes");
            Assert.That(Exists(middle) && Exists(newest), Is.True, "and no more than needed");
        }

        [UnityTest]
        public IEnumerator ACallDuringACheckIsNotLost()
        {
            string bundle = AddBundle("https://cdn.example/1.bee", Current, size: 40000);
            yield return Await(BasisLoadHandler.EnsureInitializationComplete());

            BasisStorageManagement.MaxCacheSizeBytes = 100000;
            var running = BasisStorageManagement.EnforceCacheSizeLimitAsync();
            Thread.Sleep(300); // its worker has read the sizes by now; what follows them waits for this thread
            AddBundle("https://cdn.example/not-listed.bee", Current, size: 90000); // over the limit now, which the running check has not seen
            BasisStorageManagement.EnforceCacheSizeLimit();
            BasisStorageManagement.EnforceCacheSizeLimit();
            yield return Await(running);
            Assert.That(Exists(bundle), Is.False, "the calls that came in while it ran were answered");
        }
    }
}
