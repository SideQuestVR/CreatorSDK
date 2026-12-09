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
    /// FlexaBody's player rig in a preview scene, posing an avatar copy from scripted head and controller poses, as
    /// FlexaBody's own EditMode tests run it: true pose, then the avatar solve. No physics or locomotion; the feet step
    /// under the head when it moves away or turns.
    /// </summary>
    internal sealed class FlexaPreview : IDisposable, IAvatarLegSource
    {
        const string PlayerPrefab = "Packages/com.sidequest.flexabody/Prefabs/FlexabodyPlayerComplete.prefab";
        const float FeetApart = 0.11f, StepAfter = 0.25f, TurnAfter = 40f;

        readonly GameObject player, xrHolder;
        readonly AvatarSystem system;
        readonly TruePoseSystem truePose;
        readonly XRTrackingData tracking;
        readonly PhysicsHands hands;
        readonly FootData feet;
        readonly XRManager xr;
        readonly Transform rig;
        readonly FlexableSystem flexable;
        FlexaAvatar avatar;
        readonly TruePoseData poseData;
        readonly Vector3[] legAnkles = new Vector3[2], legKnees = new Vector3[2];
        readonly Quaternion[] legFeet = { Quaternion.identity, Quaternion.identity };
        float legWeight;
        Vector3 feetCentre;
        float feetYaw;
        bool feetPlaced, hipSeen, underHip;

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
            if (on)
            {
                seat = EditorUtility.CreateGameObjectWithHideFlags("Seat", HideFlags.HideAndDontSave).transform;
                SceneManager.MoveGameObjectToScene(seat.gameObject, player.scene);
                seat.SetPositionAndRotation(rig.position + Vector3.up * SeatHeight, rig.rotation);
                seatBox = GameObject.CreatePrimitive(PrimitiveType.Cube);
                seatBox.hideFlags = HideFlags.HideAndDontSave;
                Object.DestroyImmediate(seatBox.GetComponent<Collider>());
                SceneManager.MoveGameObjectToScene(seatBox, player.scene);
                seatBox.transform.SetParent(seat, false);
                seatBox.transform.localPosition = new Vector3(0f, -0.04f - (SeatHeight - 0.04f) * 0.5f, -0.04f);
                seatBox.transform.localScale = new Vector3(0.5f, SeatHeight - 0.04f, 0.44f);
                poseData.SeatedAnchor = seat;
                poseData.SeatedPose = SideQuest.FlexaBody.SeatPose.Default;
                poseData.SeatedViewMode = SideQuest.FlexaBody.SeatViewMode.FollowSeat;
                poseData.UseAuthoredSeatPose = true;
                poseData.IsSeated = true;
            }
            else
            {
                poseData.IsSeated = false;
                poseData.UseAuthoredSeatPose = false;
                poseData.SeatedAnchor = null;
                Object.DestroyImmediate(seat.gameObject);
                seat = null;
                seatBox = null;
                ResetFeet();
            }
        }

        /// <summary>The material the seat box is drawn with (the stage's ground material).</summary>
        internal void SeatMaterial(Material material)
        {
            if (seatBox != null && material != null) seatBox.GetComponent<Renderer>().sharedMaterial = material;
        }

        /// <summary>The seat frame FlexaMover.PrepareSeatFrame publishes, and the feet on the seat pose (FootPlacerSystem's seated feet).</summary>
        void SeatFrame()
        {
            poseData.SeatLocalToWorld = Matrix4x4.TRS(seat.position, seat.rotation, Vector3.one);
            poseData.SeatWorldRotation = seat.rotation;
            var pelvis = poseData.SeatPelvisWorld;
            poseData.SeatPelvisTracking = new Pose(rig.InverseTransformPoint(pelvis.position), Quaternion.Inverse(rig.rotation) * pelvis.rotation);
            var torso = player.GetComponentInChildren<LocoBallSystem>(true);
            if (torso != null && torso.TorsoRB != null)
            {
                var inverse = Quaternion.Inverse(torso.TorsoRB.transform.rotation);
                poseData.SeatTrackingToTorso = new Pose(inverse * (rig.position - torso.TorsoRB.transform.position), inverse * rig.rotation);
            }
            var pose = poseData.SeatedPose;
            feet.Bases[0] = new Pose(poseData.SeatPointToWorld(pose.leftFootPosition), poseData.SeatWorldRotation * pose.leftFootRotation);
            feet.Bases[1] = new Pose(poseData.SeatPointToWorld(pose.rightFootPosition), poseData.SeatWorldRotation * pose.rightFootRotation);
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

            system = player.GetComponentInChildren<AvatarSystem>(true);
            truePose = player.GetComponentInChildren<TruePoseSystem>(true);
            tracking = player.GetComponentInChildren<XRTrackingData>(true);
            hands = player.GetComponentInChildren<PhysicsHands>(true);
            poseData = player.GetComponentInChildren<TruePoseData>(true);
            feet = player.GetComponentInChildren<FootData>(true);
            rig = (Transform)typeof(AvatarSystem).GetField("_vrRig", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(system);
            rig.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            system.LegSource = this;

            flexable = EditorUtility.CreateGameObjectWithHideFlags("Flexable", HideFlags.HideAndDontSave).AddComponent<FlexableSystem>();
            flexable.transform.SetParent(player.transform, false);
            player.GetComponent<FlexabodyPlayer>().Flexable = flexable;
            Lifecycle("OnEnable");

            // The standing torso asks the XR manager about extra trackers: none here.
            xrHolder = EditorUtility.CreateGameObjectWithHideFlags("xr", HideFlags.HideAndDontSave);
            SceneManager.MoveGameObjectToScene(xrHolder, scene);
            xr = xrHolder.AddComponent<XRManager>();
            xr.ChestTracker = new TrackerDevice();
            xr.WaistTracker = new TrackerDevice();
            xr.LeftFootTracker = new TrackerDevice();
            xr.RightFootTracker = new TrackerDevice();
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
            feetPlaced = hipSeen = underHip = false;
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
                if (Seated) SeatFrame();
                else PlaceFeet(head);
                // FlexabodyPlayer.Update runs Flexable first, then the pose systems.
                if (flexable != null && flexable.enabled) flexable.PlayerUpdate(dt);
                truePose.PlayerUpdate(false);
                FlightBody();
                for (int side = 0; side < 2; side++)
                {
                    var hand = hands.Hands[side].RB;
                    var pose = side == 0 ? left : right;
                    var position = rig.TransformPoint(pose.position);
                    var rotation = rig.rotation * pose.rotation;
                    hand.position = position;
                    hand.rotation = rotation;
                    hand.transform.SetPositionAndRotation(position, rotation);
                }
                system.PlayerLateUpdate();
                hipSeen = true;
            });
        }

        /// <summary>Forgets where the feet stand: the next tick places them under the rig again.</summary>
        internal void ResetFeet() => feetPlaced = underHip = false;

        /// <summary>FlexaBody finds the avatar's body shape and space again (after they changed on the shown copy).</summary>
        internal void RescanBodyShape() =>
            typeof(AvatarSystem).GetField("_bodyVolumesOf", BindingFlags.Instance | BindingFlags.NonPublic)?.SetValue(system, null);

        /// <summary>Where the feet stand (between them, facing their way); they step when the head moves or turns far enough.</summary>
        internal Pose Feet => feetPlaced ? new Pose(feetCentre, Quaternion.Euler(0f, feetYaw, 0f)) : new Pose(rig.position, rig.rotation);

        void PlaceFeet(Pose head)
        {
            // Under the hip, as the app's foot rig stands them (FootPlacerSystem steps from FootData.WorldHipPose): under
            // the head they would stand ahead of an avatar whose eyes sit far in front of its neck, and it would lean back.
            // The first frame has no hip yet: the head stands in, and the feet move under the hip as soon as there is one.
            var hip = feet.WorldHipPose.position;
            var centre = hipSeen
                ? new Vector3(hip.x, rig.position.y, hip.z)
                : rig.TransformPoint(new Vector3(head.position.x, 0f, head.position.z));
            if (hipSeen && !underHip)
            {
                feetPlaced = false;
                underHip = true;
            }
            var forward = Vector3.ProjectOnPlane(rig.rotation * head.rotation * Vector3.forward, Vector3.up);
            var yaw = forward.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(forward).eulerAngles.y : 0f;
            if (!feetPlaced || (centre - feetCentre).magnitude > StepAfter || Mathf.Abs(Mathf.DeltaAngle(yaw, feetYaw)) > TurnAfter)
            {
                feetCentre = centre;
                feetYaw = yaw;
                feetPlaced = true;
            }
            var turn = Quaternion.Euler(0f, feetYaw, 0f);
            for (int i = 0; i < 2; i++)
                feet.Bases[i] = new Pose(feetCentre + turn * new Vector3(i == 0 ? -FeetApart : FeetApart, 0f, 0f), turn);
        }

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
        }
    }
}
