using System;

namespace BS
{
    /// <summary>
    /// The user agent a world browser's page sees (<see cref="BSBrowser"/> useCustomUserAgent / userAgent).
    ///
    /// <para>Measured 2026-12-08 on a Quest 3 (system WebView 156), in a world browser playing a YouTube IFrame API
    /// embed: with every desktop user agent tried (Windows or Linux, Chrome 123 or 156, with or without matching client
    /// hints) YouTube stopped the video 44-48 s in (error 5, <c>ump.spsrejectfailure</c>); with the WebView's own user
    /// agent it played on. So on Android a browser keeps the WebView's own unless the world asks for another: Ora's
    /// Android host passes an empty user agent to <c>WebSettings.setUserAgentString</c>, which means the system
    /// default. Elsewhere (Windows, the editor) the browser keeps Ora's desktop Chrome string.</para>
    /// </summary>
    internal static class BrowserUserAgent
    {
        /// <summary>The custom user agent a new BSBrowser starts with: desktop Chrome on Windows, as current Chrome
        /// sends it (only the major version).</summary>
        internal const string DesktopChrome =
            "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/156.0.0.0 Safari/537.36";

        /// <summary>Longest user agent a world may set.</summary>
        internal const int MaxLength = 512;

        /// <summary>
        /// What the page sees: the world's own user agent when it switched it on and it is usable, otherwise
        /// <paramref name="appDefault"/>. <paramref name="customRefused"/> says a switched-on one was unusable.
        /// </summary>
        internal static string Resolve(bool useCustom, string custom, string appDefault, out bool customRefused)
        {
            customRefused = false;
            if (!useCustom) return appDefault;
            var clean = Clean(custom);
            if (clean.Length > 0) return clean;
            customRefused = true;
            return appDefault;
        }

        /// <summary>
        /// A user agent fit for an HTTP header: printable ASCII only (no line breaks, tabs or other controls), trimmed,
        /// at most <see cref="MaxLength"/> characters. It comes from world content.
        /// </summary>
        internal static string Clean(string userAgent)
        {
            if (string.IsNullOrEmpty(userAgent)) return "";
            var sb = new System.Text.StringBuilder(Math.Min(userAgent.Length, MaxLength));
            foreach (var c in userAgent)
            {
                if (c < ' ' || c > '~') continue;
                sb.Append(c);
                if (sb.Length == MaxLength) break;
            }
            return sb.ToString().Trim();
        }

        /// <summary>
        /// The app's own user agent for a world browser: on Android empty, which Ora's host turns into the WebView's
        /// own; anywhere else <paramref name="desktop"/>.
        /// </summary>
        internal static string AppDefault(string desktop) => AppDefault(desktop,
#if UNITY_ANDROID && !UNITY_EDITOR
            true);
#else
            false);
#endif

        internal static string AppDefault(string desktop, bool android) => android ? "" : desktop;
    }
}
