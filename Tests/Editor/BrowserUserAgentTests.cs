using NUnit.Framework;

namespace BS.SDKEditor.Tests
{
    /// <summary>
    /// The user agent a world's browser gives its page (BSBrowser useCustomUserAgent / userAgent, BrowserUserAgent).
    /// Off: the app's own (on Android the WebView's own, through an empty string). On: the world's string,
    /// made fit for an HTTP header, or the app's own when nothing usable is left of it.
    /// </summary>
    public class BrowserUserAgentTests
    {
        const string App = "Mozilla/5.0 (Linux; Android 14; Quest 3 Build/UP1A.231005.007.A1; wv) AppleWebKit/537.36 (KHTML, like Gecko) Version/4.0 Chrome/156.0.8078.47 VR Safari/537.36";

        [Test]
        public void SwitchedOffTheAppsOwnIsUsedWhateverTheStringSays()
        {
            Assert.AreEqual(App, BrowserUserAgent.Resolve(false, "Custom/1.0", App, out var refused));
            Assert.IsFalse(refused);
        }

        [Test]
        public void SwitchedOnTheWorldsStringIsUsedAsWritten()
        {
            Assert.AreEqual("Custom/1.0 (X)", BrowserUserAgent.Resolve(true, "Custom/1.0 (X)", App, out var refused));
            Assert.IsFalse(refused);
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("   ")]
        [TestCase("\r\n\t")]
        [TestCase("\u00e9\u4e2d")]
        public void SwitchedOnWithNothingUsableTheAppsOwnIsUsedAndSaidSo(string custom)
        {
            Assert.AreEqual(App, BrowserUserAgent.Resolve(true, custom, App, out var refused));
            Assert.IsTrue(refused);
        }

        [Test]
        public void ANewBrowserStartsSwitchedOffWithTheTestedDesktopChromeStringReady()
        {
            // The page's default (new BS.Browser() in JS) is the See attribute's; the Inspector's is the field's.
            const System.Reflection.BindingFlags Field = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
            var userAgent = (SeeAttribute)System.Attribute.GetCustomAttribute(typeof(BSBrowser).GetField("userAgent", Field), typeof(SeeAttribute));
            var useCustom = (SeeAttribute)System.Attribute.GetCustomAttribute(typeof(BSBrowser).GetField("useCustomUserAgent", Field), typeof(SeeAttribute));
            Assert.AreEqual("'" + BrowserUserAgent.DesktopChrome + "'", userAgent.initial);
            Assert.AreEqual("false", useCustom.initial);
            StringAssert.Contains("Windows NT 10.0", BrowserUserAgent.DesktopChrome);
            StringAssert.Contains("Chrome/156.0.0.0", BrowserUserAgent.DesktopChrome);
        }

        [Test]
        public void LineBreaksAndControlsCannotReachTheHeader()
        {
            Assert.AreEqual("Agent/1X-Injected: 1", BrowserUserAgent.Clean("Agent/1\r\nX-Injected: 1"));
            Assert.AreEqual("ab", BrowserUserAgent.Clean("a\u0000\u0007\u007f\u0085b"));
            Assert.AreEqual("Agent/1", BrowserUserAgent.Clean("  Agent/1 \t"));
        }

        [Test]
        public void NonAsciiIsDropped()
        {
            Assert.AreEqual("Agent/1 ()", BrowserUserAgent.Clean("Agent/1 (\u00e9\u2028)"));
        }

        [Test]
        public void AtMost512Characters()
        {
            var clean = BrowserUserAgent.Clean(new string('a', 2000));
            Assert.AreEqual(BrowserUserAgent.MaxLength, clean.Length);
            Assert.AreEqual(512, BrowserUserAgent.MaxLength);
        }

        [Test]
        public void OnAndroidTheAppsOwnIsEmptyWhichOraTurnsIntoTheWebViewsOwn()
        {
            Assert.AreEqual("", BrowserUserAgent.AppDefault("Desktop/1", android: true));
        }

        [Test]
        public void ElsewhereTheAppsOwnIsTheDesktopString()
        {
            Assert.AreEqual("Desktop/1", BrowserUserAgent.AppDefault("Desktop/1", android: false));
            Assert.AreEqual("Desktop/1", BrowserUserAgent.AppDefault("Desktop/1"));   // this build is not an Android player
        }

        [Test]
        public void OnAndroidAnUnusableCustomStringFallsBackToTheWebViewsOwn()
        {
            Assert.AreEqual("", BrowserUserAgent.Resolve(true, "\r\n", BrowserUserAgent.AppDefault("Desktop/1", android: true), out var refused));
            Assert.IsTrue(refused);
        }
    }
}
