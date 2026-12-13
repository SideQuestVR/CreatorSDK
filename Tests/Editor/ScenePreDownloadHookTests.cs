using System.Collections.Generic;
using System.Runtime.Serialization;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;

namespace BS.SDKEditor.Tests
{
    /// <summary>
    /// <see cref="BSScene.PreDownload"/>, the host's hook for keeping the player in the open world while the next one
    /// downloads. While it holds a trip nothing of the world being left closes (<c>loading</c> stays false), a newer
    /// LoadUrl ends the wait (newest wins), and a trip the host calls off loads nothing. The load itself, once the hook
    /// lets the trip go, is the unchanged LoadUrl path and is not run here (it needs a live scene).
    /// </summary>
    public class ScenePreDownloadHookTests
    {
        private const string Here = "https://here.worldspace.host";
        private const string There = "https://there.worldspace.host";
        private const string Elsewhere = "https://elsewhere.worldspace.host";

        private sealed class Asked
        {
            public string Url;
            public CancellationToken Wait;
            public TaskCompletionSource<bool> Answer;
        }

        private readonly List<Asked> _asked = new List<Asked>();
        private SynchronizationContext _context;

        [SetUp]
        public void SetUp()
        {
            _context = SynchronizationContext.Current;
            SynchronizationContext.SetSynchronizationContext(null); // continuations inline, no frames needed
            _asked.Clear();
            BSScene.PreDownload = (url, wait) =>
            {
                var asked = new Asked { Url = url, Wait = wait, Answer = new TaskCompletionSource<bool>() };
                // As the app's hook does: a replaced wait ends its task cancelled.
                wait.Register(() => asked.Answer.TrySetCanceled());
                _asked.Add(asked);
                return asked.Answer.Task;
            };
        }

        [TearDown]
        public void TearDown()
        {
            BSScene.PreDownload = null;
            SynchronizationContext.SetSynchronizationContext(_context);
        }

        private static BSScene OpenWorld()
        {
            var scene = (BSScene)FormatterServices.GetUninitializedObject(typeof(BSScene));
            scene.CurrentUrl = Here;
            scene.loaded = true;
            scene.loading = false;
            return scene;
        }

        [Test]
        public void WhileTheHookHolds_TheWorldStaysOpen()
        {
            var scene = OpenWorld();
            var trip = scene.LoadUrl(There);

            Assert.AreEqual(1, _asked.Count);
            Assert.AreEqual(There, _asked[0].Url);
            Assert.IsFalse(trip.IsCompleted);
            Assert.IsFalse(scene.loading, "nothing closes, and other joins are not refused");
            Assert.AreEqual(There, scene.PreDownloadingUrl);
            Assert.AreEqual(Here, scene.CurrentUrl);
        }

        [Test]
        public void ANewerLoad_EndsTheOlderWait()
        {
            var scene = OpenWorld();
            var first = scene.LoadUrl(There);
            var second = scene.LoadUrl(Elsewhere);

            Assert.IsTrue(_asked[0].Wait.IsCancellationRequested);
            Assert.IsTrue(first.IsCanceled, "replaced: cancelled, which is never reported as a failure");
            Assert.AreEqual(2, _asked.Count, "the newer trip is asked about too");
            Assert.IsFalse(second.IsCompleted);
            Assert.AreEqual(Elsewhere, scene.PreDownloadingUrl);
            Assert.IsFalse(scene.loading);
        }

        [Test]
        public void ATripCalledOff_LoadsNothing()
        {
            var scene = OpenWorld();
            var trip = scene.LoadUrl(There);
            _asked[0].Answer.SetResult(false);

            Assert.IsTrue(trip.IsCanceled);
            Assert.IsFalse(scene.loading);
            Assert.IsNull(scene.PreDownloadingUrl);
            Assert.AreEqual(Here, scene.CurrentUrl);
        }

        [Test]
        public void ALoadThatStartedAnotherWayMeanwhile_Wins()
        {
            var scene = OpenWorld();
            var trip = scene.LoadUrl(There);
            scene.loading = true; // a load that did not come through LoadUrl
            _asked[0].Answer.SetResult(true);

            Assert.IsTrue(trip.IsCanceled);
            Assert.IsNull(scene.PreDownloadingUrl);
        }
    }
}
