// <mirror source="Assets/Systems/Attachments/AttachmentNetworkBridge.cs" sha256="619e45f5c04415d9fae195725f4dd63584b2e457c083bec1ff17d10fbf75f807" mode="port" />
// <mirror source="Assets/Systems/Attachments/PilotOffset.cs" sha256="1a8d427f6cc2c0ee4c3dba737b83f880580826110f721eac461702e30fe10806" mode="port" />
// AttachmentNetworkBridge (:27-391) with PacketParty swapped for the relay session, line by line. Substitutions:
//   NetworkService.SetLocalUserState(key, value)        -> ILocalSession.SetEngineUserState (EditableOwnUserState)
//   NetworkService.TryGetLocalHipBone                   -> ILocalRig.HipPosition / HipRotation (FlexaRig: the player's
//                                                          avatar's hip bone)
//   AttachmentsSystem.TryGetLocalSeatSample             -> FlexaMover.TryGetSeatSample on the Play-mode player
//   PacketPartyClient.OnUserStateChanged / Snapshot     -> ILocalSession.EngineUserStateChanged / EngineUserStateSnapshot
//   PacketPartyClient.UserStates (HasUserState)         -> the players this bridge has seen engine user state for, until
//                                                          their removal or the next snapshot (the session keeps no view)
//   RemoteAvatarService.TryGetRemoteBone / SetPilotSeat -> IRemoteBoneSource, the orb avatars
//   BSSeat / SyncedObjectSystem rider resolvers         -> IsOccupiedByOther, from the pilots received (the synced-object
//                                                          module asks BSSeat)
//                                                          (production's RemoteRiderOf asks first whether anyone else
//                                                          publishes a seat at all; nothing to port in this bridge. The
//                                                          port's own seat walk is SyncedObjectsModule.HasOtherRider,
//                                                          once per take, not periodic)
//   Start / OnDestroy / Update                          -> Start / Stop / Update, driven by AttachmentModule
//   RemoteAvatarTearingDown                             -> PeerLeft: an orb is never reloaded, but it goes with a peer
//                                                          whose socket closed. The relay keeps their user state for
//                                                          the 30 s they may resume in (same room session, nothing
//                                                          sent again), so what they wear is released and waits in
//                                                          _pending again, their seat with it, for the orb a resume
//                                                          builds; HasUserState drops it once their session ends
//   RemoteAttachmentDestroyed                           -> nothing: only what ReleaseRemoteAttachment reports released
//                                                          is queued again, and a destroyed object has nothing to release
//   EditableOwnUserState.Remove(key)                    -> SetEngineUserState(key, null)
// Left out: the reveal wait (an orb's reveal touches only its own renderers), the avatar-before-object lookup order (the
// waiting diagnostics read the object first), the profiler markers and OldAppPoses (a pilot pose also in the old
// layout, for app builds older than any local multiplayer peer).
// Added, diagnostics only (behaviour unchanged): instructions pending over 3 s for an object or seat this scene
// lacks, and, once per Id, the attachments not told because their Id can't be a user-state key (production logs each).
// The pilot offset is published from LateUpdate (AttachmentModule's, after FlexaBody has posed the avatar), measured
// against the seat pose the avatar was posed on (PilotOffset.Compute, below), and not in the frame of sitting, as
// production does.
using System;
using System.Collections.Generic;
using BS;
using UnityEngine;

namespace BS.LocalMultiplayer.Attachments
{
    /// <summary>
    /// Networks scripted (BSAttachedObject) AttachToAvatar attachments and seats. Broadcasts the local player's
    /// autoSync attachments and their seat over user state, and reproduces peers' attachments on their avatars
    /// (rigid-parented to the mapped orb bone) and their seats (the orb's hip glued to the seat). This is Banter's
    /// PublicState instruction model on user state: the attached object's TRANSFORM is never synced — each player
    /// re-parents its own copy of the object to its copy of that peer's avatar. So the object must exist for every
    /// player (authored with a stable, saved BSObjectId) and should NOT also be a synced-transform object.
    /// </summary>
    internal sealed class LocalAttachmentBridge
    {
        private const string KeyPrefix = AttachmentWireCodec.KeyPrefix;
        private const string PilotKey = AttachmentWireCodec.PilotKey; // single seat a player rides (AvatarAttachTo)

        // Diagnostics: how long an instruction may wait for an object or seat before the creator hears about it.
        const double PendingWarningSeconds = 3;

        private readonly ILocalHost _host;
        private readonly LocalAttachmentsSystem _attachments;
        private readonly AttachmentDiagnostics _diag;
        private ILocalSession _client;
        private BSScene _scene;

        // Remote attachment instructions awaiting their peer's avatar (or the object) to exist, keyed by
        // object BSObjectId.Id. Retried each Update until applied or cleared.
        private readonly Dictionary<string, Pending> _pending = new(StringComparer.Ordinal);
        // Remote attachments currently reproduced, keyed the same way: a peer's orb goes when their socket closes, so
        // these go back into _pending to be applied to the orb their resume builds.
        private readonly Dictionary<string, Pending> _applied = new(StringComparer.Ordinal);
        // Remote pilot state awaiting the peer's avatar / seat object, keyed by roomSessionId.
        private readonly Dictionary<string, PendingPilot> _pendingPilots = new(StringComparer.Ordinal);
        // The seat each peer's user state says they ride (production reads it from PacketParty's UserStates), with the
        // offset, so their seat can be glued again when they come back.
        private readonly Dictionary<string, PendingPilot> _remotePilotSeats = new(StringComparer.Ordinal);
        // Peers that have user state (HasUserState): seen in a change or the snapshot, gone with their removal.
        private readonly HashSet<string> _withUserState = new(StringComparer.Ordinal);
        private readonly List<string> _retryScratch = new();

        // Local pilot broadcast state: while seated we publish our hip's seat-relative offset (debounced)
        // so remotes glue our avatar to their copy of the seat at the exact spot — no bone-stream capture
        // race, so no mid-air freeze.
        private string _localPilotSeatId;
        private Transform _localSeatTf;
        // The seat's object was found once: if it is gone afterwards, it was destroyed under the player.
        private bool _localSeatResolved;
        private int _pilotSinceFrame = -1;
        private readonly PilotBroadcastGate _gate = new PilotBroadcastGate();

        // Diagnostics only: since when each instruction waits.
        private readonly Dictionary<string, double> _pendingSince = new(StringComparer.Ordinal);
        private readonly Dictionary<string, double> _pilotSince = new(StringComparer.Ordinal);

        private struct Pending
        {
            public string RoomSessionId;
            public BSAttachment Data;
        }

        // Cached so every unsubscribe removes the delegate that was added.
        private readonly Action<BSAttachment, bool> _onLocalAttachmentChanged;
        private readonly Action<string, bool> _onLocalPilotChanged;
        private readonly Action<string, string, string, bool> _onUserStateChanged;
        private readonly Action<IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>> _onUserStateSnapshot;
        private readonly Action<LocalPeer> _onPeerLeft;
        private readonly Action<string> _onUserStateRemoved;
        private readonly Func<BSSeat, bool> _occupiedByOther;
        private bool _started;

        public LocalAttachmentBridge(ILocalHost host, LocalAttachmentsSystem attachments, AttachmentDiagnostics diagnostics)
        {
            _host = host;
            _attachments = attachments;
            _diag = diagnostics;
            _onLocalAttachmentChanged = OnLocalAttachmentChanged;
            _onLocalPilotChanged = OnLocalPilotChanged;
            _onUserStateChanged = OnUserStateChanged;
            _onUserStateSnapshot = OnUserStateSnapshot;
            _onPeerLeft = OnPeerLeft;
            _onUserStateRemoved = OnUserStateRemoved;
            _occupiedByOther = IsOccupiedByOther;
        }

        /// <summary>The seat this player broadcasts as riding, or null.</summary>
        public string LocalPilotSeatId => _localPilotSeatId;
        /// <summary>Peers' attachment instructions waiting for their object or avatar.</summary>
        public int PendingAttachmentCount => _pending.Count;
        /// <summary>Peers' seats waiting for the seat object or the avatar.</summary>
        public int PendingPilotCount => _pendingPilots.Count;

        private ILocalRig Rig => AttachmentServices.Get<ILocalRig>(_host);
        private IRemoteBoneSource Bones => AttachmentServices.Get<IRemoteBoneSource>(_host);

        public void Start(BSScene scene, ILocalSession session)
        {
            if (_started)
            {
                return;
            }
            _started = true;
            _scene = scene;
            _attachments.LocalAttachmentChanged += _onLocalAttachmentChanged;
            _attachments.LocalPilotChanged += _onLocalPilotChanged;
            _client = session;
            BSSeat.OccupiedByOtherResolver = _occupiedByOther;
            if (_client != null)
            {
                _client.EngineUserStateChanged += _onUserStateChanged;
                _client.EngineUserStateSnapshot += _onUserStateSnapshot;
                _client.PeerLeft += _onPeerLeft;
                _client.EngineUserStateRemoved += _onUserStateRemoved;
            }
        }

        public void Stop()
        {
            if (!_started)
            {
                return;
            }
            _started = false;
            _attachments.LocalAttachmentChanged -= _onLocalAttachmentChanged;
            _attachments.LocalPilotChanged -= _onLocalPilotChanged;
            if (_client != null)
            {
                _client.EngineUserStateChanged -= _onUserStateChanged;
                _client.EngineUserStateSnapshot -= _onUserStateSnapshot;
                _client.PeerLeft -= _onPeerLeft;
                _client.EngineUserStateRemoved -= _onUserStateRemoved;
            }
            if (BSSeat.OccupiedByOtherResolver == _occupiedByOther)
                BSSeat.OccupiedByOtherResolver = null;
            _remotePilotSeats.Clear();
            _withUserState.Clear();
            _client = null;
            _scene = null;
        }

        // ---------------------------------------------------------------- broadcast (local player)

        private void OnLocalAttachmentChanged(BSAttachment data, bool attached)
        {
            var id = data?.attachedObject.id;
            if (id == null || string.IsNullOrEmpty(id.Id)) return;
            // An id the room can't take as a key would fail every later batch of this player's state: it isn't told.
            if (!AttachmentRules.TryKey(id.Id, out var key))
            {
                WarnUntoldAttachment(id.Id);
                return;
            }
            if (attached) SetLocalUserState(key, AttachmentWireCodec.Serialize(data));
            // Detach takes the key away (remotes clear on a deleted path as on an empty one), so keys don't pile up.
            else RemoveLocalUserState(key);
        }

        private void OnLocalPilotChanged(string seatObjId, bool seated)
        {
            // A player rides one seat at a time. While seated we publish the seat objId + our hip's
            // seat-relative offset (updated in LateUpdate as we shift). Empty = off.
            if (seated && !string.IsNullOrEmpty(seatObjId))
            {
                CheckSeatId(seatObjId);
                _localPilotSeatId = seatObjId;
                _pilotSinceFrame = Time.frameCount;
                _localSeatTf = null; // resolved lazily (the object may not exist the frame we sit)
                _localSeatResolved = false;
                _gate.ForceNextSend(); // force the first publish
            }
            else
            {
                _localPilotSeatId = null;
                _localSeatTf = null;
                _localSeatResolved = false;
                SetLocalUserState(PilotKey, string.Empty);
            }
        }

        // Publish our hip's current seat-relative offset while seated, debounced (only on meaningful change,
        // and no faster than PilotMinInterval — user state is a low-frequency lane). Settles to silence once
        // seated and still; a moving seat needs no updates (the offset is constant relative to the seat).
        private void BroadcastLocalPilot()
        {
            if (_localSeatTf == null)
            {
                // Found before and gone now: the seat was destroyed under the player (its scene unloaded). Nothing
                // unseats them through the attachment then, so every other player kept them on that seat (as the
                // client's BroadcastLocalPilot).
                if (_localSeatResolved)
                {
                    OnLocalPilotChanged(null, false);
                    return;
                }
                var seat = _scene != null ? _scene.GetObjectByBid(_localPilotSeatId) : default;
                if (seat.gameObject == null) return; // seat object not present yet
                _localSeatTf = seat.gameObject.transform;
                _localSeatResolved = true;
            }
            var rig = Rig;
            if (rig == null) return; // no local rig (production: avatar not loaded yet)

            var mover = BSFlexaPlayer.Instance != null ? BSFlexaPlayer.Instance.Mover : null;
            Vector3 seatPos = default;
            Quaternion seatRot = Quaternion.identity;
            bool sampled = mover != null && mover.TryGetSeatSample(out seatPos, out seatRot);
            ComputePilotOffset(_localSeatTf, rig.HipPosition, rig.HipRotation, sampled, seatPos, seatRot,
                out Vector3 localPos, out Quaternion localRot);

            if (!_gate.ShouldSend(localPos, localRot, Time.time)) return;

            SetLocalUserState(PilotKey, AttachmentWireCodec.SerializePilot(_localPilotSeatId, localPos, localRot));
            _gate.MarkSent(localPos, localRot, Time.time);
        }

        // NetworkService.SetLocalUserState: this player's own engine user state (EditableOwnUserState), which the
        // session diff-syncs to the room and pushes again on every join.
        private void SetLocalUserState(string key, string value)
        {
            if (_client != null && !string.IsNullOrEmpty(key))
                _client.SetEngineUserState(key, value);
        }

        // EditableOwnUserState.Remove: the key goes, and the next sync deletes it for everyone.
        private void RemoveLocalUserState(string key) => SetLocalUserState(key, null);

        // ---------------------------------------------------------------- receive (remote peers)

        private void OnUserStateChanged(string roomSessionId, string path, string value, bool deleted)
        {
            if (string.IsNullOrEmpty(roomSessionId) || IsSelf(roomSessionId)) return;
            _withUserState.Add(roomSessionId);
            if (path == null) return;
            string val = deleted ? null : value;
            if (path.StartsWith(KeyPrefix, StringComparison.Ordinal))
            {
                string objId = path.Substring(KeyPrefix.Length);
                if (string.IsNullOrEmpty(val)) RemoveRemote(objId);
                else ReceiveRemote(roomSessionId, objId, val);
            }
            else if (path == PilotKey)
            {
                if (string.IsNullOrEmpty(val)) ClearPilot(roomSessionId);
                else ReceivePilot(roomSessionId, val);
            }
        }

        private void OnUserStateSnapshot(IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> users)
        {
            if (users == null) return;
            // The snapshot replaces every player's state, as PacketPartyClient's UserStates is replaced.
            _withUserState.Clear();
            foreach (var user in users)
                if (user.Value != null && !IsSelf(user.Key)) _withUserState.Add(user.Key);
            _retryScratch.Clear();
            _retryScratch.AddRange(_remotePilotSeats.Keys);
            foreach (var roomSessionId in _retryScratch)
            {
                if (!users.TryGetValue(roomSessionId, out var state) || state == null
                    || !state.TryGetValue(PilotKey, out var pilot) || !AttachmentWireCodec.TryParsePilot(pilot, out _))
                    ClearPilot(roomSessionId);
            }
            _retryScratch.Clear();
            foreach (var user in users)
            {
                if (user.Value == null || IsSelf(user.Key)) continue;
                foreach (var kv in user.Value)
                {
                    if (kv.Key == null) continue;
                    string val = kv.Value;
                    if (kv.Key.StartsWith(KeyPrefix, StringComparison.Ordinal))
                    {
                        string objId = kv.Key.Substring(KeyPrefix.Length);
                        if (string.IsNullOrEmpty(val)) RemoveRemote(objId);
                        else ReceiveRemote(user.Key, objId, val);
                    }
                    else if (kv.Key == PilotKey)
                    {
                        if (string.IsNullOrEmpty(val)) ClearPilot(user.Key);
                        else ReceivePilot(user.Key, val);
                    }
                }
            }
        }

        private void ReceiveRemote(string roomSessionId, string objId, string serialized)
        {
            if (!AttachmentWireCodec.TryDeserialize(serialized, out var data)) return;
            _pending[objId] = new Pending { RoomSessionId = roomSessionId, Data = data };
            if (!_pendingSince.ContainsKey(objId)) _pendingSince[objId] = Time.realtimeSinceStartupAsDouble;
            TryApplyPending(objId);
        }

        private void RemoveRemote(string objId)
        {
            _pending.Remove(objId);
            ClearPendingDiagnostic(objId);
            _applied.Remove(objId);
            _attachments.RemoveRemoteAttachment(objId);
        }

        // ---- pilot/seat (remote) ----
        private void ReceivePilot(string roomSessionId, string serialized)
        {
            if (!AttachmentWireCodec.TryParsePilot(serialized, out var pp)) { ClearPilot(roomSessionId); return; }
            _remotePilotSeats[roomSessionId] = pp;
            _pendingPilots[roomSessionId] = pp;
            if (!_pilotSince.ContainsKey(roomSessionId)) _pilotSince[roomSessionId] = Time.realtimeSinceStartupAsDouble;
            TryApplyPilot(roomSessionId);
        }

        private void ClearPilot(string roomSessionId)
        {
            if (string.IsNullOrEmpty(roomSessionId)) return;
            _remotePilotSeats.Remove(roomSessionId);
            _pendingPilots.Remove(roomSessionId);
            ClearPilotDiagnostic(roomSessionId);
            Bones?.SetPilotSeat(roomSessionId, null, Vector3.zero, Quaternion.identity);
        }

        private void TryApplyPilot(string roomSessionId)
        {
            if (!_pendingPilots.TryGetValue(roomSessionId, out var pp)) return;
            var seat = _scene != null ? _scene.GetObjectByBid(pp.SeatObjId) : default;
            if (seat.gameObject == null) { NoteWaitingForSeat(roomSessionId, pp.SeatObjId); return; } // seat object not present yet — keep pending
            var bones = Bones;
            if (bones != null &&
                bones.SetPilotSeat(roomSessionId, seat.gameObject.transform, pp.HipLocalPos, pp.HipLocalRot))
            {
                _pendingPilots.Remove(roomSessionId); // applied (or remembered until the avatar loads)
                ClearPilotDiagnostic(roomSessionId);
            }
            else
            {
                // The seat exists; the peer's avatar doesn't yet.
                _diag.Clear(UnknownSeatKey(roomSessionId));
            }
        }

        // After FlexaBody's LateUpdate (order -1100) has posed the avatar. Not in the frame the player sat down: a sit
        // that came after that pose would publish the standing hip, and hold it for the gate's minimum interval.
        public void LateUpdate()
        {
            if (_localPilotSeatId != null && Time.frameCount != _pilotSinceFrame) BroadcastLocalPilot();
        }

        /// <summary>
        /// PilotOffset.Compute: the hip in <paramref name="seat"/>'s local space (its scale included, as the receiver's
        /// TransformPoint expects). With <paramref name="hasSample"/>, the hip is first carried from the seat pose it was
        /// posed on to where the seat is now, so the seat's movement since the sample cancels out.
        /// </summary>
        internal static void ComputePilotOffset(Transform seat, Vector3 hipPosition, Quaternion hipRotation,
            bool hasSample, Vector3 samplePosition, Quaternion sampleRotation,
            out Vector3 localPosition, out Quaternion localRotation)
        {
            if (hasSample)
            {
                Quaternion carry = seat.rotation * Quaternion.Inverse(sampleRotation);
                hipPosition = seat.position + carry * (hipPosition - samplePosition);
                hipRotation = carry * hipRotation;
            }
            localPosition = seat.InverseTransformPoint(hipPosition);
            localRotation = Quaternion.Inverse(seat.rotation) * hipRotation;
        }

        // Retry pending attachments/pilots whose object/seat/avatar weren't ready when the instruction arrived.
        public void Update()
        {
            if (_pending.Count > 0)
            {
                _retryScratch.Clear();
                foreach (var key in _pending.Keys) _retryScratch.Add(key);
                foreach (var objId in _retryScratch) TryApplyPending(objId);
            }
            if (_pendingPilots.Count > 0)
            {
                _retryScratch.Clear();
                foreach (var key in _pendingPilots.Keys) _retryScratch.Add(key);
                foreach (var rsid in _retryScratch) TryApplyPilot(rsid);
            }
        }

        private void TryApplyPending(string objId)
        {
            if (!_pending.TryGetValue(objId, out var pending)) return;
            var data = pending.Data;

            // The peer's session ended while this waited.
            if (!HasUserState(pending.RoomSessionId)) { _pending.Remove(objId); ClearPendingDiagnostic(objId); return; }

            // The object must exist locally (authored with the same BSObjectId across clients).
            var obj = _scene != null ? _scene.GetObjectByBid(objId) : default;
            if (obj.gameObject == null) { NoteWaitingForObject(objId, pending.RoomSessionId); return; } // not present yet — keep pending

            if (!TryResolveBone(data, out var boneEnum)) { _pending.Remove(objId); ClearPendingDiagnostic(objId); return; } // unmappable bone
            var bones = Bones;
            if (bones == null ||
                !bones.TryGetRemoteBone(pending.RoomSessionId, boneEnum, out var bone))
            {
                _diag.Clear(UnknownObjectKey(objId)); // the object exists; the peer's avatar doesn't yet
                return; // peer's avatar not loaded yet — keep pending
            }

            // A part of someone's inventory object is worn only by who spawned it (no inventory here: anyone may).
            if (!AttachmentRules.Allows(objId, pending.RoomSessionId)) { _pending.Remove(objId); ClearPendingDiagnostic(objId); return; }

            data.attachedObject = obj;
            var user = _scene.users.Find(u => !u.isLocal && u.id == pending.RoomSessionId);
            if (user != null) data.uid = user.uid; // bookkeeping/parity

            _attachments.ApplyRemoteAttachment(objId, data, bone);
            _applied[objId] = pending; // kept, so a resume can apply it again
            _pending.Remove(objId);
            ClearPendingDiagnostic(objId);
        }

        // Whether a peer still has user state. The relay removes a peer's whole state when their session ends
        // (app.userState.removed); a rejoin's snapshot replaces it all. True without a session: nothing to check.
        private bool HasUserState(string roomSessionId)
        {
            return _client == null || (roomSessionId != null && _withUserState.Contains(roomSessionId));
        }

        // A peer's user state is gone: their seat clears, and what still waits for them goes on the next retry.
        private void OnUserStateRemoved(string roomSessionId)
        {
            if (!string.IsNullOrEmpty(roomSessionId)) _withUserState.Remove(roomSessionId);
            ClearPilot(roomSessionId);
        }

        private static bool TryResolveBone(BSAttachment data, out HumanBodyBones bone)
        {
            if (data.attachmentType == AttachmentType.NonPhysics)
                return AvatarBoneMapping.TryGetHumanBone(data.avatarAttachmentPoint, out bone);
            bone = AvatarBoneMapping.FromPhysicsPoint(data.physicsAttachmentPoint);
            return true;
        }

        private bool IsSelf(string roomSessionId) => _client != null && roomSessionId == _client.OwnRoomSessionId;

        private bool IsOccupiedByOther(BSSeat seat)
        {
            if (seat == null || !seat.TryGetComponent<BSObjectId>(out var id)) return false;
            foreach (var pilot in _remotePilotSeats.Values)
                if (string.Equals(pilot.SeatObjId, id.Id, StringComparison.Ordinal)) return true;
            return false;
        }

        // A peer's socket closed while we stay in the room (production: their avatar is torn down). Their orb goes with
        // them, so whatever was reproduced on it comes off and drops in place, as in production, and waits in _pending
        // again, as production re-queues it, unless a newer instruction already waits there. The relay keeps their user
        // state for the 30 s they may resume in, under the same room session and without sending it again: their seat
        // stays taken, and both are applied to the orb a resume builds. When their session really ends, its removal
        // drops them (HasUserState, OnUserStateRemoved). The player's own leave restores reproductions first
        // (AttachmentModule), so it is not this case.
        private void OnPeerLeft(LocalPeer peer)
        {
            if (peer == null || string.IsNullOrEmpty(peer.RoomSessionId)) return;
            var roomSessionId = peer.RoomSessionId;
            if (_remotePilotSeats.TryGetValue(roomSessionId, out var pilot)) _pendingPilots.TryAdd(roomSessionId, pilot);
            if (_client == null || _client.State != SessionState.Joined) return;
            _retryScratch.Clear();
            foreach (var kv in _applied)
            {
                if (kv.Value.RoomSessionId == roomSessionId) _retryScratch.Add(kv.Key);
            }
            foreach (var objId in _retryScratch)
            {
                var applied = _applied[objId];
                _applied.Remove(objId);
                if (_attachments.ReleaseRemoteAttachment(objId)) _pending.TryAdd(objId, applied);
            }
            _retryScratch.Clear();
        }

        // ---------------------------------------------------------------- diagnostics (no behaviour)

        private void NoteWaitingForObject(string objId, string roomSessionId)
        {
            if (!_pendingSince.TryGetValue(objId, out var since))
            {
                _pendingSince[objId] = Time.realtimeSinceStartupAsDouble;
                return;
            }
            if (Time.realtimeSinceStartupAsDouble - since < PendingWarningSeconds) return;
            var key = UnknownObjectKey(objId);
            if (_diag.IsActive(key)) return;
            _diag.Warn(key,
                $"{PeerName(roomSessionId)} wears the object with BSObjectId '{objId}', which doesn't exist here, so it "
                + "can't be shown on their avatar; it waits (production keeps it pending for good, Greenfield "
                + "AttachmentNetworkBridge.cs:363). Save the scene so every player loads the same Ids, and give "
                + "objects created at runtime a fixed Id.");
        }

        private void NoteWaitingForSeat(string roomSessionId, string seatObjId)
        {
            if (!_pilotSince.TryGetValue(roomSessionId, out var since))
            {
                _pilotSince[roomSessionId] = Time.realtimeSinceStartupAsDouble;
                return;
            }
            if (Time.realtimeSinceStartupAsDouble - since < PendingWarningSeconds) return;
            var key = UnknownSeatKey(roomSessionId);
            if (_diag.IsActive(key)) return;
            _diag.Warn(key,
                $"{PeerName(roomSessionId)} sits on the seat with BSObjectId '{seatObjId}', which doesn't exist here, so "
                + "their avatar isn't seated; it waits (production keeps it pending for good, Greenfield "
                + "AttachmentNetworkBridge.cs:320). Save the scene so every player loads the same Ids.");
        }

        private void ClearPendingDiagnostic(string objId)
        {
            _pendingSince.Remove(objId);
            _diag.Clear(UnknownObjectKey(objId));
        }

        private void ClearPilotDiagnostic(string roomSessionId)
        {
            _pilotSince.Remove(roomSessionId);
            _diag.Clear(UnknownSeatKey(roomSessionId));
        }

        // AttachmentRules.TryKey refused the Id: the room would refuse the key, failing the whole engine batch it rides
        // in and every one after it (the session mirrors PacketPartyClient's EditableOwnUserState sync), so, as in
        // production, the attachment isn't told.
        private void WarnUntoldAttachment(string objId)
        {
            var key = KeyPrefix + objId;
            string why = EngineUserStateKey.Classify(key) == EngineUserStateKey.Shape.Nested
                ? "contains '.', which would make it a nested path"
                : "isn't 1-64 of A-Z a-z 0-9 _ - : @";
            _diag.Warn(BadIdKey(objId),
                $"Other players don't see the attachment of BSObjectId '{objId}': its user-state key '{key}' {why}, "
                + "so, as in production, it isn't sent. Give the object a plain Id (Assign Stable Ids in the Local "
                + "Multiplayer window, opened from Creator SDK > Setup).");
        }

        private void CheckSeatId(string seatObjId)
        {
            if (seatObjId.IndexOf('|') < 0) return;
            _diag.Warn("pilot.badSeatId:" + seatObjId,
                $"Seat BSObjectId '{seatObjId}' contains '|', the separator of the 'pilot' broadcast, so other players "
                + "look for the wrong seat. Give the seat an Id without '|'.");
        }

        private string PeerName(string roomSessionId)
        {
            if (_client != null && !string.IsNullOrEmpty(roomSessionId) && _client.TryGetPeer(roomSessionId, out var peer) && peer != null)
            {
                if (!string.IsNullOrEmpty(peer.Slot)) return peer.Slot;
                if (!string.IsNullOrEmpty(peer.DisplayName)) return peer.DisplayName;
            }
            return string.IsNullOrEmpty(roomSessionId) ? "A player" : roomSessionId;
        }

        private static string UnknownObjectKey(string objId) => "attach.unknownObject:" + objId;
        private static string UnknownSeatKey(string roomSessionId) => "pilot.unknownSeat:" + roomSessionId;
        private static string BadIdKey(string objId) => "attach.badId:" + objId;
    }
}
