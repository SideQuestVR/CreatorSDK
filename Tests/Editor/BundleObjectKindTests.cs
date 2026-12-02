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

        [TestCase(20, TestName = "Camera")]
        [TestCase(81, TestName = "AudioListener")]
        [TestCase(223, TestName = "Canvas")]
        [TestCase(218, TestName = "Terrain")]
        [TestCase(215, TestName = "ReflectionProbe")]
        [TestCase(220, TestName = "LightProbeGroup")]
        [TestCase(59, TestName = "HingeJoint")]
        [TestCase(153, TestName = "ConfigurableJoint")]
        [TestCase(182, TestName = "WindZone")]
        [TestCase(328, TestName = "VideoPlayer")]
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

        [TestCase("BS.SDK.dll", "BS", "BSBillboard")]
        [TestCase("BS.SDK.dll", "BS", "BSObjectId")]
        [TestCase("BS.SDK.dll", "BS", "BSGrababble")]
        public void AListedScriptPasses(string assembly, string ns, string cls) => AssertPassed(CheckObject(ScriptedObject(assembly, ns, cls)));

        [TestCase("BSTeleporter")]
        [TestCase("BSSettings")]
        [TestCase("BSBrowser")]
        [TestCase("BSPortal")]
        [TestCase("BSGLTF")]
        [TestCase("BSKitItem")]
        [TestCase("BSAssetBundle")]
        [TestCase("BSSyncedObject")]
        [TestCase("BSGrantXP")]
        [TestCase("BSSpawnerObject")]
        [TestCase("BSVideoPlayer")]
        [TestCase("BSLargeWorld")]
        [TestCase("BSSeat")]
        [TestCase("BSMirror")]
        public void AnSdkScriptThatActsOnTheWorldIsRefusedInAnObject(string cls)
        {
            var bundle = ScriptedObject("BS.SDK.dll", "BS", cls);
            AssertRefused(CheckObject(bundle), BundleRule.ObjectScript);
            AssertPassed(Check(bundle, BundleCheckOptions.Kit()));
        }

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
