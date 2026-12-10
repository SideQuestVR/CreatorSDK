#if GREENFIELD_PROJECT
using System;
using System.Linq;
using NUnit.Framework;
using Unity.VisualScripting;
using UnityEngine;
using UnityObject = UnityEngine.Object;

namespace BS.SDKEditor.Tests
{
    /// <summary>
    /// What a copy's scripts can't get past at any safety level (ScopedCalls): light and colour flashes, how fast its body goes
    /// and how often it is pushed, particles emitted by script, a line's points, a light's reach. And which copies run the nodes
    /// marked "full" (GraphScope): the owner's, and Full Trust ones.
    /// </summary>
    public class ContentLevelCapsTests
    {
        GameObject content;
        float now;

        [SetUp]
        public void SetUp()
        {
            content = new GameObject("copy");
            content.SetActive(false);
            now = 100f;
            ScopedCalls.timeNow = () => now;
        }

        [TearDown]
        public void TearDown()
        {
            ScopedCalls.timeNow = () => Time.unscaledTime;
            UnityObject.DestroyImmediate(content);
        }

        GraphScope Scope(ContentKind kind = ContentKind.Object, bool isOwner = true, bool ownerNodesHere = false) =>
            GraphScope.Create(content, "caps test", kind, isOwner, "rsid|caps", ownerNodesHere);

        // ------------------------------------------------------------------ flashes

        [Test]
        public void ThreeOpposingChangesASecond_TheFourthIsHeld()
        {
            var scope = Scope();
            var light = content.AddComponent<Light>();
            Assert.IsTrue(ScopedCalls.MayChange(scope, light, "color", 0f), "the first is where it starts");
            Assert.IsTrue(ScopedCalls.MayChange(scope, light, "color", 1f), "up");
            Assert.IsTrue(ScopedCalls.MayChange(scope, light, "color", 0f), "down");
            Assert.IsTrue(ScopedCalls.MayChange(scope, light, "color", 1f), "up");
            Assert.IsFalse(ScopedCalls.MayChange(scope, light, "color", 0f), "a fourth in the second");
            Assert.IsTrue(ScopedCalls.MayChange(scope, light, "color", 1f), "staying where it is was never a change");
            now += 1.01f;
            Assert.IsTrue(ScopedCalls.MayChange(scope, light, "color", 0f), "a second later");
        }

        [Test]
        public void FadesAndFlickersNeverCount()
        {
            var scope = Scope();
            var light = content.AddComponent<Light>();
            for (var i = 0; i <= 100; i++) Assert.IsTrue(ScopedCalls.MayChange(scope, light, "intensity", i / 100f), "up " + i);
            for (var i = 100; i >= 0; i--) Assert.IsTrue(ScopedCalls.MayChange(scope, light, "intensity", i / 100f), "down " + i);
            for (var i = 0; i < 50; i++) Assert.IsTrue(ScopedCalls.MayChange(scope, light, "intensity", i % 2 == 0 ? 0.05f : 0f), "flicker " + i);
        }

        [Test]
        public void TheBudgetIsTheCopysNotEachLights()
        {
            var scope = Scope();
            var lights = Enumerable.Range(0, 4).Select(i =>
            {
                var part = new GameObject("light " + i);
                part.transform.SetParent(content.transform, false);
                return part.AddComponent<Light>();
            }).ToArray();
            foreach (var light in lights) ScopedCalls.MayChange(scope, light, "color", 0f);
            Assert.IsTrue(ScopedCalls.MayChange(scope, lights[0], "color", 1f));
            Assert.IsTrue(ScopedCalls.MayChange(scope, lights[1], "color", 1f));
            Assert.IsTrue(ScopedCalls.MayChange(scope, lights[2], "color", 1f));
            Assert.IsFalse(ScopedCalls.MayChange(scope, lights[3], "color", 1f));
        }

        [Test]
        public void AHeldLightKeepsItsColour()
        {
            var scope = Scope();
            var light = content.AddComponent<Light>();
            light.color = Color.black;
            var color = new Member(typeof(Light), nameof(Light.color));
            object Set(Color value)
            {
                var allowed = ScopedCalls.BeforeSet(scope, color, light, value);
                light.color = (Color)allowed;
                return allowed;
            }
            Set(Color.black);
            Set(Color.white);
            Set(Color.black);
            Set(Color.white);
            Assert.AreEqual(Color.white, Set(Color.black), "held at white");
            Assert.AreEqual(Color.white, light.color);
        }

        [Test]
        public void AMaterialsColourIsHeldToo()
        {
            var scope = Scope();
            var material = new Material(Shader.Find("Hidden/Internal-Colored") ?? Shader.Find("Sprites/Default"));
            try
            {
                var setColor = new Member(typeof(Material), nameof(Material.SetColor), new[] { typeof(string), typeof(Color) });
                bool Ran(Color value)
                {
                    var arguments = new object[] { "_Color", value };
                    ScopedCalls.Invoke(scope, setColor, material, arguments, true);
                    return material.GetColor("_Color") == value;
                }
                Assert.IsTrue(Ran(Color.black));
                Assert.IsTrue(Ran(Color.white));
                Assert.IsTrue(Ran(Color.black));
                Assert.IsTrue(Ran(Color.white));
                Assert.IsFalse(Ran(Color.black), "held");
                Assert.AreEqual(Color.white, material.GetColor("_Color"));
            }
            finally
            {
                UnityObject.DestroyImmediate(material);
            }
        }

        // ------------------------------------------------------------------ lights and lines

        [Test]
        public void ALightsReachAndBrightnessAreItsKinds()
        {
            var light = content.AddComponent<Light>();
            var range = new Member(typeof(Light), nameof(Light.range));
            var intensity = new Member(typeof(Light), nameof(Light.intensity));
            var objectScope = Scope();
            Assert.AreEqual(ScopedCalls.MaxLightRange, ScopedCalls.BeforeSet(objectScope, range, light, 1000f));
            Assert.AreEqual(ScopedCalls.MaxLightIntensity, ScopedCalls.BeforeSet(objectScope, intensity, light, 1000f));
            var avatar = new GameObject("avatar");
            avatar.SetActive(false);
            try
            {
                var avatarLight = avatar.AddComponent<Light>();
                var avatarScope = GraphScope.Create(avatar, "caps test", ContentKind.Avatar, true, "rsid|avatar");
                Assert.AreEqual(ScopedCalls.MaxAvatarLightRange, ScopedCalls.BeforeSet(avatarScope, range, avatarLight, 1000f));
                Assert.AreEqual(ScopedCalls.MaxAvatarLightIntensity, ScopedCalls.BeforeSet(avatarScope, intensity, avatarLight, 1000f));
            }
            finally
            {
                UnityObject.DestroyImmediate(avatar);
            }
        }

        [Test]
        public void ALineHasAtMostAListsPoints()
        {
            var line = content.AddComponent<LineRenderer>();
            var count = new Member(typeof(LineRenderer), nameof(LineRenderer.positionCount));
            Assert.AreEqual(ScopedCalls.MaxLinePositions, ScopedCalls.BeforeSet(Scope(), count, line, int.MaxValue));
            Assert.AreEqual(ScopedValues.MaxItems, ScopedCalls.MaxLinePositions);
        }

        // ------------------------------------------------------------------ bodies

        [Test]
        public void ABodyGoesNoFasterThanTheCaps()
        {
            var scope = Scope();
            var body = content.AddComponent<Rigidbody>();
            var velocity = new Member(typeof(Rigidbody), nameof(Rigidbody.linearVelocity));
            var spin = new Member(typeof(Rigidbody), nameof(Rigidbody.angularVelocity));
            Assert.AreEqual(ScopedCalls.MaxSpeed, ((Vector3)ScopedCalls.BeforeSet(scope, velocity, body, new Vector3(100, 0, 0))).magnitude, 1e-3f);
            Assert.AreEqual(new Vector3(0, 3, 4), ScopedCalls.BeforeSet(scope, velocity, body, new Vector3(0, 3, 4)), "slower is as it was");
            Assert.AreEqual(ScopedCalls.MaxSpin, ((Vector3)ScopedCalls.BeforeSet(scope, spin, body, new Vector3(0, 0, 1000))).magnitude, 1e-3f);
            Assert.LessOrEqual(body.maxLinearVelocity, ScopedCalls.MaxSpeed, "and pushes can't take it past either");
            Assert.LessOrEqual(body.maxAngularVelocity, ScopedCalls.MaxSpin);
        }

        [Test]
        public void SixtyPushesASecond()
        {
            var scope = Scope();
            var body = content.AddComponent<Rigidbody>();
            var pushed = Enumerable.Range(0, 100).Count(_ => ScopedCalls.MayPush(scope, body));
            Assert.AreEqual(ScopedCalls.MaxPushesPerSecond, pushed);
            Assert.LessOrEqual(body.maxLinearVelocity, ScopedCalls.MaxSpeed);
            now += 0.5f;
            Assert.AreEqual(ScopedCalls.MaxPushesPerSecond / 2, Enumerable.Range(0, 100).Count(_ => ScopedCalls.MayPush(scope, body)), "half a second later");
            foreach (var name in new[] { "AddForce", "AddRelativeForce", "AddForceAtPosition", "AddTorque", "AddRelativeTorque", "AddExplosionForce" })
                Assert.IsTrue(ScopedCalls.IsPush(name), name);
            Assert.IsFalse(ScopedCalls.IsPush("Sleep"));
        }

        // ------------------------------------------------------------------ particles

        [Test]
        public void EmitMakesAtMost200ACall_And1000ASecond()
        {
            var scope = Scope();
            var arguments = new object[] { 500 };
            Assert.IsTrue(ScopedCalls.MayEmit(scope, arguments));
            Assert.AreEqual(ScopedCalls.MaxEmitPerCall, arguments[0]);
            for (var i = 0; i < 4; i++) Assert.IsTrue(ScopedCalls.MayEmit(scope, new object[] { 200 }), "call " + i);
            Assert.IsFalse(ScopedCalls.MayEmit(scope, new object[] { 1 }), "a thousand this second");
            now += 0.1f;
            var more = new object[] { 200 };
            Assert.IsTrue(ScopedCalls.MayEmit(scope, more));
            // A tenth of a second's worth (99 or 100: the clock is a float).
            Assert.That((int)more[0], Is.InRange(99, 100), "a tenth of a second's worth");
            Assert.IsFalse(ScopedCalls.MayEmit(scope, new object[] { 0 }), "none is nothing to do");
            var withParameters = new object[] { new ParticleSystem.EmitParams(), 300 };
            now += 1f;
            Assert.IsTrue(ScopedCalls.MayEmit(scope, withParameters));
            Assert.AreEqual(ScopedCalls.MaxEmitPerCall, withParameters[1]);
        }

        // ------------------------------------------------------------------ whose copy runs "full" nodes

        [Test]
        public void FullNodesRunOnTheOwnersCopyAndAtFullTrust_NotAtBalanced()
        {
            var unit = new BS.VisualScripting.SendHapticImpulse();
            var graph = new FlowGraph();
            graph.units.Add(unit);

            Assert.IsTrue(BanterStubsAllowed.IsFullOnlyIn(ContentKind.Object, "BS.VisualScripting.SendHapticImpulse"));
            Assert.IsTrue(BanterStubsAllowed.IsOwnerOnlyIn(ContentKind.Object, "BS.VisualScripting.SendHapticImpulse"), "the old name");

            var balanced = GraphScope.Create(Fresh("balanced"), "balanced", ContentKind.Object, false, "rsid|b");
            var fullTrust = GraphScope.Create(Fresh("full"), "full", ContentKind.Object, false, "rsid|f", ownerNodesHere: true);
            var owners = GraphScope.Create(Fresh("owner"), "owner", ContentKind.Object, true, "rsid|o");
            Assert.IsFalse(balanced.RunsFullNodes);
            Assert.IsTrue(fullTrust.RunsFullNodes);
            Assert.IsFalse(fullTrust.isOwner, "Full Trust never makes a copy the owner's");
            Assert.IsTrue(owners.RunsFullNodes);
            foreach (var scope in new[] { balanced, fullTrust, owners }) Assert.IsFalse(BanterStubsAllowed.IsBlockedAtStartInObject(graph, scope));

            Assert.Throws<GraphBudgetException>(() => balanced.CheckRuns(unit));
            Assert.Throws<GraphScopeException>(() => balanced.CheckRuns(unit, reading: true));
            Assert.DoesNotThrow(() => fullTrust.CheckRuns(unit));
            Assert.DoesNotThrow(() => owners.CheckRuns(unit));
        }

        [TestCase("BS.VisualScripting.IsHeldByMe")]
        [TestCase("BS.VisualScripting.HolderId")]
        [TestCase("BS.VisualScripting.HolderPose")]
        [TestCase("BS.VisualScripting.HolderHaptics")]
        [TestCase("BS.VisualScripting.SelfCast")]
        public void TheHolderNodesAndSelfCastRunAtBalanced(string id)
        {
            foreach (var kind in new[] { ContentKind.Object, ContentKind.Avatar })
            {
                Assert.IsTrue(BanterStubsAllowed.IsListedIn(kind, id), id);
                Assert.IsFalse(BanterStubsAllowed.IsFullOnlyIn(kind, id), id);
            }
        }

        [TestCase("BS.VisualScripting.AttachToPlayer", true)]
        [TestCase("BS.VisualScripting.SendHapticImpulse", false)]
        [TestCase("BS.VisualScripting.GetLocalUserInfo", false)]
        [TestCase("BS.VisualScripting.GetLocalUserState", false)]
        [TestCase("BS.VisualScripting.SetSyncedValue", false)]
        [TestCase("UnityEngine.Physics.Raycast(UnityEngine.Vector3,UnityEngine.Vector3,UnityEngine.RaycastHit&,System.Single)", false)]
        [TestCase("BS.BSVideoPlayer.Url(Set)", false)]
        public void WhatReadsOrSensesPlayersOrTakesAnAddressRunsOnlyAtFullTrust(string id, bool objectsOnly)
        {
            foreach (var kind in objectsOnly ? new[] { ContentKind.Object } : new[] { ContentKind.Object, ContentKind.Avatar })
            {
                Assert.IsTrue(BanterStubsAllowed.IsListedIn(kind, id), kind + " " + id);
                Assert.IsTrue(BanterStubsAllowed.IsFullOnlyIn(kind, id), kind + " " + id);
            }
        }

        GameObject Fresh(string name)
        {
            var go = new GameObject(name);
            go.SetActive(false);
            go.transform.SetParent(content.transform, false);
            return go;
        }
    }
}
#endif
