using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BS.SDKEditor.Tests
{
    /// <summary>
    /// The stream BSStreamingSplat hands Gracia. Gracia's model has no setter for a stream source, so the renderer writes
    /// its serialized fields; if Gracia renames them, this fails instead of a streamed splat silently never loading.
    /// </summary>
    public class BSStreamingSplatTests
    {
        [Test]
        public void ShowStreamGivesTheModelTheStream()
        {
            if (BSSplat.Renderer == null)
                Assert.Ignore("The Gracia SDK isn't in this project.");
            var parent = new GameObject("stream-test");
            try
            {
                var child = BSSplat.Renderer.ShowStream(parent.transform, "https://example.invalid/stream", "the-key");
                Assert.AreSame(parent.transform, child.transform.parent);
                var model = child.GetComponent("GraciaSplatsModel");
                Assert.IsNotNull(model, "no Gracia model on the child");
                var json = JsonUtility.ToJson(model);
                StringAssert.Contains("\"sourceType\":1", json);
                StringAssert.Contains("\"streamUrl\":\"https://example.invalid/stream\"", json);
                StringAssert.Contains("\"streamKey\":\"the-key\"", json);
                BSSplat.Renderer.Unload(child);
            }
            finally
            {
                Object.DestroyImmediate(parent);
            }
        }
    }
}
