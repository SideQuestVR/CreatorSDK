// <mirror source="Assets/Tests/SeatSync/Editor/SeatExitClearanceTests.cs" sha256="ef606ba9a1e1de3e5ead1b98481bcde8081e84ff50fddbc8712b1a6f6356e82c" mode="port" />
// The app's SeatExitClearanceTests against its port on the SDK's Play-mode player (BSFlexaPlayer.Seat.cs).
#if !GREENFIELD_PROJECT
using NUnit.Framework;
using UnityEngine;
using SeatExitClearance = BS.BSFlexaPlayer.SeatExitClearance;

namespace BS.SDKEditor.Tests
{
    /// <summary>
    /// When a seat's body and the player who just got off it may collide again: only once the player is clear of it.
    /// Switched back on while they overlap, the two are pushed apart at once, and a 900 kg car was thrown into the
    /// air when its driver got out.
    /// </summary>
    public class FlexaPlayerSeatExitClearanceTests
    {
        GameObject _car, _player;
        BoxCollider _cabin;
        CapsuleCollider _torso;

        [SetUp]
        public void SetUp()
        {
            // A cabin 2 m wide, 1.4 m high and 4 m long, and a player's torso capsule 0.5 m across.
            _car = new GameObject("car");
            _car.transform.SetPositionAndRotation(new Vector3(40f, 3f, -20f), Quaternion.Euler(0f, 30f, 0f));
            _cabin = _car.AddComponent<BoxCollider>();
            _cabin.size = new Vector3(2f, 1.4f, 4f);
            _player = new GameObject("torso");
            _torso = _player.AddComponent<CapsuleCollider>();
            _torso.radius = 0.25f;
            _torso.height = 1f;
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_car);
            Object.DestroyImmediate(_player);
        }

        // The torso, upright, its centre this far to the right of the cabin's centre line.
        void PlaceTorso(float right)
        {
            _player.transform.SetPositionAndRotation(_car.transform.TransformPoint(new Vector3(right, 0f, 0f)), _car.transform.rotation);
            Physics.SyncTransforms();
        }

        [Test]
        public void InTheSeat_ThePlayerIsInside()
        {
            PlaceTorso(0.4f);
            Assert.That(SeatExitClearance.Inside(_torso, _cabin), Is.True);
        }

        [Test]
        public void HalfWayOutOfTheDoor_ThePlayerIsStillInside()
        {
            PlaceTorso(1.1f); // the cabin's side is at 1.0: 15 cm of the torso is still in it
            Assert.That(SeatExitClearance.Inside(_torso, _cabin), Is.True);
        }

        [Test]
        public void TouchingTheSide_ThePlayerIsClear()
        {
            PlaceTorso(1.22f); // 3 cm in: resting against it, as feet rest a little inside a deck
            Assert.That(SeatExitClearance.Inside(_torso, _cabin), Is.False);
        }

        [Test]
        public void BesideTheCar_ThePlayerIsClear()
        {
            PlaceTorso(2.2f);
            Assert.That(SeatExitClearance.Inside(_torso, _cabin), Is.False);
        }

        [Test]
        public void ATriggerNeverHoldsThePlayer()
        {
            PlaceTorso(0.4f);
            _cabin.isTrigger = true; // a vehicle's "player is near" volume
            Assert.That(SeatExitClearance.Inside(_torso, _cabin), Is.False);
        }

        [Test]
        public void AColliderThatIsOffNeverHoldsThePlayer()
        {
            PlaceTorso(0.4f);
            _torso.enabled = false; // the ball and the shock while seated
            Assert.That(SeatExitClearance.Inside(_torso, _cabin), Is.False);
            _torso.enabled = true;
            _car.SetActive(false);
            Assert.That(SeatExitClearance.Inside(_torso, _cabin), Is.False);
        }

        [Test]
        public void LayersThatNeverCollideNeverHoldThePlayer()
        {
            PlaceTorso(0.4f);
            int a = _player.layer, b = LayerMask.NameToLayer("UI");
            bool before = Physics.GetIgnoreLayerCollision(a, b);
            try
            {
                _car.layer = b; // a seat's click box that is not a trigger
                Physics.IgnoreLayerCollision(a, b, true);
                Assert.That(SeatExitClearance.Inside(_torso, _cabin), Is.False);
            }
            finally { Physics.IgnoreLayerCollision(a, b, before); }
        }

        // A teleport puts the centre of the player's ball on its target, so a ball that has just landed on a deck is
        // a radius inside it: the caller allows the ball that much, and no more.
        [Test]
        public void ABallStandingOnADeckIsClear_AndOneSunkInItIsNot()
        {
            var ballObject = new GameObject("ball");
            try
            {
                var ball = ballObject.AddComponent<SphereCollider>();
                ball.radius = 0.1f;
                ballObject.transform.localScale = Vector3.one * 2f; // 0.2 m in the world
                Assert.That(SeatExitClearance.WorldRadius(ball), Is.EqualTo(0.2f).Within(1e-5f));
                float allowed = SeatExitClearance.WorldRadius(ball) + SeatExitClearance.FeetDepth;

                // The cabin's roof is 0.7 m above its centre. Centre of the ball on the roof:
                ballObject.transform.position = _car.transform.TransformPoint(new Vector3(0f, 0.7f, 0f));
                Physics.SyncTransforms();
                Assert.That(SeatExitClearance.Inside(ball, _cabin), Is.True, "by the plain rule a ball on a deck is in it");
                Assert.That(SeatExitClearance.Inside(ball, _cabin, allowed), Is.False, "standing on the deck");

                // An exit point put 15 cm low is still the deck.
                ballObject.transform.position = _car.transform.TransformPoint(new Vector3(0f, 0.55f, 0f));
                Physics.SyncTransforms();
                Assert.That(SeatExitClearance.Inside(ball, _cabin, allowed), Is.False, "an exit point a little low");

                // 30 cm under it is in the cabin.
                ballObject.transform.position = _car.transform.TransformPoint(new Vector3(0f, 0.4f, 0f));
                Physics.SyncTransforms();
                Assert.That(SeatExitClearance.Inside(ball, _cabin, allowed), Is.True, "sunk into the deck");
            }
            finally { Object.DestroyImmediate(ballObject); }
        }

        // A teleport writes the Rigidbody's pose; the transform follows a physics step later. Judged on the transform,
        // a player just put on an exit point still read as sitting in the cabin, and one step later had begun to fall
        // through the deck they should have landed on.
        [Test]
        public void AColliderOnABodyIsJudgedWhereTheBodyIs()
        {
            var body = _player.AddComponent<Rigidbody>();
            body.isKinematic = true;
            PlaceTorso(0.4f); // transform and body in the seat
            Assert.That(SeatExitClearance.Inside(_torso, _cabin), Is.True);

            // Teleported out beside the car: the body is there, the transform has not followed yet.
            body.position = _car.transform.TransformPoint(new Vector3(2.2f, 0f, 0f));
            Assert.That(Vector3.Distance(_player.transform.position, _car.transform.TransformPoint(new Vector3(0.4f, 0f, 0f))),
                Is.LessThan(0.001f), "the fixture's transform moved with the body: nothing to tell apart");
            Assert.That(SeatExitClearance.Inside(_torso, _cabin), Is.False, "the body is beside the car");

            // And back in, the transform still where it was put last.
            _player.transform.position = _car.transform.TransformPoint(new Vector3(2.2f, 0f, 0f));
            Physics.SyncTransforms();
            body.position = _car.transform.TransformPoint(new Vector3(0.4f, 0f, 0f));
            Assert.That(SeatExitClearance.Inside(_torso, _cabin), Is.True, "the body is in the seat");
        }

        [Test]
        public void AHullThatIsNotConvexStillCounts()
        {
            // A cabin as a world often has it: a non-convex mesh (here a box's mesh, flagged as not convex).
            Object.DestroyImmediate(_cabin);
            var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var mesh = box.GetComponent<MeshFilter>().sharedMesh;
            Object.DestroyImmediate(box);
            var hull = _car.AddComponent<MeshCollider>();
            hull.sharedMesh = mesh;
            hull.convex = false;
            _car.transform.localScale = new Vector3(2f, 1.4f, 4f);

            // Coming out through the side wall, 15 cm of the torso still in it (the wall is at 1.0 m, as the box's was).
            PlaceTorsoAt(1.1f);
            Assert.That(SeatExitClearance.Inside(_torso, hull), Is.True, "half way through the wall");

            // A surface mesh has no inside: in the middle of the cabin the torso touches none of it.
            PlaceTorsoAt(0f);
            Assert.That(SeatExitClearance.Inside(_torso, hull), Is.False, "in the middle of the hollow hull");

            PlaceTorsoAt(3f);
            Assert.That(SeatExitClearance.Inside(_torso, hull), Is.False, "beside the car");
        }

        // As PlaceTorso, in metres whatever the car's scale.
        void PlaceTorsoAt(float right)
        {
            _player.transform.SetPositionAndRotation(_car.transform.position + _car.transform.right * right, _car.transform.rotation);
            Physics.SyncTransforms();
        }
    }
}
#endif
