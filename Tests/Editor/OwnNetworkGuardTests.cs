using System;
using System.Collections.Generic;
using System.Threading;
using BS.AudioStream;
using BS.VideoStream;
using NUnit.Framework;

namespace BS.SDKEditor.Tests
{
    /// <summary>
    /// A video session's transport outside the editor, unless the world's page is on the player's own network: nothing on
    /// that network is contacted, whether a playlist names it or a redirect leads there. Run through StreamFetcher, which
    /// opens every redirect hop through the transport.
    /// </summary>
    public class OwnNetworkGuardTests
    {
        /// <summary>Answers a public host with a redirect to the player's network, and notes every request.</summary>
        sealed class Network : IStreamTransport
        {
            public readonly List<Uri> Asked = new List<Uri>();

            public IStreamResponse Open(Uri uri, long start, long length)
            {
                Asked.Add(uri);
                return new Redirect("http://192.168.1.1/admin");
            }
        }

        sealed class Redirect : IStreamResponse
        {
            public Redirect(string location)
            {
                Location = location;
            }

            public int Status => 302;
            public string ContentType => null;
            public string Location { get; }
            public long ContentLength => -1;
            public bool Interrupted => false;
            public bool WaitForHeaders(int milliseconds) => true;
            public int Read(byte[] buffer, int offset, int count, int milliseconds) => -1;
            public void Dispose()
            {
            }
        }

        static string Refusal(IStreamTransport transport, string address)
        {
            var uri = new Uri(address);
            var fetcher = new StreamFetcher(transport, CancellationToken.None, 1000);
            var failure = Assert.Throws<StreamFailure>(() => fetcher.Open(ref uri));
            return failure.Message;
        }

        [TestCase("http://192.168.1.1/a.m3u8")]
        [TestCase("http://10.0.0.5/seg.ts")]
        [TestCase("http://localhost:8080/a.mp4")]
        [TestCase("http://[::1]/a.mp4")]
        [TestCase("http://printer.local/a.mp4")]
        public void AnAddressOnTheOwnNetworkIsNeverAsked(string address)
        {
            var network = new Network();
            Assert.AreEqual(PageUrl.OwnNetworkOnly, Refusal(new OwnNetworkGuard(network), address));
            Assert.IsEmpty(network.Asked);
        }

        [Test]
        public void ARedirectThereStopsAtTheHopBeforeIt()
        {
            var network = new Network();
            Assert.AreEqual(PageUrl.OwnNetworkOnly, Refusal(new OwnNetworkGuard(network), "https://media.example.com/a.m3u8"));
            Assert.AreEqual(1, network.Asked.Count, "only the public host was asked");
            Assert.AreEqual("media.example.com", network.Asked[0].Host);
        }

        [Test]
        public void WithoutTheGuardTheRedirectIsFollowed()
        {
            // The control: the same fake, unguarded, does lead the fetcher to the private address.
            var network = new Network();
            Refusal(network, "https://media.example.com/a.m3u8");
            Assert.That(network.Asked.Exists(uri => uri.Host == "192.168.1.1"));
        }
    }
}
