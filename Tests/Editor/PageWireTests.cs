using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Serialization;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using BS.Utilities.Async;
using NUnit.Framework;
using Unity.VisualScripting;
using UnityEngine;
using UnityEngine.TestTools;

namespace BS.SDKEditor.Tests
{
    /// <summary>
    /// The string bus as the page sees it: script assets (asset.ts sends CREATE_ASSET and DESTROY_ASSET without a request
    /// id, and waits on !al! and !af!), the free text fields, and the order the page and graphs hear an event in. The
    /// literal messages here are the ones Injection~/test/wire/page-wire.test.mjs feeds or expects on the page, so the
    /// two suites hold the same contract from each end. Get's cache stands in for a download. The link has no pipe here,
    /// so Send buffers into its private `messages` list.
    /// </summary>
    public class PageWireTests
    {
        const string P = MessageDelimiters.PRIMARY;
        const string S = MessageDelimiters.SECONDARY;
        const string Id = "asset_Texture2D_0001";
        const string Url = "https://cdn.example/a.png";

        static readonly FieldInfo SceneInstance = typeof(BSScene).GetField("_instance", BindingFlags.Static | BindingFlags.NonPublic);
        static readonly FieldInfo RegistryInstance = typeof(BSAssetRegistry).GetField("_instance", BindingFlags.Static | BindingFlags.NonPublic);

        static ConcurrentDictionary<string, UnityEngine.Object> Cache =>
            (ConcurrentDictionary<string, UnityEngine.Object>)typeof(Get).GetField("objectCache", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);

        static Dictionary<string, Task<Texture2D>> Downloads =>
            (Dictionary<string, Task<Texture2D>>)typeof(Get).GetField("textureDownloads", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);

        GameObject _go;
        GameObject _registryGo;
        BSLink _link;
        BSAssetRegistry _registry;
        List<string> _sent;
        object _previousScene, _previousRegistry;
        readonly List<UnityEngine.Object> _created = new List<UnityEngine.Object>();
        readonly List<string> _seeded = new List<string>();

        // UnityMainThreadTaskScheduler.Default is shared by every test: parked here so RunQueued runs this test's work only.
        List<object> _parked;

        static object SchedulerQueue() => typeof(UnityMainThreadTaskScheduler)
            .GetField("tasks", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(UnityMainThreadTaskScheduler.Default);

        static List<object> TakeAll(object queue)
        {
            var tryDequeue = queue.GetType().GetMethod("TryDequeue");
            var items = new List<object>();
            var args = new object[1];
            while ((bool)tryDequeue.Invoke(queue, args)) { items.Add(args[0]); args[0] = null; }
            return items;
        }

        static void RunQueued()
        {
            for (int pass = 0; pass < 100 && UnityMainThreadTaskScheduler.Default.QueuedCount > 0; pass++)
                UnityMainThreadTaskScheduler.Default.RunPass();
        }

        [SetUp]
        public void SetUp()
        {
            _parked = TakeAll(SchedulerQueue());

            _go = new GameObject("PageWireTests");
            _go.SetActive(false); // no Awake/Start
            _link = _go.AddComponent<BSLink>();
            _link.scene = (BSScene)FormatterServices.GetUninitializedObject(typeof(BSScene));
            _link.scene.link = _link;
            _link.scene.events = new BSSceneEvents();
            _link.scene.data = new DataBridge();
            _link.scene.state = SceneState.SCENE_START;
            typeof(BSScene).GetField("banterComponents", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(_link.scene, new ConcurrentDictionary<int, BSComponent>());
            _sent = (List<string>)typeof(BSLink).GetField("messages", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(_link);
            _previousScene = SceneInstance.GetValue(null);
            SceneInstance.SetValue(null, _link.scene);

            // Instance would make its own, which DontDestroyOnLoad refuses in Edit Mode.
            _registryGo = new GameObject("BSAssetRegistry");
            _registryGo.SetActive(false);
            _registry = _registryGo.AddComponent<BSAssetRegistry>();
            _previousRegistry = RegistryInstance.GetValue(null);
            RegistryInstance.SetValue(null, _registry);
        }

        [TearDown]
        public void TearDown()
        {
            SceneInstance.SetValue(null, _previousScene);
            RegistryInstance.SetValue(null, _previousRegistry);
            foreach (var url in _seeded) Cache.TryRemove(url, out _);
            _seeded.Clear();
            foreach (var created in _created) UnityEngine.Object.DestroyImmediate(created);
            _created.Clear();
            UnityEngine.Object.DestroyImmediate(_registryGo);
            UnityEngine.Object.DestroyImmediate(_go);

            var queue = SchedulerQueue();
            TakeAll(queue);
            var enqueue = queue.GetType().GetMethod("Enqueue");
            foreach (var item in _parked) enqueue.Invoke(queue, new[] { item });
        }

        T Made<T>(T created) where T : UnityEngine.Object
        {
            _created.Add(created);
            return created;
        }

        Texture2D Cached(string url)
        {
            var texture = Made(new Texture2D(2, 2));
            Cache[url] = texture;
            _seeded.Add(url);
            return texture;
        }

        void Handle(string message) =>
            typeof(BSLink).GetMethod("HandleMessage", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(_link, new object[] { message });

        /// <summary>A command as the page sends it, with no request id, and the work it queued.</summary>
        void FromPage(string command, string data)
        {
            Handle(command + P + data);
            RunQueued();
        }

        static string Request(int id, string command, string data) =>
            APICommands.REQUEST_ID + MessageDelimiters.REQUEST_ID + id + P + command + P + data;

        static string CreateMessage(string id, int type, string url, string tag = "") => id + S + type + S + url + S + tag;

        // ---------------------------------------------------------------------------------------------- script assets

        [Test]
        public void ATexture_IsStoredUnderThePagesId_AndThePageHearsItLoaded()
        {
            var texture = Cached(Url);
            string registered = null;
            _registry.OnAssetRegistered += (id, type) => registered = id;

            FromPage(APICommands.CREATE_ASSET, CreateMessage(Id, (int)AssetType.Texture2D, Url, "hero"));

            Assert.AreSame(texture, _registry.GetAsset<Texture2D>(Id));
            Assert.AreEqual(Id, registered, "BSMaterial follows the id through this event");
            var metadata = _registry.GetMetadata(Id).Value;
            Assert.IsTrue(metadata.loaded);
            Assert.AreEqual(Url, metadata.url);
            Assert.AreEqual("hero", metadata.tag);
            Assert.AreSame(texture, _registry.FindAssetByUrl(Url));
            CollectionAssert.AreEqual(new[]
            {
                "!ar!" + P + Id + S + "0" + S + Url + S + "0" + S + "hero",
                "!al!" + P + Id + S + "16",
            }, _sent);
        }

        [Test]
        public void AnAudioClip_IsStoredUnderThePagesId()
        {
            const string id = "asset_Texture2D_0002", url = "https://cdn.example/a.ogg";
            var clip = Made(AudioClip.Create("clip", 100, 1, 1000, false));
            Cache[url] = clip;
            _seeded.Add(url);

            FromPage(APICommands.CREATE_ASSET, CreateMessage(id, (int)AssetType.AudioClip, url));

            Assert.AreSame(clip, _registry.GetAsset<AudioClip>(id));
            Assert.IsTrue(_registry.GetMetadata(id).Value.loaded);
        }

        [Test]
        public void AMaterial_IsStoredUnderThePagesId()
        {
            const string id = "asset_Material_0001";
            FromPage(APICommands.CREATE_ASSET, CreateMessage(id, (int)AssetType.Material, ""));
            var material = _registry.GetAsset<Material>(id);
            Assert.IsNotNull(material);
            Made(material);
            Assert.IsTrue(_registry.GetMetadata(id).Value.loaded);
        }

        [Test]
        public void AUrlAndTagWithADelimiter_AreDecoded()
        {
            var url = "https://cdn.example/a" + S + "b.png";
            var texture = Cached(url);
            FromPage(APICommands.CREATE_ASSET, Id + S + "0" + S + "\"https://cdn.example/a\\u00a7b.png\"" + S + "\"x\\u00a7y\"");
            Assert.AreSame(texture, _registry.GetAsset<Texture2D>(Id));
            Assert.AreEqual(url, _registry.GetMetadata(Id).Value.url);
            Assert.AreEqual("x" + S + "y", _registry.GetMetadata(Id).Value.tag);
        }

        [Test]
        public void AMesh_IsRefusedInWordsThePageCanShow()
        {
            const string id = "asset_Texture2D_0003";
            FromPage(APICommands.CREATE_ASSET, CreateMessage(id, (int)AssetType.Mesh, "https://cdn.example/a.glb"));
            CollectionAssert.AreEqual(new[] { "!af!" + P + id + S + "Mesh assets can't be created from a script" }, _sent);
            Assert.IsFalse(_registry.GetMetadata(id).HasValue);
        }

        [Test]
        public void AFailureWithADelimiter_StaysOneField()
        {
            _registry.MarkAssetFailed(Id, "bad " + S + " url");
            CollectionAssert.AreEqual(new[] { "!af!" + P + Id + S + "\"bad \\u00a7 url\"" }, _sent);
        }

        [Test]
        public void ATextureWithNoUrl_Fails()
        {
            FromPage(APICommands.CREATE_ASSET, CreateMessage(Id, (int)AssetType.Texture2D, ""));
            CollectionAssert.AreEqual(new[] { "!af!" + P + Id + S + "No URL provided" }, _sent);
        }

        [Test]
        public void AMalformedCreate_FailsForItsId()
        {
            FromPage(APICommands.CREATE_ASSET, Id);
            CollectionAssert.AreEqual(new[] { "!af!" + P + Id + S + "Invalid CREATE_ASSET message" }, _sent);

            _sent.Clear();
            FromPage(APICommands.CREATE_ASSET, Id + S + "not a number");
            Assert.AreEqual(1, _sent.Count);
            StringAssert.StartsWith("!af!" + P + Id + S, _sent[0]);
        }

        [Test]
        public void AsARequest_ItIsStillAnswered()
        {
            Handle(Request(5, APICommands.CREATE_ASSET, CreateMessage(Id, (int)AssetType.Mesh, "https://cdn.example/a.glb")));
            CollectionAssert.Contains(_sent, APICommands.REQUEST_ID + MessageDelimiters.REQUEST_ID + 5);

            _sent.Clear();
            Handle(Request(6, APICommands.CREATE_ASSET, Id + S + "not a number"));
            Assert.AreEqual(2, _sent.Count, "the failure, and the reply");
            StringAssert.StartsWith(APICommands.REQUEST_ID + MessageDelimiters.REQUEST_ID + 6 + P + APICommands.REQUEST_ERROR, _sent[1]);

            _sent.Clear();
            Handle(Request(7, APICommands.DESTROY_ASSET, Id));
            CollectionAssert.AreEqual(new[] { APICommands.REQUEST_ID + MessageDelimiters.REQUEST_ID + 7 }, _sent);
        }

        [Test]
        public void Destroy_UnregistersAndLeavesTheSharedObjectAlone()
        {
            var texture = Cached(Url);
            FromPage(APICommands.CREATE_ASSET, CreateMessage(Id, (int)AssetType.Texture2D, Url));
            _sent.Clear();

            FromPage(APICommands.DESTROY_ASSET, Id);

            Assert.IsFalse(_registry.GetMetadata(Id).HasValue);
            Assert.IsTrue(texture != null, "Get's cache owns it, and other assets may share it");
            CollectionAssert.AreEqual(new[] { "!ad!" + P + Id }, _sent);
        }

        [Test]
        public void Destroy_OnlyReachesThePagesOwnAssets()
        {
            var texture = Made(new Texture2D(2, 2));
            _registry.SetAsset(BSLink.WORLD_BROWSER_TEXTURE, texture, AssetType.Texture2D, "browser:world");

            FromPage(APICommands.DESTROY_ASSET, BSLink.WORLD_BROWSER_TEXTURE);
            Assert.AreSame(texture, _registry.GetAsset<Texture2D>(BSLink.WORLD_BROWSER_TEXTURE));

            FromPage(APICommands.CREATE_ASSET, CreateMessage(BSLink.WORLD_BROWSER_TEXTURE, 999, ""));
            FromPage(APICommands.DESTROY_ASSET, BSLink.WORLD_BROWSER_TEXTURE);
            Assert.AreSame(texture, _registry.GetAsset<Texture2D>(BSLink.WORLD_BROWSER_TEXTURE), "creating under an id doesn't make it the page's");
        }

        // Without a SynchronizationContext the load's continuation runs inside SetResult, so this needs no frames.
        void WhileTheTextureLoads(Action meanwhile, Texture2D result)
        {
            var context = SynchronizationContext.Current;
            SynchronizationContext.SetSynchronizationContext(null);
            var download = new TaskCompletionSource<Texture2D>();
            Downloads[Url] = download.Task;
            try
            {
                FromPage(APICommands.CREATE_ASSET, CreateMessage(Id, (int)AssetType.Texture2D, Url));
                meanwhile();
                download.SetResult(result);
            }
            finally
            {
                Downloads.Remove(Url);
                SynchronizationContext.SetSynchronizationContext(context);
            }
        }

        [Test]
        public void ALoadThatFinishes_IsStored()
        {
            var texture = Made(new Texture2D(2, 2));
            WhileTheTextureLoads(() => Assert.IsEmpty(_sent), texture);
            Assert.AreSame(texture, _registry.GetAsset<Texture2D>(Id));
        }

        [Test]
        public void AnAssetDestroyedWhileLoading_IsNotStored()
        {
            WhileTheTextureLoads(() => FromPage(APICommands.DESTROY_ASSET, Id), Made(new Texture2D(2, 2)));
            Assert.IsFalse(_registry.GetMetadata(Id).HasValue);
            Assert.IsEmpty(_sent);
        }

        void WireStart() => typeof(BSLink).GetMethod("Start", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(_link, null);

        [Test]
        public void AnAssetWhosePageWentWhileLoading_IsNotStored()
        {
            WireStart();
            WhileTheTextureLoads(() => _link.scene.events.OnLoad.Invoke(), Made(new Texture2D(2, 2)));
            Assert.IsFalse(_registry.GetMetadata(Id).HasValue);
        }

        [Test]
        public void APagesAssets_LeaveWithIt_AndTheNextPagesStay()
        {
            const string nextId = "asset_Texture2D_0004";
            WireStart();
            Cached(Url);
            FromPage(APICommands.CREATE_ASSET, CreateMessage(Id, (int)AssetType.Texture2D, Url));

            // BSScene.OnLoad queues its reset, and the next document's ops come behind it.
            UnityMainThreadTaskScheduler.Default.Enqueue(() => _link.scene.events.OnLoad.Invoke());
            Handle(APICommands.CREATE_ASSET + P + CreateMessage(nextId, (int)AssetType.Texture2D, Url));
            RunQueued();

            Assert.IsFalse(_registry.GetMetadata(Id).HasValue);
            Assert.IsTrue(_registry.GetMetadata(nextId).HasValue);
        }

        // --------------------------------------------------------------------------------------- page to Unity fields

        [Test]
        public void SpaceProps_DecodeKeysAndValues()
        {
            var got = new List<string>();
            _link.scene.events.OnPublicSpaceStateChanged.AddListener((key, value) => got.Add(key + "=" + value));
            _link.scene.events.OnProtectedSpaceStateChanged.AddListener((key, value) => got.Add("protected " + key + "=" + value));

            Handle(APICommands.SET_PUBLIC_SPACE_PROPS + P + "a|b" + S + "with space|{\"json\":1}");
            Handle(APICommands.SET_PUBLIC_SPACE_PROPS + P + "\"k\\u007c1\"|\"a\\u007cb\\u00a7c\"" + S + "quoted|\"\\\"x\\\"\"");
            Handle(APICommands.SET_PROTECTED_SPACE_PROPS + P + "a|\"b\\u00b6\"");

            CollectionAssert.AreEqual(new[]
            {
                "a=b", "with space={\"json\":1}",
                "k|1=a|b" + S + "c", "quoted=\"x\"",
                "protected a=b" + P,
            }, got);
        }

        [Test]
        public void ARawPropWithAStrayPipe_IsStillRefused()
        {
            LogAssert.Expect(LogType.Error, new Regex("Invalid prop"));
            Handle(APICommands.SET_PUBLIC_SPACE_PROPS + P + "a|b|c");
        }

        [Test]
        public void DeepLink_DecodesTheAppIdAndLeavesTheMessageAlone()
        {
            var got = new List<string>();
            _link.scene.events.OnDeepLink.AddListener((app, message) => got.Add(app + "=" + message));

            Handle(Request(BSLink.NoReplyRequestId, APICommands.DEEP_LINK, "1234" + P + "hello"));
            Handle(Request(BSLink.NoReplyRequestId, APICommands.DEEP_LINK, "\"12\\u00b634\"" + P + "hi|" + S + P + "there"));

            CollectionAssert.AreEqual(new[] { "1234=hello", "12" + P + "34=hi|" + S + P + "there" }, got);
        }

        [Test]
        public void ShowToast_RaisesOnToastWithTheDecodedMessage()
        {
            var got = new List<string>();
            _link.scene.events.OnToast.AddListener((message, timeoutMs, delayMs, color) =>
                got.Add(string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0}={1},{2},{3},{4},{5},{6}",
                    message, timeoutMs, delayMs, color.r, color.g, color.b, color.a)));

            Handle(Request(BSLink.NoReplyRequestId, APICommands.SHOW_TOAST, "5000" + P + "0" + P + "0" + P + "0" + P + "0" + P + "0" + P + "Welcome!"));
            Handle(Request(BSLink.NoReplyRequestId, APICommands.SHOW_TOAST, "2500" + P + "1000" + P + "1" + P + "0.5" + P + "0" + P + "1" + P + "\"a\\u007cb\\u00a7c\\u00b6d\""));
            Handle(Request(BSLink.NoReplyRequestId, APICommands.SHOW_TOAST, "0" + P + "0" + P + "0" + P + "0" + P + "0" + P + "0" + P + "\"\\\"quoted\\\"\""));
            RunQueued();

            CollectionAssert.AreEqual(new[]
            {
                "Welcome!=5000,0,0,0,0,0",
                "a|b" + S + "c" + P + "d=2500,1000,1,0.5,0,1",
                "\"quoted\"=0,0,0,0,0,0",
            }, got);
        }

        [Test]
        public void ShowToast_IgnoresAMalformedMessage()
        {
            var got = 0;
            _link.scene.events.OnToast.AddListener((message, timeoutMs, delayMs, color) => got++);
            LogAssert.Expect(LogType.Warning, new Regex("ShowToast message is malformed"));

            Handle(Request(BSLink.NoReplyRequestId, APICommands.SHOW_TOAST, "5000" + P + "0" + P + "hello"));
            RunQueued();

            Assert.AreEqual(0, got);
        }

        [Test]
        public void ShowGizmo_RaisesOnGizmoRequestedAndADragGoesBackToTheObject()
        {
            var pad = new GameObject("pad");
            _created.Add(pad);
            var oid = BSScene.UnityId(pad);
            var objects = new ConcurrentDictionary<int, UnityAndBanterObject>();
            objects[oid] = new UnityAndBanterObject { gameObject = pad };
            typeof(BSScene).GetField("objects", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(_link.scene, objects);
            var got = new List<string>();
            _link.scene.events.OnGizmoRequested.AddListener((target, mode, space, pivot) =>
                got.Add((target != null ? target.name : "none") + "=" + mode + "," + space + "," + pivot));

            Handle(Request(BSLink.NoReplyRequestId, APICommands.SHOW_GIZMO, oid + P + "1" + P + "1" + P + "1"));
            Handle(Request(BSLink.NoReplyRequestId, APICommands.SHOW_GIZMO, "0" + P + "0" + P + "0" + P + "0"));
            LogAssert.Expect(LogType.Warning, new Regex("ShowGizmo message is malformed"));
            Handle(Request(BSLink.NoReplyRequestId, APICommands.SHOW_GIZMO, oid + P + "3" + P + "0" + P + "0"));
            LogAssert.Expect(LogType.Warning, new Regex("not in the scene"));
            Handle(Request(BSLink.NoReplyRequestId, APICommands.SHOW_GIZMO, "12345" + P + "0" + P + "0" + P + "0"));
            RunQueued();
            CollectionAssert.AreEqual(new[] { "pad=Rotate,Local,Center", "none=Move,World,Pivot" }, got);

            pad.transform.localPosition = new Vector3(1.5f, 2, -3);
            pad.transform.localScale = new Vector3(2, 3, 4);
            _sent.Clear();
            _link.scene.GizmoDragged(pad, GizmoMode.Scale, false);
            CollectionAssert.Contains(_sent, "!e!gzd!" + P + oid + S + "0" + S + "2" + S + "1.5" + S + "2" + S + "-3" + S + "0" + S + "0" + S + "0" + S + "1" + S + "2" + S + "3" + S + "4");
        }

        [Test]
        public void OpenMenuPage_RaisesOnMenuPageRequestedWithTheKindIdAndDecodedEventId()
        {
            var got = new List<string>();
            _link.scene.events.OnMenuPageRequested.AddListener((kind, id, eventId) => got.Add(kind + "=" + id + "," + (eventId ?? "null")));

            Handle(Request(BSLink.NoReplyRequestId, APICommands.OPEN_MENU_PAGE, "group" + P + "5628" + P));
            Handle(Request(BSLink.NoReplyRequestId, APICommands.OPEN_MENU_PAGE, "world" + P + "77" + P));
            Handle(Request(BSLink.NoReplyRequestId, APICommands.OPEN_MENU_PAGE, "event" + P + "5628" + P + "abc_1"));
            Handle(Request(BSLink.NoReplyRequestId, APICommands.OPEN_MENU_PAGE, "event" + P + "1" + P + "\"a\\u00b6b\""));
            // An event id on a group or world request is dropped; the direct calls (the nodes' path) raise the same event.
            Handle(Request(BSLink.NoReplyRequestId, APICommands.OPEN_MENU_PAGE, "group" + P + "9" + P + "stray"));
            _link.scene.OpenWorld(12);
            _link.scene.OpenEvent(3, " 44 ");
            RunQueued();

            CollectionAssert.AreEqual(new[]
            {
                "Group=5628,null",
                "World=77,null",
                "Event=5628,abc_1",
                "Event=1,a" + P + "b",
                "Group=9,null",
                "World=12,null",
                "Event=3,44",
            }, got);
        }

        [Test]
        public void OpenMenuPage_IgnoresMalformedAndEmptyRequests()
        {
            var got = 0;
            _link.scene.events.OnMenuPageRequested.AddListener((kind, id, eventId) => got++);
            LogAssert.Expect(LogType.Warning, new Regex("message is malformed"));
            LogAssert.Expect(LogType.Warning, new Regex("message is malformed"));
            LogAssert.Expect(LogType.Warning, new Regex("message is malformed"));
            LogAssert.Expect(LogType.Warning, new Regex("message is malformed"));
            LogAssert.Expect(LogType.Warning, new Regex("OpenGroup needs a group id above 0"));
            LogAssert.Expect(LogType.Warning, new Regex("OpenEvent needs the event's group id"));
            LogAssert.Expect(LogType.Warning, new Regex("OpenWorld needs a world id above 0"));

            Handle(Request(BSLink.NoReplyRequestId, APICommands.OPEN_MENU_PAGE, "user" + P + "5" + P));
            Handle(Request(BSLink.NoReplyRequestId, APICommands.OPEN_MENU_PAGE, "group" + P + "-5" + P));
            Handle(Request(BSLink.NoReplyRequestId, APICommands.OPEN_MENU_PAGE, "group" + P + "\"5\"" + P));
            Handle(Request(BSLink.NoReplyRequestId, APICommands.OPEN_MENU_PAGE, "group" + P + "5"));
            Handle(Request(BSLink.NoReplyRequestId, APICommands.OPEN_MENU_PAGE, "group" + P + "0" + P));
            Handle(Request(BSLink.NoReplyRequestId, APICommands.OPEN_MENU_PAGE, "event" + P + "5628" + P));
            _link.scene.OpenWorld(-1);
            RunQueued();

            Assert.AreEqual(0, got);
        }

        [Test]
        public void AiImageAndBase64ToCdn_DecodeTheirTextField()
        {
            _link.scene.data.UnsupportedRequests.Clear();
            var got = new List<string>();
            _link.scene.events.OnAiImage.AddListener((prompt, ratio) => got.Add(prompt + "=" + (int)ratio));
            _link.scene.events.OnBase64ToCDN.AddListener((name, base64) => got.Add(name + "=" + base64));

            Handle(Request(1, APICommands.AI_IMAGE, "a red cube" + P + "2"));
            Handle(Request(2, APICommands.AI_IMAGE, "\"a\\u00b6b\"" + P + "1"));
            Handle(Request(3, APICommands.BASE_64_TO_CDN, "file.png" + P + "QUJD"));
            Handle(Request(4, APICommands.BASE_64_TO_CDN, "\"a\\u00b6b.png\"" + P + "QUJD"));
            RunQueued();

            CollectionAssert.AreEqual(new[] { "a red cube=2", "a" + P + "b=1", "file.png=QUJD", "a" + P + "b.png=QUJD" }, got);
        }

        static string Keys((string eventName, KeyValuePair<string, string>[] keyValues) telemetry)
        {
            var text = telemetry.eventName + ":";
            foreach (var pair in telemetry.keyValues) text += pair.Key + "=" + pair.Value + ";";
            return text;
        }

        [TestCase("event" + P + "k|v" + S + "k2|v2", "event:k=v;k2=v2;")]
        [TestCase("\"e\\u00b61\"" + P + "\"k\\u007c\"|\"v\\u00a7\"", "e" + P + "1:k|=v" + S + ";")]
        [TestCase("event" + P, "event:")]
        [TestCase("event", "event:")]
        [TestCase("event" + P + "k", "event:k=;")]
        [TestCase("event" + P + "k|a|b", "event:k=a|b;")]
        public void Telemetry_ReadsEveryField(string data, string expected)
        {
            Assert.AreEqual(expected, Keys(BSLink.ParseTelemetry(data)));
        }

        // --------------------------------------------------------------------------------------- Unity to page fields

        [Test]
        public void TriggerNames_AreEncodedOnlyWhenTheyNeedIt()
        {
            var obj = Made(new GameObject("Trigger"));
            var plain = Made(new GameObject("Door")).AddComponent<BoxCollider>();
            var marked = Made(new GameObject("Door" + S + "1")).AddComponent<BoxCollider>();
            int oid = BSScene.UnityId(obj), plainId = BSScene.UnityId(plain.gameObject), markedId = BSScene.UnityId(marked.gameObject);

            _link._OnTriggerEnter(obj, plain);
            _link._OnTriggerStay(obj, plain);
            _link._OnTriggerExit(obj, plain);
            _link._OnTriggerEnter(obj, marked);
            _link._OnTriggerStay(obj, marked);
            _link._OnTriggerExit(obj, marked);

            const string encoded = "\"Door\\u00a71\"";
            CollectionAssert.AreEqual(new[]
            {
                "!e!te!" + P + oid + S + plainId + S + "Untagged" + S + "Door" + S + "-1",
                "!e!ts!" + P + oid + S + plainId + S + "Untagged" + S + "Door",
                "!e!tx!" + P + oid + S + plainId + S + "Untagged" + S + "Door" + S + "-1",
                "!e!te!" + P + oid + S + markedId + S + "Untagged" + S + encoded + S + "-1",
                "!e!ts!" + P + oid + S + markedId + S + "Untagged" + S + encoded,
                "!e!tx!" + P + oid + S + markedId + S + "Untagged" + S + encoded + S + "-1",
            }, _sent);
        }

        // ---------------------------------------------------------------------------- pointer enter, move and exit
        // The page's half is "pointer enter, move and exit reach the object..." and "an object tells Unity which pointer
        // events it listens for..." in page-wire.test.mjs, with these same messages.

        [Test]
        public void PointerEvents_AreSentOnceThePageSaysItListens_WithThePointTheNormalAndTheHand()
        {
            var pad = Made(new GameObject("Pad"));
            var id = pad.AddComponent<BSObjectId>(); // Edit Mode runs no Awake: registered by hand below
            int oid = BSScene.UnityId(pad);
            var objects = new ConcurrentDictionary<int, UnityAndBanterObject>();
            objects[oid] = new UnityAndBanterObject { gameObject = pad, id = id };
            typeof(BSScene).GetField("objects", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(_link.scene, objects);

            // Nobody listens yet: the pointer crossing the object is not the page's business.
            _link.scene.PointerHover(2, HandSide.RIGHT, pad, new Vector3(1f, 2f, 3f), Vector3.up);
            _link.scene.PointerHover(2, HandSide.RIGHT, null, default, default);
            CollectionAssert.IsEmpty(_sent);

            FromPage(APICommands.WATCH_POINTER, oid + S + "7");
            Assert.AreEqual(BSPointerHover.WatchEnter | BSPointerHover.WatchMove | BSPointerHover.WatchExit, id.pointerWatch);
            FromPage(APICommands.WATCH_POINTER, "999999" + S + "7"); // an object that has gone: ignored
            CollectionAssert.IsEmpty(_sent);

            _link.scene.PointerHover(2, HandSide.RIGHT, pad, new Vector3(1f, 2f, 3f), Vector3.up);
            _link.scene.PointerHover(2, HandSide.RIGHT, pad, new Vector3(1.5f, 2f, -3f), Vector3.forward);
            _link.scene.PointerHover(2, HandSide.RIGHT, null, default, default);
            _link.scene.PointerHover(1, HandSide.LEFT, pad, Vector3.zero, Vector3.up);

            CollectionAssert.AreEqual(new[]
            {
                "!e!pen!" + P + oid + S + "1" + S + "2" + S + "3" + S + "0" + S + "1" + S + "0" + S + "1",
                "!e!pmv!" + P + oid + S + "1.5" + S + "2" + S + "-3" + S + "0" + S + "0" + S + "1" + S + "1",
                "!e!pex!" + P + oid + S + "1",
                "!e!pen!" + P + oid + S + "0" + S + "0" + S + "0" + S + "0" + S + "1" + S + "0" + S + "0",
            }, _sent);

            // A page that listens for exits only is sent exits only.
            _sent.Clear();
            FromPage(APICommands.WATCH_POINTER, oid + S + "4");
            _link.scene.PointerHover(2, HandSide.RIGHT, pad, new Vector3(1f, 2f, 3f), Vector3.up);
            _link.scene.PointerHover(2, HandSide.RIGHT, null, default, default);
            CollectionAssert.AreEqual(new[] { "!e!pex!" + P + oid + S + "1" }, _sent);

            FromPage(APICommands.WATCH_POINTER, oid + S + "0");
            Assert.AreEqual(0, id.pointerWatch);
            LogAssert.Expect(LogType.Error, new Regex("WatchPointer message is malformed"));
            FromPage(APICommands.WATCH_POINTER, "pad");
        }

        // ------------------------------------------------------------------------------------------------ space settings

        /// <summary>The space's settings as a page load leaves them. The constructor makes objects; only the values matter here.</summary>
        BSSceneSettings UseSettings()
        {
            var settings = (BSSceneSettings)FormatterServices.GetUninitializedObject(typeof(BSSceneSettings));
            typeof(BSSceneSettings).GetField("scene", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(settings, _link.scene);
            settings.KitBundles = new List<BSAssetBundle>();
            settings.KitPaths = new Dictionary<string, BSAssetBundle>();
            // Its field initialisers don't run without the constructor either: what Reset and the site settings use.
            void Field(string name, object value) =>
                typeof(BSSceneSettings).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(settings, value);
            Field("<PhysicsLayers>k__BackingField", new BSPhysicsLayers());
            Field("_scriptSet", new HashSet<string>(StringComparer.Ordinal));
            Field("_pageSent", new Dictionary<string, string>(StringComparer.Ordinal));
            settings.Reset().GetAwaiter().GetResult();
            _link.scene.settings = settings;
            return settings;
        }

        void PageSets(string settings)
        {
            Handle(Request(BSLink.NoReplyRequestId, APICommands.SCENE_SETTINGS, settings));
            RunQueued();
        }

        static UnityEngine.Events.UnityEvent<bool> Changed(BSSceneEvents events, string property) =>
            (UnityEngine.Events.UnityEvent<bool>)typeof(BSSceneEvents).GetField("On" + property + "Changed").GetValue(events);

        [TestCase("MegaphoneLocked", "IsMegaphoneLocked", "isMegaphoneLocked")]
        [TestCase("ObjectSpawningLocked", "IsObjectSpawningLocked", "isObjectSpawningLocked")]
        [TestCase("CustomAvatarsLocked", "IsCustomAvatarsLocked", "isCustomAvatarsLocked")]
        [TestCase("CustomAvatarScriptingLocked", "IsCustomAvatarScriptingLocked", "isCustomAvatarScriptingLocked")]
        public void ALock_StaysOnWhateverIsSentAfterIt_UntilTheSpaceIsLeft(string key, string property, string field)
        {
            var settings = UseSettings();
            var locked = typeof(BSSceneSettings).GetProperty(property);
            bool Locked() => (bool)locked.GetValue(settings);
            var changes = new List<bool>();
            Changed(_link.scene.events, property).AddListener(changes.Add);

            PageSets(key + S + "0");
            Assert.IsFalse(Locked());
            CollectionAssert.IsEmpty(changes);

            // SettingsLocked in the same call comes first, as scene.ts sends it, and doesn't hold the lock back.
            PageSets("SettingsLocked" + S + "1" + P + key + S + "1");
            Assert.IsTrue(settings.IsSettingsLocked);
            Assert.IsTrue(Locked());
            PageSets(key + S + "1");
            PageSets(key + S + "0");
            PageSets("SettingsLocked" + S + "0" + P + key + S + "0");
            Assert.IsTrue(Locked(), "a page can't undo it");

            // A Settings component with it off, and one of its properties changed back to off.
            var apply = typeof(BSSettings).GetMethod("Apply", BindingFlags.Instance | BindingFlags.NonPublic);
            var lockField = typeof(BSSettings).GetField(field, BindingFlags.Instance | BindingFlags.NonPublic);
            var other = _go.AddComponent<BSSettings>();
            Assert.IsFalse((bool)lockField.GetValue(other), "off by default");
            apply.Invoke(other, new object[] { null });
            apply.Invoke(other, new object[] { new List<PropertyName> { (PropertyName)Enum.Parse(typeof(PropertyName), field) } });
            Assert.IsTrue(Locked(), "nor can a Settings component");

            // Code that has the settings, and a component that had locked it itself.
            lockField.SetValue(other, true);
            apply.Invoke(other, new object[] { null });
            lockField.SetValue(other, false);
            apply.Invoke(other, new object[] { null });
            locked.SetValue(settings, false);
            Assert.IsTrue(Locked());
            CollectionAssert.AreEqual(new[] { true }, changes, "heard once, when it came on");

            settings.Reset().GetAwaiter().GetResult();
            Assert.IsFalse(Locked(), "leaving the space clears it");
            CollectionAssert.AreEqual(new[] { true, false }, changes);

            lockField.SetValue(other, true);
            apply.Invoke(other, new object[] { null });
            Assert.IsTrue(Locked(), "a component locks it too, and it can come on again");
            CollectionAssert.AreEqual(new[] { true, false, true }, changes);
        }

        [Test]
        public void ObjectSpawning_IsChangedByThePageAndTheComponent_AndHeldBySettingsLocked()
        {
            var settings = UseSettings();
            Assert.IsTrue(settings.EnableObjectSpawning, "on unless the space turns it off");
            Assert.IsTrue(settings.CustomAvatarsAllowed);
            Assert.IsFalse(settings.CustomAvatarScriptingAllowed);
            var changes = new List<bool>();
            _link.scene.events.OnEnableObjectSpawningChanged.AddListener(changes.Add);

            PageSets("EnableObjectSpawning" + S + "0" + P + "CustomAvatarsAllowed" + S + "0" + P + "CustomAvatarScriptingAllowed" + S + "1");
            Assert.IsFalse(settings.EnableObjectSpawning);
            Assert.IsFalse(settings.CustomAvatarsAllowed);
            Assert.IsTrue(settings.CustomAvatarScriptingAllowed);

            var component = _go.AddComponent<BSSettings>();
            var apply = typeof(BSSettings).GetMethod("Apply", BindingFlags.Instance | BindingFlags.NonPublic);
            apply.Invoke(component, new object[] { null });
            Assert.IsTrue(settings.EnableObjectSpawning, "the component's own value");
            component.enableObjectSpawning = false;
            apply.Invoke(component, new object[] { new List<PropertyName> { PropertyName.enableObjectSpawning } });
            CollectionAssert.AreEqual(new[] { false, true, false }, changes);

            PageSets("SettingsLocked" + S + "1" + P + "EnableObjectSpawning" + S + "1");
            Assert.IsFalse(settings.EnableObjectSpawning, "locked settings stay as they were");

            settings.Reset().GetAwaiter().GetResult();
            Assert.IsTrue(settings.EnableObjectSpawning);
            Assert.IsTrue(settings.CustomAvatarsAllowed);
            Assert.IsFalse(settings.CustomAvatarScriptingAllowed);
            CollectionAssert.AreEqual(new[] { false, true, false, true }, changes);
        }

        [Test]
        public void AvatarSaturation_KeepsAComponentsValueUntilThePageChangesIt()
        {
            var settings = UseSettings();
            Assert.AreEqual(1f, settings.AvatarSaturation, "full colour unless the space sets it");
            var changes = new List<float>();
            _link.scene.events.OnAvatarSaturationChanged.AddListener(changes.Add);

            var component = _go.AddComponent<BSSettings>();
            Assert.AreEqual(1f, component.avatarSaturation);
            component.avatarSaturation = 0f;
            ApplyComponent(component, PropertyName.avatarSaturation);
            Assert.AreEqual(0f, settings.AvatarSaturation);

            // SetSettings sends every setting (SettingsLocked among them), so its default 1 is not a choice.
            string all = P + "SettingsLocked" + S + "0";
            PageSets("AvatarSaturation" + S + "1" + all);
            Assert.AreEqual(0f, settings.AvatarSaturation, "a call meant for something else leaves the component's value");
            PageSets("AvatarSaturation" + S + "0.5" + all);
            Assert.AreEqual(0.5f, settings.AvatarSaturation);
            PageSets("AvatarSaturation" + S + "1" + all);
            Assert.AreEqual(1f, settings.AvatarSaturation, "back to 1 is a change after 0.5");

            // SetSomeSettings names it alone: it is meant, whatever its value.
            component.avatarSaturation = 0.25f;
            ApplyComponent(component, PropertyName.avatarSaturation);
            PageSets("AvatarSaturation" + S + "1");
            Assert.AreEqual(1f, settings.AvatarSaturation);

            // The world's look, not one of altvr.app's settings.
            settings.ApplySite(Site());
            PageSets("AvatarSaturation" + S + "0");
            Assert.AreEqual(0f, settings.AvatarSaturation, "also in a world whose settings are saved on altvr.app");
            PageSets("AvatarSaturation" + S + "1" + all);
            Assert.AreEqual(0f, settings.AvatarSaturation, "SetSettings for something else leaves SetAvatarSaturation's value");
            Assert.AreEqual(0f, settings.AvatarSaturationSeconds, "at once unless it says how long");
            settings.IsSettingsLocked = true;
            PageSets("AvatarSaturation" + S + "0.75,2.5");
            Assert.AreEqual(0.75f, settings.AvatarSaturation, "how the world looks: the settings lock leaves it alone");
            Assert.AreEqual(2.5f, settings.AvatarSaturationSeconds);
            PageSets("AvatarSaturation" + S + "grey");
            Assert.AreEqual(0.75f, settings.AvatarSaturation, "not a number: nothing changes");

            settings.Reset().GetAwaiter().GetResult();
            Assert.AreEqual(1f, settings.AvatarSaturation, "leaving the space brings the colours back");
            CollectionAssert.AreEqual(new[] { 0f, 0.5f, 1f, 0.25f, 1f, 0f, 0.75f, 1f }, changes);
        }

        [TestCase(0.02f, 1500f, 1f, 0.02f)]
        [TestCase(0.02f, 1500f, 4f, 0.08f)]
        [TestCase(0.02f, 1500f, 0.5f, 0.01f)]
        [TestCase(0.02f, 1500f, 0.25f, 0.01f)]    // no nearer than the least
        [TestCase(0.2f, 1500f, 0.25f, 0.05f)]
        [TestCase(0.002f, 1500f, 0.25f, 0.002f)]  // the space's own is nearer still: kept, not raised or brought closer
        [TestCase(0.002f, 1500f, 4f, 0.008f)]
        [TestCase(3f, 10f, 4f, 5f)]               // stays before the far plane
        [TestCase(8f, 10f, 4f, 8f)]
        public void NearClip_GoesByThePlayersSize_WithinSafeLimits(float near, float far, float size, float expected) =>
            Assert.AreEqual(expected, BSSceneSettings.NearClipFor(near, far, size, 0.01f), 1e-6f);

        [Test]
        public void PlayerSize_IsASetting_AndTheCallsOfItsOwnDoNothing()
        {
            var settings = UseSettings();
            Assert.AreEqual(1f, settings.PlayerScale, "their normal size unless the space sets it");
            var component = _go.AddComponent<BSSettings>();
            component.playerScale = 0.5f;
            ApplyComponent(component, PropertyName.playerScale);
            Assert.AreEqual(0.5f, settings.PlayerScale);

            // SetSettings sends every setting (SettingsLocked among them), so its default 1 is not a choice.
            string all = P + "SettingsLocked" + S + "0";
            PageSets("PlayerScale" + S + "1" + all);
            Assert.AreEqual(0.5f, settings.PlayerScale, "a call meant for something else leaves the component's value");
            PageSets("PlayerScale" + S + "2" + all);
            Assert.AreEqual(2f, settings.PlayerScale, "SetSettings with a size of its own");
            PageSets("PlayerScale" + S + "2" + all);
            component.playerScale = 0.75f;
            ApplyComponent(component, PropertyName.playerScale);
            PageSets("PlayerScale" + S + "2" + all);
            Assert.AreEqual(0.75f, settings.PlayerScale, "the same size sent again is no new choice");
            PageSets("PlayerScale" + S + "3");
            Assert.AreEqual(3f, settings.PlayerScale, "SetSomeSettings names it: meant, whatever its value");
            PageSets("PlayerScale" + S + "2" + all);
            Assert.AreEqual(3f, settings.PlayerScale, "a SetSettings meant for something else leaves a size named alone");
            PageSets("PlayerScale" + S + "4" + all);
            Assert.AreEqual(4f, settings.PlayerScale, "and one with a new size of its own sets it");
            PageSets("PlayerScale" + S + "3");
            PageSets("PlayerScale" + S + "big");
            Assert.AreEqual(3f, settings.PlayerScale, "not a number: nothing changes");

            // SetPlayerHeight is switched off: what an older page still sends does nothing, and says so once a load.
            LogAssert.Expect(LogType.Warning, new Regex("SetPlayerHeight is deprecated"));
            PageSets("PlayerHeight" + S + "0.9");
            PageSets("PlayerHeight" + S + "1.2");
            Assert.AreEqual(0f, settings.PlayerHeight);
            Assert.AreEqual(3f, settings.PlayerScale);

            // A rule for players: the settings lock keeps it out.
            settings.IsSettingsLocked = true;
            PageSets("PlayerScale" + S + "0.25");
            component.playerScale = 0.6f;
            ApplyComponent(component, PropertyName.playerScale);
            Assert.AreEqual(3f, settings.PlayerScale);

            settings.Reset().GetAwaiter().GetResult();
            Assert.AreEqual(1f, settings.PlayerScale, "leaving the space puts them back");
            settings.PlayerHeight = 1f;
            settings.Reset().GetAwaiter().GetResult();
            Assert.AreEqual(0f, settings.PlayerHeight);

            // The app's side of a height, which nothing in a world reaches any more: head to sole, known by the eyes.
            Assert.AreEqual(1f, settings.PlayerScaleFor(1.63f));
            settings.PlayerHeight = 0.875f;
            Assert.AreEqual(0.5f, settings.PlayerScaleFor(1.63f), 1e-4f);
            Assert.AreEqual(1f, settings.PlayerScaleFor(1.63f * 0.5f), 1e-4f, "a player whose own height changes keeps the height asked for");
            Assert.AreEqual(1f, settings.PlayerScaleFor(0f), "their height is not known yet");
            settings.PlayerScale = 2f;
            Assert.AreEqual(2f, settings.PlayerScaleFor(1.63f));
        }

        [Test]
        public void PlayerSize_IsTheOwnersOnAltvrApp_UnlessScriptsMay()
        {
            // Scripts may change physics: Never. The owner's size, whatever the world's page or its BS Settings ask for.
            var settings = UseSettings();
            var component = _go.AddComponent<BSSettings>();
            component.playerScale = 0.5f;
            ApplyComponent(component);
            Assert.AreEqual(0.5f, settings.PlayerScale, "the world's own, before the join");
            settings.ApplySite(Site("script_physics", "off", "player_scale", 2.0));
            Assert.AreEqual(2f, settings.PlayerScale);
            LogAssert.Expect(LogType.Warning, new Regex("can't change PlayerScale"));
            PageSets("PlayerScale" + S + "4");
            ApplyComponent(component, PropertyName.playerScale);
            ApplyComponent(component);
            Assert.AreEqual(2f, settings.PlayerScale, "nothing in the world changes it");

            settings = UseSettings();
            ApplyComponent(component);
            Assert.AreEqual(0.5f, settings.PlayerScale);
            settings.ApplySite(Site("script_physics", "signed"));
            Assert.AreEqual(1f, settings.PlayerScale, "no size on the site: their normal size");
            settings = UseSettings();
            settings.PlayerHeight = 0.9f;
            settings.ApplySite(Site("script_physics", "signed"));
            Assert.AreEqual(0f, settings.PlayerHeight, "and no height");
            Assert.AreEqual(1f, settings.PlayerScaleFor(1.63f));

            // Any script (what a site without the choice means): the world's own choice stays, and its scripts change it in play.
            settings = UseSettings();
            ApplyComponent(component);
            settings.ApplySite(Site("player_scale", 2.0));
            Assert.AreEqual(0.5f, settings.PlayerScale, "what the world chose before the join");
            PageSets("PlayerScale" + S + "3");
            Assert.AreEqual(3f, settings.PlayerScale, "the page, in play");
            component.playerScale = 0.25f;
            ApplyComponent(component, PropertyName.playerScale);
            Assert.AreEqual(0.25f, settings.PlayerScale, "a script on the component, in play");

            settings = UseSettings();
            settings.ApplySite(Site("player_scale", 2.0));
            Assert.AreEqual(2f, settings.PlayerScale, "the owner's, where the world chose none");
            settings = UseSettings();
            settings.ApplySite(Site("player_scale", 0.25));
            Assert.AreEqual(0.25f, settings.PlayerScale, "the smallest");
            settings = UseSettings();
            settings.ApplySite(Site("player_scale", 4.5));
            Assert.AreEqual(1f, settings.PlayerScale, "out of range: the default");
        }

        [Test]
        public void ASettingsComponent_SetsItsOwnSpacesSettings()
        {
            var settings = UseSettings();
            var root = new GameObject("PageWireTests world root");
            root.SetActive(false); // no Awake/Start
            _created.Add(root);
            settings.parentTransform = root.transform;
            var madeGo = new GameObject("made by the page");
            madeGo.transform.SetParent(root.transform);
            var made = madeGo.AddComponent<BSSettings>();
            made.playerScale = 0.5f;
            made.enableTeleport = false;
            var stays = _go.AddComponent<BSSettings>();
            stays.enableRun = false;
            try
            {
                // Outside a site-controlled world a component writes all its values, so the last one started counts.
                stays.StartStuff();
                made.StartStuff();
                Assert.AreEqual(0.5f, settings.PlayerScale);
                Assert.IsFalse(settings.EnableTeleport);

                // A change of space: the components of the one being left are told, then the next one's settings exist
                // and OnLoad fires.
                BSSettings.SpaceLeaving(settings);
                var next = UseSettings();
                _link.scene.events.OnLoad.Invoke();
                Assert.AreEqual(1f, next.PlayerScale);
                Assert.IsTrue(next.EnableTeleport);
                Assert.IsFalse(next.EnableRun, "one that stays (the creator's own scene, over a page reload) applies again");

                // A script that sets one of its values afterwards.
                made.PlayerScale = 0.25f;
                Assert.AreEqual(1f, next.PlayerScale);
                stays.PlayerScale = 2f;
                Assert.AreEqual(2f, next.PlayerScale, "the one that stays still sets its own");

                // The SDK's Play mode: the page's world bundle is there and loads no scene. The creator's open scene is
                // the world, and its component applies again after a page reload.
                var bundle = _go.AddComponent<BSAssetBundle>();
                next.SceneAssetBundle = bundle;
                BSSettings.SpaceLeaving(next);
                var reloaded = UseSettings();
                _link.scene.events.OnLoad.Invoke();
                Assert.IsFalse(reloaded.EnableRun, "the creator's own scene, where the bundle loaded none");
                Assert.AreEqual(2f, reloaded.PlayerScale);

                // The app: the bundle loaded the world's scene, and what is in that scene goes with the world.
                typeof(BSAssetBundle).GetField("worldScene", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(bundle, _go.scene);
                reloaded.SceneAssetBundle = bundle;
                BSSettings.SpaceLeaving(reloaded);
                var last = UseSettings();
                _link.scene.events.OnLoad.Invoke();
                Assert.IsTrue(last.EnableRun);
                Assert.AreEqual(1f, last.PlayerScale);
            }
            finally
            {
                made.DestroyStuff();
                stays.DestroyStuff();
            }
        }

        // ------------------------------------------------------------------------------------------------ settings from altvr.app

        static Dictionary<string, object> Site(params object[] pairs)
        {
            var site = new Dictionary<string, object>();
            for (int i = 0; i < pairs.Length; i += 2) site.Add((string)pairs[i], pairs[i + 1]);
            return site;
        }

        static void ApplyComponent(BSSettings component, params PropertyName[] changed) =>
            typeof(BSSettings).GetMethod("Apply", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(component, new object[] { changed.Length == 0 ? null : new List<PropertyName>(changed) });

        /// <summary>What each of the website's settings is now.</summary>
        static Dictionary<string, object> Values(BSSceneSettings settings)
        {
            var values = new Dictionary<string, object>();
            foreach (var property in typeof(BSSceneSettings).GetProperties(BindingFlags.Instance | BindingFlags.Public))
                if (BSSiteSettings.Owns(property.Name) || property.Name == "IsMegaphoneLocked") values[property.Name] = property.GetValue(settings);
            return values;
        }

        // Every setting the website has, away from its default, as a page sends it.
        const string PageAwayFromDefaults =
            "EnableTeleport" + S + "0" + P + "TeleportMaxRange" + S + "5" + P + "EnableRun" + S + "0" + P + "EnableForceGrab" + S + "0" + P +
            "EnableSpiderMan" + S + "1" + P + "EnableBirdFlight" + S + "0" + P + "EnableNametags" + S + "0" + P + "EnableRadar" + S + "0" + P +
            "EnableHandHold" + S + "0" + P + "EnableAvatars" + S + "0" + P + "EnableUserUICollider" + S + "0" + P +
            "EnableBrowserStreaming" + S + "0" + P + "VoiceDistanceMultiplier" + S + "2" + P + "EnableMegaphone" + S + "1" + P +
            "MegaphoneLocked" + S + "1" + P + "MegaphoneDistanceMultiplier" + S + "3" + P + "EnableSafetyNet" + S + "0" + P +
            "SafetyNetHeight" + S + "-10" + P + "EnableDistanceLimit" + S + "0" + P + "RefreshRate" + S + "90" + P +
            "ClippingPlane" + S + "9" + MessageDelimiters.TERTIARY + "0.5" + MessageDelimiters.TERTIARY + "99" + P +
            "AvatarSyncMode" + S + "action" + P + "PhysicsMoveSpeed" + S + "9" + P + "PhysicsMoveAcceleration" + S + "9" + P +
            "PhysicsAirControlSpeed" + S + "9" + P + "PhysicsAirControlAcceleration" + S + "9" + P + "PhysicsDrag" + S + "9" + P +
            "PhysicsJumpStrength" + S + "9" + P + "PhysicsHandPositionStrength" + S + "9" + P + "PhysicsHandRotationStrength" + S + "9" + P +
            "PhysicsHandSpringiness" + S + "9" + P + "PhysicsGrappleRange" + S + "9" + P + "PhysicsGrappleReelSpeed" + S + "9" + P +
            "PhysicsGrappleSpringiness" + S + "9" + P + "PhysicsGorillaMode" + S + "1" + P + "EnablePortals" + S + "0" + P +
            "CustomAvatarsAllowed" + S + "0" + P + "CustomAvatarsLocked" + S + "1" + P + "CustomAvatarScriptingAllowed" + S + "1" + P +
            "CustomAvatarScriptingLocked" + S + "1" + P + "PhysicsFreeFallAngularDrag" + S + "9" + P + "PlayerScale" + S + "2";

        BSSettings ComponentAwayFromDefaults()
        {
            var component = _go.AddComponent<BSSettings>();
            component.enableTeleport = component.enableRun = component.enableForceGrab = component.enableBirdFlight = false;
            component.enableNametags = component.enableRadar = component.enableHandHold = component.enableUserUICollider = false;
            component.enableBrowserStreaming = component.enableSafetyNet = component.enableDistanceLimit = false;
            component.enableSpiderMan = component.enableMegaphone = component.isMegaphoneLocked = component.physicsGorillaMode = true;
            component.teleportMaxRange = component.voiceDistanceMultiplier = component.megaphoneDistanceMultiplier = 4f;
            component.safetyNetHeight = -20f;
            component.refreshRate = 80f;
            component.clippingPlane = new Vector2(0.4f, 88f);
            component.avatarSyncMode = AvatarSyncModes.Action;
            component.physicsMoveSpeed = component.physicsMoveAcceleration = component.physicsAirControlSpeed = 8f;
            component.physicsAirControlAcceleration = component.physicsDrag = component.physicsJumpStrength = 8f;
            component.physicsHandPositionStrength = component.physicsHandRotationStrength = component.physicsHandSpringiness = 8f;
            component.physicsGrappleRange = component.physicsGrappleReelSpeed = component.physicsGrappleSpringiness = 8f;
            component.enablePortals = component.customAvatarsAllowed = false;
            component.isCustomAvatarsLocked = component.customAvatarScriptingAllowed = component.isCustomAvatarScriptingLocked = true;
            component.physicsFreeFallAngularDrag = 8f;
            component.playerScale = 3f;
            return component;
        }

        void PageSetsRefreshRateTheOldWay(float rate)
        {
            typeof(BSLink).GetMethod("ParseLegacy", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(_link, new object[] { APICommands.LEGACY_SET_REFRESH_RATE + P + rate });
            RunQueued();
        }

        // SetUp's scene was made without its constructor; a page turning an ability back on looks in this.
        BSSceneSettings UseSettingsAndAbilities()
        {
            typeof(BSScene).GetField("_pageAbilityWarned", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(_link.scene, new HashSet<string>());
            return UseSettings();
        }

        [Test]
        public void EverySetting_IsEitherTheSitesOrTheWorlds()
        {
            // A new setting belongs in one of the two: BSSiteSettings (and ApplySite, the API and the website), or here.
            var worlds = new HashSet<string>
            {
                "EnableDevTools", "EnableGuests", "EnableObjectSpawning", "EnableQuaternionPose", "EnableControllerExtras", "MaxOccupancy",
                "SpawnPoint", "Skybox", "WorldBuilding", "VisualScriptingAcceleration", "SettingsLocked", "PhysicsSettingsLocked",
                "ObjectSpawningLocked", "AvatarSaturation", "PlayerHeight",
            };
            int owned = 0;
            foreach (var field in typeof(SettingsMap).GetFields(BindingFlags.Public | BindingFlags.Static))
            {
                var key = (string)field.GetValue(null);
                Assert.AreNotEqual(worlds.Contains(key), BSSiteSettings.Owns(key), key);
                if (BSSiteSettings.Owns(key)) owned++;
            }
            Assert.AreEqual(42, owned);
            Assert.IsTrue(BSSiteSettings.Owns(nameof(PropertyName.enableTeleport)), "the component's names too");
        }

        [Test]
        public void SiteSettings_AnEmptyList_IsEveryDefault_AndRaisesNothingInAFreshWorld()
        {
            var settings = UseSettings();
            var before = Values(settings);
            Assert.AreEqual(42, before.Count);
            int raised = 0;
            foreach (var field in typeof(BSSceneEvents).GetFields(BindingFlags.Instance | BindingFlags.Public))
            {
                if (field.GetValue(_link.scene.events) is UnityEngine.Events.UnityEvent<bool> b) b.AddListener(_ => raised++);
                if (field.GetValue(_link.scene.events) is UnityEngine.Events.UnityEvent<float> f) f.AddListener(_ => raised++);
                if (field.GetValue(_link.scene.events) is UnityEngine.Events.UnityEvent<string> s) s.AddListener(_ => raised++);
                if (field.GetValue(_link.scene.events) is UnityEngine.Events.UnityEvent<Vector2> v) v.AddListener(_ => raised++);
            }
            settings.ApplySite(Site());
            CollectionAssert.AreEquivalent(before, Values(settings));
            Assert.AreEqual(0, raised);
            Assert.IsTrue(settings.IsSiteControlled);
        }

        [Test]
        public void SiteSettings_UndoWhatTheWorldSet_AndNothingInTheWorldChangesThemAfter()
        {
            var settings = UseSettingsAndAbilities();
            var defaults = Values(settings);
            PageSets(PageAwayFromDefaults + P + "SettingsLocked" + S + "1" + P + "PhysicsSettingsLocked" + S + "1");
            foreach (var value in Values(settings)) Assert.AreNotEqual(defaults[value.Key], value.Value, value.Key + " was changed by the page");

            // Scripts may change physics: Never (with Any script, the default, the world keeps what it changed).
            settings.ApplySite(Site("script_physics", "off"));
            CollectionAssert.AreEquivalent(defaults, Values(settings));

            settings.IsSettingsLocked = settings.IsPhysicsSettingsLocked = false; // the locks are not what stops them
            PageSets(PageAwayFromDefaults);
            CollectionAssert.AreEquivalent(defaults, Values(settings), "the page");
            var component = ComponentAwayFromDefaults();
            ApplyComponent(component);
            CollectionAssert.AreEquivalent(defaults, Values(settings), "a Settings component");
            ApplyComponent(component, PropertyName.enableTeleport, PropertyName.physicsMoveSpeed, PropertyName.isMegaphoneLocked, PropertyName.clippingPlane);
            CollectionAssert.AreEquivalent(defaults, Values(settings), "its properties changing");

            float? rate = null;
            _link.scene.events.OnRefreshRateChanged.AddListener(r => rate = r);
            PageSetsRefreshRateTheOldWay(90f);
            Assert.IsNull(rate, "the old refresh rate call");
        }

        [Test]
        public void WithoutSiteSettings_ThePageAndTheComponentStillSetThem()
        {
            var settings = UseSettings();
            var defaults = Values(settings);
            Assert.IsFalse(settings.IsSiteControlled);
            float? rate = null;
            _link.scene.events.OnRefreshRateChanged.AddListener(r => rate = r);
            PageSetsRefreshRateTheOldWay(90f);
            Assert.AreEqual(90f, settings.RefreshRate, "the old refresh rate call");
            Assert.AreEqual(90f, rate);
            settings.ApplySite(Site("script_physics", "off"));
            Assert.AreEqual(72f, rate, "the owner's, over the old call's");
            settings = UseSettings();
            ApplyComponent(ComponentAwayFromDefaults());
            settings.EnableAvatars = false; // the component has no such property
            foreach (var value in Values(settings)) Assert.AreNotEqual(defaults[value.Key], value.Value, value.Key);
        }

        [Test]
        public void SiteSettings_TakeEachValue()
        {
            var settings = UseSettings();
            settings.ApplySite(Site("enable_teleport", false, "teleport_max_range", 12.5, "enable_run", false, "enable_force_grab", false,
                "enable_spider_man", true, "enable_bird_flight", false, "enable_nametags", false, "enable_radar", false,
                "enable_hand_hold", false, "enable_avatars", false, "enable_user_ui_collider", false, "enable_browser_streaming", false,
                "voice_distance_multiplier", 0.1, "megaphone", "everyone", "megaphone_distance_multiplier", 100L, "enable_safety_net", false,
                "safety_net_height", -5.5, "enable_distance_limit", false, "refresh_rate", 120, "clipping_near", 0.001, "clipping_far", 50000.0,
                "avatar_sync_mode", "action", "physics_move_speed", 1.0, "physics_move_acceleration", 2.2, "physics_air_control_speed", 3.0,
                "physics_air_control_acceleration", 4.0, "physics_drag", 5.0, "physics_jump_strength", 6.0, "physics_hand_position_strength", 7.0,
                "physics_hand_rotation_strength", 8.0, "physics_hand_springiness", 0.01, "physics_grapple_range", 9.0,
                "physics_grapple_reel_speed", 11.0, "physics_grapple_springiness", 12.0, "physics_gorilla_mode", true,
                "enable_portals", false, "allow_custom_avatars", false, "allow_custom_avatar_scripting", true,
                "physics_free_fall_angular_drag", 2.5, "player_scale", 0.5));
            CollectionAssert.AreEquivalent(new Dictionary<string, object>
            {
                ["PlayerScale"] = 0.5f,
                ["EnablePortals"] = false,
                ["CustomAvatarsAllowed"] = false,
                ["IsCustomAvatarsLocked"] = false,
                ["CustomAvatarScriptingAllowed"] = true,
                ["IsCustomAvatarScriptingLocked"] = false,
                ["PhysicsFreeFallAngularDrag"] = 2.5f,
                ["EnableTeleport"] = false,
                ["TeleportMaxRange"] = 12.5f,
                ["EnableRun"] = false,
                ["EnableForceGrab"] = false,
                ["EnableSpiderMan"] = true,
                ["EnableBirdFlight"] = false,
                ["EnableNametags"] = false,
                ["EnableRadar"] = false,
                ["EnableHandHold"] = false,
                ["EnableAvatars"] = false,
                ["EnableUserUICollider"] = false,
                ["EnableBrowserStreaming"] = false,
                ["VoiceDistanceMultiplier"] = 0.1f,
                ["EnableMegaphone"] = true,
                ["IsMegaphoneLocked"] = false,
                ["MegaphoneDistanceMultiplier"] = 100f,
                ["EnableSafetyNet"] = false,
                ["SafetyNetHeight"] = -5.5f,
                ["EnableDistanceLimit"] = false,
                ["RefreshRate"] = 120f,
                ["ClippingPlane"] = new Vector2(0.001f, 50000f),
                ["AvatarSyncMode"] = "action",
                ["PhysicsMoveSpeed"] = 1f,
                ["PhysicsMoveAcceleration"] = 2.2f,
                ["PhysicsAirControlSpeed"] = 3f,
                ["PhysicsAirControlAcceleration"] = 4f,
                ["PhysicsDrag"] = 5f,
                ["PhysicsJumpStrength"] = 6f,
                ["PhysicsHandPositionStrength"] = 7f,
                ["PhysicsHandRotationStrength"] = 8f,
                ["PhysicsHandSpringiness"] = 0.01f,
                ["PhysicsGrappleRange"] = 9f,
                ["PhysicsGrappleReelSpeed"] = 11f,
                ["PhysicsGrappleSpringiness"] = 12f,
                ["PhysicsGorillaMode"] = true,
            }, Values(settings));
        }

        [Test]
        public void SiteSettings_AValueThatCannotBeRight_IsTheDefault()
        {
            var settings = UseSettings();
            var defaults = Values(settings);
            settings.ApplySite(Site("enable_teleport", "false", "enable_run", 0L, "teleport_max_range", -1.0, "voice_distance_multiplier", 11.0,
                "megaphone", "nobody", "megaphone_distance_multiplier", 0.01, "safety_net_height", double.NaN, "refresh_rate", 1000.0,
                "clipping_far", double.PositiveInfinity, "avatar_sync_mode", 1L, "physics_move_speed", "9", "physics_move_acceleration", 1.0,
                "physics_drag", -1.0, "physics_hand_springiness", 0.0, "physics_grapple_range", null, "physics_gorilla_mode", "true", "not_a_setting", 1.0,
                "player_scale", 0.2));
            CollectionAssert.AreEquivalent(defaults, Values(settings));
            settings.ApplySite(Site("clipping_near", 5.0, "clipping_far", 4.0));
            Assert.AreEqual(new Vector2(0.02f, 1500f), settings.ClippingPlane, "near beyond far");
        }

        [Test]
        public void SiteSettings_LeaveTheRestToTheWorld()
        {
            var settings = UseSettings();
            settings.ApplySite(Site());
            PageSets("EnableGuests" + S + "0" + P + "EnableObjectSpawning" + S + "0" + P + "ObjectSpawningLocked" + S + "1" + P +
                     "VisualScriptingAcceleration" + S + "on" + P + "SpawnPoint" + S + "1" + MessageDelimiters.TERTIARY + "1" +
                     MessageDelimiters.TERTIARY + "2" + MessageDelimiters.TERTIARY + "3" + MessageDelimiters.TERTIARY + "90");
            Assert.IsFalse(settings.EnableGuests);
            Assert.IsFalse(settings.EnableObjectSpawning);
            Assert.IsTrue(settings.IsObjectSpawningLocked);
            Assert.AreEqual(VisualScriptingAcceleration.ForceOn, settings.VisualScriptingAcceleration);
            Assert.AreEqual(new Vector4(1, 2, 3, 90), settings.SpawnPoint);
        }

        [Test]
        public void SiteSettings_MegaphoneChoices_AndWhatChangesOnARejoin()
        {
            var settings = UseSettings();
            var locks = new List<bool>();
            _link.scene.events.OnIsMegaphoneLockedChanged.AddListener(locks.Add);
            PageSets("MegaphoneLocked" + S + "1");

            // Scripts may change physics: Never (with Any script the world's own lock stays).
            settings.ApplySite(Site("script_physics", "off", "megaphone", "everyone"));
            Assert.IsTrue(settings.EnableMegaphone);
            Assert.IsFalse(settings.IsMegaphoneLocked, "the owner's choice, over the world's lock");
            settings.ApplySite(Site("script_physics", "off", "megaphone", "moderators"));
            Assert.IsFalse(settings.EnableMegaphone);
            Assert.IsTrue(settings.IsMegaphoneLocked);
            settings.ApplySite(Site("script_physics", "off", "megaphone", "moderators"));
            settings.ApplySite(Site("script_physics", "off"));
            Assert.IsFalse(settings.EnableMegaphone);
            Assert.IsFalse(settings.IsMegaphoneLocked);
            CollectionAssert.AreEqual(new[] { true, false, true, false }, locks);
        }

        [Test]
        public void SiteSettings_ACustomAvatarLock_IsTheWorldsOnlyWithAnyScript()
        {
            // Never: neither the page nor a Settings component can lock them once the site decides.
            var settings = UseSettings();
            settings.ApplySite(Site("script_physics", "off"));
            PageSets("CustomAvatarsLocked" + S + "1");
            var component = _go.AddComponent<BSSettings>();
            component.isCustomAvatarScriptingLocked = true;
            ApplyComponent(component);
            Assert.IsFalse(settings.IsCustomAvatarsLocked, "the page");
            Assert.IsFalse(settings.IsCustomAvatarScriptingLocked, "a Settings component");

            // Any script: the world's own locks still lock.
            settings = UseSettings();
            settings.ApplySite(Site("allow_custom_avatars", false));
            PageSets("CustomAvatarsLocked" + S + "1");
            ApplyComponent(component);
            Assert.IsTrue(settings.IsCustomAvatarsLocked, "the page");
            Assert.IsTrue(settings.IsCustomAvatarScriptingLocked, "a Settings component");

            // A lock sent as "0" does nothing, so it doesn't make the switch the world's: the owner's still applies.
            settings = UseSettings();
            PageSets("CustomAvatarsLocked" + S + "0" + P + "MegaphoneLocked" + S + "0");
            settings.ApplySite(Site("allow_custom_avatars", false, "megaphone", "moderators"));
            Assert.IsFalse(settings.CustomAvatarsAllowed, "the owner's switch");
            Assert.IsTrue(settings.IsMegaphoneLocked, "the owner's megaphone choice");
        }

        [Test]
        public void SiteSettings_EndWithTheWorld()
        {
            var settings = UseSettings();
            var defaults = Values(settings);
            settings.ApplySite(Site("enable_run", false, "megaphone", "moderators", "physics_jump_strength", 4.0));
            settings.Reset().GetAwaiter().GetResult();
            Assert.IsFalse(settings.IsSiteControlled);
            CollectionAssert.AreEquivalent(defaults, Values(settings));
            PageSets("EnableRun" + S + "0");
            Assert.IsFalse(settings.EnableRun, "the next page's own again");
            Assert.Throws<ArgumentNullException>(() => settings.ApplySite(null));
        }

        // ------------------------------------------------------------------------------------------------ event order

        [Test]
        public void AGraphThatThrows_DoesNotCostThePageItsOneShot()
        {
            var hook = new EventHook("OnOneShot");
            Action<CustomEventArgs> throwing = _ => throw new InvalidOperationException("graph");
            EventBus.Register(hook, throwing);
            try
            {
                Assert.Throws<InvalidOperationException>(() => _link.OnOneShot("hello", "u1", false));
            }
            finally
            {
                EventBus.Unregister(hook, throwing);
            }
            CollectionAssert.AreEqual(new[] { "!e!on!" + P + "u1" + S + "0" + S + "hello" }, _sent);
        }
    }
}
