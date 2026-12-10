using NUnit.Framework;

namespace BS.SDKEditor.Tests
{
    /// <summary>
    /// Which kit (prefab) bundles load as encrypted bundles: a file name ending in .bee, as the Builder's Snippet bundles tab
    /// makes them. Everything else stays a plain asset bundle, so snippets made before encrypted bundles keep loading.
    /// </summary>
    public class EncryptedKitUrlTests
    {
        [TestCase("https://cdn.example/file/12/lamp-1a2b3c4d.bee")]
        [TestCase("https://cdn.example/LAMP.BEE?v=3#top")]
        [TestCase("file:///C:/World/SnippetBundles/lamp-1a2b3c4d.bee")]
        [TestCase("C:/World/SnippetBundles/lamp.bee")]
        public void ADotBeeFileIsEncrypted(string url) => Assert.That(BSAssetBundle.IsEncryptedKitUrl(url), Is.True);

        [TestCase("https://cdn.example/kitbundle_android.banter")]
        [TestCase("https://cdn.example/bundle")]
        [TestCase("https://cdn.example/bundle?name=x.bee")]
        [TestCase("https://cdn.example/x.bee/bundle")]
        [TestCase("https://bee.example/")]
        [TestCase("")]
        [TestCase(null)]
        public void AnythingElseStaysAPlainBundle(string url) => Assert.That(BSAssetBundle.IsEncryptedKitUrl(url), Is.False);
    }
}
