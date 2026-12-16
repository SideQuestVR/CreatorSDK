using System;
using System.Collections;
using System.IO;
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

                var lease = BSSplatFiles.Acquire(big);
                Assert.IsFalse(lease.IsDone, "a three-chunk file takes more than one frame");
                BSSplatFiles.Release(lease);
                for (int i = 0; i < 5; i++)
                    yield return null;

                Assert.IsEmpty(Directory.GetFiles(folder), "neither the file nor its .tmp is left");
            }
            finally
            {
                Destroy(probe);
                Destroy(big);
            }
        }
    }
}
