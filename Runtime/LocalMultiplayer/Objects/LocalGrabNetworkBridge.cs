// <mirror source="Assets/Systems/Networking/GrabNetworkBridge.cs" sha256="4fc9fa832cfbde6785c2481b67783ece21bf94c1f253ac2d1fce34938f2f8397" mode="port" />
// GrabNetworkBridge's networking on the SDK's Play-mode player (BSFlexaPlayer): both FlexaBody GrabHands, with
// PacketParty's objects swapped for local multiplayer's (LocalNetworkObject, LocalGrabbable, LocalHeldObject).
// Differences:
//   - the SDK grab and release events (scene.Grab / Release), the spawner's local copy and the script release
//     (DataBridge.ReleaseGrab, ReleaseFromScript) are the player's own (BSFlexaPlayer.Grab.cs, SdkGrabRelease). This
//     bridge takes the hands from the player once it has hooked them, so it hears of a grab after the SDK event; a
//     world script that let go while hearing of it has already been heard here as a release, so what the hand no
//     longer holds is not claimed (production: "(leftHand ? _leftObject : _rightObject) != grabbed");
//   - the hand anchor is the local rig's hand (ILocalRig.LeftHand / RightHand, what the others see as this player's
//     orb hand) instead of NetworkService.TryGetLocalHandBone;
//   - RemotePlayer -> RemoteOrbAvatar; SyncedObjectSystem.RemoteRiderOf -> a seat on the object that someone else
//     sits on (SyncedObjectsModule.HasOtherRider); SpawnerObjectNetwork -> LocalSpawnerObjects.
// Left out: the LocalGrabbed / LocalReleased events, ReleaseLocal and HandsHolding, which nothing here uses (a
// spawner's copy lets go through BSFlexaPlayer.Release). IsHeldLocally is kept for the safety net's idle reset.
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using BS.LocalMultiplayer.Avatars;
using SideQuest.FlexaBody;
using UnityEngine;

namespace BS.LocalMultiplayer.Objects
{
    /// <summary>
    /// Bridges the Play-mode player's hand grabs to synced-object ownership and held-object replication, so a grabbed
    /// <see cref="BSSyncedObject"/> rides the grabber's hand on every remote player. On grab: atomically acquire+lock
    /// the object (<see cref="LocalGrabbable"/>), then <see cref="LocalHeldObject.Attach"/> it to the local hand, which
    /// publishes the grip-relative pose; remotes place it relative to that player's orb hand. On release: Detach and
    /// Drop (commit pose+velocity, keep authority so the free object keeps transform-syncing).
    ///
    /// A grab at a distance (<see cref="GrabHand.GrabAtDistance"/>) is the same grab: acquired and locked, and the
    /// sync-transform shows it moving. It is attached to the hand once it is in the hand (<see cref="GrabHand.TakenInHand"/>).
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("")]
    public sealed class LocalGrabNetworkBridge : MonoBehaviour
    {
        private static LocalGrabNetworkBridge s_instance;

        /// <summary>Whether a local hand is holding <paramref name="target"/> (or a part of it): any grab, networked or not.</summary>
        public static bool IsHeldLocally(GameObject target)
        {
            if (s_instance == null || !s_instance._live || target == null) return false;
            var t = target.transform;
            return (s_instance._leftObject != null && Holds(s_instance._leftObject.transform, t)) ||
                   (s_instance._rightObject != null && Holds(s_instance._rightObject.transform, t));
        }

        // Before capturing the grip pose, let the FlexaBody joint pull the object into the hand and settle:
        // the joint starts loose (0.15 m) and tightens over ~0.5 s, so a fixed few frames captured a
        // half-settled pose and remotes held the object slightly off from where the grabber sees it. Wait
        // until its pose relative to the hand holds still for a few frames, within a frame cap.
        private const int GripSettleMinFrames = 3;
        private const int GripSettleMaxFrames = 45;
        private const int GripSettleStableFrames = 3;
        private const float GripSettleMaxMove = 0.002f;    // metres per frame, relative to the hand
        private const float GripSettleMaxTurn = 0.5f;      // degrees per frame, relative to the hand

        [NonSerialized] bool _live;
        private ILocalHost _host;
        private LocalSpawnerObjects _spawns;
        private GrabHand _left, _right;

        // Per-hand held network object, so a release targets the right one and non-synced grabs are ignored.
        private LocalNetworkObject _leftHeld, _rightHeld;

        // What each hand holds right now (the GameObject GrabHand reported), networked or not (IsHeldLocally).
        private GameObject _leftObject, _rightObject;
        private Func<Collider, bool> _mayTake;

        // The claim or drop under way for an object, whichever hand's it is: the next one waits for it. Sent while one is
        // in flight, LocalGrabbable only says how things stand: a claim of ours still out read as a refusal, and a drop
        // still out as held, which then landed under the new hold and unlocked it.
        private readonly Dictionary<LocalNetworkObject, Task> _underWay = new();

        // Who rides what costs a walk of the object's hierarchy, and the line asks every physics step.
        private readonly Dictionary<GameObject, (float until, bool ridden)> _ridden = new();
        private const float RiddenFor = 0.25f;

        private void Awake() => s_instance = this;

        internal void Configure(ILocalHost host, LocalSpawnerObjects spawns = null)
        {
            _host = host;
            _spawns = spawns;
            _live = true;
            _mayTake = MayTakeAtDistance;
            DistanceGrabSystem.MayTake = _mayTake;
        }

        // The Play-mode player can be rebuilt while networking persists, so keep the GrabHand subscription current
        // rather than binding once.
        private void Update()
        {
            if (!_live) return;
            EnsureSubscribed();
        }

        private void EnsureSubscribed()
        {
            var player = BSFlexaPlayer.Instance;
            if (player == null) return;
            GrabHand left = player.LeftGrabHand, right = player.RightGrabHand;
            if (left == null || right == null || (left == _left && right == _right)) return;
            Bind(left, right);
        }

        /// <summary>Follows these two hands' grabs and releases (the player's, once it has hooked them).</summary>
        internal void Bind(GrabHand left, GrabHand right)
        {
            Unsubscribe();
            _left = left;
            _right = right;
            if (_left != null) { _left.Grabbed += OnGrabLeft; _left.Released += OnReleaseLeft; _left.TakenInHand += OnTakenInHandLeft; }
            if (_right != null) { _right.Grabbed += OnGrabRight; _right.Released += OnReleaseRight; _right.TakenInHand += OnTakenInHandRight; }
        }

        private void Unsubscribe()
        {
            if (_left != null) { _left.Grabbed -= OnGrabLeft; _left.Released -= OnReleaseLeft; _left.TakenInHand -= OnTakenInHandLeft; }
            if (_right != null) { _right.Grabbed -= OnGrabRight; _right.Released -= OnReleaseRight; _right.TakenInHand -= OnTakenInHandRight; }
            _left = _right = null;
            _leftObject = _rightObject = null;
            _leftHeld = _rightHeld = null;
        }

        private void OnDestroy()
        {
            if (s_instance == this) s_instance = null;
            Teardown();
        }

        internal void Teardown()
        {
            Unsubscribe();
            // Hand the hook back only if it is still ours.
            if (_mayTake != null && DistanceGrabSystem.MayTake == _mayTake)
                DistanceGrabSystem.MayTake = null;
            _mayTake = null;
            _underWay.Clear();
            _ridden.Clear();
            _spawns = null;
            _live = false;
        }

        /// <summary>
        /// <see cref="DistanceGrabSystem.MayTake"/>: not what another player has in their hand (or otherwise locked), wears
        /// (their things are on their orb here) or rides. From across a room they could not do anything about it.
        /// </summary>
        private bool MayTakeAtDistance(Collider col)
        {
            if (col == null || col.attachedRigidbody == null) return true;
            if (col.GetComponentInParent<RemoteOrbAvatar>() != null) return false;
            var netObj = col.GetComponentInParent<LocalNetworkObject>();
            if (netObj != null && netObj.IsRemoteOwned && (netObj.IsLocked || netObj.IsAttachmentActive)) return false;
            return netObj == null || !IsRiddenByOther(netObj);
        }

        private bool IsRiddenByOther(LocalNetworkObject netObj)
        {
            var go = netObj.gameObject;
            float now = Time.unscaledTime;
            if (_ridden.TryGetValue(go, out var known) && now < known.until) return known.ridden;
            if (_ridden.Count >= 32) _ridden.Clear();
            bool ridden = SyncedObjectsModule.HasOtherRider(netObj);
            _ridden[go] = (now + RiddenFor, ridden);
            return ridden;
        }

        private void OnGrabLeft(GameObject go, Vector3 point)
        {
            if (!StillHolds(_left, go)) return;
            _leftObject = go;
            _ = HandleGrab(go, point, leftHand: true);
        }

        private void OnGrabRight(GameObject go, Vector3 point)
        {
            if (!StillHolds(_right, go)) return;
            _rightObject = go;
            _ = HandleGrab(go, point, leftHand: false);
        }

        private void OnReleaseLeft(GameObject go) { _leftObject = null; _ = HandleRelease(go, leftHand: true); }
        private void OnReleaseRight(GameObject go) { _rightObject = null; _ = HandleRelease(go, leftHand: false); }
        private void OnTakenInHandLeft(GameObject go) => HandleTakenInHand(leftHand: true);
        private void OnTakenInHandRight(GameObject go) => HandleTakenInHand(leftHand: false);

        // The hand still has what it reported grabbing: a world script hearing of the grab may have let go of it already.
        private static bool StillHolds(GrabHand hand, GameObject grabbed)
        {
            if (hand == null || grabbed == null) return false;
            var col = hand.GrabbedCollider;
            return col != null && Holds(col.transform, grabbed.transform);
        }

        private GrabHand Hand(bool leftHand) => leftHand ? _left : _right;
        private LocalNetworkObject HeldBy(bool leftHand) => leftHand ? _leftHeld : _rightHeld;
        private static string AnchorKey(bool leftHand) => leftHand ? HeldAnchorKeys.LeftHand : HeldAnchorKeys.RightHand;

        // GrabHand reports the held handle's Rigidbody, else the grabbed collider: that object, a part of it, or what
        // it is part of.
        private static bool Holds(Transform held, Transform target) =>
            held == target || held.IsChildOf(target) || target.IsChildOf(held);

        internal async Task HandleGrab(GameObject grabbed, Vector3 point, bool leftHand)
        {
            if (!_live || grabbed == null) return;

            // The player has already raised the SDK grab event (onGrab) for this grab.

            // A spawner hands over a synced copy of itself (which comes back through here as an ordinary grab). When no
            // copy can be made, the hand just holds the spawner, which is never networked.
            var spawner = grabbed.GetComponentInParent<BSSpawnerObject>();
            if (spawner != null)
            {
                if (_spawns != null) _spawns.SpawnFromGrab(spawner, Hand(leftHand));
                return;
            }

            var netObj = grabbed.GetComponentInParent<LocalNetworkObject>();
            if (netObj == null) return;                               // not a synced object → local grab only
            // A grab of what this player already owns has no claim to wait for; any other wakes once it is granted.
            bool rests = netObj.TryGetComponent(out SyncedObjectRestHold restHold) && restHold.enabled;
            if (rests && netObj.IsOwned) restHold.Wake();
            if (!netObj.TryGetComponent(out LocalGrabbable grabbable)) return; // not opted into grab ownership

            if (leftHand) _leftHeld = netObj; else _rightHeld = netObj;

            try
            {
                // A spawner's copy is in the hand before the relay has given it an id: wait for that, then grab it as
                // usual (we created it owned and locked, so the acquire below just confirms). A failed create has let go.
                var spawns = _spawns;
                if (!netObj.IsBound && spawns != null && spawns.IsPendingSpawn(netObj) &&
                    !await spawns.WaitForBindAsync(netObj))
                    return;

                await WaitForClaimsAsync(netObj);
                if (!_live || HeldBy(leftHand) != netObj) return;     // let go of meanwhile: not claimed
                bool owned = await ClaimAsync(netObj, () => grabbable.TryGrabAsync(netObj.destroyCancellationToken));
                if (!_live) return;
                if (!owned)
                {
                    // Lost the ownership race — physically let go so we don't pin a kinematic object we
                    // don't own (it would be stuck to the dead hand joint). Unless the hand let go of it while
                    // waiting: what it holds by now is something else.
                    if (HeldBy(leftHand) != netObj) return;
                    Hand(leftHand)?.ReleaseGrab();
                    if (leftHand) _leftHeld = null; else _rightHeld = null;
                    return;
                }
                if (rests && restHold != null) restHold.Wake();
                if (HeldBy(leftHand) != netObj)
                {
                    // Let go before the acquire landed: drop it (commit + unlock), or the object stays owned and
                    // locked by us and nobody else can grab it until we leave.
                    await DropAsync(netObj, grabbable);
                    return;
                }

                // Whoever had it last left it attached to a hand (they crashed): not to ours, out at a distance.
                var hand = Hand(leftHand);
                if (hand != null && hand.IsGrabbingAtDistance && HeldBy(!leftHand) != netObj &&
                    netObj.TryGetComponent(out LocalHeldObject left) && left.IsAttached)
                    left.Detach(preserveWorldPose: true);

                // Held out at a distance: the sync-transform shows it moving until it is in the hand (HandleTakenInHand).
                await AttachToHandAsync(netObj, leftHand);
            }
            catch (OperationCanceledException) { }
            catch (Exception e) { Debug.LogWarning($"[LocalMP][GrabNetwork] grab failed: {e.Message}"); }
        }

        private async Task WaitForClaimsAsync(LocalNetworkObject netObj)
        {
            while (_underWay.TryGetValue(netObj, out var task)) await task;
        }

        private async Task<bool> ClaimAsync(LocalNetworkObject netObj, Func<Task<bool>> claim)
        {
            var done = new TaskCompletionSource<bool>();
            _underWay[netObj] = done.Task;
            try { return await claim(); }
            finally
            {
                _underWay.Remove(netObj);
                done.TrySetResult(true);
            }
        }

        // Commit the pose and velocity and unlock, unless a hand has it (again).
        private async Task DropAsync(LocalNetworkObject netObj, LocalGrabbable grabbable)
        {
            await WaitForClaimsAsync(netObj);
            if (netObj == null || HeldBy(true) == netObj || HeldBy(false) == netObj) return;
            await ClaimAsync(netObj, async () =>
            {
                await grabbable.ReleaseGrabAsync(netObj.destroyCancellationToken);
                return true;
            });
        }

        // What this hand held at a distance is in it now. Not ours yet: HandleGrab attaches it when the claim lands.
        private async void HandleTakenInHand(bool leftHand)
        {
            var netObj = HeldBy(leftHand);
            if (netObj == null || !netObj.TryGetComponent(out LocalGrabbable grabbable) || !grabbable.IsHeld) return;
            try { await AttachToHandAsync(netObj, leftHand); }
            catch (OperationCanceledException) { }
            catch (Exception e) { Debug.LogWarning($"[LocalMP][GrabNetwork] attach failed: {e.Message}"); }
        }

        // Ride the hand on remotes, for an object this hand has in it (not one it holds at a distance).
        private async Task AttachToHandAsync(LocalNetworkObject netObj, bool leftHand)
        {
            var hand = Hand(leftHand);
            if (hand == null || !hand.IsGrabbing) return;
            if (!netObj.TryGetComponent(out LocalHeldObject held)) return; // not set up for held replication
            if (!TryGetLocalHand(leftHand, out Transform handAnchor)) return; // no local hand to anchor the grip to

            // Let the FlexaBody joint pull the object into the hand and settle, then capture the grip: HeldObject
            // records the object's pose relative to the hand and publishes it. HeldSyncSuspender disables the
            // sync-transform so HeldObject drives on remotes (hand-relative → lag-free). Attach requires ownership,
            // so re-check after the settle.
            if (!await SettleInHand(netObj, handAnchor)) return;
            if (HeldBy(leftHand) != netObj) return;               // released while settling
            if (hand == null || !hand.IsGrabbing) return;         // ... and held at a distance again
            if (!netObj.IsOwned) return;
            held.Attach(handAnchor, AnchorKey(leftHand));
        }

        internal async Task HandleRelease(GameObject released, bool leftHand)
        {
            if (!_live) return;
            // The player has already raised the SDK release event (onRelease).

            var netObj = leftHand ? _leftHeld : _rightHeld;
            if (leftHand) _leftHeld = null; else _rightHeld = null;
            if (netObj == null) return;

            try
            {
                netObj.TryGetComponent(out LocalHeldObject held);
                if (HeldBy(!leftHand) == netObj)
                {
                    // The other hand has it still (it took it from this one, or both held it): it stays ours and
                    // locked, and rides that hand from now on.
                    if (held != null && held.IsAttached && held.AnchorKey == AnchorKey(leftHand))
                    {
                        held.Detach(preserveWorldPose: true);
                        await AttachToHandAsync(netObj, !leftHand);
                    }
                    return;
                }
                if (held != null && held.IsAttached)
                    held.Detach(preserveWorldPose: true); // re-enables the sync-transform via HeldSyncSuspender
                if (netObj.TryGetComponent(out LocalGrabbable grabbable))
                    await DropAsync(netObj, grabbable);
            }
            catch (OperationCanceledException) { }
            catch (Exception e) { Debug.LogWarning($"[LocalMP][GrabNetwork] release failed: {e.Message}"); }
        }

        // Wait while the grabbed object settles into the hand (its pose relative to the hand stops changing),
        // up to GripSettleMaxFrames; bails if it's gone/unbound.
        private async Task<bool> SettleInHand(LocalNetworkObject netObj, Transform hand)
        {
            Vector3 lastPos = default;
            Quaternion lastRot = Quaternion.identity;
            int stable = 0;
            for (int i = 0; i < GripSettleMaxFrames; i++)
            {
                await Task.Yield();
                if (!_live || netObj == null || !netObj.IsBound) return false;
                if (hand == null) return true;

                Transform t = netObj.transform;
                Vector3 pos = hand.InverseTransformPoint(t.position);
                Quaternion rot = Quaternion.Inverse(hand.rotation) * t.rotation;
                if (i > 0 && Vector3.Distance(pos, lastPos) <= GripSettleMaxMove
                          && Quaternion.Angle(rot, lastRot) <= GripSettleMaxTurn)
                    stable++;
                else
                    stable = 0;
                lastPos = pos;
                lastRot = rot;

                if (i + 1 >= GripSettleMinFrames && stable >= GripSettleStableFrames) break;
            }
            return netObj != null;
        }

        // NetworkService.TryGetLocalHandBone for the Play-mode player: the local rig's hand, published to the others
        // as the orb's hand.
        private bool TryGetLocalHand(bool leftHand, out Transform hand)
        {
            var rig = _host != null ? _host.Get<ILocalRig>() : null;
            hand = rig == null ? null : leftHand ? rig.LeftHand : rig.RightHand;
            return hand != null;
        }
    }

    /// <summary>The held-object anchor keys (Greenfield NetworkService.HeldAnchorKeys).</summary>
    public static class HeldAnchorKeys
    {
        public const string LeftHand = "left";
        public const string RightHand = "right";
        public const string Head = "head";
    }
}
