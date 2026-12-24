using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;

namespace BS.SDKEditor.Tests
{
    /// <summary>
    /// One approved code must be one sign-in. The API hands a code's tokens out once and answers 400 from then on, so
    /// anything that loses them after that sends the creator back for a second code. The fake server here does the same;
    /// the saved login lives in a throwaway folder, never the real one.
    /// </summary>
    public class SqEditorSignInTests
    {
        sealed class FakeServer : HttpMessageHandler
        {
            public DateTimeOffset Now = DateTimeOffset.UtcNow;
            public bool Approved;
            public HttpStatusCode Profile = HttpStatusCode.OK;
            public HttpStatusCode Achievements = HttpStatusCode.OK;
            public int CodesCollected;

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                switch (request.RequestUri.AbsolutePath)
                {
                    case "/v2/oauth/getshortcode":
                        return Reply(HttpStatusCode.OK, $"{{\"code\":\"ABC123\",\"device_id\":\"device\",\"interval\":0,\"expires_at\":\"{Now.AddMinutes(15):o}\"}}");
                    case "/v2/oauth/checkshortcode":
                        if (!Approved) return Reply(HttpStatusCode.NoContent, "");
                        if (CodesCollected++ > 0) return Reply(HttpStatusCode.BadRequest, "{}");
                        return Reply(HttpStatusCode.OK, "{\"access_token\":\"access\",\"refresh_token\":\"refresh\",\"client_id\":\"test-client\",\"users_id\":7," +
                            $"\"scopes\":[\"{SqEditorAuthScopes.ReadAppAchievements}\"],\"access_token_expires_at\":\"{Now.AddHours(1):o}\"}}");
                    case "/v2/users/me":
                        return Reply(Profile, "{\"users_id\":7,\"name\":\"Creator\"}");
                    case "/v2/users/me/apps/me/achievements":
                        return Reply(Achievements, "[]");
                    default:
                        return Reply(HttpStatusCode.NotFound, "{}");
                }
            }

            static Task<HttpResponseMessage> Reply(HttpStatusCode status, string body) =>
                Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body) });
        }

        string _folder;
        FakeServer _server;
        SqEditorAppApi _api;

        [SetUp]
        public void SetUp()
        {
            _folder = Path.Combine(Path.GetTempPath(), "SqEditorSignInTests_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_folder);
            _server = new FakeServer();
            _api = NewClient();
        }

        [TearDown]
        public void TearDown() => Directory.Delete(_folder, true);

        // A second one on the same folder is what a script reload makes.
        SqEditorAppApi NewClient() =>
            new SqEditorAppApi(new SqEditorAppApiConfig("test-client", _folder, testMode: true), new HttpClient(_server));

        [TestCase(-120)]
        [TestCase(0)]
        [TestCase(120)]
        public void ACodeLastsFifteenMinutes_WhateverThisComputersClockSays(int minutesOff)
        {
            var clock = _server.Now.AddMinutes(minutesOff);
            _api.UtcNow = () => clock;
            GetCode();

            Assert.IsFalse(_api.IsLoginCodeExpired, "expired as it arrived");
            Assert.IsNull(Check().Error);
            clock = clock.AddMinutes(14);
            Assert.IsFalse(_api.IsLoginCodeExpired, "expired early");
            clock = clock.AddMinutes(2);
            Assert.IsTrue(_api.IsLoginCodeExpired, "never expires");
            Assert.IsInstanceOf<SqEditorLoginCodeExpiredException>(Check().Error);
        }

        [Test]
        public void ACodeApprovedAtTheLastMomentStillSignsIn()
        {
            var clock = _server.Now;
            _api.UtcNow = () => clock;
            GetCode();
            _server.Approved = true;
            clock = clock.AddMinutes(16);

            Assert.IsTrue(Check().Done);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void AProfileThatFailsToLoadDoesNotCostASecondCode(bool scriptsReload)
        {
            GetCode();
            _server.Approved = true;
            _server.Profile = HttpStatusCode.InternalServerError;
            Assert.IsNotNull(Check().Error);

            _server.Profile = HttpStatusCode.OK;
            if (scriptsReload) _api = NewClient();
            var result = Check();

            Assert.IsNull(result.Error);
            Assert.IsTrue(result.Done);
            Assert.AreEqual(1, _server.CodesCollected);
            Assert.AreEqual("Creator", NewClient().User?.Name, "the sign-in was not saved");
        }

        [Test]
        public void AchievementsThatFailToLoadDoNotUndoTheSignIn()
        {
            GetCode();
            _server.Approved = true;
            _server.Achievements = HttpStatusCode.InternalServerError;

            var result = Check();

            Assert.IsNull(result.Error);
            Assert.IsTrue(result.Done);
            Assert.AreEqual("Creator", NewClient().User?.Name, "the sign-in was not saved");
        }

        void GetCode()
        {
            Exception error = null;
            Run(_api.GetLoginCode(_ => { }, e => error = e));
            Assert.IsNull(error);
        }

        (bool Done, Exception Error) Check()
        {
            var done = false;
            Exception error = null;
            Run(_api.CheckLoginCodeComplete((d, _) => done = d, e => error = e));
            return (done, error);
        }

        // Runs a coroutine to its end, nested ones included.
        static void Run(IEnumerator routine)
        {
            var deadline = DateTime.UtcNow.AddSeconds(10);
            var stack = new Stack<IEnumerator>();
            stack.Push(routine);
            while (stack.Count > 0)
            {
                Assert.Less(DateTime.UtcNow, deadline, "the call never finished");
                if (!stack.Peek().MoveNext()) stack.Pop();
                else if (stack.Peek().Current is IEnumerator nested) stack.Push(nested);
                else Thread.Yield();
            }
        }
    }
}
