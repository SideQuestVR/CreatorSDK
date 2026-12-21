using System;
using System.Reflection;
using SideQuest.FlexaBody;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;
using FlexaAvatar = SideQuest.FlexaBody.Avatar;

namespace BS.AvatarCreator
{
    /// <summary>
    /// FlexaBody's player in a preview scene, posing an avatar copy from scripted head and controller poses. Its whole
    /// frame runs as in the app (<see cref="FlexaLoop"/>): physics on the scene's own floor, locomotion, feet and hands.
    /// </summary>
    internal sealed class FlexaPreview : IDisposable, IAvatarLegSource
    {
        const string PlayerPrefab = "Packages/com.sidequest.flexabody/Prefabs/FlexabodyPlayerComplete.prefab";

        readonly GameObject player, xrHolder, floor;
        readonly FlexaLoop loop;
        readonly ActionsData actions;
        readonly PhysicsData physicsData;
        readonly Teleporter teleporter;
        readonly LocoBallSystem loco;

        /// <summary>The stick as the app's actions hand it on: move (x right, y forward), turn, run, jump.</summary>
        internal Vector2 Move, Turn;
        internal bool Run, Jump;

        /// <summary>The body stands on the ground (FlexaBody's own check).</summary>
        internal bool Grounded => physicsData == null || physicsData.GroundDetected;

        /// <summary>The body's velocity (world, m/s).</summary>
        internal Vector3 BodyVelocity => loco != null && loco.TorsoRB != null ? loco.TorsoRB.linearVelocity : Vector3.zero;

        /// <summary>Puts the player there, standing still, as the app's teleport does.</summary>
        internal void PlaceAt(Vector3 position, Quaternion rotation)
        {
            if (teleporter != null) WithXR(() => teleporter.TeleportTo(position, rotation));
        }

        /// <summary>Holds the body there (flight, which the player has no system for): set every frame, null lets go.</summary>
        internal Pose? Held;

        void Input()
        {
            if (Held is Pose held && teleporter != null) teleporter.TeleportTo(held.position, held.rotation);
            var locomotion = actions != null ? actions.Locomotion : null;
            if (locomotion == null) return;
            locomotion.Move = Move;
            locomotion.Turn = Turn;
            locomotion.Run = Run;
            locomotion.Jump = Jump;
        }
        readonly AvatarSystem system;
        readonly TruePoseSystem truePose;
        readonly XRTrackingData tracking;
        readonly PhysicsHands hands;
        readonly XRManager xr;
        readonly Transform rig;
        readonly FlexableSystem flexable;
        FlexaAvatar avatar;
        readonly TruePoseData poseData;
        readonly Vector3[] legAnkles = new Vector3[2], legKnees = new Vector3[2];
        readonly Quaternion[] legFeet = { Quaternion.identity, Quaternion.identity };
        float legWeight;
        bool hipSeen;

        internal Transform Head => avatar != null ? avatar.Head : null;

        /// <summary>Seat height above the floor (metres, a 1.75 m player): the default seat pose's feet reach the floor from it.</summary>
        internal const float SeatHeight = 0.6f;
        Transform seat;
        GameObject seatBox;

        internal bool Seated => seat != null;

        /// <summary>Flying: how much the torso lies along the travel (0..1), the travel in the rig's frame, the bank (-1..1).</summary>
        internal float FlightWeight;
        internal Vector3 FlightVelocity;
        internal float FlightBank;

        /// <summary>FlexaBody's flight body pose (TruePoseSystem.ApplyFlightBody), with the preview's own travel instead of the flight system's.</summary>
        void FlightBody()
        {
            if (FlightWeight <= 0f) return;
            var settings = player.GetComponent<FlexabodyPlayer>()?.Flight?.Settings;
            float pitch = settings != null ? settings.MaximumBodyPitch : 170f, bankAngle = settings != null ? settings.BodyBankAngle : 25f;
            var rotation = BirdFlightBodyPose.Rotation(FlightVelocity, poseData.BodyForwardQuat, FlightBank, pitch, bankAngle);
            var lengths = new Vector3(Vector3.Distance(poseData.Neck.position, poseData.Chest.position),
                Vector3.Distance(poseData.Chest.position, poseData.Spine.position), Vector3.Distance(poseData.Spine.position, poseData.Hip.position));
            BirdFlightBodyPose.Apply(poseData, rotation, FlightWeight, lengths);
        }

        /// <summary>
        /// Sits the player on a seat in front of the play space (the default seat pose, as an app seat without its own), or
        /// stands them up. The seat frame is what FlexaMover publishes for a seated player; here it stands still.
        /// </summary>
        internal void Sit(bool on)
        {
            if (on == Seated) return;
            var mover = player.GetComponentInChildren<FlexaMover>(true);
            if (on)
            {
                // A seat as a world gives one: a body to sit on, attached by FlexaMover as in the app.
                seat = EditorUtility.CreateGameObjectWithHideFlags("Seat", HideFlags.HideAndDontSave).transform;
                SceneManager.MoveGameObjectToScene(seat.gameObject, player.scene);
                var ahead = rig.rotation * Vector3.forward;
                ahead.y = 0f;
                var facing = ahead.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(ahead) : Quaternion.identity;
                seat.SetPositionAndRotation(new Vector3(rig.position.x, SeatHeight, rig.position.z), facing);
                var body = seat.gameObject.AddComponent<Rigidbody>();
                body.isKinematic = true;
                seatBox = GameObject.CreatePrimitive(PrimitiveType.Cube);
                seatBox.hideFlags = HideFlags.HideAndDontSave;
                Object.DestroyImmediate(seatBox.GetComponent<Collider>());
                SceneManager.MoveGameObjectToScene(seatBox, player.scene);
                seatBox.transform.SetParent(seat, false);
                seatBox.transform.localPosition = new Vector3(0f, -0.04f - (SeatHeight - 0.04f) * 0.5f, -0.04f);
                seatBox.transform.localScale = new Vector3(0.5f, SeatHeight - 0.04f, 0.44f);
                if (mover != null)
                    WithXR(() => mover.AttachToSeat(body, seat, SideQuest.FlexaBody.SeatViewMode.FollowSeat,
                        SideQuest.FlexaBody.SeatPose.Default, unseatOnMove: false, unseatOnJump: false));
            }
            else
            {
                if (mover != null) WithXR(mover.RemoveSeatJoint);
                Object.DestroyImmediate(seat.gameObject);
                seat = null;
                seatBox = null;
            }
        }

        /// <summary>The material the seat box is drawn with (the stage's ground material).</summary>
        internal void SeatMaterial(Material material)
        {
            if (seatBox != null && material != null) seatBox.GetComponent<Renderer>().sharedMaterial = material;
        }

        /// <summary>The app's Body Estimation setting (Comfort tab): Flexable draws the hips and legs from the real body. Off: the procedural walk.</summary>
        internal bool BodyEstimation
        {
            get => flexable != null && flexable.enabled;
            set
            {
                if (flexable == null || flexable.enabled == value) return;
                flexable.enabled = value;
                // Outside Play mode Unity calls neither: they register it on the player and reset it, as in the app.
                Lifecycle(value ? "OnEnable" : "OnDisable");
            }
        }

        void Lifecycle(string method) =>
            typeof(FlexableSystem).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)?.Invoke(flexable, null);

        /// <summary>Where the camera sits: the eye point FlexaBody found on the avatar.</summary>
        /// <summary>The physics player's torso capsule radius (m): its hands are kept outside it.</summary>
        internal float TorsoRadius
        {
            get
            {
                if (torso == null && player != null)
                    torso = System.Array.Find(player.GetComponentsInChildren<CapsuleCollider>(true), c => c.name == "Torso");
                return torso != null ? torso.radius * Mathf.Abs(torso.transform.lossyScale.x) : 0f;
            }
        }

        CapsuleCollider torso;

        internal Vector3 EyeWorld => avatar != null && avatar.Head != null ? avatar.Head.TransformPoint(avatar.EyeRef) : Vector3.zero;

        internal FlexaPreview(Scene scene, float playerHeight)
        {
            player = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefab), scene);
            if (player == null) throw new InvalidOperationException("FlexaBody's player prefab is missing: " + PlayerPrefab);
            try
            {
            Hide(player);
            foreach (var r in player.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
            foreach (var c in player.GetComponentsInChildren<Camera>(true)) c.enabled = false;
            foreach (var l in player.GetComponentsInChildren<AudioListener>(true)) l.enabled = false;

            var settings = player.GetComponentInChildren<SettingsInstance>(true);
            settings.PlayerSettings = new Settings_Player(settings.PlayerSettingsObject.Settings);
            settings.PlayerProfile = new Settings_PlayerProfile(settings.PlayerProfileObject.Settings);
            settings.TruePoseSettings = new Settings_TruePose(settings.TruePoseSettingsObject.Settings);
            settings.PhysicsSettings = new Settings_Physics(settings.PhysicsSettingsObject.Settings);
            settings.PlayerSettings.DeviceMode = PlayerDeviceMode.XR;
            settings.PlayerSettings.XRControlMode = PlayerXRControlMode.Controller;
            settings.PlayerProfile.Height = playerHeight;
            settings.GrabSettings = new Settings_Grab(settings.GrabSettingsObject.Settings);
            settings.GrappleSettings = settings.GrappleSettingsObject.Settings;
            settings.UISettings = settings.UISettingsObject.Settings;

            // The floor the player's physics stands on (the stage's ground disc is only drawn).
            // The collider is added after the move: one made in another scene stays out of this scene's physics.
            floor = EditorUtility.CreateGameObjectWithHideFlags("Floor", HideFlags.HideAndDontSave);
            SceneManager.MoveGameObjectToScene(floor, scene);
            floor.AddComponent<BoxCollider>();
            int groundMask = settings.PhysicsSettings.GroundLayers.value;
            for (int layer = 0; layer < 32; layer++)
                if ((groundMask & (1 << layer)) != 0) { floor.layer = layer; break; }
            var box = floor.GetComponent<BoxCollider>();
            box.size = new Vector3(400f, 1f, 400f);
            box.center = new Vector3(0f, -0.5f, 0f);

            system = player.GetComponentInChildren<AvatarSystem>(true);
            truePose = player.GetComponentInChildren<TruePoseSystem>(true);
            tracking = player.GetComponentInChildren<XRTrackingData>(true);
            hands = player.GetComponentInChildren<PhysicsHands>(true);
            poseData = player.GetComponentInChildren<TruePoseData>(true);
            rig = (Transform)typeof(AvatarSystem).GetField("_vrRig", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(system);
            rig.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            system.LegSource = this;

            flexable = EditorUtility.CreateGameObjectWithHideFlags("Flexable", HideFlags.HideAndDontSave).AddComponent<FlexableSystem>();
            flexable.transform.SetParent(player.transform, false);
            player.GetComponent<FlexabodyPlayer>().Flexable = flexable;

            // The standing torso asks the XR manager about extra trackers: none here.
            xrHolder = EditorUtility.CreateGameObjectWithHideFlags("xr", HideFlags.HideAndDontSave);
            SceneManager.MoveGameObjectToScene(xrHolder, scene);
            xr = xrHolder.AddComponent<XRManager>();
            xr.ChestTracker = new TrackerDevice();
            xr.WaistTracker = new TrackerDevice();
            xr.LeftFootTracker = new TrackerDevice();
            xr.RightFootTracker = new TrackerDevice();

            actions = player.GetComponentInChildren<ActionsData>(true);
            physicsData = player.GetComponentInChildren<PhysicsData>(true);
            teleporter = player.GetComponentInChildren<Teleporter>(true);
            loco = player.GetComponentInChildren<LocoBallSystem>(true);

            // Everything runs as Unity runs it in the app; Awake to Start now, then a frame at each Tick.
            loop = new FlexaLoop(player, scene);
            WithXR(loop.Start);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        /// <summary>Binds <paramref name="model"/> (rescaled to the player height); the error when FlexaBody can't rig it.</summary>
        internal string Bind(GameObject model)
        {
            if (!HumanoidAvatarBinder.TryBind(model, out var bound, out var error)) return error;
            avatar = bound;
            WithXR(() =>
            {
                system.SetAvatar(avatar);
                system.OnLoadAvatar();
            });
            hipSeen = false;
            return null;
        }

        /// <summary>Where the play space is (the avatar stands on it); moved to walk the avatar along.</summary>
        internal Vector3 RigPosition
        {
            get => rig.position;
            set => rig.position = value;
        }

        /// <summary>Which way the play space faces: turning it turns the player standing in it.</summary>
        internal Quaternion RigRotation
        {
            get => rig.rotation;
            set => rig.rotation = value;
        }

        /// <summary>Legs from an animation (world ankle, knee hint, foot frame); weight 0 gives them back to FlexaBody's feet.</summary>
        internal void SetLegs(Vector3[] ankles, Vector3[] knees, Quaternion[] feetFrames, float weight)
        {
            for (int i = 0; i < 2; i++)
            {
                legAnkles[i] = ankles[i];
                legKnees[i] = knees[i];
                legFeet[i] = feetFrames[i];
            }
            legWeight = weight;
            // FlexaBody's own gait sways the hips on its step cycle, out of time with animated legs.
            if (poseData != null) poseData.GaitHipWeight = 1f - weight;
        }

        float IAvatarLegSource.GetLeg(int side, out Vector3 ankle, out Vector3 kneeHint, out Quaternion foot)
        {
            ankle = legAnkles[side];
            kneeHint = legKnees[side];
            foot = legFeet[side];
            return legWeight;
        }

        /// <summary>One frame: <paramref name="head"/> and the controllers in the rig's frame (floor at y 0).</summary>
        internal void Tick(Pose head, Pose left, Pose right, float dt)
        {
            if (avatar == null) return;
            WithXR(() =>
            {
                tracking.HMDActive = true;
                tracking.HMD = head;
                tracking.Controllers[0] = left;
                tracking.Controllers[1] = right;
                loop.Frame(dt, Input, FlightBody);
                hipSeen = true;
            });
        }

        /// <summary>The feet snap under the body on the next frame instead of stepping there (after a jump in place).</summary>
        internal void ResetFeet() => player.GetComponentInChildren<FlexaMover>(true)?.RequestFootSnap();

        /// <summary>FlexaBody finds the avatar's body shape and space again (after they changed on the shown copy).</summary>
        internal void RescanBodyShape() =>
            typeof(AvatarSystem).GetField("_bodyVolumesOf", BindingFlags.Instance | BindingFlags.NonPublic)?.SetValue(system, null);

        void WithXR(Action body)
        {
            var before = XRManager.Instance;
            XRManager.Instance = xr;
            try { body(); }
            finally { XRManager.Instance = before; }
        }

        static void Hide(GameObject go)
        {
            foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.hideFlags = HideFlags.HideAndDontSave;
        }

        public void Dispose()
        {
            if (seat != null) Object.DestroyImmediate(seat.gameObject);
            if (player != null) Object.DestroyImmediate(player);
            if (xrHolder != null) Object.DestroyImmediate(xrHolder);
            if (floor != null) Object.DestroyImmediate(floor);
        }
    }
}
