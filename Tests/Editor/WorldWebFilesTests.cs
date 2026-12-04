using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;

namespace BS.SDKEditor.Tests
{
    /// <summary>
    /// Publishing the files beside the page: which ones go up, and that uploading one never replaces another file, never
    /// sends what the world already has, and never attaches bytes that didn't arrive. The upload runs the real
    /// SqEditorAppApi coroutines against a fake server that matches names as the real one does.
    /// </summary>
    public class WorldWebFilesTests
    {
        const string WorldId = "123";
        const string StorageHost = "storage.test.invalid";

        /// <summary>The world's files, by the server's rules: ILIKE names, a new file id for every upload.</summary>
        sealed class FakeServer : HttpMessageHandler
        {
            public readonly List<(string Name, long FilesId)> Files = new List<(string, long)>();
            public HttpStatusCode ListStatus = HttpStatusCode.OK;
            public HttpStatusCode CreateStatus = HttpStatusCode.OK;
            public HttpStatusCode PutStatus = HttpStatusCode.OK;
            public HttpStatusCode AttachStatus = HttpStatusCode.OK;
            public string ListQuery, ListAuthorization;
            public readonly List<string> Sent = new List<string>();
            long _nextFile = 5000;

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                var uri = request.RequestUri;
                if (uri.Host == "api.sidetestvr.com" && request.Method == HttpMethod.Get && uri.AbsolutePath == $"/v2/worlds/{WorldId}/assets")
                {
                    ListQuery = uri.Query;
                    ListAuthorization = request.Headers.Authorization?.ToString();
                    if (ListStatus != HttpStatusCode.OK)
                        return new HttpResponseMessage(ListStatus) { Content = new StringContent("{}") };
                    var pattern = Uri.UnescapeDataString(uri.Query.Substring("?name=".Length));
                    // The server's numbers come as strings.
                    return Json("[" + string.Join(",", Files.Where(f => ILike(f.Name, pattern))
                        .Select(f => $"{{\"name\":\"{f.Name}\",\"type\":99,\"platform\":0,\"files_id\":\"{f.FilesId}\"}}")) + "]");
                }
                if (uri.Host == "cdn.sidetestvr.com" && uri.AbsolutePath == "/create-upload")
                {
                    Sent.Add("create");
                    if (CreateStatus != HttpStatusCode.OK)
                        return new HttpResponseMessage(CreateStatus) { Content = new StringContent("{}") };
                    var id = ++_nextFile;
                    return Json($"{{\"fileId\":{id},\"path\":\"file/{id}/x\",\"upload_uri\":\"https://{StorageHost}/put/{id}\"}}");
                }
                if (uri.Host == StorageHost)
                {
                    Sent.Add("put");
                    return new HttpResponseMessage(PutStatus) { Content = new StringContent("") };
                }
                if (uri.Host == "api.sidetestvr.com" && request.Method == HttpMethod.Put)
                {
                    Sent.Add("attach " + uri.AbsolutePath);
                    if (AttachStatus != HttpStatusCode.OK)
                        return new HttpResponseMessage(AttachStatus) { Content = new StringContent("{}") };
                    var body = await request.Content.ReadAsStringAsync();
                    var name = Regex.Match(body, "\"name\":\"([^\"]*)\"").Groups[1].Value;
                    var at = Files.FindIndex(f => ILike(f.Name, name));
                    if (at >= 0) Files.RemoveAt(at);
                    Files.Add((name, long.Parse(Regex.Match(body, "\"files_id\":([0-9]+)").Groups[1].Value)));
                    return Json($"{{\"name\":\"{name}\"}}");
                }
                return new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent("") };
            }

            static bool ILike(string name, string pattern) => Regex.IsMatch(name,
                "^" + Regex.Escape(pattern).Replace("_", ".").Replace("%", ".*") + "$",
                RegexOptions.IgnoreCase);

            static HttpResponseMessage Json(string json) =>
                new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        }

        string _folder;
        FakeServer _server;
        SqEditorAppApi _api;

        string WebRoot => Path.Combine(_folder, "WebRoot");
        string RecordsPath => Path.Combine(_folder, "records.json");

        [SetUp]
        public void SetUp()
        {
            _folder = Path.Combine(Path.GetTempPath(), "WorldWebFilesTests_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(WebRoot);
            _server = new FakeServer();
            _api = new SqEditorAppApi(new SqEditorAppApiConfig("test-client", _folder, testMode: true), new HttpClient(_server));
            _api.UploadRetryDelay = _ => TimeSpan.Zero;
            _api.Data.Token = new SqEditorTokenInfo
            {
                AccessToken = "test-access-token",
                AccessTokenExpiresAt = DateTimeOffset.Now.AddHours(1),
                RefreshToken = "test-refresh-token",
                ClientId = "test-client",
                UserId = 1,
            };
        }

        [TearDown]
        public void TearDown()
        {
            try { Directory.Delete(_folder, true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        void Write(string path, int bytes = 4)
        {
            var file = Path.Combine(WebRoot, path);
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            using (var stream = File.Create(file))
                stream.SetLength(bytes);
        }

        string WhyNot(WorldWebFiles found, string name) => found.NotUploaded.SingleOrDefault(f => f.Name == name)?.Why;

        // ------------------------------------------------------------------ which files

        [Test]
        public void EveryKindTheServerTakesIsUploaded()
        {
            var names = new[] { "a.css", "b.html", "c.ico", "d.jpeg", "e.jpg", "f.js", "g.json", "h.mp3", "i.ogg", "j.png", "k.wav", "l.webp" };
            foreach (var name in names) Write(name);

            var found = WorldWebFiles.Find(WebRoot);

            Assert.AreEqual(names, found.Names);
            Assert.IsEmpty(found.NotUploaded);
        }

        [Test]
        public void NamesAreKeptAsTheyAre()
        {
            Write("My Photo (1).PNG");

            Assert.AreEqual(new[] { "My Photo (1).PNG" }, WorldWebFiles.Find(WebRoot).Names);
        }

        [TestCase("index.html")]
        [TestCase("Index.HTML")]
        [TestCase("script.js")]
        [TestCase("Script.js")]
        [TestCase("bullshcript.js")]
        [TestCase("asset.world")]
        [TestCase("world.asset")]
        [TestCase("windows.banter")]
        [TestCase("logo.png.meta")]
        [TestCase("globals.d.ts")]
        [TestCase(".hidden.json")]
        [TestCase("old.js~")]
        public void FilesWithTheirOwnSlotAndProjectFilesAreNeitherUploadedNorMentioned(string name)
        {
            Write(name);

            var found = WorldWebFiles.Find(WebRoot);

            Assert.IsEmpty(found.Names);
            Assert.IsEmpty(found.NotUploaded);
        }

        [TestCase("anim.gif")]
        [TestCase("icon.svg")]
        [TestCase("notes")]
        [TestCase("font.woff2")]
        [TestCase("__persisted_scenes.json")]
        [TestCase("__PERSISTED_scenes.json")]
        [TestCase("100%.png")]
        public void WhatTheServerRefusesOrMustNotGetIsLeftOutWithAReason(string name)
        {
            Write(name);

            var found = WorldWebFiles.Find(WebRoot);

            Assert.IsEmpty(found.Names);
            Assert.IsNotEmpty(WhyNot(found, name));
        }

        [Test]
        public void EmptyAndTooLargeFilesAreLeftOut()
        {
            Write("empty.js", 0);
            Write("limit.mp3", (int)WorldWebFiles.MaxBytes);
            Write("over.mp3", (int)WorldWebFiles.MaxBytes + 1);

            var found = WorldWebFiles.Find(WebRoot);

            Assert.AreEqual(new[] { "limit.mp3" }, found.Names);
            StringAssert.Contains("empty", WhyNot(found, "empty.js"));
            StringAssert.Contains("50 MB", WhyNot(found, "over.mp3"));
        }

        [Test]
        public void FoldersAreMentionedOnlyWhenTheyHoldFiles()
        {
            Write("css/deep/style.css");
            Write(".vscode/settings.json");
            Write("old~/a.js");
            Write("metas/a.png.meta");
            Directory.CreateDirectory(Path.Combine(WebRoot, "nothing"));

            var found = WorldWebFiles.Find(WebRoot);

            Assert.IsEmpty(found.Names);
            Assert.AreEqual(new[] { "css/" }, found.NotUploaded.Select(f => f.Name));
        }

        [Test]
        public void OfTwoNamesTheServerConfusesTheOneWithTheUnderscoreIsLeftOut()
        {
            Write("tile-1.png");
            Write("tile_1.png");
            Write("frame_1.png");
            Write("frame_2.png");

            var found = WorldWebFiles.Find(WebRoot);

            Assert.AreEqual(new[] { "frame_1.png", "frame_2.png", "tile-1.png" }, found.Names);
            StringAssert.Contains("tile-1.png", WhyNot(found, "tile_1.png"));
        }

        [Test]
        public void AMissingFolderHasNothing()
        {
            var found = WorldWebFiles.Find(Path.Combine(_folder, "nowhere"));

            Assert.IsEmpty(found.Names);
            Assert.IsEmpty(found.NotUploaded);
            Assert.IsNull(found.Details());
        }

        [TestCase("tile_1.png", "tile-1.png", true)]
        [TestCase("tile_1.png", "TILE-1.PNG", true)]
        [TestCase("tile_1.png", "tile_1.png", false)]
        [TestCase("tile_1.png", "Tile_1.png", false)]
        [TestCase("tile-1.png", "tile_1.png", false)]
        [TestCase("tile_1.png", "tile--1.png", false)]
        [TestCase("tile_1.png", "tile-2.png", false)]
        [TestCase("tile_1.png", null, false)]
        public void AnUnderscoreStandsForAnyCharacter(string name, string other, bool clashes)
        {
            Assert.AreEqual(clashes, WorldWebFiles.Clashes(name, other));
        }

        [Test]
        public void TheConfirmationCountsAndNamesEveryFile()
        {
            Write("a.css");
            Write("b.png");
            Write("c.gif");

            var found = WorldWebFiles.Find(WebRoot);

            Assert.AreEqual("page, script and 2 other files; 1 not uploaded", found.Summary());
            StringAssert.Contains("a.css, b.png", found.Details());
            StringAssert.Contains("Not uploaded: c.gif", found.Details());
        }

        // ------------------------------------------------------------------ uploading one

        sealed class Outcome
        {
            public readonly List<bool> Done = new List<bool>();
            public readonly List<Exception> Errors = new List<Exception>();
        }

        Outcome Upload(string name, string content = "test bytes")
        {
            _server.Sent.Clear();
            var outcome = new Outcome();
            Pump(WorldWebFiles.Upload(_api, WorldWebFileRecords.Load(RecordsPath), WorldId, "test-world", name,
                Encoding.UTF8.GetBytes(content), outcome.Done.Add, outcome.Errors.Add));
            return outcome;
        }

        [Test]
        public void ANewFileIsSentAndAttachedByName()
        {
            var outcome = Upload("style.css");

            Assert.AreEqual(new[] { true }, outcome.Done, string.Join("; ", outcome.Errors));
            Assert.AreEqual(new[] { "create", "put", $"attach /v2/worlds/{WorldId}/assets/type/99/platform/0" }, _server.Sent);
            Assert.AreEqual("style.css", _server.Files.Single().Name);
        }

        [Test]
        public void TheLookupMatchesAsTheServerDoesAndIsSignedIn()
        {
            Upload("my &#+style.css");

            Assert.AreEqual("?name=my%20%26%23%2Bstyle.css%25", _server.ListQuery);
            Assert.AreEqual("Bearer test-access-token", _server.ListAuthorization);
        }

        [Test]
        public void AnUnchangedFileIsNotSentAgain()
        {
            Upload("logo.png");
            var before = _server.Files.Single();

            var outcome = Upload("logo.png");

            Assert.AreEqual(new[] { false }, outcome.Done);
            Assert.IsEmpty(_server.Sent);
            Assert.AreEqual(before, _server.Files.Single());
        }

        [Test]
        public void AChangedFileIsSent()
        {
            Upload("logo.png", "one");

            Assert.AreEqual(new[] { true }, Upload("logo.png", "two").Done);
            Assert.AreEqual(3, _server.Sent.Count);
            Assert.AreEqual(new[] { false }, Upload("logo.png", "two").Done);
        }

        [Test]
        public void AFileReplacedOnTheWebsiteIsSentAgain()
        {
            Upload("logo.png");
            _server.Files[0] = ("logo.png", 99999);

            Assert.AreEqual(new[] { true }, Upload("logo.png").Done);
        }

        [Test]
        public void AFileDeletedOnTheWebsiteIsSentAgain()
        {
            Upload("logo.png");
            _server.Files.Clear();

            Assert.AreEqual(new[] { true }, Upload("logo.png").Done);
        }

        [Test]
        public void WhatOneWorldHasSaysNothingAboutAnother()
        {
            var records = WorldWebFileRecords.Load(RecordsPath);
            records.Set(WorldId, "logo.png", 7, "hash");

            Assert.IsTrue(WorldWebFileRecords.Load(RecordsPath).Matches(WorldId, "logo.png", 7, "hash"));
            Assert.IsFalse(WorldWebFileRecords.Load(RecordsPath).Matches("456", "logo.png", 7, "hash"));
        }

        [TestCase("not json")]
        [TestCase("[]")]
        [TestCase("{\"worlds\":{\"123\":3,\"4\":{\"a.js\":5}}}")]
        [TestCase("<<<<<<< HEAD\n{}")]
        public void AnUnreadableRecordOnlyMeansSendingAgain(string content)
        {
            File.WriteAllText(RecordsPath, content);

            Assert.AreEqual(new[] { true }, Upload("logo.png").Done);
            Assert.AreEqual(new[] { false }, Upload("logo.png").Done);
        }

        [Test]
        public void AFileTheServerWouldReplaceByMistakeStopsTheUpload()
        {
            _server.Files.Add(("tile-1.png", 11));

            var outcome = Upload("tile_1.png");

            Assert.IsEmpty(outcome.Done);
            StringAssert.Contains("tile-1.png", outcome.Errors.Single().Message);
            Assert.IsEmpty(_server.Sent);
            Assert.AreEqual(("tile-1.png", 11L), _server.Files.Single());
        }

        [Test]
        public void AClashIsFoundBesideTheFileItself()
        {
            _server.Files.Add(("tile_1.png", 10));
            _server.Files.Add(("tile-1.png", 11));

            Assert.AreEqual(1, Upload("tile_1.png").Errors.Count);
            Assert.IsEmpty(_server.Sent);
        }

        [TestCase(HttpStatusCode.InternalServerError)]
        [TestCase(HttpStatusCode.NotFound)]
        [TestCase(HttpStatusCode.Forbidden)]
        public void NothingIsSentWhenTheWorldsFilesCannotBeLookedUp(HttpStatusCode status)
        {
            _server.ListStatus = status;

            var outcome = Upload("logo.png");

            Assert.IsEmpty(outcome.Done);
            Assert.AreEqual(1, outcome.Errors.Count);
            Assert.IsEmpty(_server.Sent);
        }

        [Test]
        public void CapitalsOnTheWorldMakeNoDifference()
        {
            Upload("logo.png");
            _server.Files[0] = ("LOGO.png", _server.Files[0].FilesId);

            Assert.AreEqual(new[] { false }, Upload("logo.png").Done);
        }

        [Test]
        public void ARefusedUploadIsNotRemembered([Values("create", "attach")] string step)
        {
            if (step == "create") _server.CreateStatus = HttpStatusCode.BadRequest;
            else _server.AttachStatus = HttpStatusCode.BadRequest;

            var outcome = Upload("logo.png");

            Assert.IsEmpty(outcome.Done);
            Assert.AreEqual(1, outcome.Errors.Count);
            Assert.AreEqual(step == "create" ? 1 : 3, _server.Sent.Count);
            Assert.IsFalse(File.Exists(RecordsPath));
        }

        [Test]
        public void AReadOnlyRecordDoesNotFailTheUpload()
        {
            File.WriteAllText(RecordsPath, "{}");
            File.SetAttributes(RecordsPath, FileAttributes.ReadOnly);
            try
            {
                Assert.AreEqual(new[] { true }, Upload("logo.png").Done);
                Assert.AreEqual(new[] { true }, Upload("logo.png").Done);
            }
            finally
            {
                File.SetAttributes(RecordsPath, FileAttributes.Normal);
            }
        }

        [Test]
        public void AFailedSendIsNeitherAttachedNorRemembered()
        {
            _server.PutStatus = HttpStatusCode.Forbidden;

            var outcome = Upload("logo.png");

            Assert.IsEmpty(outcome.Done);
            Assert.AreEqual(1, outcome.Errors.Count);
            Assert.AreEqual(new[] { "create", "put" }, _server.Sent);
            _server.PutStatus = HttpStatusCode.OK;
            Assert.AreEqual(new[] { true }, Upload("logo.png").Done);
        }

        /// <summary>As in SqEditorUploadAttachTests: no synchronization context, so awaits don't wait for an editor frame.</summary>
        static void Pump(IEnumerator routine)
        {
            var saved = SynchronizationContext.Current;
            SynchronizationContext.SetSynchronizationContext(null);
            try
            {
                var stack = new Stack<IEnumerator>();
                stack.Push(routine);
                var deadline = DateTime.UtcNow.AddSeconds(30);
                while (stack.Count > 0)
                {
                    if (DateTime.UtcNow > deadline)
                        Assert.Fail("The upload coroutine did not finish within 30 s");
                    var top = stack.Peek();
                    if (!top.MoveNext())
                    {
                        stack.Pop();
                        continue;
                    }
                    if (top.Current is IEnumerator nested)
                    {
                        stack.Push(nested);
                        continue;
                    }
                    Thread.Sleep(1);
                }
            }
            finally
            {
                SynchronizationContext.SetSynchronizationContext(saved);
            }
        }
    }
}
