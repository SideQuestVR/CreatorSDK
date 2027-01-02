using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using BS.Security;
using BS.SDKEditor.Objects;
using NUnit.Framework;
using UnityEngine;

namespace BS.SDKEditor.Tests
{
    /// <summary>
    /// The Inventory Builder's upload, run for real against a fake transport: no network, and the saved login lives in a
    /// throwaway folder. An object is only made once every one of its files has arrived.
    /// </summary>
    public class ObjectUploadTests
    {
        const string StorageHost = "storage.test.invalid";
        const string CreatedJson = "{\"object_key\":\"0b9f5a3e-1111-4222-8333-444455556666\",\"name\":\"Lamp\",\"size_bytes\":4404019,\"images\":[\"https://cdn.test/1.png\"],\"created_at\":\"2026-12-01T10:00:00.000Z\"}";

        sealed class FakeTransport : HttpMessageHandler
        {
            /// <summary>Which PUT to storage fails, counting from 1; 0 for none.</summary>
            public int FailingPut;
            public HttpStatusCode CreateStatus = HttpStatusCode.OK;
            public string CreateBody = CreatedJson;
            public Func<string, string> Get = _ => null;
            public HttpStatusCode DeleteStatus = HttpStatusCode.NoContent;

            readonly object _gate = new object();
            readonly List<(HttpMethod Method, Uri Uri, string Body)> _requests = new List<(HttpMethod, Uri, string)>();
            int _files;
            int _puts;

            public List<(HttpMethod Method, Uri Uri, string Body)> Requests
            {
                get { lock (_gate) return _requests.ToList(); }
            }

            public List<string> CreateBodies => Requests.Where(r => r.Uri.AbsolutePath == "/v3/inventory/objects").Select(r => r.Body).ToList();

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                var host = request.RequestUri.Host;
                var path = request.RequestUri.AbsolutePath;
                var body = request.Content != null && host != StorageHost ? await request.Content.ReadAsStringAsync() : null;
                lock (_gate) _requests.Add((request.Method, request.RequestUri, body));

                if (host == "cdn.sidetestvr.com" && path == "/create-upload")
                {
                    var id = 100 + Interlocked.Increment(ref _files);
                    return Json(HttpStatusCode.OK, $"{{\"fileId\":{id},\"path\":\"file/{id}/x\",\"upload_uri\":\"https://{StorageHost}/put/{id}\",\"contentType\":\"application/octet-stream\"}}");
                }
                if (host == StorageHost)
                    return new HttpResponseMessage(Interlocked.Increment(ref _puts) == FailingPut ? HttpStatusCode.Forbidden : HttpStatusCode.OK) { Content = new StringContent("") };
                if (host == "api.sidetestvr.com" && request.Method == HttpMethod.Post && path == "/v3/inventory/objects") return Json(CreateStatus, CreateBody);
                if (host == "api.sidetestvr.com" && request.Method == HttpMethod.Get && Get(request.RequestUri.PathAndQuery) is string json) return Json(HttpStatusCode.OK, json);
                if (host == "api.sidetestvr.com" && request.Method == HttpMethod.Delete) return new HttpResponseMessage(DeleteStatus) { Content = new StringContent("") };
                return new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent("") };
            }

            static HttpResponseMessage Json(HttpStatusCode status, string json) =>
                new HttpResponseMessage(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        }

        string _dataDir;
        FakeTransport _transport;
        SqEditorAppApi _api;
        SqEditorInventoryObject _created;
        List<string> _failures;

        [SetUp]
        public void SetUp()
        {
            _dataDir = Path.Combine(Path.GetTempPath(), "ObjectUploadTests_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dataDir);
            _transport = new FakeTransport();
            _api = new SqEditorAppApi(new SqEditorAppApiConfig("test-client", _dataDir, testMode: true), new HttpClient(_transport));
            _api.UploadRetryDelay = _ => TimeSpan.Zero;
            _api.Data.Token = new SqEditorTokenInfo
            {
                AccessToken = "test-access-token",
                AccessTokenExpiresAt = DateTimeOffset.Now.AddHours(1),
                RefreshToken = "test-refresh-token",
                ClientId = "test-client",
                UserId = 1,
            };
            _created = null;
            _failures = new List<string>();
        }

        [TearDown]
        public void TearDown()
        {
            try { Directory.Delete(_dataDir, true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        void Upload(string replaces = null, Func<bool> cancelled = null)
        {
            var upload = new ObjectUpload
            {
                Name = "Lamp",
                Description = "  A lamp.  ",
                Bundle = Encoding.UTF8.GetBytes("bundle"),
                Pictures = new[] { Encoding.UTF8.GetBytes("one"), Encoding.UTF8.GetBytes("two") },
                Stats = new SqEditorInventoryStats { Triangles = 12, Materials = 1, SizeX = 0.5, RulesVersion = 1, UnityVersion = "6000.3.21f1" },
                ReplacesObjectKey = replaces,
            };
            Pump(ObjectUploader.Run(_api, upload, cancelled ?? (() => false), (title, part) => { }, created => _created = created, why => _failures.Add(why)));
        }

        [Test]
        public void Upload_SendsTheFiles_ThenMakesTheObjectWithThem()
        {
            Upload();

            Assert.IsEmpty(_failures);
            Assert.AreEqual("0b9f5a3e-1111-4222-8333-444455556666", _created.ObjectKey);
            Assert.AreEqual(4404019, _created.SizeBytes);
            var types = _transport.Requests.Where(r => r.Uri.AbsolutePath == "/create-upload").Select(r => r.Body).ToList();
            Assert.AreEqual(3, types.Count);
            StringAssert.Contains("\"type\":\"bee\"", types[0]);
            StringAssert.Contains("\"type\":\"png\"", types[1]);
            StringAssert.Contains("\"type\":\"png\"", types[2]);
            Assert.AreEqual(1, _transport.CreateBodies.Count);
            var body = _transport.CreateBodies[0];
            StringAssert.Contains("\"name\":\"Lamp\"", body);
            StringAssert.Contains("\"description\":\"A lamp.\"", body);
            StringAssert.Contains("\"bundle_files_id\":101", body);
            StringAssert.Contains("\"image_files_ids\":[102,103]", body);
            StringAssert.Contains("\"platforms\":[1,4]", body);
            StringAssert.Contains("\"triangles\":12", body);
            StringAssert.Contains("\"rules_version\":1", body);
            StringAssert.DoesNotContain("replaces_object_key", body);
            Assert.AreEqual("/v3/inventory/objects", _transport.Requests.Last().Uri.AbsolutePath, "the object was made before the last file was sent");
        }

        [Test]
        public void Upload_ToReplace_SaysWhichOne()
        {
            Upload("11111111-2222-4333-8444-555555555555");

            StringAssert.Contains("\"replaces_object_key\":\"11111111-2222-4333-8444-555555555555\"", _transport.CreateBodies.Single());
        }

        [TestCase(1, "The object")]
        [TestCase(2, "Picture 1")]
        [TestCase(3, "Picture 2")]
        public void Upload_WhenAFileDoesNotArrive_MakesNoObject(int failingPut, string what)
        {
            _transport.FailingPut = failingPut;

            Upload();

            Assert.IsNull(_created);
            Assert.IsEmpty(_transport.CreateBodies, "an object was made of files that never arrived");
            Assert.AreEqual(1, _failures.Count);
            StringAssert.StartsWith(what + " didn't upload:", _failures[0]);
            StringAssert.EndsWith("Nothing was added to your inventory.", _failures[0]);
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(3)]
        public void Upload_Cancelled_StopsAtTheNextStep(int afterSteps)
        {
            var asked = 0;

            Upload(cancelled: () => asked++ >= afterSteps);

            Assert.IsNull(_created);
            Assert.IsEmpty(_transport.CreateBodies);
            Assert.AreEqual(afterSteps, _transport.Requests.Count(r => r.Uri.Host == StorageHost), "files sent before it stopped");
            Assert.AreEqual("Cancelled. Nothing was added to your inventory.", _failures.Single());
        }

        [Test]
        public void Upload_WhenTheInventoryIsFull_SaysTheNumbers()
        {
            _transport.CreateStatus = HttpStatusCode.Forbidden;
            _transport.CreateBody = "{\"type\":\"INVENTORY_FULL\",\"title\":\"Inventory Full\",\"detail\":\"Not enough storage left in your inventory\",\"extra_data\":{\"used_bytes\":47185920,\"limit_bytes\":52428800,\"needed_bytes\":10485760}}";

            Upload();

            Assert.AreEqual("It doesn't fit in your inventory: it needs 10 MB, and 5 MB of your 50 MB is left. Remove something first.", _failures.Single());
        }

        [TestCase(HttpStatusCode.Forbidden, "{\"type\":\"AUTHORIZATION_ERROR\",\"detail\":\"Inventories aren't available yet\"}", "Inventories aren't available yet")]
        [TestCase(HttpStatusCode.Forbidden, "Forbidden", "Your sign-in is from before inventories. Sign out, then sign in again.")]
        [TestCase(HttpStatusCode.Forbidden, "{\"type\":\"INVENTORY_FULL\"}", "It doesn't fit in your inventory. Remove something first.")]
        [TestCase(HttpStatusCode.BadRequest, "{\"type\":\"INVALID\",\"detail\":\"That name isn't allowed\"}", "SideQuest didn't accept it: That name isn't allowed")]
        [TestCase(HttpStatusCode.BadRequest, "not json {", "SideQuest didn't accept it.")]
        [TestCase((HttpStatusCode)420, "{\"type\":\"CALM_DOWN\",\"detail\":\"You are uploading objects too quickly. Try again later.\"}", "You are uploading objects too quickly. Try again later.")]
        [TestCase((HttpStatusCode)420, "", "You are uploading objects too quickly. Try again later.")]
        [TestCase(HttpStatusCode.NotFound, "{\"type\":\"NOT_FOUND\",\"detail\":\"The object to replace isn't one of yours\"}", "The object to replace isn't one of yours")]
        [TestCase(HttpStatusCode.InternalServerError, "<html>", "SideQuest had a problem (500). Try again in a little while.")]
        public void Upload_WhenRefused_SaysWhyInPlainWords(HttpStatusCode status, string body, string expected)
        {
            _transport.CreateStatus = status;
            _transport.CreateBody = body;

            Upload();

            Assert.IsNull(_created);
            Assert.AreEqual(expected, _failures.Single());
        }

        [Test]
        public void ListInventory_ReadsEveryPage()
        {
            var asked = new List<string>();
            _transport.Get = path =>
            {
                asked.Add(path);
                return path.EndsWith("skip=0")
                    ? "{\"items\":[{\"object\":{\"object_key\":\"a\",\"name\":\"A\",\"size_bytes\":1},\"is_mine\":true},{\"object\":null}],\"has_more\":true}"
                    : "{\"items\":[{\"object\":{\"object_key\":\"b\",\"name\":\"B\",\"size_bytes\":2,\"creator\":{\"users_id\":9,\"name\":\"Bo\"}},\"is_mine\":false}],\"has_more\":false}";
            };
            List<SqEditorInventoryEntry> entries = null;

            Pump(_api.ListInventory(found => entries = found, e => Assert.Fail(e.Message)));

            CollectionAssert.AreEqual(new[] { "/v3/users/me/inventory?limit=100&skip=0", "/v3/users/me/inventory?limit=100&skip=2" }, asked);
            CollectionAssert.AreEqual(new[] { "a", "b" }, entries.Select(entry => entry.Object.ObjectKey).ToArray());
            Assert.AreEqual("Bo", entries[1].Object.Creator.Name);
        }

        [Test]
        public void GetInventoryStorage_ReadsTheNumbers()
        {
            _transport.Get = path => path == "/v3/users/me/inventory/storage"
                ? "{\"used_bytes\":5,\"limit_bytes\":52428800,\"object_count\":1,\"max_objects\":200,\"max_object_bytes\":100000000,\"level\":1,\"next_level_limit_bytes\":61865984,\"enabled\":true,\"scripts_enabled\":false}"
                : null;
            SqEditorInventoryStorage storage = null;

            Pump(_api.GetInventoryStorage(found => storage = found, e => Assert.Fail(e.Message)));

            Assert.AreEqual(52428800, storage.LimitBytes);
            Assert.AreEqual(61865984, storage.NextLevelLimitBytes);
            Assert.AreEqual(ObjectAccount.Ready, ObjectUploadLogic.Account(storage, null));
        }

        [Test]
        public void RemoveInventoryObject_DeletesTheLink_AndSendsNoBody()
        {
            var done = 0;

            Pump(_api.RemoveInventoryObject("0b9f5a3e-1111-4222-8333-444455556666", () => done++, e => Assert.Fail(e.Message)));

            Assert.AreEqual(1, done);
            var request = _transport.Requests.Single();
            Assert.AreEqual(HttpMethod.Delete, request.Method);
            Assert.AreEqual("/v3/users/me/inventory/0b9f5a3e-1111-4222-8333-444455556666", request.Uri.AbsolutePath);
            Assert.IsNull(request.Body, "the API refuses a JSON body that isn't an object");
        }

        // As SqEditorUploadAttachTests: a finished nested routine resumes its parent at once, and the synchronization
        // context is cleared so awaits don't wait for an editor frame.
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
                    if (DateTime.UtcNow > deadline) Assert.Fail("The coroutine did not finish within 30 s");
                    var top = stack.Peek();
                    if (!top.MoveNext()) stack.Pop();
                    else if (top.Current is IEnumerator nested) stack.Push(nested);
                    else Thread.Sleep(1);
                }
            }
            finally
            {
                SynchronizationContext.SetSynchronizationContext(saved);
            }
        }
    }

    /// <summary>What the Inventory Builder decides: whether an object fits, what to ask, and which object a prefab was.</summary>
    public class ObjectUploadLogicTests
    {
        const long MB = 1048576;
        const string Key = "0b9f5a3e-1111-4222-8333-444455556666";

        static SqEditorInventoryStorage Storage(long used = 0, long limit = 50 * MB, int count = 0, int max = 200) => new SqEditorInventoryStorage
        {
            UsedBytes = used,
            LimitBytes = limit,
            ObjectCount = count,
            MaxObjects = max,
            MaxObjectBytes = 100000000,
            Level = 1,
            NextLevelLimitBytes = 59 * MB,
            Enabled = true,
        };

        static SqEditorInventoryEntry Entry(string key = Key, long size = 10 * MB, bool mine = true) => new SqEditorInventoryEntry
        {
            IsMine = mine,
            Object = new SqEditorInventoryObject { ObjectKey = key, Name = "Old lamp", SizeBytes = size, CreatedAt = new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero) },
        };

        [Test]
        public void Plan_NewAndFits_JustUploads()
        {
            var plan = ObjectUploadLogic.Plan("Lamp", 10 * MB, Storage(used: 40 * MB, count: 4), null);

            Assert.IsNull(plan.Refusal);
            Assert.IsNull(plan.Question);
            Assert.IsTrue(plan.CanKeepBoth);
            Assert.IsFalse(plan.CanReplace);
        }

        [Test]
        public void Plan_OneByteTooMany_IsRefusedWithTheNumbers()
        {
            var plan = ObjectUploadLogic.Plan("Lamp", 10 * MB + 1, Storage(used: 40 * MB, count: 4), null);

            StringAssert.Contains("\"Lamp\" came to 10 MB, and you have 10 MB left of 50 MB.", plan.Refusal);
            StringAssert.Contains("It needs 1 byte more.", plan.Refusal);
            StringAssert.Contains("It would fit at level 2 (59 MB).", plan.Refusal);
        }

        [Test]
        public void Plan_OverTheLargestObject_IsRefusedWhateverTheRoom()
        {
            var plan = ObjectUploadLogic.Plan("Lamp", 100000001, Storage(limit: 512 * MB), null);

            StringAssert.Contains("One object may be at most 95.3 MB.", plan.Refusal);
            Assert.IsNull(ObjectUploadLogic.Plan("Lamp", 100000000, Storage(limit: 512 * MB), null).Refusal);
        }

        [Test]
        public void Plan_AnUpdateWithRoomForBoth_AsksWithBothSizes()
        {
            var plan = ObjectUploadLogic.Plan("Lamp", 12 * MB, Storage(used: 10 * MB, count: 1), Entry());

            Assert.IsNull(plan.Refusal);
            Assert.IsTrue(plan.CanReplace);
            Assert.IsTrue(plan.CanKeepBoth);
            StringAssert.Contains("\"Old lamp\" in your inventory (10 MB, uploaded " + ObjectUploadLogic.FormatDate(Entry().Object.CreatedAt.Value) + ")", plan.Question);
            StringAssert.Contains("The new one is 12 MB.", plan.Question);
            StringAssert.Contains("Everyone who saved the old one keeps it", plan.Question);
        }

        [Test]
        public void Plan_AnUpdateThatOnlyFitsInItsPlace_OffersOnlyThat()
        {
            var plan = ObjectUploadLogic.Plan("Lamp", 12 * MB, Storage(used: 45 * MB, count: 3), Entry());

            Assert.IsNull(plan.Refusal);
            Assert.IsTrue(plan.CanReplace, "the old one's 10 MB come free first");
            Assert.IsFalse(plan.CanKeepBoth);
            StringAssert.Contains("There isn't room to keep both: you have 5 MB left.", plan.Question);
        }

        [Test]
        public void Plan_AnUpdateThatFitsNowhere_IsRefusedCountingTheOldOnesRoom()
        {
            var plan = ObjectUploadLogic.Plan("Lamp", 20 * MB, Storage(used: 45 * MB, count: 3), Entry());

            StringAssert.Contains("you have 15 MB left of 50 MB, counting the 10 MB of the one it would replace.", plan.Refusal);
            StringAssert.Contains("It needs 5 MB more.", plan.Refusal);
        }

        [Test]
        public void Plan_WithEveryPlaceTaken_OnlyReplaces()
        {
            var storage = Storage(used: 10 * MB, count: 200, max: 200);

            StringAssert.Contains("it holds 200 objects, and the most is 200", ObjectUploadLogic.Plan("Lamp", MB, storage, null).Refusal);
            var update = ObjectUploadLogic.Plan("Lamp", MB, storage, Entry());
            Assert.IsTrue(update.CanReplace);
            Assert.IsFalse(update.CanKeepBoth);
        }

        [Test]
        public void FindMine_IgnoresSavedCopies_AndObjectsThatAreGone()
        {
            var entries = new[] { Entry("other"), Entry(mine: false) };

            Assert.IsNull(ObjectUploadLogic.FindMine(entries, Key), "a copy of someone else's isn't mine to replace");
            Assert.IsNull(ObjectUploadLogic.FindMine(new SqEditorInventoryEntry[0], Key));
            Assert.IsNull(ObjectUploadLogic.FindMine(entries, null));
            Assert.AreEqual(Key, ObjectUploadLogic.FindMine(new[] { Entry("other"), Entry() }, Key.ToUpperInvariant()).Object.ObjectKey);
        }

        [Test]
        public void Account_TellsAnOldSignInFromAnAccountWithoutInventories()
        {
            SqEditorApiException Refused(int code, string body) => new SqEditorApiAuthException(code, "refused") { ResponseBody = body };

            Assert.AreEqual(ObjectAccount.Ready, ObjectUploadLogic.Account(Storage(), null));
            Assert.AreEqual(ObjectAccount.NotAvailable, ObjectUploadLogic.Account(new SqEditorInventoryStorage { Enabled = false }, null));
            Assert.AreEqual(ObjectAccount.SignInAgain, ObjectUploadLogic.Account(null, Refused(403, "Forbidden")));
            Assert.AreEqual(ObjectAccount.NotAvailable, ObjectUploadLogic.Account(null, Refused(403, "{\"type\":\"AUTHORIZATION_ERROR\"}")));
            Assert.AreEqual(ObjectAccount.NotAvailable, ObjectUploadLogic.Account(null, Refused(404, "")));
            Assert.AreEqual(ObjectAccount.Unknown, ObjectUploadLogic.Account(null, Refused(500, "")));
            Assert.AreEqual(ObjectAccount.Unknown, ObjectUploadLogic.Account(null, new SqEditorApiNetworkException("offline")));
        }

        [Test]
        public void Checks_OnlyErrorsBlock_AndGraphsAreOnlyMentioned()
        {
            var summary = new BundleObjectRules.Summary { HasGraphs = true };
            var none = new string[0];

            var fine = ObjectUploadLogic.Checks(none, new[] { "heavy" }, summary, true, false);
            Assert.IsFalse(ObjectUploadLogic.Blocks(fine));
            Assert.IsTrue(fine.Any(check => check.Severity == ObjectCheckSeverity.Info && check.Text.StartsWith("Its scripts run on your own copy")));
            Assert.IsTrue(fine.Any(check => check.Severity == ObjectCheckSeverity.Info && check.Text.StartsWith("It has no collider")));
            Assert.AreEqual("Ready to build, with 1 warning.", ObjectUploadLogic.ChecksSummary(fine));

            var blocked = ObjectUploadLogic.Checks(new[] { "Camera can't be in an object." }, none, summary, true, false);
            Assert.IsTrue(ObjectUploadLogic.Blocks(blocked));
            Assert.AreEqual(ObjectCheckSeverity.Error, blocked[0].Severity);
            Assert.AreEqual("1 problem to fix before it can be built.", ObjectUploadLogic.ChecksSummary(blocked));
        }

        [Test]
        public void AttachmentProblems_AreAboutMoreThanThree_NotCountingASeat()
        {
            var root = new GameObject("Outfit");
            try
            {
                void Part(string name)
                {
                    var part = new GameObject(name);
                    part.transform.SetParent(root.transform);
                    part.AddComponent<BSAttachedObject>();
                }
                var chair = new GameObject("Chair");
                chair.transform.SetParent(root.transform);
                chair.AddComponent<BSSeat>();
                foreach (var name in new[] { "Hat", "Left glove", "Right glove" }) Part(name);
                Assert.IsEmpty(ObjectUploadLogic.AttachmentProblems(root));

                Part("Belt");
                CollectionAssert.AreEqual(new[] { "It has 4 Attached Objects; objects may have up to 3." }, ObjectUploadLogic.AttachmentProblems(root));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void ScriptProblems_AreListedUpToAFew()
        {
            Assert.IsEmpty(ObjectUploadLogic.ScriptProblems(new string[0]));
            CollectionAssert.AreEqual(new[] { "Its scripts use something objects can't: UnityEngine.Transform.parent(Get) (Lamp/Switch)." },
                ObjectUploadLogic.ScriptProblems(new[] { "UnityEngine.Transform.parent(Get) (Lamp/Switch)" }));

            var many = ObjectUploadLogic.ScriptProblems(Enumerable.Range(0, 13).Select(i => "node " + i).ToList()).ToList();
            Assert.AreEqual(ObjectUploadLogic.MaxScriptProblems + 1, many.Count);
            Assert.AreEqual("Its scripts use 3 more things objects can't.", many.Last());
        }

        [Test]
        public void Request_KeepsWithinTheLimits()
        {
            var request = ObjectUploadLogic.Request("  " + new string('n', 100), "   ", 1, new long[] { 2 }, null, "");

            Assert.AreEqual(80, request.Name.Length);
            Assert.IsNull(request.Description);
            Assert.IsNull(request.ReplacesObjectKey);
            Assert.AreEqual(500, ObjectUploadLogic.Request("n", new string('d', 600), 1, new long[] { 2 }, null, null).Description.Length);
            Assert.AreEqual(79, ObjectUploadLogic.CleanName(new string('n', 79) + "\U0001F4A1").Length, "half an emoji was kept");
        }

        [Test]
        public void StatsFor_StampsTheRulesVersion_AndNeverSendsNaN()
        {
            var summary = new BundleObjectRules.Summary { Triangles = 7, Materials = 2, Bounds = new Bounds(Vector3.zero, new Vector3(float.NaN, 1.23456f, 2f)) };

            var stats = ObjectUploadLogic.StatsFor(summary, "6000.3.21f1", "4.0.35");

            Assert.AreEqual(BundleObjectRules.Version, stats.RulesVersion);
            Assert.AreEqual(0d, stats.SizeX);
            Assert.AreEqual(1.235d, stats.SizeY, 1e-9);
            Assert.AreEqual(7, stats.Triangles);
        }

        [TestCase(0L, "0 bytes")]
        [TestCase(1L, "1 byte")]
        [TestCase(2048L, "2 KB")]
        [TestCase(52428800L, "50 MB")]
        [TestCase(4404019L, "4.2 MB")]
        public void FormatBytes_CountsAsStorageDoes(long bytes, string expected) => Assert.AreEqual(expected, ObjectUploadLogic.FormatBytes(bytes));

        [Test]
        public void StorageText_SaysWhatTheNextLevelHolds()
        {
            var storage = Storage(used: 12 * MB);
            Assert.AreEqual("12 MB of 50 MB used (level 1). Level 2 holds 59 MB.", ObjectUploadLogic.StorageText(storage));
            Assert.AreEqual(0.24f, ObjectUploadLogic.StorageFraction(storage), 1e-4f);
            Assert.AreEqual(1f, ObjectUploadLogic.StorageFraction(storage, 400 * MB));
            storage.NextLevelLimitBytes = null;
            Assert.AreEqual("12 MB of 50 MB used (level 1).", ObjectUploadLogic.StorageText(storage));
        }

        // ---------------------------------------------------------- the mapping file

        static void WithFile(string content, Action<string> test)
        {
            var path = Path.Combine(Path.GetTempPath(), "ObjectMappings_" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                if (content != null) File.WriteAllText(path, content);
                test(path);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Test]
        public void Mappings_AreKeptInTheProject_BothWaysRound() => WithFile(null, path =>
        {
            Assert.IsNull(ObjectMappings.Load(path).KeyFor("guid-a"));
            ObjectMappings.Load(path).Set("guid-a", "key-1");
            ObjectMappings.Load(path).Set("guid-b", "key-2");
            ObjectMappings.Load(path).Set("guid-a", "key-3");

            var mappings = ObjectMappings.Load(path);
            Assert.AreEqual("key-3", mappings.KeyFor("guid-a"), "the last upload of a prefab is the one to replace");
            Assert.AreEqual("guid-b", mappings.PrefabFor("KEY-2"));
            Assert.IsNull(mappings.PrefabFor("key-1"));
            Assert.IsNull(mappings.KeyFor(""));
            Assert.IsNull(mappings.KeyFor(null));
        });

        [TestCase("")]
        [TestCase("{")]
        [TestCase("[]")]
        [TestCase("null")]
        [TestCase("{\"objects\":[1,2]}")]
        [TestCase("{\"objects\":{\"guid-a\":{\"nested\":1},\"guid-b\":7,\"guid-c\":\"\"}}")]
        [TestCase("<<<<<<< HEAD\n{\"objects\":{}}\n=======")]
        public void Mappings_UnreadableFile_OffersNothing_AndCanBeWrittenAgain(string content) => WithFile(content, path =>
        {
            Assert.IsNull(ObjectMappings.Load(path).KeyFor("guid-a"));
            Assert.IsNull(ObjectMappings.Load(path).KeyFor("guid-b"));
            Assert.IsNull(ObjectMappings.Load(path).KeyFor("guid-c"));

            ObjectMappings.Load(path).Set("guid-a", "key-1");
            Assert.AreEqual("key-1", ObjectMappings.Load(path).KeyFor("guid-a"));
        });
    }
}
