using System;
using System.Collections;
using System.Globalization;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace BS.SDKEditor.Tests
{
    /// <summary>
    /// The file a bundle's splat bytes are written to for Gracia (<see cref="BSSplatFiles"/>): byte for byte, a chunk a
    /// frame, one file per asset however many components show it, gone with the last of them, and nothing but a known
    /// format as its extension (the format comes from the bundle).
    /// </summary>
    public class BSSplatFilesTests
    {
        const int Frames = 600;

        static BSSplatAsset MakeAsset(int size, string format, out byte[] bytes)
        {
            bytes = new byte[size];
            new System.Random(size).NextBytes(bytes);
            var asset = ScriptableObject.CreateInstance<BSSplatAsset>();
            asset.name = "splat-test";
            asset.format = format;
            asset.sizeBytes = size;
            asset.data = new TextAsset(new ReadOnlySpan<byte>(bytes));
            return asset;
        }

        static void Destroy(BSSplatAsset asset)
        {
            Object.DestroyImmediate(asset.data);
            Object.DestroyImmediate(asset);
        }

        static IEnumerator WaitFor(BSSplatFiles.Lease lease)
        {
            for (int i = 0; i < Frames && !lease.IsDone; i++)
                yield return null;
            Assert.IsTrue(lease.IsDone, "the file was never written");
        }

        [TestCase("ply")]
        [TestCase("sog")]
        [TestCase("mint")]
        [TestCase("guf")]
        public void KnownFormatsNameTheFile(string format)
        {
            Assert.AreEqual("7." + format, BSSplatFiles.FileName(7, format));
        }

        [TestCase((string)null)]
        [TestCase("")]
        [TestCase("PLY")]
        [TestCase("exe")]
        [TestCase("ply ")]
        [TestCase("../ply")]
        [TestCase("ply/../../evil")]
        [TestCase("ply\\..\\evil")]
        public void AnyOtherFormatIsRefused(string format)
        {
            Assert.IsNull(BSSplatFiles.FileName(7, format));
        }

        [UnityTest]
        public IEnumerator WritesTheBytesOnce_SharesTheFile_AndDeletesItWithTheLastHolder()
        {
            // Two whole chunks and a bit, so the write takes three frames.
            var asset = MakeAsset(BSSplatFiles.ChunkBytes * 2 + 123, "ply", out var bytes);
            try
            {
                var first = BSSplatFiles.Acquire(asset);
                var second = BSSplatFiles.Acquire(asset);
                yield return WaitFor(first);
                yield return WaitFor(second);

                string path = first.Path;
                Assert.IsNotNull(path);
                Assert.AreEqual(path, second.Path, "one file per asset");
                Assert.AreEqual(".ply", Path.GetExtension(path));
                StringAssert.Contains("bs-splats", path);
                CollectionAssert.AreEqual(bytes, File.ReadAllBytes(path));
                Assert.IsFalse(File.Exists(path + ".tmp"));

                BSSplatFiles.Release(first);
                Assert.IsTrue(File.Exists(path), "the other holder still uses it");
                BSSplatFiles.Release(second);
                Assert.IsFalse(File.Exists(path), "the last holder's release deletes it");
            }
            finally
            {
                Destroy(asset);
            }
        }

        [UnityTest]
        public IEnumerator ANameAlreadyTaken_IsSkipped()
        {
            // A domain reload starts the file numbers again while the folder keeps its files.
            var first = MakeAsset(4096, "ply", out var firstBytes);
            var second = MakeAsset(8192, "ply", out var secondBytes);
            BSSplatFiles.Lease firstLease = null, secondLease = null;
            try
            {
                firstLease = BSSplatFiles.Acquire(first);
                yield return WaitFor(firstLease);
                string taken = firstLease.Path;
                BSSplatFiles.s_NextFile = int.Parse(Path.GetFileNameWithoutExtension(taken), CultureInfo.InvariantCulture) - 1;

                secondLease = BSSplatFiles.Acquire(second);
                yield return WaitFor(secondLease);
                Assert.IsNotNull(secondLease.Path, "the second file is written");
                Assert.AreNotEqual(taken, secondLease.Path);
                CollectionAssert.AreEqual(firstBytes, File.ReadAllBytes(taken), "the first file is untouched");
                CollectionAssert.AreEqual(secondBytes, File.ReadAllBytes(secondLease.Path));
            }
            finally
            {
                BSSplatFiles.Release(firstLease);
                BSSplatFiles.Release(secondLease);
                Destroy(first);
                Destroy(second);
            }
        }

        [UnityTest]
        public IEnumerator AcquiredAgainAfterTheLastRelease_WritesItAgain()
        {
            var asset = MakeAsset(4096, "mint", out var bytes);
            try
            {
                var lease = BSSplatFiles.Acquire(asset);
                yield return WaitFor(lease);
                string firstPath = lease.Path;
                BSSplatFiles.Release(lease);
                Assert.IsFalse(File.Exists(firstPath));

                lease = BSSplatFiles.Acquire(asset);
                yield return WaitFor(lease);
                Assert.IsNotNull(lease.Path);
                CollectionAssert.AreEqual(bytes, File.ReadAllBytes(lease.Path));
                BSSplatFiles.Release(lease);
            }
            finally
            {
                Destroy(asset);
            }
        }

        [UnityTest]
        public IEnumerator AFormatGraciaDoesNotRead_WritesNothing()
        {
            var asset = MakeAsset(1024, "../evil", out _);
            try
            {
                LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("not a splat format"));
                var lease = BSSplatFiles.Acquire(asset);
                yield return WaitFor(lease);
                Assert.IsNull(lease.Path);
                BSSplatFiles.Release(lease);
            }
            finally
            {
                Destroy(asset);
            }
        }

        [UnityTest]
        public IEnumerator ReleasedWhileWriting_LeavesNoFile()
        {
            // A small one first, to learn this process's folder.
            var probe = MakeAsset(16, "ply", out _);
            var big = MakeAsset(BSSplatFiles.ChunkBytes * 3, "sog", out _);
            try
            {
                var probeLease = BSSplatFiles.Acquire(probe);
                yield return WaitFor(probeLease);
                string folder = Path.GetDirectoryName(probeLease.Path);
                BSSplatFiles.Release(probeLease);

                var before = Directory.GetFiles(folder);
                var lease = BSSplatFiles.Acquire(big);
                Assert.IsFalse(lease.IsDone, "a three-chunk file takes more than one frame");
                BSSplatFiles.Release(lease);
                for (int i = 0; i < 5; i++)
                    yield return null;

                CollectionAssert.IsEmpty(Directory.GetFiles(folder).Except(before), "neither the file nor its .tmp is left");
            }
            finally
            {
                Destroy(probe);
                Destroy(big);
            }
        }
    }
}
