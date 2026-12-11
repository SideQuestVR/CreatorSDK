// <mirror source="Assets/Systems/Attachments/AttachmentsSystem.cs" sha256="885f75a199b09376352a4eac3be4f5bf165755bc1428287394ea98d0f27c7115" mode="port" />
// <mirror source="Assets/Systems/Attachments/SeatExitClearance.cs" sha256="d6424da0872ea24759d32aad5b0ad31317c7d8f47be2513bfcac8d1e696c766c" mode="port" />
// AttachmentsSystem's seat handling (ToggleFlexaPhysics, the authored seat animation, IgnoreSeatCollisions and the hold on
// getting off, HoldSeatCollisionsUntilClear with SeatExitClearance) on the SDK's FlexaBody player, for SdkAttachments and
// for local multiplayer's attachments. Substitutions: _flexaBall -> LocoBall.BallRB, _physicsHands -> Hands,
// FlexaMover.OnSeatRemoved -> SeatRemoved (also clearing SeatAnchor), PersonalSeatPose.ToFlexaPose -> ToFlexaPose (its
// field copy). Left out: personal seat poses (the seat's own pose and animation are used, as when a player has none) and
// the measuring switch SeatIgnoresHands, which the app never sets.
#if !GREENFIELD_PROJECT
using System;
using System.Collections.Generic;
using UnityEngine;

namespace BS
{
    public partial class BSFlexaPlayer
    {
        /// <summary>The loco ball: what a pilot's offset is measured from, and what a seat stops colliding with.</summary>
        public Rigidbody Ball => LocoBall != null ? LocoBall.BallRB : null;

        /// <summary>The player sits on a seat (FlexaBody's seat joint holds the torso).</summary>
        public bool IsSeated => Mover != null && Mover.SeatJoint != null;

        /// <summary>The transform the player sits at, or null when standing.</summary>
        public Transform SeatAnchor => IsSeated ? _seatPoint : null;

        /// <summary>The player left their seat, whatever made them (jump, move, a teleport, <see cref="Stand"/>, the seat going).</summary>
        public event Action SeatRemoved;

        Transform _seatPoint;

        void HookSeat()
        {
            if (Mover != null)
                Mover.OnSeatRemoved += OnMoverSeatRemoved;
        }

        void UnhookSeat()
        {
            if (Mover != null)
                Mover.OnSeatRemoved -= OnMoverSeatRemoved;
            RestoreSeatCollisions();
        }

        void OnMoverSeatRemoved()
        {
            ClearSeatAnimation();
            _seatPoint = null;
            SeatRemoved?.Invoke();
        }

        /// <summary>
        /// Sits the player at <paramref name="seatPoint"/>, jointed to <paramref name="body"/> (the seat's own body, or the
        /// vehicle's it is part of), with a <see cref="BSSeat"/>'s view mode, pose and animation when it has one. Nothing
        /// happens while the player sits somewhere already. <paramref name="isSeat"/>: FlexaBody's seated pose too.
        /// </summary>
        public void Sit(Rigidbody body, Transform seatPoint, bool unseatOnMove, bool unseatOnJump, bool isSeat)
        {
            ToggleFlexaPhysics(true, body, seatPoint, unseatOnMove, unseatOnJump);
            if (isSeat && Mover != null)
                Mover.SetSeated(true);
        }

        /// <summary>Takes the player off their seat (<see cref="SeatRemoved"/> follows) and out of the seated pose.</summary>
        public void Stand(bool isSeat)
        {
            ToggleFlexaPhysics(false, null, null, true, true);
            if (isSeat && Mover != null)
                Mover.SetSeated(false);
        }

        void ToggleFlexaPhysics(bool enabled, Rigidbody body, Transform seatPoint, bool unseatOnMove, bool unseatOnJump)
        {
            if (Mover == null)
                return;
            if (!enabled)
            {
                ClearSeatAnimation();
                Mover.RemoveSeatJoint();
                return;
            }
            if (!body || !seatPoint || Mover.SeatJoint)
                return;
            ClearSeatAnimation();
            if (seatPoint.TryGetComponent<BSSeat>(out var seat))
            {
                var frames = seat.HasPoseAnimation ? AnimationPoses(seat) : null;
                // Set every animation frame first so the seat fits even the longest reach.
                Mover.SetSeatAnimationPoses(frames, animatePelvis: false);
                Mover.AttachToSeat(body, seatPoint, (SideQuest.FlexaBody.SeatViewMode)(int)seat.ViewMode, ToFlexaPose(seat.Pose),
                    unseatOnMove, unseatOnJump, seat.ViewSmoothing);
                var seatJoint = Mover.SeatJoint;
                if (frames != null && Mover.HasAuthoredSeat && seatJoint && seatJoint.connectedBody == body)
                {
                    _animatedSeat = seat;
                    _animatedSeatJoint = seatJoint;
                    _seatAnimationTime = 0f;
                }
            }
            else
            {
                Mover.SetSeatAnimationPoses(null);
                Mover.AttachToSeat(body, seatPoint, unseatOnMove, unseatOnJump);
            }
            if (Mover.SeatJoint)
                _seatPoint = seatPoint;
        }

        // Every baked frame as the seat plays it (around the seat's pelvis, with its nudges).
        static SideQuest.FlexaBody.SeatPose[] AnimationPoses(BSSeat seat)
        {
            int count = seat.PoseAnimationFrameCount;
            float length = seat.PoseAnimationLength;
            var poses = new SideQuest.FlexaBody.SeatPose[count];
            for (int i = 0; i < count; i++)
                poses[i] = ToFlexaPose(seat.SamplePoseAnimation(count > 1 ? Mathf.Min(length * i / (count - 1), length - 1e-4f) : 0f));
            return poses;
        }

        static SideQuest.FlexaBody.SeatPose ToFlexaPose(SeatPose pose) => new SideQuest.FlexaBody.SeatPose
        {
            pelvisPosition = pose.pelvisPosition,
            pelvisRotation = pose.pelvisRotation,
            leftFootPosition = pose.leftFootPosition,
            leftFootRotation = pose.leftFootRotation,
            rightFootPosition = pose.rightFootPosition,
            rightFootRotation = pose.rightFootRotation,
            leftKneeHint = pose.leftKneeHint,
            rightKneeHint = pose.rightKneeHint,
            chestHint = pose.chestHint,
            leftHandPosition = pose.leftHandPosition,
            leftHandRotation = pose.leftHandRotation,
            rightHandPosition = pose.rightHandPosition,
            rightHandRotation = pose.rightHandRotation,
            leftElbowHint = pose.leftElbowHint,
            rightElbowHint = pose.rightElbowHint
        };

        // Played into the local seated body before FlexaBody poses it in LateUpdate.
        BSSeat _animatedSeat;
        ConfigurableJoint _animatedSeatJoint;
        float _seatAnimationTime;

        void ClearSeatAnimation()
        {
            _animatedSeat = null;
            _animatedSeatJoint = null;
        }

        void PlaySeatAnimation()
        {
            if (ReferenceEquals(_animatedSeat, null))
                return;
            if (!_animatedSeat || !_animatedSeat.isActiveAndEnabled || Mover == null || !Mover.HasAuthoredSeat
                || !_animatedSeatJoint || Mover.SeatJoint != _animatedSeatJoint || !_animatedSeatJoint.connectedBody)
            {
                ClearSeatAnimation();
                return;
            }
            _seatAnimationTime += Time.deltaTime;
            Mover.SetSeatPose(ToFlexaPose(_animatedSeat.SamplePoseAnimation(_seatAnimationTime)));
        }

        bool _seatIgnoredWholeRig;

        /// <summary>Sitting down: the seat's body and the ball (with hand collisions widened, the whole rig) stop colliding.</summary>
        public void IgnoreSeatCollisions(Rigidbody body)
        {
            // Only a Physics pilot has a body, and a seat destroyed under its rider has none left either.
            var ball = Ball;
            if (ball == null || body == null)
                return;

            // A seat left a moment ago and not yet clear of: settled first, so nothing it switched off outlives it.
            RestoreSeatCollisions();

            // The ball's colliders. Whenever the hands collide with more than their usual layers, the whole rig (the
            // ball's parent holds every body and the hands): a cabin would otherwise be pushed by its own pilot's hands.
            Transform rig = ball.transform.parent;
            _seatIgnoredWholeRig = SideQuest.FlexaBody.PhysicsHandSystem.ExtraCollisionLayers.value != 0 && rig != null;
            var playerColliders = _seatIgnoredWholeRig
                ? rig.GetComponentsInChildren<Collider>(true)
                : ball.GetComponentsInChildren<Collider>();
            var bodyColliders = body.GetComponentsInChildren<Collider>();
            foreach (var pc in playerColliders)
                foreach (var bc in bodyColliders)
                    Physics.IgnoreCollision(bc, pc, true);
        }

        // ---- Getting off a seat -------------------------------------------------------------------------------
        // The player leaves a seat from inside its body. Switched back on against the seat's body at that moment, the rig's
        // colliders are pushed out of it at once and the body takes the other half of every push: a light vehicle is
        // thrown. So the rig keeps out of the seat body's way until it is clear of it:
        //  - the player's body (ball, shock, torso, head) as ONE: while any of the four is inside, none collides.
        //  - each hand collider on its own: a hand left in a railing keeps only itself out of that railing's way.
        struct SeatExitPair { public Collider player, body; public float depth; public bool hand; }
        readonly List<SeatExitPair> _seatExitPairs = new List<SeatExitPair>();
        string _seatExitName;
        float _seatExitSince;

        /// <summary>
        /// Getting off: the rig and the seat's body collide again only once each part is clear of it (checked every
        /// physics step), instead of being pushed apart at once.
        /// </summary>
        public void HoldSeatCollisionsUntilClear(Rigidbody body)
        {
            var ball = Ball;
            if (ball == null || body == null)
                return;
            // A hold still running is settled first: an earlier seat's, or this same one's.
            RestoreSeatCollisions();

            Transform rig = ball.transform.parent;
            var sat = _seatIgnoredWholeRig && rig != null
                ? rig.GetComponentsInChildren<Collider>(true)
                : ball.GetComponentsInChildren<Collider>();
            _seatIgnoredWholeRig = false;
            var all = rig != null ? rig.GetComponentsInChildren<Collider>(true) : sat;
            var bodyColliders = body.GetComponentsInChildren<Collider>();
            foreach (var pc in all)
            {
                bool satOff = Array.IndexOf(sat, pc) >= 0;
                bool hand = IsHandCollider(pc);
                // A teleport puts the CENTRE of the ball on its target, and an exit point is where the feet go: on the
                // seat body's own deck the ball starts a radius inside it. That is standing on the deck, not being in it.
                float depth = pc is SphereCollider sphere && pc.attachedRigidbody == ball
                    ? SeatExitClearance.WorldRadius(sphere) + SeatExitClearance.FeetDepth
                    : SeatExitClearance.ClearDepth;
                foreach (var bc in bodyColliders)
                {
                    if (pc == bc) continue;
                    // What sitting down switched off is this code's to give back. Of the rest: a trigger pushes nothing,
                    // and a pair something else already keeps apart is not this code's to switch back on.
                    if (!satOff && (pc.isTrigger || bc.isTrigger || Physics.GetIgnoreCollision(pc, bc))) continue;
                    Physics.IgnoreCollision(bc, pc, true);
                    _seatExitPairs.Add(new SeatExitPair { player = pc, body = bc, depth = depth, hand = hand });
                }
            }
            _seatExitName = body.name;
            _seatExitSince = Time.time;
        }

        bool IsHandCollider(Collider collider)
        {
            var hands = Hands != null ? Hands.PhysHands : null;
            if (hands == null)
                return false;
            Rigidbody owner = collider.attachedRigidbody;
            foreach (var hand in hands)
                if (hand != null && hand.RB == owner) return true;
            return false;
        }

        void FixedUpdate()
        {
            if (_seatExitPairs.Count == 0)
                return;
            // Just off the seat, the rig's own colliders are off until the seat's exit puts the player down (FlexaMover):
            // a collider that is off counts as clear, and the hold would end before the player has moved.
            if (Mover != null && Mover.SeatReleasePending)
                return;
            bool bodyInside = false;
            foreach (var pair in _seatExitPairs)
                if (!pair.hand && SeatExitClearance.Inside(pair.player, pair.body, pair.depth)) { bodyInside = true; break; }
            for (int i = _seatExitPairs.Count - 1; i >= 0; i--)
            {
                var pair = _seatExitPairs[i];
                if (pair.hand ? SeatExitClearance.Inside(pair.player, pair.body, pair.depth) : bodyInside) continue;
                if (pair.player != null && pair.body != null)
                    Physics.IgnoreCollision(pair.body, pair.player, false);
                _seatExitPairs[i] = _seatExitPairs[_seatExitPairs.Count - 1];
                _seatExitPairs.RemoveAt(_seatExitPairs.Count - 1);
            }
            // Said only when it took a while: a player who stayed inside the body, which is worth knowing from a log.
            if (_seatExitPairs.Count == 0 && Time.time - _seatExitSince > 1f)
                LogLine.Do($"[Player] Clear of '{_seatExitName}' {Time.time - _seatExitSince:0.0} s after getting off: it collides with the player again.");
        }

        void RestoreSeatCollisions()
        {
            foreach (var pair in _seatExitPairs)
                if (InLoadedScene(pair.player) && InLoadedScene(pair.body))
                    Physics.IgnoreCollision(pair.body, pair.player, false);
            _seatExitPairs.Clear();
        }

        // As Play ends the player goes after the world has started unloading, and Unity logs an error for a collider
        // already out of its scene instead of changing it.
        static bool InLoadedScene(Collider collider) => collider != null && collider.gameObject.scene.isLoaded;

        /// <summary>Whether a player who has just got off a seat is still inside the seat's body.</summary>
        internal static class SeatExitClearance
        {
            /// <summary>m. An overlap no deeper than this counts as clear: feet resting on a deck sit a little inside it.</summary>
            public const float ClearDepth = 0.05f;

            /// <summary>m. How far under a surface the centre of the player's ball may be and still count as standing on it.</summary>
            public const float FeetDepth = 0.2f;

            /// <summary>
            /// True when the two overlap by more than <paramref name="depth"/> metres. Only solid, enabled colliders that
            /// can collide at all count. A collider on a Rigidbody is judged where the BODY is: a teleport writes the
            /// body's pose, and its transform only follows a physics step later.
            /// </summary>
            public static bool Inside(Collider player, Collider body, float depth = ClearDepth)
            {
                if (!Solid(player) || !Solid(body)) return false;
                if (Physics.GetIgnoreLayerCollision(player.gameObject.layer, body.gameObject.layer)) return false;
                // ComputePenetration takes a primitive or a convex mesh first; the second may be any shape.
                Collider first = player, second = body;
                if (!Simple(first))
                {
                    if (!Simple(second)) return false;
                    (first, second) = (second, first);
                }
                Pose(first, out Vector3 positionA, out Quaternion rotationA);
                Pose(second, out Vector3 positionB, out Quaternion rotationB);
                return Physics.ComputePenetration(first, positionA, rotationA, second, positionB, rotationB,
                        out _, out float distance)
                    && distance > depth;
            }

            // Where the collider is for physics: on its body's pose when it has one, else its transform's.
            static void Pose(Collider collider, out Vector3 position, out Quaternion rotation)
            {
                Transform own = collider.transform;
                Rigidbody body = collider.attachedRigidbody;
                if (body == null)
                {
                    position = own.position;
                    rotation = own.rotation;
                    return;
                }
                Transform of = body.transform;
                Quaternion carry = body.rotation * Quaternion.Inverse(of.rotation);
                position = body.position + carry * (own.position - of.position);
                rotation = carry * own.rotation;
            }

            /// <summary>A sphere collider's radius in metres, its transform's scale included.</summary>
            public static float WorldRadius(SphereCollider sphere)
            {
                Vector3 scale = sphere.transform.lossyScale;
                return sphere.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Max(Mathf.Abs(scale.y), Mathf.Abs(scale.z)));
            }

            static bool Solid(Collider collider) =>
                collider != null && collider.enabled && collider.gameObject.activeInHierarchy && !collider.isTrigger
                && !(collider is WheelCollider);

            static bool Simple(Collider collider) =>
                collider is BoxCollider || collider is SphereCollider || collider is CapsuleCollider
                || (collider is MeshCollider mesh && mesh.convex);
        }
    }
}
#endif
