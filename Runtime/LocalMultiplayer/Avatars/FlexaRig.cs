using System;
using SideQuest.FlexaBody;
using UnityEngine;

namespace BS.LocalMultiplayer.Avatars
{
    /// <summary>
    /// The local player's body parts, read off the SDK's Play-mode player (<see cref="BSFlexaPlayer"/>) where
    /// production reads them: the camera as the head, FlexaBody's physics hands, its loco ball as the torso body
    /// (AttachmentsSystem's _flexaBall), the avatar's hip bone (NetworkService.TryGetLocalHipBone) and FlexaBody's Torso
    /// as the published root (NetworkService._playerRoot, set in Main.unity).
    /// </summary>
    /// <remarks>
    /// <para><see cref="Torso"/> is AttachmentsSystem's torso anchor: the loco ball's position, upright and facing the
    /// camera's heading, since the ball itself rolls.</para>
    /// <para>The seated leg pose is FlexaBody's (TruePoseData.IsSeated, which BSFlexaPlayer.Sit sets for a seat whose
    /// isSeat is on), as production's bone stream carries it.</para>
    /// <para>No orb of this player's own: as in the app, a player sees only their own avatar (the Play-mode player's
    /// ghost robot), never a stand-in, and the others see their orb.</para>
    /// </remarks>
    // LateUpdate after FlexabodyPlayer's (-1100), which poses the avatar; before the default-order systems that read
    // the anchors.
    [DefaultExecutionOrder(-80)]
    [AddComponentMenu("")]
    [DisallowMultipleComponent]
    public sealed class FlexaRig : MonoBehaviour, ILocalRig
    {
        [NonSerialized] bool _live;

        BSFlexaPlayer _player;
        Transform _head;
        Transform _root;
        Transform _torso;
        Rigidbody _ball;
        Rigidbody _leftHandBody;
        Rigidbody _rightHandBody;
        TruePoseData _pose;

        public Transform Head => _head;
        public Transform Torso => _torso;
        public Transform LeftHand => _leftHandBody != null ? _leftHandBody.transform : null;
        public Transform RightHand => _rightHandBody != null ? _rightHandBody.transform : null;
        public Rigidbody TorsoBody => _ball;
        public Rigidbody LeftHandBody => _leftHandBody;
        public Rigidbody RightHandBody => _rightHandBody;

        /// <summary>The published root: FlexaBody's Torso. Its pose is what gets published.</summary>
        public Transform Root => _root;

        /// <summary>The avatar's hip bone, else the torso anchor (no humanoid avatar).</summary>
        public Vector3 HipPosition
        {
            get
            {
                Hip(out var position, out _);
                return position;
            }
        }

        /// <summary>The hip's rotation, read like <see cref="HipPosition"/>.</summary>
        public Quaternion HipRotation
        {
            get
            {
                Hip(out _, out var rotation);
                return rotation;
            }
        }

        /// <summary>Builds the rig under <paramref name="player"/>. Null when the player has no camera, hands or ball.</summary>
        public static FlexaRig Create(BSFlexaPlayer player)
        {
            var head = player.Camera != null ? player.Camera.transform : null;
            var hands = player.Hands != null ? player.Hands.PhysHands : null;
            var torso = player.LocoBall != null ? player.LocoBall.TorsoRB : null;
            if (head == null || hands == null || hands.Length < 2 || torso == null || player.Ball == null)
            {
                Debug.LogWarning("[LocalMP][Avatars] The Play-mode player has no camera, hands or loco ball; this player has no rig and publishes no pose.");
                return null;
            }

            var go = new GameObject("LocalMP Rig");
            go.transform.SetParent(player.transform, false);
            FlexaRig rig = null;
            try
            {
                rig = go.AddComponent<FlexaRig>();
                rig._player = player;
                rig._head = head;
                rig._root = torso.transform;
                rig._ball = player.Ball;
                rig._leftHandBody = Hand(hands, HandID.Left);
                rig._rightHandBody = Hand(hands, HandID.Right);
                rig._pose = player.GetComponentInChildren<TruePoseData>(true);
                rig._torso = new GameObject("LocalMP Torso").transform;
                rig._torso.SetParent(go.transform, false);

                rig._live = true;
                rig.UpdateTorso();
                return rig;
            }
            catch
            {
                // Nothing half-built stays behind.
                if (rig != null) rig.Teardown();
                else if (Application.isPlaying) Destroy(go);
                else DestroyImmediate(go);
                throw;
            }
        }

        static Rigidbody Hand(PhysicsHand[] hands, HandID id)
        {
            foreach (var hand in hands)
                if (hand != null && hand.HandId == id)
                    return hand.RB;
            return null;
        }

        /// <summary>Takes the rig down. Its objects are hidden at once and destroyed at the end of the frame.</summary>
        internal void Teardown()
        {
            _live = false;
            if (this == null) return;
            try
            {
                // Inactive straight away, so nothing of the rig lingers in view if the destroy never runs (a script
                // reload ends the domain first).
                gameObject.SetActive(false);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[LocalMP][Avatars] Couldn't hide the rig: {e.Message}");
            }
            if (Application.isPlaying) Destroy(gameObject);
            else DestroyImmediate(gameObject);
        }

        void Update()
        {
            if (!_live) return;
            UpdateTorso();
        }

        void LateUpdate()
        {
            if (!_live) return;
            UpdateTorso();
        }

        // AttachmentsSystem.UpdateTorsoAnchor.
        void UpdateTorso()
        {
            if (_torso == null || _ball == null) return;
            var forward = _head != null ? _head.forward : Vector3.forward;
            forward.y = 0f;
            _torso.SetPositionAndRotation(_ball.position,
                forward.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(forward, Vector3.up) : Quaternion.identity);
        }

        void Hip(out Vector3 position, out Quaternion rotation)
        {
            var hip = _player != null && _player.Avatar != null ? GhostRobot.Bone(_player.Avatar, HumanBodyBones.Hips) : null;
            var source = hip != null ? hip : _torso;
            if (source == null)
            {
                position = Vector3.zero;
                rotation = Quaternion.identity;
                return;
            }
            position = source.position;
            rotation = source.rotation;
        }

        /// <summary>
        /// This player's pose extension: the hip, and the head and hands relative to it, with the seated leg pose
        /// when FlexaBody is in it. False once a part is gone (the player is being torn down), as production's
        /// bone source sends nothing without bones.
        /// </summary>
        public bool TryCaptureExt(out PoseExt ext)
        {
            var left = LeftHand;
            var right = RightHand;
            if (_torso == null || _head == null || left == null || right == null)
            {
                ext = default;
                return false;
            }
            Hip(out var hipPosition, out var hipRotation);
            ext = PoseExtCodec.Capture(hipPosition, hipRotation,
                _head.position, _head.rotation,
                left.position, left.rotation,
                right.position, right.rotation,
                _pose != null && _pose.IsSeated);
            return true;
        }
    }
}
