using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BS.SDKEditor.Tests
{
    /// <summary>
    /// What BSStreamingSplat hands the RIGS Player, and the addresses it refuses before RIGS sees them.
    /// </summary>
    public class BSStreamingSplatTests
    {
        [Test]
        public void ShowStreamGivesThePlayerTheStream()
        {
            if (BSSplat.Renderer == null)
                Assert.Ignore("The RIGS Player isn't in this project.");
            var parent = new GameObject("stream-test");
            try
            {
                var child = BSSplat.Renderer.ShowStream(parent.transform, "https://example.invalid/scan.rigs");
                Assert.AreSame(parent.transform, child.transform.parent);
                Assert.IsTrue(BSSplat.Renderer.IsShown(child));
                // By name: the tests don't reference RIGS's assembly. RIGS doesn't play in edit mode, so nothing opens here.
                var player = child.GetComponent("RigsPlayer");
                Assert.IsNotNull(player, "no RIGS player on the child");
                var json = JsonUtility.ToJson(player);
                StringAssert.Contains("\"source\":\"https://example.invalid/scan.rigs\"", json);
                // The app owns the render scale and foveation.
                StringAssert.Contains("\"adaptiveResolution\":false", json);
                BSSplat.Renderer.Unload(child);
                StringAssert.DoesNotContain("example.invalid", JsonUtility.ToJson(player));
            }
            finally
            {
                Object.DestroyImmediate(parent);
            }
        }

        [TestCase("https://example.com/scan.rigs")]
        [TestCase("http://127.0.0.1:8000/scan.rigs")]
        [TestCase("http://localhost/scan.rigs")]
        public void HttpsAndLoopbackAreAllowed(string address)
        {
            Assert.IsNull(BSStreamingSplat.SchemeProblem(address));
        }

        [TestCase("http://example.com/scan.rigs")]
        [TestCase("ftp://example.com/scan.rigs")]
        [TestCase("file:///C:/scan.rigs")]
        [TestCase("C:\\scan.rigs")]
        [TestCase("scan.rigs")]
        public void OtherAddressesAreRefused(string address)
        {
            Assert.IsNotNull(BSStreamingSplat.SchemeProblem(address));
        }
    }
}
