using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using BS.Security;
using NUnit.Framework;

namespace BS.SDKEditor.Tests
{
    /// <summary>Inventory objects in the pre-load check: what one may be made of, and that its verdict always counts.</summary>
    public partial class BundlePreloadCheckTests
    {
        const string ObjectCab = "CAB-0123456789abcdef";

        static readonly N transformTree = new N("Transform", "Base", -1, false, Str("m_Name"));

        static Obj Native(long pathId, int classId) => new Obj { PathId = pathId, ClassId = classId, Tree = transformTree, Data = w => w.Str("") };

        static byte[] ObjectBundle(params Obj[] objects) => Bundle((ObjectCab, SerializedFile(new[] { GameObject(1, "Chair"), Native(90, 4) }.Concat(objects).ToArray())));

        static byte[] ScriptedObject(string assembly, string ns, string cls) =>
            ObjectBundle(Script(2, assembly, ns, cls), Behaviour(3, 2, MonoBehaviourBase(), w => { }));

        static BundleVerdict CheckObject(byte[] bundle) => Check(bundle, BundleCheckOptions.Object());

        [Test]
        public void APlainObjectPasses() => AssertPassed(CheckObject(ObjectBundle(Native(4, 33), Native(5, 23), Native(6, 43), Native(7, 21), Native(8, 65), Native(9, 54))));

        [TestCase(81, TestName = "AudioListener")]
        [TestCase(223, TestName = "Canvas")]
        [TestCase(218, TestName = "Terrain")]
        [TestCase(220, TestName = "LightProbeGroup")]
        [TestCase(182, TestName = "WindZone")]
        [TestCase(143, TestName = "CharacterController")]
        [TestCase(195, TestName = "NavMeshAgent")]
        [TestCase(72, TestName = "ComputeShader")]
        [TestCase(167, TestName = "AudioReverbZone")]
        public void AClassThatReachesOutsideTheObjectIsRefused(int classId)
        {
            var bundle = ObjectBundle(Native(4, classId));
            AssertRefused(CheckObject(bundle), BundleRule.ObjectClass);
            AssertPassed(Check(bundle, BundleCheckOptions.Kit()));
        }

        // Allowed in the file since the safety levels: the owner's copy has them, and other players' copies keep them only at the
        // level the content table gives them (a camera, video and reflections at Full Trust; joints from Safe on objects).
        [TestCase(20, TestName = "CameraMayBeInAnObject")]
        [TestCase(215, TestName = "ReflectionProbeMayBeInAnObject")]
        [TestCase(59, TestName = "HingeJointMayBeInAnObject")]
        [TestCase(153, TestName = "ConfigurableJointMayBeInAnObject")]
        [TestCase(328, TestName = "VideoPlayerMayBeInAnObject")]
        public void AClassALevelRunsPasses(int classId) => AssertPassed(CheckObject(ObjectBundle(Native(4, classId))));

        [TestCase("BS.SDK.dll", "BS", "BSBillboard")]
        [TestCase("BS.SDK.dll", "BS", "BSObjectId")]
        [TestCase("BS.SDK.dll", "BS", "BSGrababble")]
        public void AListedScriptPasses(string assembly, string ns, string cls) => AssertPassed(CheckObject(ScriptedObject(assembly, ns, cls)));

        /// <summary>Its assembly is denied to worlds, but the object and avatar tables list it (custom avatars with jiggle were refused).</summary>
        [Test]
        public void AJiggleRigPassesInPlayerContentOnly()
        {
            const string assembly = "com.gator-dragon-games.jigglephysics.dll", space = "GatorDragonGames.JigglePhysics";
            var rig = ScriptedObject(assembly, space, "JiggleRig");
            AssertPassed(CheckObject(rig));
            AssertPassed(Check(rig, BundleCheckOptions.Avatar()));
            AssertRefused(Check(rig, BundleCheckOptions.Kit()), BundleRule.DeniedScript);
            // Nothing else in that assembly.
            var other = ScriptedObject(assembly, space, "JiggleUpdateExample");
            AssertRefused(CheckObject(other), BundleRule.DeniedScript);
            AssertRefused(Check(other, BundleCheckOptions.Avatar()), BundleRule.DeniedScript);
        }

        /// <summary>The world lists must not refuse what the object and avatar tables allow.</summary>
        [Test]
        public void NoListedScriptIsDenied()
        {
            foreach (var options in new[] { BundleCheckOptions.Object(), BundleCheckOptions.Avatar() })
            {
                foreach (var name in options.Profile.Components.Keys.Concat(options.Profile.Assets))
                {
                    foreach (var type in BundleTypeResolver.ResolveTypeName(name) ?? Array.Empty<Type>())
                    {
                        if (!typeof(UnityEngine.MonoBehaviour).IsAssignableFrom(type)) continue;
                        var verdict = Check(ScriptedObject(type.Assembly.GetName().Name + ".dll", type.Namespace, type.Name), options);
                        Assert.IsFalse(verdict.Reasons.Any(r => r.Rule == BundleRule.DeniedScript), options.KindName + ", " + verdict.Describe(name));
                    }
                }
            }
        }

        [TestCase("BSTeleporter")]
        [TestCase("BSSettings")]
        [TestCase("BSPortal")]
        [TestCase("BSKitItem")]
        [TestCase("BSAssetBundle")]
        [TestCase("BSSyncedObject")]
        [TestCase("BSGrantXP")]
        [TestCase("BSSpawnerObject")]
        [TestCase("BSLargeWorld")]
        public void AnSdkScriptThatActsOnTheWorldIsRefusedInAnObject(string cls)
        {
            var bundle = ScriptedObject("BS.SDK.dll", "BS", cls);
            AssertRefused(CheckObject(bundle), BundleRule.ObjectScript);
            AssertPassed(Check(bundle, BundleCheckOptions.Kit()));
        }

        // A browser, video, a model by address and a mirror run only on Full Trust copies; a seat from Balanced.
        [TestCase("BSBrowser")]
        [TestCase("BSGLTF")]
        [TestCase("BSVideoPlayer")]
        [TestCase("BSSeat")]
        [TestCase("BSPointerRange")]
        [TestCase("BSMirror")]
        public void AnSdkScriptALevelRunsPassesInAnObject(string cls) => AssertPassed(CheckObject(ScriptedObject("BS.SDK.dll", "BS", cls)));

        [Test]
        public void AMissingScriptOrNoScriptIsRefused()
        {
            AssertRefused(CheckObject(ScriptedObject("NoSuch.dll", "No", "Such")), BundleRule.ObjectScript);
            AssertRefused(CheckObject(ObjectBundle(Behaviour(3, 0, MonoBehaviourBase(), w => { }))), BundleRule.ObjectScript);
        }

        [Test]
        public void ASceneOrTooManyGameObjectsIsRefused()
        {
            var scene = SerializedFile(new[] { GameObject(1, "A") });
            AssertRefused(CheckObject(Bundle(("BuildPlayer-One", scene))), BundleRule.TooManyScenes);
            var many = Enumerable.Range(0, BundleObjectRules.MaxGameObjects).Select(i => GameObject(100 + i, "G")).ToArray();
            AssertRefused(CheckObject(ObjectBundle(many)), BundleRule.ObjectClass);
            AssertPassed(CheckObject(ObjectBundle(many.Skip(1).ToArray())));
        }

        // ---- events and animations

        [Test]
        public void AnEventThatCallsAnythingIsRefused()
        {
            var tree = MonoBehaviourBase(new N("UnityEvent", "loaded", -1, false, PersistentCalls()));
            Obj[] With(params Call[] calls) => new[] { Script(2, "BS.SDK.dll", "BS", "BSText"), Behaviour(3, 2, tree, w => WriteCalls(w, calls)) };
            // A listed call on its own part, which a world or kit may have.
            var call = new Call { Target = 1, TypeName = "UnityEngine.GameObject, UnityEngine.CoreModule", Method = "SetActive", Mode = 6 };
            AssertRefused(CheckObject(ObjectBundle(With(call))), BundleRule.ObjectEvent);
            AssertPassed(Check(ObjectBundle(With(call)), BundleCheckOptions.Kit()));
            AssertPassed(CheckObject(ObjectBundle(With())));
            AssertPassed(CheckObject(ObjectBundle(With(new Call { Method = "" })))); // never valid: Unity drops it
        }

        static N Bindings(string classField, N type = null) => Vector("genericBindings",
            new N("GenericBinding", "data", -1, false, new N("unsigned int", "path", 4), new N("unsigned int", "attribute", 4), PPtr("script"), type ?? Int(classField), Byte("customType")));

        static Obj Clip(long pathId, params int[] classes) => new Obj
        {
            PathId = pathId,
            ClassId = 74,
            Tree = new N("AnimationClip", "Base", -1, false, Str("m_Name"), Vector("m_Padding", Float("data")),
                new N("AnimationClipBindingConstant", "m_ClipBindingConstant", -1, false, Bindings("typeID")), Bool("m_Last")),
            Data = w =>
            {
                w.Str("Spin");
                w.I32(3); w.I32(1); w.I32(2); w.I32(3);
                w.I32(classes.Length);
                foreach (var id in classes) { w.I32(7); w.I32(8); w.I32(0); w.I64(0); w.I32(id); w.U8(0); w.Align(4); }
                w.U8(1); w.Align(4);
            },
        };

        static Obj LegacyClip(long pathId, int classId) => new Obj
        {
            PathId = pathId,
            ClassId = 74,
            Tree = new N("AnimationClip", "Base", -1, false, Str("m_Name"),
                Vector("m_FloatCurves", new N("FloatCurve", "data", -1, false, Vector("m_Curve", Float("data")), Str("attribute"), Str("path"), new N("Type*", "classID", 4), PPtr("script")))),
            Data = w =>
            {
                w.Str("Old");
                w.I32(2);
                foreach (var id in new[] { 4, classId }) { w.I32(1); w.I32(0); w.Str("m_LocalScale.x"); w.Str("Part"); w.I32(id); w.I32(0); w.I64(0); }
            },
        };

        [Test]
        public void AnAnimationMayMoveAndShowParts()
        {
            AssertPassed(CheckObject(ObjectBundle(Clip(5, 1, 4, 23, 95, 96, 120, 137, 212, 224))));
            AssertPassed(CheckObject(ObjectBundle(Clip(5))));
            AssertPassed(CheckObject(ObjectBundle(LegacyClip(6, 23))));
        }

        [TestCase(82, TestName = "Animating AudioSource")]
        [TestCase(108, TestName = "Animating Light")]
        [TestCase(114, TestName = "Animating a script")]
        [TestCase(54, TestName = "Animating Rigidbody")]
        [TestCase(65, TestName = "Animating BoxCollider")]
        [TestCase(198, TestName = "Animating ParticleSystem")]
        [TestCase(0, TestName = "Animating nothing known")]
        public void AnAnimationOfAnythingElseIsRefused(int classId)
        {
            AssertRefused(CheckObject(ObjectBundle(Clip(5, 4, 4, classId))), BundleRule.ObjectAnimation);
            AssertRefused(CheckObject(ObjectBundle(LegacyClip(5, classId))), BundleRule.ObjectAnimation);
            AssertPassed(Check(ObjectBundle(Clip(5, 4, classId)), BundleCheckOptions.Kit()));
        }

        [Test]
        public void ABindingThatIsNotAClassIdIsRefused()
        {
            var curve = LegacyClip(5, 23);
            AssertPassed(CheckObject(ObjectBundle(curve)));
            curve.Tree.Children[1].Children[0].Children[1].Children[3].Type = "float";
            AssertRefused(CheckObject(ObjectBundle(curve)), BundleRule.TypeTreeShape);

            var clip = Clip(5, 4);
            clip.Tree = new N("AnimationClip", "Base", -1, false, Bindings("typeID", Long("typeID")));
            clip.Data = w => { w.I32(1); w.I32(7); w.I32(8); w.I32(0); w.I64(0); w.I64(4); w.U8(0); w.Align(4); };
            AssertRefused(CheckObject(ObjectBundle(clip)), BundleRule.TypeTreeShape);
        }

        // ---- what it comes to in memory

        static Obj Texture(long pathId, int format, int width, int height) => new Obj
        {
            PathId = pathId,
            ClassId = 28,
            Tree = new N("Texture2D", "Base", -1, false, Str("m_Name"), Int("m_Width"), Int("m_Height"), Int("m_CompleteImageSize"), Int("m_TextureFormat"), Int("m_ImageCount")),
            Data = w => { w.Str("T"); w.I32(width); w.I32(height); w.I32(0); w.I32(format); w.I32(1); },
        };

        [Test]
        public void CrunchedTexturesCountAsTheyAreUsed()
        {
            AssertPassed(CheckObject(ObjectBundle(Texture(5, 29, 4096, 4096), Texture(6, 29, 4096, 2048))));
            AssertRefused(CheckObject(ObjectBundle(Texture(5, 29, 16384, 16384))), BundleRule.TooLarge);
            AssertRefused(CheckObject(ObjectBundle(Enumerable.Range(0, 5).Select(i => Texture(5 + i, 65, 8192, 8192)).ToArray())), BundleRule.TooLarge);
            AssertRefused(CheckObject(ObjectBundle(Texture(5, 28, int.MaxValue, int.MaxValue))), BundleRule.TooLarge);
            // What isn't crunched is in the file as it is used, and counted there.
            AssertPassed(CheckObject(ObjectBundle(Texture(5, 10, 16384, 16384))));
            AssertPassed(Check(ObjectBundle(Texture(5, 29, 16384, 16384)), BundleCheckOptions.Kit()));
        }

        static Obj Sound(long pathId, long bytes) => new Obj
        {
            PathId = pathId,
            ClassId = 83,
            Tree = new N("AudioClip", "Base", -1, false, Str("m_Name"), Int("m_LoadType"),
                new N("StreamedResource", "m_Resource", -1, false, Str("m_Source"), new N("UInt64", "m_Offset", 8), new N("UInt64", "m_Size", 8)), Int("m_CompressionFormat")),
            Data = w => { w.Str("S"); w.I32(0); w.Str("archive:/CAB/CAB.resource"); w.I64(16); w.I64(bytes); w.I32(1); },
        };

        [Test]
        public void SoundIsBounded()
        {
            AssertPassed(CheckObject(ObjectBundle(Sound(5, 4 << 20), Sound(6, 6 << 20))));
            AssertRefused(CheckObject(ObjectBundle(Sound(5, 4 << 20), Sound(6, (6 << 20) + 1))), BundleRule.TooLarge);
            AssertRefused(CheckObject(ObjectBundle(Sound(5, -1))), BundleRule.TooLarge);
            AssertRefused(CheckObject(ObjectBundle(Sound(5, long.MaxValue), Sound(6, long.MaxValue))), BundleRule.TooLarge);
        }

        [Test]
        public void ABundleThatUnpacksTooLargeIsRefused()
        {
            // Stored, so the archive is as long as what it holds: the limit is on that, whatever the file was compressed to.
            var payload = new byte[(int)BundleObjectRules.MaxDataBytes];
            var bundle = Bundle((ObjectCab, SerializedFile(new[] { GameObject(1, "Chair"), Native(90, 4) }), 4), (ObjectCab + ".resS", payload, 0));
            AssertRefused(CheckObject(bundle), BundleRule.TooLarge);
            AssertPassed(Check(bundle, BundleCheckOptions.Kit()));
        }

        [Test]
        public void EveryListedTypeExists()
        {
            foreach (var name in BundleObjectRules.Components.Concat(BundleObjectRules.ScriptAssets).Concat(BundleObjectRules.GraphComponents))
            {
                Assert.IsTrue(AppDomain.CurrentDomain.GetAssemblies().Any(assembly => assembly.GetType(name) != null), name + " is not a type");
            }
            CollectionAssert.IsSubsetOf(BundleObjectRules.GraphComponents, BundleObjectRules.Components);
        }

        [Test]
        public void NoKindsVerdictStandsForAnothers()
        {
            var versions = new[] { BundleCheckOptions.World(), BundleCheckOptions.Kit(), BundleCheckOptions.Object() }
                .Select(options => BundleCheckPolicy.Versions(options, "e")).ToArray();
            Assert.AreEqual(3, versions.Distinct().Count());
            CollectionAssert.AreEqual(new[] { "World", "Kit", "Object" },
                new[] { BundleCheckOptions.World(), BundleCheckOptions.Kit(), BundleCheckOptions.Object() }.Select(options => options.KindName));
        }

        [Test]
        public async Task AnObjectsRefusalAlwaysStopsIt()
        {
            var refused = ScriptedObject("BS.SDK.dll", "BS", "BSTeleporter");
            var before = BundleCheckService.Mode;
            try
            {
                foreach (BundleCheckService.EnforcementMode mode in Enum.GetValues(typeof(BundleCheckService.EnforcementMode)))
                {
                    BundleCheckService.Mode = mode;
                    var asObject = await BundlePreloadHooks.CheckDecryptedAsync(refused, Request(BasisPreLoadCheck.Kind.Object));
                    StringAssert.StartsWith("This object was refused by the content check: ObjectScript", asObject, mode.ToString());
                    Assert.IsNull(await BundlePreloadHooks.CheckDecryptedAsync(refused, Request(BasisPreLoadCheck.Kind.Kit)), "a kit, " + mode);
                    Assert.IsNull(await BundlePreloadHooks.CheckDecryptedAsync(ObjectBundle(), Request(BasisPreLoadCheck.Kind.Object)), "a good object, " + mode);
                    StringAssert.StartsWith("This object was refused", await BundlePreloadHooks.CheckDecryptedAsync(null, Request(BasisPreLoadCheck.Kind.Object)));
                    Assert.IsFalse(BundlePreloadHooks.RecallDecrypted(Request(BasisPreLoadCheck.Kind.Object), 100).recalled, "nothing kept to recall, " + mode);
                }
            }
            finally
            {
                BundleCheckService.Mode = before;
            }
        }

        static BasisPreLoadCheck.Request Request(BasisPreLoadCheck.Kind kind) => new BasisPreLoadCheck.Request { Kind = kind, Url = "https://cdn.example/object.bin" };

        [Test]
        public void ObjectsHaveASmallerBudgetOfTheirOwn()
        {
            var options = BundleCheckOptions.Object();
            Assert.Less(options.WallClockBudget.Value, BundleCheckService.WallClockBudget);
            Assert.Less(options.ByteBudget.Value, BundleCheckService.ByteBudget);
            Assert.IsNull(BundleCheckOptions.World().WallClockBudget);
        }

        [Test]
        public async Task AStuckObjectCheckNeverLeavesAWorldUnchecked()
        {
            var grace = BundleCheckService.OverrunGrace;
            var release = new System.Threading.ManualResetEventSlim();
            BundleCheckService.OverrunGrace = TimeSpan.FromMilliseconds(50);
            try
            {
                var slow = BundleCheckOptions.Object();
                slow.WallClockBudget = TimeSpan.FromMilliseconds(50);
                var pass = CheckObject(ObjectBundle());
                var stuck = new List<Task<BundleCheckService.CheckRun>>();
                for (var i = 0; i < BundleCheckService.MaxAbandoned; i++)
                    stuck.Add(BundleCheckService.RunCheckAsync(() => { release.Wait(); return pass; }, slow));
                foreach (var check in stuck) Assert.AreEqual(BundleCheckService.CheckState.Unknown, (await check).State);
                Assert.AreEqual(BundleCheckService.MaxAbandoned, BundleCheckService.AbandonedChecksFor(slow));
                Assert.AreEqual(0, BundleCheckService.AbandonedChecks);

                Assert.AreEqual(BundleCheckService.CheckState.Unknown, (await BundleCheckService.RunCheckAsync(() => pass, slow)).State, "no more objects for now");
                Assert.AreEqual(BundleCheckService.CheckState.Judged, (await BundleCheckService.RunCheckAsync(() => pass, BundleCheckOptions.World())).State, "a world is still judged");
            }
            finally
            {
                BundleCheckService.OverrunGrace = grace;
                release.Set();
            }
            for (var i = 0; i < 100 && BundleCheckService.AbandonedChecksFor(BundleCheckOptions.Object()) > 0; i++) await Task.Delay(20);
            Assert.AreEqual(0, BundleCheckService.AbandonedChecksFor(BundleCheckOptions.Object()), "counted down once they end");
        }

        [Test]
        public void ObjectsCacheFilesAreNamedByTheirUrl()
        {
            var one = BasisIOManagement.UrlCacheIdentity("https://cdn.sidequestvr.com/file/1/a.bin");
            Assert.AreEqual(one, BasisIOManagement.UrlCacheIdentity(" https://cdn.sidequestvr.com/file/1/a.bin"));
            Assert.AreNotEqual(one, BasisIOManagement.UrlCacheIdentity("https://cdn.sidequestvr.com/file/2/a.bin"));
            StringAssert.StartsWith(BasisIOManagement.UrlCacheIdentityPrefix, one);
        }
    }
}
