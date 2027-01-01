// <mirror source="Assets/Systems/Networking/GrabNetworkBridge.cs" sha256="4fc9fa832cfbde6785c2481b67783ece21bf94c1f253ac2d1fce34938f2f8397" mode="port" />
// <mirror source="Assets/Systems/SceneEvents/GripHologramBridge.cs" sha256="727bf3e038b5d44330d75e7f193bbc88f5cd3a3a43dd7480eede6e2c651f2de0" mode="port" />
// GrabNetworkBridge's local half on the SDK's FlexaBody player: both hands' grabs and releases raise the SDK's grab and
// release events, a spawner grabbed hands over a copy, and a script lets go through the hands (ReleaseFromScript, the
// SDK's DataBridge.ReleaseGrab through SdkGrabRelease). Its networking (ownership, held objects, the distance-grab
// gate) is local multiplayer's (LocalGrabNetworkBridge). A spawner's copy: SpawnerObjectNetwork -> the spawner's own
// local copy (BSSpawnerObject.SpawnLocalCopy) unless local multiplayer makes networked ones (NetworkMakesCopies).
// GripHologramBridge, whole: the grip hologram for each hand's next grab, or in 2D where the aimed grab will put it.
#if !GREENFIELD_PROJECT
using SideQuest.FlexaBody;
using UnityEngine;

namespace BS
{
    public partial class BSFlexaPlayer
    {
        /// <summary>The left hand that grabs, once FlexaBody has made it.</summary>
        public GrabHand LeftGrabHand => _left;
        /// <summary>The right hand that grabs, once FlexaBody has made it.</summary>
        public GrabHand RightGrabHand => _right;

        GrabHand _left, _right;
        GameObject _leftObject, _rightObject;
        ActionsSystem _actions;
        readonly BSGripHologram _leftHologram = new BSGripHologram();
        readonly BSGripHologram _rightHologram = new BSGripHologram();

        // FlexaBody makes its grab hands as it starts: subscribe once they are there.
        void EnsureHandsHooked()
        {
            if (_left != null && _right != null)
                return;
            var grabHands = Hands != null ? Hands.GrabHands : null;
            if (grabHands == null || grabHands.Length < 2)
                return;
            UnhookHands();
            foreach (var hand in grabHands)
            {
                if (hand == null) continue;
                if (hand.HandId == HandID.Left) _left = hand;
                else _right = hand;
            }
            if (_left != null) { _left.Grabbed += OnGrabLeft; _left.Released += OnReleaseLeft; }
            if (_right != null) { _right.Grabbed += OnGrabRight; _right.Released += OnReleaseRight; }
        }

        void UnhookHands()
        {
            if (_left != null) { _left.Grabbed -= OnGrabLeft; _left.Released -= OnReleaseLeft; _left = null; }
            if (_right != null) { _right.Grabbed -= OnGrabRight; _right.Released -= OnReleaseRight; _right = null; }
            _leftObject = _rightObject = null;
        }

        void ReleaseHands()
        {
            UnhookHands();
            _leftHologram.Dispose();
            _rightHologram.Dispose();
        }

        void OnGrabLeft(GameObject go, Vector3 point) { _leftObject = go; HandleGrab(go, point, leftHand: true); }
        void OnGrabRight(GameObject go, Vector3 point) { _rightObject = go; HandleGrab(go, point, leftHand: false); }
        void OnReleaseLeft(GameObject go) { _leftObject = null; HandleRelease(go, leftHand: true); }
        void OnReleaseRight(GameObject go) { _rightObject = null; HandleRelease(go, leftHand: false); }

        void HandleGrab(GameObject grabbed, Vector3 point, bool leftHand)
        {
            if (grabbed == null)
                return;
            // SDK grab event (onGrab) for every grab, whether or not the object is networked.
            _scene?.Grab(grabbed, point, leftHand ? HandSide.LEFT : HandSide.RIGHT);

            // A world script that hears of the grab can have let go of the object, or destroyed it.
            if (grabbed == null || (leftHand ? _leftObject : _rightObject) != grabbed)
                return;

            // A spawner hands over a copy of itself, which comes back through here as an ordinary grab.
            var spawner = grabbed.GetComponentInParent<BSSpawnerObject>();
            if (spawner != null && !BSSpawnerObject.NetworkMakesCopies)
                spawner.SpawnLocalCopy(leftHand ? _left : _right);
        }

        void HandleRelease(GameObject released, bool leftHand)
        {
            // SDK release event (onRelease) for every release.
            _scene?.Release(released, leftHand ? HandSide.LEFT : HandSide.RIGHT);
        }

        /// <summary>
        /// Lets go with this player's hand(s) — <paramref name="side"/> is a <see cref="HandSide"/> value, or -1 for both —
        /// of <paramref name="target"/>, or of whatever they hold when it is null. Through <see cref="GrabHand.ReleaseGrab"/>,
        /// so Released fires and the release event follows. True when a hand let go.
        /// </summary>
        public bool Release(GameObject target, int side)
        {
            EnsureHandsHooked();
            bool released = false;
            if (side != (int)HandSide.RIGHT)
                released |= ReleaseHand(_left, _leftObject, target);
            if (side != (int)HandSide.LEFT)
                released |= ReleaseHand(_right, _rightObject, target);
            return released;
        }

        static bool ReleaseHand(GrabHand hand, GameObject held, GameObject target)
        {
            if (hand == null || held == null)
                return false;
            if (target != null && !Holds(held.transform, target.transform))
                return false;
            hand.ReleaseGrab();
            return true;
        }

        // GrabHand reports the held handle's Rigidbody, else the grabbed collider: the page may name that object, a part
        // of it, or what it is part of.
        static bool Holds(Transform held, Transform target) =>
            held == target || held.IsChildOf(target) || target.IsChildOf(held);

        // ---- The grip hologram (GripHologramBridge) -----------------------------------------------------------

        void LateUpdate()
        {
            if (_actions == null && Player != null)
                _actions = Player.GetComponentInChildren<ActionsSystem>(true);
            if (Hands == null || !Hands.isActiveAndEnabled || _actions == null ||
                !_actions.isActiveAndEnabled || _actions.DisableInput || !ActionsSystem.canGrab)
            {
                _leftHologram.Clear();
                _rightHologram.Clear();
                return;
            }
            if (ScreenGrabSystem.IsActive)
            {
                // 2D: the hands show where the aimed grab will put them, whatever the object's own hint setting.
                UpdateAimedHand(_leftHologram, _left, 0, ActionsSystem.Blocker_LeftGrip.Grab);
                UpdateAimedHand(_rightHologram, _right, 1, ActionsSystem.Blocker_RightGrip.Grab);
                return;
            }
            UpdateHand(_leftHologram, _left, ActionsSystem.Blocker_LeftGrip.Grab);
            UpdateHand(_rightHologram, _right, ActionsSystem.Blocker_RightGrip.Grab);
        }

        static void UpdateAimedHand(BSGripHologram hologram, GrabHand hand, int index, bool blocked)
        {
            GrabHandle handle = null;
            Pose wrist = default;
            if (!blocked && hand != null && hand.isActiveAndEnabled && !hand.IsGrabbing && hand.PhysicsHand != null &&
                hand.PhysicsHand.RB != null && ScreenGrabSystem.PreviewGrip(index, out Collider col, out Vector3 point))
            {
                handle = col.GetComponent<GrabHandle>();
                if (handle == null)
                    handle = GrabHand.EnsureHandle(col);    // as the grab would make it
                if (handle != null)
                {
                    Rigidbody rb = hand.PhysicsHand.RB;
                    // An authored point grab has its own place; any other grab keeps the hand's turn (the 2D reach does)
                    // with its palm on the aimed point.
                    Quaternion turn = ScreenGrabSystem.PreviewClimbRotation(index, out Quaternion palm) ? palm : rb.rotation;
                    wrist = handle.GrabType == GrabType.Point
                        ? BSGripHologram.GetWristPose(handle, hand.PhysicsHand, hand.GrabPoint, PlayerScale.Value)
                        : new Pose(point - turn * (hand.GrabPoint * PlayerScale.Value), turn);
                }
            }
            hologram.UpdateAt(handle, wrist, index == 0, Time.unscaledDeltaTime, showAlways: true, PlayerScale.Value);
        }

        static void UpdateHand(BSGripHologram hologram, GrabHand hand, bool blocked)
        {
            if (blocked || hand == null || !hand.isActiveAndEnabled || hand.IsGrabbing ||
                hand.PhysicsHand == null || !hand.PhysicsHand.isActiveAndEnabled)
            {
                hologram.Clear();
                return;
            }
            var candidate = hand.FindGrabCandidate();
            var handle = candidate != null ? candidate.GetComponent<GrabHandle>() : null;
            hologram.Update(handle, hand.PhysicsHand, hand.GrabPoint, Time.unscaledDeltaTime, PlayerScale.Value);
        }
    }
}
#endif
