using System;
using System.Text;
using NUnit.Framework;

namespace BS.SDKEditor.Tests
{
    /// <summary>
    /// <see cref="BSScene.LeaveToLoadingScreen"/>: the host closes a world with nowhere to go. Its body (the cage closing,
    /// the blank page replacing the world's, the failure) runs only in Play mode, so here: the blank page it navigates to,
    /// which must carry Ora's marker (or Ora's error page replaces it) and must be a document with nothing in it.
    /// </summary>
    public class SceneLeaveToLoadingScreenTests
    {
        [Test]
        public void TheBlankPage_IsAnEmptyDataDocument_WithOrasMarker()
        {
            string url = BSScene.LeftWorldPageUrl;
            StringAssert.StartsWith(MissingWorldPage.DataUrlPrefix, url);
            StringAssert.EndsWith(MissingWorldPage.OraDefaultMarkerFragment, url,
                "without it Ora's load-failure handler sends the view to its error page");

            string base64 = url.Substring(MissingWorldPage.DataUrlPrefix.Length,
                url.Length - MissingWorldPage.DataUrlPrefix.Length - MissingWorldPage.OraDefaultMarkerFragment.Length);
            string html = Encoding.UTF8.GetString(Convert.FromBase64String(base64));
            StringAssert.Contains("<body></body>", html);
            StringAssert.DoesNotContain("<script", html.ToLowerInvariant(), "the page makes no world of its own");
        }

        [Test]
        public void LeftWorld_IsAddedAfterEveryOlderKind()
        {
            // Kinds may be compared by number across a bridge: a new one goes last.
            Assert.AreEqual((int)SceneLoadFailureKind.UserCancel + 1, (int)SceneLoadFailureKind.LeftWorld);
        }
    }
}
