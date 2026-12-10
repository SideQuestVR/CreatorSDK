using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using BS.AudioStream;

namespace BS.VideoStream
{
    /// <summary>
    /// An HLS playlist a page wrote itself and gave as a <c>data:</c> URL (base64 or percent-encoded), so it can play media
    /// it found the addresses of without a server to turn them into a playlist. Playlists named inside it (variant streams,
    /// audio renditions, an init section) may be <c>data:</c> URLs too. Every other address in it is fetched as in any other
    /// playlist, so it must be absolute http or https.
    /// <para>
    /// The documents are decoded once and kept in memory under short addresses on a host that never resolves
    /// (<see cref="Host"/>): the engine's addresses are Uris, a Uri holds at most about 64 K characters, and a playlist of a
    /// long video easily takes more. Only this player's own transport answers for that host, from what this page gave it,
    /// so it can't reach anything the page couldn't already have played from a playlist on its own server.
    /// </para>
    /// </summary>
    internal sealed class DataPlaylist : IStreamTransport
    {
        /// <summary>Reserved for documentation and tests (RFC 2606), so a request for it can never leave the machine.</summary>
        internal const string Host = "data-url.invalid";

        /// <summary>The most decoded bytes one player keeps, all its documents together.</summary>
        internal const int MaxTotalBytes = 8 * 1024 * 1024;

        /// <summary>The most documents one top-level URL can hold, itself included.</summary>
        internal const int MaxDocuments = 64;

        /// <summary>
        /// The longest data: URL decoded at all: <see cref="MaxTotalBytes"/> as base64, and a little over. A longer one is
        /// refused before any work, so an oversized url costs the main thread nothing.
        /// </summary>
        internal const int MaxUrlChars = MaxTotalBytes / 3 * 4 + 4096;

        const string WhatItMustBe = "a data: URL here must hold an HLS playlist (text starting with #EXTM3U)";

        static readonly string TooBig = "data: playlists are over " + (MaxTotalBytes >> 20) + " MB in all";

        // A data: playlist has no address of its own, so there is nothing a relative address could be relative to.
        const string MustBeAbsolute = "a data: playlist's addresses must be data: URLs or full http or https URLs, not relative ones";

        // A URI attribute: right after the tag's colon or a comma, so NAME="URI=" or a KEYFORMAT-URI-like name isn't one.
        static readonly Regex QuotedUri = new Regex("(?<=[:,]\\s*)URI=\"([^\"]*)\"", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

        sealed class Document
        {
            public byte[] Bytes;
            public string ContentType;
        }

        readonly IStreamTransport _inner;
        readonly List<Document> _documents = new List<Document>();
        int _totalBytes;

        DataPlaylist(IStreamTransport inner)
        {
            _inner = inner;
        }

        /// <summary>Where the session starts: the top-level playlist's short address.</summary>
        public string Entry { get; private set; }

        public static bool IsDataUrl(string url) => url != null && url.StartsWith("data:", StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// Decodes <paramref name="url"/> and every <c>data:</c> URL inside it. Null, with <paramref name="problem"/> saying
        /// why for the page and the log, when it can't be played.
        /// </summary>
        public static DataPlaylist Create(string url, IStreamTransport inner, out string problem)
        {
            var playlist = new DataPlaylist(inner);
            problem = playlist.Add(url, 0, out var entry, topLevel: true);
            if (problem != null)
            {
                return null;
            }
            playlist.Entry = entry;
            return playlist;
        }

        // Decodes one data: URL into a document; a playlist's own data: URLs first. The address, or a problem.
        string Add(string url, int depth, out string address, bool topLevel = false)
        {
            address = null;
            if (depth > StreamLimits.MaxPlaylistDepth)
            {
                return "data: playlists nest too deeply";
            }
            if (_documents.Count >= MaxDocuments)
            {
                return "a data: playlist names more than " + MaxDocuments + " data: URLs";
            }
            if (url.Length > MaxUrlChars)
            {
                return TooBig;
            }
            var problem = Decode(url, out var mediaType, out var bytes);
            if (problem != null)
            {
                return problem;
            }
            // Before a playlist's own data: URLs come out of it, all of them are still inside it.
            if (bytes.Length > MaxTotalBytes)
            {
                return TooBig;
            }
            var isPlaylist = StartsAsPlaylist(bytes);
            if (topLevel && !isPlaylist)
            {
                return WhatItMustBe;
            }
            if (isPlaylist)
            {
                var text = Encoding.UTF8.GetString(bytes);
                // A byte-order mark would otherwise read as a line that isn't an address.
                text = text.TrimStart('﻿');
                problem = Rewrite(ref text, depth);
                if (problem != null)
                {
                    return problem;
                }
                bytes = Encoding.UTF8.GetBytes(text);
                // The engine's limit, on the playlist as the engine will read it: its data: URLs are short addresses now.
                if (bytes.Length > StreamLimits.MaxPlaylistBytes)
                {
                    return "a data: playlist is over " + (StreamLimits.MaxPlaylistBytes >> 20) + " MB";
                }
                mediaType = "application/vnd.apple.mpegurl";
            }
            // Again here: a playlist's own data: URLs were added while it was decoded.
            if (_documents.Count >= MaxDocuments)
            {
                return "a data: playlist names more than " + MaxDocuments + " data: URLs";
            }
            if (_totalBytes + (long)bytes.Length > MaxTotalBytes)
            {
                return TooBig;
            }
            _totalBytes += bytes.Length;
            _documents.Add(new Document { Bytes = bytes, ContentType = mediaType });
            // The extension lets anything that judges by the path see a playlist for what it is.
            address = "https://" + Host + "/" + (_documents.Count - 1) + (isPlaylist ? ".m3u8" : "");
            return null;
        }

        // A playlist's data: URLs, where a playlist names an address (a line of its own, or a URI="..." attribute), become
        // short addresses of their own. Any other address must be absolute.
        string Rewrite(ref string text, int depth)
        {
            // Lines end as the engine's parser takes them (CRLF, LF or a bare CR); the rewritten text uses LF.
            var lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            string problem = null;
            for (var i = 0; i < lines.Length && problem == null; i++)
            {
                var line = lines[i];
                var trimmed = line.Trim();
                if (trimmed.Length == 0)
                {
                    continue;
                }
                if (trimmed.StartsWith("#", StringComparison.Ordinal))
                {
                    if (trimmed.IndexOf("URI=", StringComparison.OrdinalIgnoreCase) < 0)
                    {
                        continue;
                    }
                    lines[i] = QuotedUri.Replace(line, match =>
                    {
                        var address = match.Groups[1].Value;
                        if (problem != null)
                        {
                            return match.Value;
                        }
                        if (!IsDataUrl(address))
                        {
                            problem = StreamUrl.Parse(address) == null ? MustBeAbsolute : null;
                            return match.Value;
                        }
                        problem = Add(address, depth + 1, out var inner);
                        return problem != null ? match.Value : "URI=\"" + inner + "\"";
                    });
                }
                else if (IsDataUrl(trimmed))
                {
                    problem = Add(trimmed, depth + 1, out var inner);
                    if (problem == null)
                    {
                        lines[i] = inner;
                    }
                }
                else if (StreamUrl.Parse(trimmed) == null)
                {
                    problem = MustBeAbsolute;
                }
            }
            if (problem == null)
            {
                text = string.Join("\n", lines);
            }
            return problem;
        }

        /// <summary>data:[media type][;base64],data, as RFC 2397 has it. The media type is "" when none is given.</summary>
        internal static string Decode(string url, out string mediaType, out byte[] bytes)
        {
            mediaType = "";
            bytes = null;
            var comma = url.IndexOf(',');
            if (!IsDataUrl(url) || comma < 0)
            {
                return "that data: URL has no comma before its data";
            }
            var meta = url.Substring(5, comma - 5);
            var data = url.Substring(comma + 1);
            var base64 = meta.EndsWith(";base64", StringComparison.OrdinalIgnoreCase);
            if (base64)
            {
                meta = meta.Substring(0, meta.Length - 7);
            }
            var semicolon = meta.IndexOf(';');
            mediaType = (semicolon >= 0 ? meta.Substring(0, semicolon) : meta).Trim();
            try
            {
                if (base64)
                {
                    // Base64 may itself have been percent-encoded, and may carry whitespace.
                    if (data.IndexOf('%') >= 0)
                    {
                        data = Uri.UnescapeDataString(data);
                    }
                    bytes = Convert.FromBase64String(data.Replace(" ", "").Replace("\r", "").Replace("\n", "").Replace("\t", ""));
                }
                else
                {
                    bytes = Encoding.UTF8.GetBytes(Uri.UnescapeDataString(data));
                }
            }
            catch (FormatException)
            {
                return "that data: URL's base64 is broken";
            }
            return null;
        }

        static bool StartsAsPlaylist(byte[] bytes)
        {
            var i = 0;
            if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
            {
                i = 3;
            }
            while (i < bytes.Length && (bytes[i] == ' ' || bytes[i] == '\t' || bytes[i] == '\r' || bytes[i] == '\n'))
            {
                i++;
            }
            const string tag = "#EXTM3U";
            if (bytes.Length - i < tag.Length)
            {
                return false;
            }
            for (var k = 0; k < tag.Length; k++)
            {
                if (bytes[i + k] != tag[k])
                {
                    return false;
                }
            }
            return true;
        }

        // ---------------------------------------------------------------- the transport

        public IStreamResponse Open(Uri uri, long start, long length)
        {
            if (!string.Equals(uri.Host, Host, StringComparison.OrdinalIgnoreCase))
            {
                return _inner.Open(uri, start, length);
            }
            var path = uri.AbsolutePath.TrimStart('/');
            var dot = path.IndexOf('.');
            if (dot >= 0)
            {
                path = path.Substring(0, dot);
            }
            if (!int.TryParse(path, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var index)
                || index < 0 || index >= _documents.Count)
            {
                return new MemoryResponse(null, null, -1, -1);
            }
            var document = _documents[index];
            return new MemoryResponse(document.Bytes, document.ContentType, start, length);
        }

        /// <summary>A document, or the part of it a range asks for, answered at once.</summary>
        sealed class MemoryResponse : IStreamResponse
        {
            readonly byte[] _bytes;
            readonly int _end;
            int _position;

            public MemoryResponse(byte[] bytes, string contentType, long start, long length)
            {
                ContentType = contentType;
                if (bytes == null)
                {
                    Status = 404;
                    return;
                }
                _bytes = bytes;
                if (start < 0)
                {
                    Status = 200;
                    _end = bytes.Length;
                }
                else if (start >= bytes.Length)
                {
                    Status = 416;
                    return;
                }
                else
                {
                    Status = 206;
                    _position = (int)start;
                    _end = length < 0 ? bytes.Length : (int)Math.Min(bytes.Length, start + length);
                }
                ContentLength = _end - _position;
            }

            public int Status { get; }
            public string ContentType { get; }
            public string Location => null;
            public long ContentLength { get; } = -1;
            public bool Interrupted => false;

            public bool WaitForHeaders(int milliseconds) => true;

            public int Read(byte[] buffer, int offset, int count, int milliseconds)
            {
                if (_bytes == null || _position >= _end)
                {
                    return -1;
                }
                var n = Math.Min(count, _end - _position);
                Buffer.BlockCopy(_bytes, _position, buffer, offset, n);
                _position += n;
                return n;
            }

            public void Dispose()
            {
            }
        }
    }
}
