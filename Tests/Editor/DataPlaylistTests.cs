using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using BS.AudioStream;
using BS.VideoStream;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace BS.SDKEditor.Tests
{
    /// <summary>
    /// An HLS playlist a page wrote itself and gave BSVideoPlayer as a data: URL (DataPlaylist). It is decoded once, its own
    /// data: URLs are answered from memory under short addresses, and every other address is fetched as usual. These run
    /// it through the engine's real fetcher and playlist parser, so they also prove the short addresses pass their rules.
    /// </summary>
    public class DataPlaylistTests
    {
        const string Stream = "https://rr1---sn-example.googlevideo.com/videoplayback?itag=136&ip=203.0.113.7";
        const string Sound = "https://rr1---sn-example.googlevideo.com/videoplayback?itag=140&ip=203.0.113.7";

        static string Base64(string text) => "data:application/vnd.apple.mpegurl;base64," + Convert.ToBase64String(Encoding.UTF8.GetBytes(text));

        static string Media(string url) =>
            "#EXTM3U\n#EXT-X-VERSION:7\n#EXT-X-TARGETDURATION:6\n#EXT-X-PLAYLIST-TYPE:VOD\n" +
            "#EXT-X-MAP:URI=\"" + url + "\",BYTERANGE=\"741@0\"\n" +
            "#EXTINF:5.0,\n#EXT-X-BYTERANGE:200000@741\n" + url + "\n" +
            "#EXTINF:5.0,\n#EXT-X-BYTERANGE:180000@200741\n" + url + "\n#EXT-X-ENDLIST\n";

        static string Master(string video, string audio) =>
            "#EXTM3U\n#EXT-X-VERSION:7\n#EXT-X-INDEPENDENT-SEGMENTS\n" +
            "#EXT-X-MEDIA:TYPE=AUDIO,GROUP-ID=\"a\",NAME=\"en\",DEFAULT=YES,AUTOSELECT=YES,URI=\"" + audio + "\"\n" +
            "#EXT-X-STREAM-INF:BANDWIDTH=2500000,CODECS=\"avc1.640028,mp4a.40.2\",RESOLUTION=1920x1080,AUDIO=\"a\"\n" +
            video + "\n";

        /// <summary>Notes what reaches the network and answers nothing.</summary>
        sealed class Network : IStreamTransport
        {
            public readonly List<Uri> Asked = new List<Uri>();

            public IStreamResponse Open(Uri uri, long start, long length)
            {
                Asked.Add(uri);
                return null;
            }
        }

        static string Text(IStreamResponse response)
        {
            var bytes = new List<byte>();
            // Small reads, so a document takes many.
            var buffer = new byte[7];
            int n;
            while ((n = response.Read(buffer, 0, buffer.Length, 0)) > 0)
            {
                for (var i = 0; i < n; i++)
                {
                    bytes.Add(buffer[i]);
                }
            }
            Assert.AreEqual(-1, n, "the end is -1, never 0 (0 means 'nothing yet')");
            return Encoding.UTF8.GetString(bytes.ToArray());
        }

        // Fetched as the session fetches: through StreamFetcher, with the address it ended at.
        static Playlist Fetch(DataPlaylist playlist, Uri uri)
        {
            var fetcher = new StreamFetcher(playlist, CancellationToken.None, 1000);
            using (var response = fetcher.Open(ref uri))
            {
                var parsed = Playlist.Parse(Text(response), uri);
                Assert.IsNull(parsed.Refusal);
                return parsed;
            }
        }

        static DataPlaylist Create(string url, IStreamTransport network = null)
        {
            var playlist = DataPlaylist.Create(url, network ?? new Network(), out var problem);
            Assert.IsNull(problem);
            Assert.IsNotNull(playlist);
            return playlist;
        }

        [Test]
        public void AMasterWithDataPlaylistsInsidePlaysThroughTheEnginesOwnParser()
        {
            var network = new Network();
            var playlist = Create(Base64(Master(Base64(Media(Stream)), Base64(Media(Sound)))), network);

            var entry = StreamUrl.Parse(playlist.Entry);
            Assert.IsNotNull(entry, "the entry passes the engine's http/https rule");
            Assert.AreEqual(DataPlaylist.Host, entry.Host);
            var master = Fetch(playlist, entry);
            Assert.AreEqual(PlaylistKind.Master, master.Kind);
            Assert.AreEqual(1, master.Variants.Count);
            Assert.AreEqual(1, master.Renditions.Count);
            Assert.AreEqual(DataPlaylist.Host, master.Variants[0].Uri.Host);
            Assert.AreEqual(DataPlaylist.Host, master.Renditions[0].Uri.Host);

            var video = Fetch(playlist, master.Variants[0].Uri);
            Assert.AreEqual(PlaylistKind.Media, video.Kind);
            Assert.IsTrue(video.Ended);
            Assert.AreEqual(2, video.Segments.Count);
            Assert.AreEqual(Stream, video.Segments[0].Uri.ToString());
            Assert.AreEqual(741, video.Segments[0].RangeStart);
            Assert.AreEqual(200000, video.Segments[0].RangeLength);
            Assert.AreEqual(Stream, video.Segments[0].MapUri.ToString());

            var audio = Fetch(playlist, master.Renditions[0].Uri);
            Assert.AreEqual(Sound, audio.Segments[1].Uri.ToString());
            Assert.IsEmpty(network.Asked, "nothing of the page's own playlists goes to the network");
        }

        [Test]
        public void PercentEncodedTextWorksAsWellAsBase64()
        {
            var url = "data:application/vnd.apple.mpegurl," + Uri.EscapeDataString(Media(Stream));
            var playlist = Create(url);
            var media = Fetch(playlist, new Uri(playlist.Entry));
            Assert.AreEqual(2, media.Segments.Count);
            Assert.AreEqual(Stream, media.Segments[1].Uri.ToString());
        }

        [Test]
        public void TheMediaTypeIsNotNeededOnlyThePlaylistItself()
        {
            Assert.IsNotNull(DataPlaylist.Create("data:;base64," + Convert.ToBase64String(Encoding.UTF8.GetBytes(Media(Stream))), new Network(), out _));
            Assert.IsNotNull(DataPlaylist.Create("data:text/plain;charset=utf-8," + Uri.EscapeDataString("﻿\r\n" + Media(Stream)), new Network(), out _));
        }

        [Test]
        public void AddressesOnOtherHostsGoToTheNetworkUntouched()
        {
            var network = new Network();
            var playlist = Create(Base64(Media(Stream)), network);
            playlist.Open(new Uri(Stream), 741, 200000);
            Assert.AreEqual(1, network.Asked.Count);
            Assert.AreEqual(Stream, network.Asked[0].ToString());
        }

        [Test]
        public void RangesAreAnsweredAsAServerWould()
        {
            var text = Media(Stream);
            var playlist = Create(Base64(text));
            var entry = new Uri(playlist.Entry);

            var whole = playlist.Open(entry, -1, -1);
            Assert.IsTrue(whole.WaitForHeaders(0));
            Assert.AreEqual(200, whole.Status);
            Assert.AreEqual(Encoding.UTF8.GetByteCount(text), whole.ContentLength);
            Assert.AreEqual(text, Text(whole));

            var part = playlist.Open(entry, 8, 10);
            Assert.AreEqual(206, part.Status);
            Assert.AreEqual(text.Substring(8, 10), Text(part));

            var toEnd = playlist.Open(entry, 8, -1);
            Assert.AreEqual(text.Substring(8), Text(toEnd));

            Assert.AreEqual(416, playlist.Open(entry, 1 << 20, -1).Status);
            Assert.AreEqual(404, playlist.Open(new Uri("https://" + DataPlaylist.Host + "/7.m3u8"), -1, -1).Status);
            Assert.AreEqual(404, playlist.Open(new Uri("https://" + DataPlaylist.Host + "/x"), -1, -1).Status);
        }

        [Test]
        public void TheTopLevelMustBeAPlaylist()
        {
            Assert.IsNull(DataPlaylist.Create("data:video/mp4;base64,AAAAIGZ0eXBpc29t", new Network(), out var problem));
            StringAssert.Contains("#EXTM3U", problem);
        }

        [Test]
        public void BrokenDataUrlsSayWhy()
        {
            Assert.IsNull(DataPlaylist.Create("data:application/vnd.apple.mpegurl;base64,#EXTM3U!!", new Network(), out var broken));
            StringAssert.Contains("base64", broken);
            Assert.IsNull(DataPlaylist.Create("data:application/vnd.apple.mpegurl;base64", new Network(), out var noComma));
            StringAssert.Contains("comma", noComma);
            Assert.IsNull(DataPlaylist.Create(Base64(Master(Base64(Media(Stream)), "data:;base64,@@@")), new Network(), out var inner));
            StringAssert.Contains("base64", inner);
        }

        [Test]
        public void RelativeAddressesAreRefusedUpFront()
        {
            // A data: playlist has no address of its own, so "seg1.ts" would resolve against the private host and fail
            // later with a confusing reason. Segment lines and URI attributes are checked apart.
            static string Plain(string segment) => "#EXTM3U\n#EXT-X-TARGETDURATION:6\n#EXTINF:5.0,\n" + segment + "\n#EXT-X-ENDLIST\n";
            Assert.IsNotNull(DataPlaylist.Create(Base64(Plain(Stream)), new Network(), out _));
            Assert.IsNull(DataPlaylist.Create(Base64(Plain("seg1.ts")), new Network(), out var line));
            StringAssert.Contains("relative", line);
            Assert.IsNull(DataPlaylist.Create(Base64(Plain("ftp://example.com/a.ts")), new Network(), out var scheme));
            StringAssert.Contains("http", scheme);
            Assert.IsNull(DataPlaylist.Create(Base64(Master(Base64(Media(Stream)), "audio.m3u8")), new Network(), out var attribute));
            StringAssert.Contains("relative", attribute);
        }

        [Test]
        public void NestingAndCountAreBounded()
        {
            var url = Base64(Media(Stream));
            for (var i = 0; i <= StreamLimits.MaxPlaylistDepth + 1; i++)
            {
                url = Base64("#EXTM3U\n#EXT-X-STREAM-INF:BANDWIDTH=1\n" + url + "\n");
            }
            Assert.IsNull(DataPlaylist.Create(url, new Network(), out var deep));
            StringAssert.Contains("nest", deep);

            var many = new StringBuilder("#EXTM3U\n");
            for (var i = 0; i < DataPlaylist.MaxDocuments; i++)
            {
                many.Append("#EXT-X-STREAM-INF:BANDWIDTH=").Append(i + 1).Append('\n').Append(Base64(Media(Stream))).Append('\n');
            }
            Assert.IsNull(DataPlaylist.Create(Base64(many.ToString()), new Network(), out var tooMany));
            StringAssert.Contains(DataPlaylist.MaxDocuments.ToString(), tooMany);
        }

        [Test]
        public void APlaylistOverTheEnginesPlaylistLimitIsRefused()
        {
            var big = new StringBuilder("#EXTM3U\n", StreamLimits.MaxPlaylistBytes + 64);
            while (big.Length <= StreamLimits.MaxPlaylistBytes)
            {
                big.Append("#EXT-X-COMMENT-PADDING-PADDING-PADDING-PADDING-PADDING-PADDING-PADDING\n");
            }
            Assert.IsNull(DataPlaylist.Create(Base64(big.ToString()), new Network(), out var problem));
            StringAssert.Contains("over " + (StreamLimits.MaxPlaylistBytes >> 20) + " MB", problem);
        }

        static string Padded(string playlist, int bytes)
        {
            var text = new StringBuilder(playlist, bytes + 128);
            while (text.Length < bytes)
            {
                text.Append("#EXT-X-COMMENT-PADDING-PADDING-PADDING-PADDING-PADDING-PADDING-PADDING\n");
            }
            return text.ToString();
        }

        [Test]
        public void NestedPlaylistsCountTowardTheTotalNotTheTopLevelsLimit()
        {
            // Inline, the two 1.6 MB playlists make the top level about 4.3 MB of base64; rewritten, it is a few lines.
            // The engine's 4 MB limit applies to each playlist as it reads it, the 8 MB to all of them together.
            var part = Padded(Media(Stream), 1600 * 1024);
            var playlist = Create(Base64(Master(Base64(part), Base64(part))));
            Assert.AreEqual(PlaylistKind.Master, Fetch(playlist, StreamUrl.Parse(playlist.Entry)).Kind);

            // Just past 8 MB decoded, but short enough as base64 to be decoded: refused for the total, before any rewrite.
            var over = Padded("#EXTM3U\n", DataPlaylist.MaxTotalBytes + 1000);
            Assert.Less(Base64(over).Length, DataPlaylist.MaxUrlChars);
            Assert.IsNull(DataPlaylist.Create(Base64(over), new Network(), out var total));
            StringAssert.Contains("in all", total);
        }

        [Test]
        public void AnOversizedUrlIsRefusedBeforeItIsDecoded()
        {
            // Broken base64 throughout: a decode would say "broken", so "in all" shows it was never decoded.
            var url = "data:application/vnd.apple.mpegurl;base64," + new string('!', DataPlaylist.MaxUrlChars);
            Assert.IsNull(DataPlaylist.Create(url, new Network(), out var problem));
            StringAssert.Contains("in all", problem);
        }

        [Test]
        public void LinesMayEndInABareCarriageReturn()
        {
            // The engine's parser takes CR, LF and CRLF alike; so must the rewrite, or a data: line would be left as it is.
            var master = "#EXTM3U\r#EXT-X-STREAM-INF:BANDWIDTH=1\r" + Base64(Media(Stream)) + "\r";
            var playlist = Create(Base64(master));
            var parsed = Fetch(playlist, StreamUrl.Parse(playlist.Entry));
            Assert.AreEqual(1, parsed.Variants.Count);
            Assert.AreEqual(DataPlaylist.Host, parsed.Variants[0].Uri.Host);
        }

        [Test]
        public void OnlyARealUriAttributeIsAnAddress()
        {
            // NAME holds the text URI=, which isn't an attribute of its own; the real URI after it is the address.
            var master = Master(Base64(Media(Stream)), Base64(Media(Sound))).Replace("NAME=\"en\"", "NAME=\"URI=\"");
            var playlist = Create(Base64(master));
            var parsed = Fetch(playlist, StreamUrl.Parse(playlist.Entry));
            Assert.AreEqual(1, parsed.Renditions.Count);
            Assert.AreEqual(DataPlaylist.Host, parsed.Renditions[0].Uri.Host);
        }

        [Test]
        public void ABrokenDataUrlStopsThePlayerAtOnceWithTheReason()
        {
            var playback = new VideoPlayback(null);
            string failed = null;
            playback.Failed += reason => failed = reason;
            LogAssert.Expect(LogType.Warning, new Regex(@"\[BSVideoPlayer\] video: Stopped: .*#EXTM3U"));
            playback.Open("data:text/plain,hello", new VideoPlaybackSettings(), true);
            StringAssert.Contains("#EXTM3U", playback.Failure);
            Assert.AreEqual(playback.Failure, failed);
            Assert.AreEqual(VideoPlaybackState.Failed, playback.State);
            playback.Dispose();
        }
    }
}
