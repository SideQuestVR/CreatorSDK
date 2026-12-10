using System;
using BS.AudioStream;

namespace BS.VideoStream
{
    /// <summary>
    /// Holds the rule a world's own <c>url</c> already follows (<see cref="PageUrl"/>) for every address a video session
    /// fetches: playlist entries, segments and each redirect hop (StreamFetcher opens every hop through its transport).
    /// Nothing on the player's own machine or network is contacted, so a playlist (a page's own <c>data:</c> one, or one on
    /// a server) can't reach that network, and BSVideoPlayer's <c>failure</c> can't tell a page what answers there.
    /// <para>
    /// Used unless the world's own page is on that network too, or in the editor (<see cref="PageUrl.OwnNetworkAllowed"/>).
    /// A name that resolves to a private address isn't caught, as with PageUrl: that would mean a lookup per request.
    /// </para>
    /// </summary>
    internal sealed class OwnNetworkGuard : IStreamTransport
    {
        readonly IStreamTransport _inner;

        public OwnNetworkGuard(IStreamTransport inner)
        {
            _inner = inner;
        }

        public IStreamResponse Open(Uri uri, long start, long length)
        {
            if (PageUrl.IsPrivateHost(uri.DnsSafeHost))
            {
                // Refused before any request, so the reason says nothing about what is there.
                throw new StreamFailure(PageUrl.OwnNetworkOnly);
            }
            return _inner.Open(uri, start, length);
        }
    }
}
