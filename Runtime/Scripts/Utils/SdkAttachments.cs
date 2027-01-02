// <mirror source="Assets/Systems/Attachments/AttachmentsSystem.cs" sha256="19c58ca4126b170b5d6a6b131adb21b7c52c8983ad2b662a4307954e336ca351" mode="port" />
// AttachmentsSystem's attachments of the local player, on the SDK's FlexaBody player (BSFlexaPlayer). Substitutions:
//   the Attachment component on the attached object  -> a Held record here, and its OnDestroy -> Update finding the object
//                                                        gone (a frame later)
//   ToggleFlexaPhysics, IgnoreSeatCollisions,        -> BSFlexaPlayer.Sit / Stand / IgnoreSeatCollisions /
//   HoldSeatCollisionsUntilClear, OnFlexaSeatRemoved    HoldSeatCollisionsUntilClear / SeatRemoved (BSFlexaPlayer.Seat.cs)
//   NetworkService.CurrentLocalAvatar                -> the ghost robot (BSFlexaPlayer.Avatar), bound once
// Left out, as the app's networking: the broadcasts (LocalAttachmentChanged, LocalPilotChanged, LocalRideChanged), remote
// reproductions, the synced-object hold while riding and the seat body step. A Ride Zone moves nobody (the app only
// publishes it). Local multiplayer's LocalAttachmentsSystem takes the scene's attach and detach over while it runs.
#if !GREENFIELD_PROJECT
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations;

namespace BS
{
    /// <summary>
    /// Attachments to the local player in SDK Play mode, as the app makes them: an object on a hand follows the physics
    /// hand, on the head or neck the camera, on any other point the ghost robot's bone; attaching the player to an object
    /// sits them on it (a seat, a vehicle). Installed as the scene's <see cref="DataBridge.AttachObject"/> and
    /// <see cref="DataBridge.DetachObject"/>; lives on the <see cref="BSFlexaPlayer"/>.
    /// </summary>
    [AddComponentMenu("")]
    public class SdkAttachments : MonoBehaviour
    {
        /// <summary>The page's attach and detach go to the player's attachments.</summary>
        public static void Install(BSScene scene)
        {
            scene.data.AttachObject = data => Current()?.Attach(data);
            scene.data.DetachObject = data => Current()?.Detach(data);
        }

        static SdkAttachments Current()
        {
            var player = BSFlexaPlayer.Instance;
            var attachments = player != null ? player.GetComponent<SdkAttachments>() : null;
            if (attachments == null)
                LogLine.Do("[SdkAttachments] There is no SDK player in this Play, so nothing attaches to the local user.");
            return attachments;
        }

        // What an attachment added and holds, as the app's Attachment component carries it.
        sealed class Held
        {
            public BSAttachment data;
            public GameObject gameObject;
            public Rigidbody attachedRigidbody;
            public bool rigidbodyWasAdded;
            public ParentConstraint parentConstraint;
            public bool parentConstraintWasAdded;
            public Rigidbody madeKinematic;
            public bool isDestroyed;
            public bool isAttached;
            public bool bodyDriven;
            public Transform bodyTarget;
        }

        readonly Dictionary<UnityAndBanterObject, Held> _attachments = new Dictionary<UnityAndBanterObject, Held>();
        readonly Dictionary<string, Held> _attachmentsTo = new Dictionary<string, Held>();
        readonly List<Held> _gone = new List<Held>();
        BSFlexaPlayer _player;
        Transform _torsoAnchor;

        // How long Attach waits for an object that is not in the scene yet before it gives up.
        const float AttachObjectWaitSeconds = 10f;

        void Awake()
        {
            _player = GetComponent<BSFlexaPlayer>();
            if (_player != null)
                _player.SeatRemoved += OnSeatRemoved;
        }

        void OnEnable() => Application.onBeforeRender += DriveBodyAttachments;
        void OnDisable() => Application.onBeforeRender -= DriveBodyAttachments;

        void OnDestroy()
        {
            if (_player != null)
                _player.SeatRemoved -= OnSeatRemoved;
        }

        static void ResolveMe(BSAttachment data)
        {
            if (data.uid == null || data.uid.ToLower().Trim() != "me")
                return;
            var localUser = BSScene.Instance()?.users.Find(u => u.isLocal);
            if (localUser != null)
                data.uid = localUser.uid;
        }

        // Only the local player is here to attach to.
        static bool IsLocalUid(string uid)
        {
            if (string.IsNullOrEmpty(uid)) return false;
            if (uid.ToLower().Trim() == "me") return true;
            var scene = BSScene.Instance();
            return scene != null && scene.users.Exists(u => u.isLocal && u.uid == uid);
        }

        void Attach(BSAttachment data)
        {
            ResolveMe(data);
            if (data.avatarAttachmentType == AvatarAttachmentType.RideZone || !IsLocalUid(data.uid))
                return;
            AttachLocal(data);
        }

        void Detach(BSAttachment data)
        {
            ResolveMe(data);
            if (data.avatarAttachmentType == AvatarAttachmentType.RideZone)
                return;
            if (data.avatarAttachmentType == AvatarAttachmentType.AvatarAttachTo)
                DetachAvatar(data.uid);
            else
                DetachObject(data.attachedObject);
        }

        // The player stood up (jump, move, a teleport, the seat going): detach the seat they were on through the SDK's own
        // detach, so the seat's BSAttachedObject resets its state too.
        void OnSeatRemoved()
        {
            Held seat = null;
            foreach (var kv in _attachmentsTo)
                if (kv.Value != null && !kv.Value.isDestroyed && kv.Value.data.isSeat) { seat = kv.Value; break; }
            if (seat == null)
                return;
            var bsAttached = seat.gameObject != null ? seat.gameObject.GetComponent<BSAttachedObject>() : null;
            if (bsAttached != null)
            {
                bsAttached._Detach(seat.data.uid);
            }
            else
            {
                _attachmentsTo.Remove(seat.data.uid);
                DestroyHeld(seat);
            }
        }

        async void AttachLocal(BSAttachment data)
        {
            // Objects attach to the player without physics; seats and vehicles keep Physics.
            data = data.WithoutPhysicsOnPlayer();
            var isPilot = data.avatarAttachmentType == AvatarAttachmentType.AvatarAttachTo;

            // Attaching an object that is already attached the same way reconfigures that attachment.
            if (_attachments.TryGetValue(data.attachedObject, out var current) && current != null && !current.isDestroyed
                && current.data.avatarAttachmentType == data.avatarAttachmentType
                && current.data.attachmentType == data.attachmentType)
            {
                current.data = data;
                current.isAttached = false;
                HandleAttachment(current);
                return;
            }

            // A clean-up that throws is logged, not allowed to cancel this attach: its entry is gone either way.
            if (_attachments.ContainsKey(data.attachedObject))
            {
                try { DetachObject(data.attachedObject); }
                catch (Exception e) { Debug.LogException(e); }
            }
            if (isPilot && _attachmentsTo.ContainsKey(data.uid))
            {
                try { DetachAvatar(data.uid); }
                catch (Exception e) { Debug.LogException(e); }
            }

            // The object may still be loading (its component resolves it on Start), so wait a while, then give up out loud.
            if (!data.attachedObject.gameObject)
            {
                float giveUpAt = Time.realtimeSinceStartup + AttachObjectWaitSeconds;
                await new WaitUntil(() => this == null || data.attachedObject.gameObject || Time.realtimeSinceStartup >= giveUpAt);
                if (this == null)
                    return;
                if (!data.attachedObject.gameObject)
                {
                    Debug.LogWarning($"[SdkAttachments] Gave up attaching ({data.avatarAttachmentType}, seat {data.isSeat}, uid '{data.uid}'): "
                        + $"its object is not in this world's scene after {AttachObjectWaitSeconds:F0} s.");
                    return;
                }
            }

            var held = new Held { data = data, gameObject = data.attachedObject.gameObject };
            HandleAttachment(held);
            if (isPilot)
                _attachmentsTo[data.uid] = held;
            else
                _attachments[data.attachedObject] = held;
        }

        void HandleAttachment(Held held)
        {
            if (held.isDestroyed || held.isAttached || _player == null)
                return;
            held.isAttached = true;

            var isPilot = held.data.avatarAttachmentType == AvatarAttachmentType.AvatarAttachTo;
            var isAttachment = held.data.avatarAttachmentType == AvatarAttachmentType.AttachToAvatar;
            var go = held.gameObject;

            // A pilot's offset is from the ball.
            var ball = _player.Ball;
            if (isPilot && ball != null)
            {
                held.data.attachmentPosition = go.transform.position - ball.position;
                held.data.attachmentRotation = ball.rotation * Quaternion.Inverse(go.transform.rotation);
            }

            // Physics attachment: only the player attached to an object (a seat or vehicle).
            if (held.data.attachmentType == AttachmentType.Physics && isPilot)
            {
                held.attachedRigidbody = GetRigidBody(held);
                // The sit-point is the attached object; the body the torso joints to is its own, or a parent vehicle's.
                var seatPoint = go.transform;
                var body = seatPoint.GetComponentInParent<Rigidbody>();
                if (body == null) body = held.attachedRigidbody;
                if (held.data.jointAvatar)
                    _player.Sit(body, seatPoint, held.data.unseatOnMove, held.data.unseatOnJump, held.data.isSeat);
                _player.IgnoreSeatCollisions(held.attachedRigidbody);
                return;
            }

            // Torso, hips, limbs: posed in DriveBodyAttachments after FlexaBody has posed the bones, not by a
            // ParentConstraint, which evaluates before that and would trail them a frame.
            held.bodyDriven = isAttachment && GetAttachmentTransform(held.data) == null;
            held.bodyTarget = null;
            if (held.bodyDriven)
            {
                if (held.parentConstraint != null) // a reattach from a hand/head point
                    held.parentConstraint.constraintActive = false;
                MakeKinematicWhileAttached(held);
                return;
            }

            held.parentConstraint = go.GetComponent<ParentConstraint>();
            if (!held.parentConstraint)
            {
                var targetGO = isPilot && ball != null ? ball.gameObject : go;
                held.parentConstraint = targetGO.AddComponent<ParentConstraint>();
                held.parentConstraintWasAdded = true;
            }
            if (!isAttachment)
                return;
            held.parentConstraint.SetSources(new List<ConstraintSource>
            {
                new ConstraintSource { sourceTransform = GetAttachmentTransform(held.data), weight = 1 }
            });
            held.parentConstraint.translationOffsets = new[] { held.data.attachmentPosition * global::SideQuest.FlexaBody.PlayerScale.Value };
            held.parentConstraint.rotationOffsets = new[] { held.data.attachmentRotation.eulerAngles };
            held.parentConstraint.constraintActive = true;
            MakeKinematicWhileAttached(held);
        }

        static Rigidbody GetRigidBody(Held held)
        {
            var go = held.gameObject;
            var rigidBody = go.GetComponent<Rigidbody>();
            if (rigidBody)
                return rigidBody;
            // A seat that is a child of a vehicle, with no collider of its own: the vehicle's body. A new Rigidbody there
            // made the seat a separate dynamic body, which fell out of the vehicle with the player jointed to it.
            var col = go.GetComponent<Collider>();
            if (col && col.attachedRigidbody)
                return col.attachedRigidbody;
            var parentBody = go.GetComponentInParent<Rigidbody>();
            if (parentBody)
                return parentBody;
            held.rigidbodyWasAdded = true;
            return go.AddComponent<Rigidbody>();
        }

        // A Rigidbody the physics engine moves would fight the attachment: kinematic while attached, given back on detach.
        static void MakeKinematicWhileAttached(Held held)
        {
            if (held.gameObject.TryGetComponent(out Rigidbody ownBody) && !ownBody.isKinematic)
            {
                ownBody.isKinematic = true;
                held.madeKinematic = ownBody;
            }
        }

        /// <summary>
        /// The player's transform for a hand or head point: the physics hand for hand bones, the camera for head/neck.
        /// Null for every other point (torso, hips, limbs): those are body-driven.
        /// </summary>
        Transform GetAttachmentTransform(BSAttachment data)
        {
            var hands = _player.Hands != null ? _player.Hands.PhysHands : null;
            switch (data.avatarAttachmentPoint)
            {
                case AvatarBoneName.LEFTARM_HAND:
                case AvatarBoneName.LEFTARM_LOWER:
                case AvatarBoneName.LEFTARM_HAND_INDEX1:
                case AvatarBoneName.LEFTARM_HAND_INDEX2:
                case AvatarBoneName.LEFTARM_HAND_INDEX3:
                case AvatarBoneName.LEFTARM_HAND_MIDDLE1:
                case AvatarBoneName.LEFTARM_HAND_MIDDLE2:
                case AvatarBoneName.LEFTARM_HAND_MIDDLE3:
                case AvatarBoneName.LEFTARM_HAND_RING1:
                case AvatarBoneName.LEFTARM_HAND_RING2:
                case AvatarBoneName.LEFTARM_HAND_RING3:
                case AvatarBoneName.LEFTARM_HAND_PINKY1:
                case AvatarBoneName.LEFTARM_HAND_PINKY2:
                case AvatarBoneName.LEFTARM_HAND_PINKY3:
                case AvatarBoneName.LEFTARM_HAND_THUMB1:
                case AvatarBoneName.LEFTARM_HAND_THUMB2:
                case AvatarBoneName.LEFTARM_HAND_THUMB3:
                    if (hands != null && hands.Length > 0)
                        return hands[0].RB.transform;
                    break;

                case AvatarBoneName.RIGHTARM_HAND:
                case AvatarBoneName.RIGHTARM_LOWER:
                case AvatarBoneName.RIGHTARM_HAND_INDEX1:
                case AvatarBoneName.RIGHTARM_HAND_INDEX2:
                case AvatarBoneName.RIGHTARM_HAND_INDEX3:
                case AvatarBoneName.RIGHTARM_HAND_MIDDLE1:
                case AvatarBoneName.RIGHTARM_HAND_MIDDLE2:
                case AvatarBoneName.RIGHTARM_HAND_MIDDLE3:
                case AvatarBoneName.RIGHTARM_HAND_RING1:
                case AvatarBoneName.RIGHTARM_HAND_RING2:
                case AvatarBoneName.RIGHTARM_HAND_RING3:
                case AvatarBoneName.RIGHTARM_HAND_PINKY1:
                case AvatarBoneName.RIGHTARM_HAND_PINKY2:
                case AvatarBoneName.RIGHTARM_HAND_PINKY3:
                case AvatarBoneName.RIGHTARM_HAND_THUMB1:
                case AvatarBoneName.RIGHTARM_HAND_THUMB2:
                case AvatarBoneName.RIGHTARM_HAND_THUMB3:
                    if (hands != null && hands.Length > 1)
                        return hands[1].RB.transform;
                    break;

                case AvatarBoneName.HEAD:
                case AvatarBoneName.NECK:
                    if (_player.Camera != null)
                        return _player.Camera.transform;
                    break;
            }
            return null;
        }

        /// <summary>
        /// What a body-driven attachment follows: the ghost robot's humanoid bone, or, with no posed body, a stand-in that
        /// tracks the ball's position but not its spin. Never the ball itself: anything on its rotation tumbles.
        /// </summary>
        Transform ResolveBodyTarget(AvatarBoneName point)
        {
            var bone = AvatarBone(_player.Avatar, point);
            return bone != null ? bone : GetTorsoAnchor();
        }

        /// <summary>
        /// The bone of the local player's <paramref name="avatar"/> that a body-driven attachment on
        /// <paramref name="point"/> follows (the hips for an optional bone the rig lacks), or null when FlexaBody doesn't
        /// pose that avatar's body: none, unbound, hands-only or not humanoid. AttachmentsSystem.GetLocalAvatarBone; local
        /// multiplayer's attachments use it too.
        /// </summary>
        internal static Transform AvatarBone(GameObject avatar, AvatarBoneName point)
        {
            if (avatar == null)
                return null;
            // FlexaBody only poses the body of a bound, full-body avatar: a hands-only one drives the wrists alone
            // and leaves the spine/hips at rest, and an unbound one isn't posed at all.
            var flexaAvatar = avatar.GetComponentInChildren<global::SideQuest.FlexaBody.Avatar>();
            if (flexaAvatar == null || flexaAvatar.HandsOnly)
                return null;
            var animator = avatar.GetComponentInChildren<Animator>();
            if (animator == null || !animator.isHuman)
                return null;
            Transform bone = null;
            if (AvatarBoneMapping.TryGetHumanBone(point, out var humanBone))
                bone = animator.GetBoneTransform(humanBone);
            // Optional humanoid bones (Chest, Neck, Toes, ...) can be missing from a rig: use the hips instead.
            return bone != null ? bone : animator.GetBoneTransform(HumanBodyBones.Hips);
        }

        // Position-only follower of the ball, kept upright and facing the camera's heading.
        Transform GetTorsoAnchor()
        {
            if (_torsoAnchor == null)
            {
                _torsoAnchor = new GameObject("AttachmentTorsoAnchor").transform;
                _torsoAnchor.SetParent(transform, worldPositionStays: false);
                UpdateTorsoAnchor();
            }
            return _torsoAnchor;
        }

        void UpdateTorsoAnchor()
        {
            var ball = _player != null ? _player.Ball : null;
            if (_torsoAnchor == null || ball == null)
                return;
            var camera = _player.Camera;
            var forward = camera != null ? camera.transform.forward : Vector3.forward;
            forward.y = 0f;
            _torsoAnchor.SetPositionAndRotation(ball.position,
                forward.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(forward, Vector3.up) : Quaternion.identity);
        }

        // An offset is in the holder's own metres, as it is on a body-driven point and on everyone else's screen. A
        // ParentConstraint takes no notice of its source's scale, so a hand or head point's offset is given at the player's size.
        float _offsetSize = 1f;

        void SizeConstraintOffsets()
        {
            float size = global::SideQuest.FlexaBody.PlayerScale.Value;
            if (size == _offsetSize) return;
            _offsetSize = size;
            foreach (var held in _attachments.Values)
                if (held != null && !held.isDestroyed && held.isAttached && !held.bodyDriven && held.data != null
                    && held.data.avatarAttachmentType == AvatarAttachmentType.AttachToAvatar && held.parentConstraint != null)
                    held.parentConstraint.translationOffsets = new[] { held.data.attachmentPosition * size };
        }

        // Runs in onBeforeRender, after every LateUpdate, so after FlexaBody has posed this frame's bones. The offset is in
        // the target's local space.
        void DriveBodyAttachments()
        {
            UpdateTorsoAnchor();
            SizeConstraintOffsets();
            foreach (var held in _attachments.Values)
            {
                if (held == null || held.isDestroyed || !held.isAttached || !held.bodyDriven || held.gameObject == null)
                    continue;
                if (held.bodyTarget == null)
                    held.bodyTarget = ResolveBodyTarget(held.data.avatarAttachmentPoint);
                var target = held.bodyTarget;
                if (target == null)
                    continue;
                held.gameObject.transform.SetPositionAndRotation(target.TransformPoint(held.data.attachmentPosition),
                    target.rotation * held.data.attachmentRotation);
            }
        }

        // An attached object went away (world unload, a script Destroy, a seat removed under its rider): take down what was
        // added and forget it, as the app's Attachment does from its OnDestroy.
        void Update()
        {
            foreach (var held in _attachments.Values)
                if (held != null && !held.isDestroyed && held.gameObject == null) _gone.Add(held);
            foreach (var held in _attachmentsTo.Values)
                if (held != null && !held.isDestroyed && held.gameObject == null) _gone.Add(held);
            if (_gone.Count == 0)
                return;
            foreach (var held in _gone)
            {
                DestroyHeld(held);
                RemoveEntriesOf(_attachments, held);
                RemoveEntriesOf(_attachmentsTo, held);
            }
            _gone.Clear();
        }

        static void RemoveEntriesOf<TKey>(Dictionary<TKey, Held> map, Held held)
        {
            List<TKey> stale = null;
            foreach (var kv in map)
                if (ReferenceEquals(kv.Value, held)) (stale ??= new List<TKey>()).Add(kv.Key);
            if (stale != null)
                foreach (var key in stale) map.Remove(key);
        }

        void DetachAvatar(string uid)
        {
            if (!_attachmentsTo.TryGetValue(uid, out var held))
                return;
            // Removed even if teardown throws: a stale entry made every later Attach for this uid re-run it.
            try
            {
                if (held.isAttached)
                    DestroyHeld(held);
            }
            finally
            {
                _attachmentsTo.Remove(uid);
            }
        }

        void DetachObject(UnityAndBanterObject attachedObject)
        {
            if (!_attachments.TryGetValue(attachedObject, out var held))
                return;
            try
            {
                if (held.isAttached)
                    DestroyHeld(held);
            }
            finally
            {
                _attachments.Remove(attachedObject);
            }
        }

        // Marked done first, so the seat removal it raises (FlexaMover.OnSeatRemoved) doesn't take it down again.
        void DestroyHeld(Held held)
        {
            if (held.isDestroyed)
                return;
            held.isDestroyed = true;
            if (_player != null && held.data.avatarAttachmentType == AvatarAttachmentType.AvatarAttachTo)
            {
                if (held.data.jointAvatar)
                    _player.Stand(held.data.isSeat);
                _player.HoldSeatCollisionsUntilClear(held.attachedRigidbody);
            }
            if (held.rigidbodyWasAdded && held.attachedRigidbody != null)
                Destroy(held.attachedRigidbody);
            if (held.madeKinematic != null)
                held.madeKinematic.isKinematic = false;
            if (held.parentConstraintWasAdded && held.parentConstraint != null)
                Destroy(held.parentConstraint);
        }
    }
}
#endif
