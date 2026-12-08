using System;
using System.Linq;
using NUnit.Framework;
using Unity.VisualScripting;
using UnityEngine;
using UnityObject = UnityEngine.Object;

namespace BS.SDKEditor.Tests
{
    /// <summary>
    /// The holder nodes and Self Cast (ContentHolder), which other players' copies run at Balanced: they answer only for the
    /// player on this device while they hold the object, name nobody, buzz only the holding hand, gently and not often, and
    /// cast from inside the object without seeing players.
    /// </summary>
    public class ContentHolderTests
    {
        GameObject host;
        Flow flow;
        float now;
        int frame;

        [SetUp]
        public void SetUp()
        {
            host = new GameObject("Held Thing");
            var machine = host.AddComponent<ScriptMachine>();
            machine.nest.SwitchToEmbed(new FlowGraph());
            flow = Flow.New(GraphReference.New(machine, true));
            now = 10f;
            frame = 1;
            ContentHolder.timeNow = () => now;
            ContentHolder.frameNow = () => frame;
        }

        [TearDown]
        public void TearDown()
        {
            flow.Dispose();
            ContentHolder.LocalHands = null;
            ContentHolder.HolderKey = null;
            ContentHolder.RoomKey = null;
            ContentHolder.LocalPart = null;
            ContentHolder.LocalHaptic = null;
            ContentHolder.timeNow = () => Time.unscaledTime;
            ContentHolder.frameNow = () => Time.frameCount;
            UnityObject.DestroyImmediate(host);
        }

        [Test]
        public void NothingIsHeldUntilTheAppSaysSo()
        {
            Assert.IsFalse(ContentHolder.IsHeldByMe(flow));
            Assert.AreEqual("", ContentHolder.HolderId(flow));
            Assert.IsFalse(ContentHolder.TryGetPose(flow, HolderPart.Head, out _, out _));
            Assert.IsFalse(ContentHolder.Haptic(flow, 0.3f, 0.1f));
        }

        [Test]
        public void HeldByMeIsAboutThisCopy()
        {
            ContentHolder.LocalHands = go => go == host ? HeldHands.Right : HeldHands.None;
            Assert.IsTrue(ContentHolder.IsHeldByMe(flow));
            Assert.AreEqual(HeldHands.Right, ContentHolder.HandsHolding(flow));
            ContentHolder.LocalHands = go => HeldHands.None;
            Assert.IsFalse(ContentHolder.IsHeldByMe(flow));
        }

        [Test]
        public void TheHolderIdNamesNobody_AndIsTheRoomsOwn()
        {
            ContentHolder.HolderKey = go => "user-1234";
            ContentHolder.RoomKey = "room A";
            var id = ContentHolder.HolderId(flow);
            StringAssert.IsMatch("^[0-9a-f]{16}$", id);
            StringAssert.DoesNotContain("1234", id);
            Assert.AreEqual(id, ContentHolder.HolderId(flow), "the same holder, the same token");
            ContentHolder.HolderKey = go => "user-5678";
            Assert.AreNotEqual(id, ContentHolder.HolderId(flow), "another holder");
            ContentHolder.HolderKey = go => "user-1234";
            ContentHolder.RoomKey = "room B";
            Assert.AreNotEqual(id, ContentHolder.HolderId(flow), "another room");
            ContentHolder.HolderKey = go => null;
            Assert.AreEqual("", ContentHolder.HolderId(flow), "nobody");
        }

        [Test]
        public void ThePoseIsTheLocalPlayersOnlyWhileTheyHoldIt()
        {
            var hand = new GameObject("Left Hand").transform;
            try
            {
                hand.SetPositionAndRotation(new Vector3(1, 2, 3), Quaternion.Euler(0, 90, 0));
                ContentHolder.LocalPart = part => part == HolderPart.LeftHand ? hand : null;
                Assert.IsFalse(ContentHolder.TryGetPose(flow, HolderPart.LeftHand, out var position, out _), "not held");
                Assert.AreEqual(Vector3.zero, position);
                ContentHolder.LocalHands = go => HeldHands.Left;
                Assert.IsTrue(ContentHolder.TryGetPose(flow, HolderPart.LeftHand, out position, out var rotation));
                Assert.AreEqual(hand.position, position);
                Assert.AreEqual(hand.rotation, rotation);
                Assert.IsFalse(ContentHolder.TryGetPose(flow, HolderPart.RightHand, out _, out _), "a hand the app doesn't give");
            }
            finally
            {
                UnityObject.DestroyImmediate(hand.gameObject);
            }
        }

        [Test]
        public void HapticsBuzzOnlyTheHoldingHand_GentlyAndNotOften()
        {
            var played = new System.Collections.Generic.List<(HeldHands hands, float amplitude, float seconds)>();
            ContentHolder.LocalHaptic = (hands, amplitude, seconds) => played.Add((hands, amplitude, seconds));
            Assert.IsFalse(ContentHolder.Haptic(flow, 1f, 1f), "not held here");
            ContentHolder.LocalHands = go => HeldHands.Left;
            Assert.IsTrue(ContentHolder.Haptic(flow, 1f, 10f));
            Assert.AreEqual((HeldHands.Left, ContentHolder.MaxHapticAmplitude, ContentHolder.MaxHapticSeconds), played[0]);
            var more = Enumerable.Range(0, 50).Count(_ => ContentHolder.Haptic(flow, 0.2f, 0.05f));
            Assert.AreEqual(ContentHolder.MaxHapticsPerSecond - 1, more, "ten a second");
            now += 1f;
            Assert.IsTrue(ContentHolder.Haptic(flow, 0.2f, 0.05f), "a second later");
            Assert.IsFalse(ContentHolder.Haptic(flow, 0f, 0.05f), "nothing to play");
            Assert.IsTrue(played.All(p => p.hands == HeldHands.Left));
        }

        [Test]
        public void TheCastNeverSeesPlayersOrMenus()
        {
            foreach (var layer in new[] { 5, 22, 23, 24, 25, 26, 27, 28, 29, 30, 31, 2 })
                Assert.AreEqual(0, ContentHolder.CastMask & (1 << layer), "layer " + layer);
            Assert.AreNotEqual(0, ContentHolder.CastMask & 1, "the default layer");
        }

        [Test]
        public void CastsAreFewAFrameAndASecond()
        {
            // Ten seconds at 90 frames a second, ten tries a frame: the 40 it starts with, and 40 a second after that.
            var limits = new ContentHolder.Limits();
            var cast = 0;
            for (var f = 0; f < 900; f++)
            {
                for (var i = 0; i < 10; i++)
                    if (limits.TryCast(f, f / 90f)) cast++;
            }
            Assert.GreaterOrEqual(cast, ContentHolder.MaxCastsPerSecond * 10);
            Assert.LessOrEqual(cast, ContentHolder.MaxCastsPerSecond * 11 + 1);
            var fresh = new ContentHolder.Limits();
            Assert.AreEqual(ContentHolder.MaxCastsPerFrame, Enumerable.Range(0, 10).Count(_ => fresh.TryCast(1, 0f)), "four a frame");
        }

        [Test]
        public void ACastStartsInsideTheObjectAndPassesThroughIt()
        {
            var cube = GameObject.CreatePrimitive(PrimitiveType.Cube); // a collider of its own, at the origin
            cube.transform.SetParent(host.transform, false);
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.transform.position = new Vector3(0, 0, 5);
            var far = GameObject.CreatePrimitive(PrimitiveType.Cube);
            far.transform.position = new Vector3(0, 0, -30);
            try
            {
                Physics.SyncTransforms();
                var bounds = ContentHolder.BoundsOf(flow, host);
                Assert.AreEqual(Vector3.zero, bounds.center);
                Assert.AreEqual(Vector3.one, bounds.size);

                var hit = ContentHolder.Cast(flow, new Vector3(0, 0, -100), Vector3.forward, 100f);
                Assert.IsTrue(hit.Hit, "from inside its bounds, whatever the origin said");
                Assert.AreEqual(4.5f, hit.Point.z, 1e-3f);
                Assert.AreEqual(Vector3.back, hit.Normal);

                frame++;
                Assert.IsFalse(ContentHolder.Cast(flow, Vector3.zero, Vector3.back, 100f).Hit, "no further than 10 metres");
            }
            finally
            {
                UnityObject.DestroyImmediate(wall);
                UnityObject.DestroyImmediate(far);
            }
        }
    }
}
