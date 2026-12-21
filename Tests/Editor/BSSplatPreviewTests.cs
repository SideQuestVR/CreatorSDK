using System.Collections;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace BS.SDKEditor.Tests
{
    /// <summary>
    /// BSSplat's preview while editing: one hidden child that is never saved, gone with the component, and not doubled by
    /// a duplicate.
    /// </summary>
    public class BSSplatPreviewTests
    {
        const string AssetPath = "Assets/__BSSplatPreviewTest.asset";

        sealed class FakeRenderer : BSSplat.IRenderer
        {
            internal int Applied;
            internal readonly List<string> Shown = new List<string>();

            public GameObject Show(BSSplat splat, string pathOrUrl, HideFlags hideFlags)
            {
                Shown.Add(pathOrUrl);
                var child = new GameObject(BSSplat.ChildName) { hideFlags = hideFlags };
                child.transform.SetParent(splat.transform, false);
                return child;
            }

            public void Apply(GameObject shown, BSSplat splat) => Applied++;
            public void SetPlaying(GameObject shown, bool playing) { }
            public bool IsPlaying(GameObject shown) => false;
            public void Unload(GameObject shown) { }
            public bool IsShown(GameObject child) => child.name == BSSplat.ChildName;
            public string RenderProblem() => null;
        }

        BSSplat.IRenderer _before;
        FakeRenderer _renderer;
        BSSplatAsset _asset;
        GameObject _object;

        [SetUp]
        public void SetUp()
        {
            _before = BSSplat.Renderer;
            BSSplat.Renderer = _renderer = new FakeRenderer();
            _asset = ScriptableObject.CreateInstance<BSSplatAsset>();
            AssetDatabase.CreateAsset(_asset, AssetPath);
            _object = new GameObject("splat-preview-test");
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_object);
            BSSplat.Renderer = _before;
            AssetDatabase.DeleteAsset(AssetPath);
        }

        static IEnumerator Ticks()
        {
            for (int i = 0; i < 3; i++)
                yield return null;
        }

        [UnityTest]
        public IEnumerator ShowsOneHiddenChildThatIsNeverSaved()
        {
            var splat = _object.AddComponent<BSSplat>();
            splat.Splat = _asset;
            yield return Ticks();
            CollectionAssert.AreEqual(new[] { Path.GetFullPath(AssetPath) }, _renderer.Shown);
            Assert.AreEqual(1, _object.transform.childCount);
            Assert.AreEqual(HideFlags.HideAndDontSave, _object.transform.GetChild(0).gameObject.hideFlags);

            splat.enabled = false;
            Assert.AreEqual(0, _object.transform.childCount, "disabled, it still shows");
            splat.enabled = true;
            yield return Ticks();
            Assert.AreEqual(1, _object.transform.childCount, "enabled again, it doesn't show");

            splat.Splat = null;
            yield return Ticks();
            Assert.AreEqual(0, _object.transform.childCount, "without a file, it still shows");
        }

        [UnityTest]
        public IEnumerator AnOptionReachesThePreviewWithoutOpeningTheFileAgain()
        {
            var splat = _object.AddComponent<BSSplat>();
            splat.Splat = _asset;
            yield return Ticks();
            int before = _renderer.Applied;
            splat.Quality = BSSplatQuality.Fixed;
            Assert.Greater(_renderer.Applied, before);
            yield return Ticks();
            Assert.AreEqual(1, _renderer.Shown.Count);

            var fields = new SerializedObject(splat);
            fields.FindProperty("showInSceneView").boolValue = false;
            fields.ApplyModifiedProperties();
            yield return Ticks();
            Assert.AreEqual(0, _object.transform.childCount, "hidden from the Scene view, it still shows");
        }

        /// <summary>Every option reaches the RIGS Player, under its own name there.</summary>
        [Test]
        public void TheRigsPlayerGetsTheOptions()
        {
            if (_before == null)
                Assert.Ignore("The RIGS Player isn't in this project.");
            var splat = _object.AddComponent<BSSplat>();
            splat.Playing = false;
            splat.Loop = false;
            splat.Speed = 2;
            splat.Quality = BSSplatQuality.Fixed;
            splat.VisibleBudget = 90000;
            splat.Importance = 3;
            splat.DetailPriority = BSSplatDetail.Fov;
            splat.CreateCollider = false;
            splat.LoadFineDetail = false;
            splat.DetailSlots = 40;
            var child = _before.Show(splat, Address, HideFlags.HideAndDontSave);
            Assert.IsTrue(_before.IsShown(child));
            Assert.AreSame(splat.transform, child.transform.parent);
            // By name: the tests don't reference RIGS's assembly.
            var json = JsonUtility.ToJson(child.GetComponent("RigsPlayer"));
            foreach (var option in new[]
            {
                "\"source\":\"" + Address + "\"", "\"playing\":false", "\"loop\":false", "\"speed\":2.0", "\"quality\":1", "\"visibleBudget\":90000", "\"importance\":3.0",
                "\"detailPriority\":2", "\"createCollider\":false", "\"loadFineDetail\":false", "\"detailSlots\":40", "\"adaptiveResolution\":false",
            })
                StringAssert.Contains(option, json);

            splat.DetailPriority = BSSplatDetail.Range;
            _before.Apply(child, splat);
            StringAssert.Contains("\"detailPriority\":1", JsonUtility.ToJson(child.GetComponent("RigsPlayer")));
            Assert.IsFalse(_before.IsPlaying(child), "putting an option on started the movie");
            _before.SetPlaying(child, true);
            Assert.IsTrue(_before.IsPlaying(child));
            _before.Unload(child);
            StringAssert.DoesNotContain("example.invalid", JsonUtility.ToJson(child.GetComponent("RigsPlayer")));
        }

        [Test]
        public void OptionsStayInRange()
        {
            var splat = _object.AddComponent<BSSplat>();
            splat.Speed = 99;
            splat.VisibleBudget = 1;
            splat.Importance = 0;
            splat.DetailSlots = 999;
            Assert.AreEqual(3f, splat.Speed);
            Assert.AreEqual(25000, splat.VisibleBudget);
            Assert.AreEqual(0.1f, splat.Importance);
            Assert.AreEqual(160, splat.DetailSlots);
        }

        const string Address = "https://example.invalid/scan.rigs", Other = "https://example.invalid/other.rigs";

        /// <summary>As on Unity's Video Player: giving it a URL or a file picks that source, and the other one is kept.</summary>
        [UnityTest]
        public IEnumerator GivingItAUrlOrAFilePicksThatSource()
        {
            var splat = _object.AddComponent<BSSplat>();
            Assert.AreEqual(BSSplatSource.File, splat.Source);
            splat.Url = Address;
            Assert.AreEqual(BSSplatSource.Url, splat.Source);
            yield return Ticks();
            CollectionAssert.AreEqual(new[] { Address }, _renderer.Shown);

            splat.Splat = _asset;
            Assert.AreEqual(BSSplatSource.File, splat.Source);
            Assert.AreEqual(Address, splat.Url);
            yield return Ticks();
            Assert.AreEqual(Path.GetFullPath(AssetPath), _renderer.Shown[1]);
            Assert.AreEqual(1, _object.transform.childCount);

            splat.Refresh();
            Assert.AreEqual(BSSplatSource.File, splat.Source, "Refresh sends the old URL again: that isn't a new one");

            splat.Source = BSSplatSource.Url;
            yield return Ticks();
            Assert.AreEqual(Address, _renderer.Shown[2]);
            splat.Url = Other;
            yield return Ticks();
            Assert.AreEqual(Other, _renderer.Shown[3]);
            splat.Url = "";
            yield return Ticks();
            Assert.AreEqual(BSSplatSource.Url, splat.Source);
            Assert.AreEqual(0, _object.transform.childCount, "without a URL, it still shows");
        }

        /// <summary>What a page sends: the values a new component starts with.</summary>
        [Test]
        public void APagesUrlPicksTheUrlSource()
        {
            var splat = _object.AddComponent<BSSplat>();
            splat.Deserialise(new List<object> { new BSString { n = PropertyName.url, x = Address } });
            Assert.AreEqual(Address, splat.Url);
            Assert.AreEqual(BSSplatSource.Url, splat.Source);
        }

        [UnityTest]
        public IEnumerator EditingNeverRegistersItWithAPage()
        {
            var before = BSScene.Current;
            var splat = _object.AddComponent<BSSplat>();
            splat.Url = Address;
            yield return Ticks();
            Object.DestroyImmediate(splat);
            yield return Ticks();
            Assert.AreSame(before, BSScene.Current);
        }

        [UnityTest]
        public IEnumerator AFilePathWorksInTheEditorOnly()
        {
            var splat = _object.AddComponent<BSSplat>();
            splat.Url = "C:/scans/scan.rigs";
            yield return Ticks();
            CollectionAssert.AreEqual(new[] { "C:/scans/scan.rigs" }, _renderer.Shown);
            foreach (var path in new[] { "C:/scans/scan.rigs", "C:\\scans\\scan.rigs", "file:///C:/scan.rigs", "Assets/scan.rigs", "scan.rigs" })
                Assert.IsNotNull(BSSplat.AddressProblem(path), path);
        }

        [TestCase("https://example.com/scan.rigs")]
        [TestCase("http://127.0.0.1:8000/scan.rigs")]
        [TestCase("http://localhost/scan.rigs")]
        public void HttpsAndLoopbackAreAllowed(string address) => Assert.IsNull(BSSplat.AddressProblem(address));

        [TestCase("http://example.com/scan.rigs")]
        [TestCase("ftp://example.com/scan.rigs")]
        [TestCase("https://")]
        public void OtherAddressesAreRefused(string address)
        {
            Assert.IsNotNull(BSSplat.AddressProblem(address));
            var splat = _object.AddComponent<BSSplat>();
            splat.Url = address;
            Assert.AreEqual(0, _renderer.Shown.Count);
        }

        [UnityTest]
        public IEnumerator ADuplicateHasOnePreviewOfItsOwn()
        {
            _object.AddComponent<BSSplat>().Splat = _asset;
            yield return Ticks();
            var copy = Object.Instantiate(_object);
            try
            {
                yield return Ticks();
                Assert.AreEqual(1, copy.transform.childCount);
                Assert.AreEqual(1, _object.transform.childCount);
                Assert.AreEqual(2, _renderer.Shown.Count);
            }
            finally
            {
                Object.DestroyImmediate(copy);
            }
        }
    }
}
