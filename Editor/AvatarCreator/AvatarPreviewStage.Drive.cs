using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using Slot = BS.BSAvatarLocomotion.Slot;

namespace BS.AvatarCreator
{
    /// <summary>
    /// Moving the FlexaBody preview as a player does: WASD walks (Shift runs), Q/E turn, C crouches, Space jumps. The legs
    /// play the locomotion slot clips the way the app's blend tree picks them; the head and hands keep the motion picked.
    /// </summary>
    internal sealed partial class AvatarPreviewStage
    {
        /// <summary>The clip a slot plays on this avatar: its own, or its style's. Set by the window.</summary>
        internal Func<Slot, AnimationClip> SlotClip;
        /// <summary>A slot shown on its own (the ▶ of a slot row) while no key is held; null: none.</summary>
        internal Slot? ShowSlot;
        internal bool Run, Crouch;

        bool bodyEstimation = true;

        /// <summary>The player's Body Estimation setting (Flexable): on, the hips and legs follow the real body.</summary>
        internal bool BodyEstimation
        {
            get => bodyEstimation;
            set
            {
                bodyEstimation = value;
                if (flexa != null) flexa.BodyEstimation = value;
            }
        }
        /// <summary>The driven play space has left its start, or a key moves it: the slots drive the legs.</summary>
        internal bool Driving => driving;
        internal Slot DriveSlot => driveSlot;

        readonly HashSet<KeyCode> keys = new HashSet<KeyCode>();
        readonly Dictionary<AnimationClip, float> speeds = new Dictionary<AnimationClip, float>();
        bool driving, jumpAsked;
        Vector3 driveAt, driveVelocity;
        float slotTime, airHeight, airSpeed, crouchAmount;
        Slot driveSlot;
        float stepSpin, mouseTurn, mouseSign;
        enum Air { Ground, TakeOff, Falling, Landing }
        Air air;

        const float JumpSpeed = 4.2f, Gravity = 9.81f, TakeOffTime = 0.2f, CrouchDrop = 0.38f;

        bool seated, flying;
        float flyBank, flyHeight;
        const float FlySpeed = 10f, FlyHeight = 0.9f;

        /// <summary>Flying with wings (the app's bird flight, arms spread): A and D bank the turn. Off: back on the ground at the start.</summary>
        internal bool Flying
        {
            get => flying;
            set
            {
                if (flying == value) return;
                if (value) Seated = false;
                ResetDrive();
                flying = value;
                flyBank = flyHeight = 0f;
                if (flexa != null)
                {
                    flexa.FlightWeight = 0f;
                    flexa.Held = null;
                }
            }
        }

        /// <summary>A flying player: arms out as wings with a slow flap, the play space travelling and climbing to flying height.</summary>
        void FlyPoses(ref Pose head, ref Pose left, ref Pose right, float dt)
        {
            if (!flying || flexa == null) return;
            float turn = (keys.Contains(KeyCode.D) ? 1f : 0f) - (keys.Contains(KeyCode.A) ? 1f : 0f);
            flyBank = Mathf.MoveTowards(flyBank, turn, dt * 1.5f);
            Spin += flyBank * 50f * dt * Speed;
            flyHeight = Mathf.MoveTowards(flyHeight, FlyHeight, dt * 1.2f);
            float eye = PlayerHeight * EyeShare, flap = Mathf.Sin(TrackTime * Mathf.PI * 1.6f);
            var tilt = Quaternion.Euler(0f, 0f, -flyBank * 20f);
            head = new Pose(new Vector3(0f, eye, 0f), Quaternion.Euler(12f, 0f, 0f) * tilt);
            for (int i = 0; i < 2; i++)
            {
                float side = i == 0 ? -1f : 1f;
                var hand = new Pose(tilt * new Vector3(side * 0.72f, eye - 0.12f + flap * 0.16f - side * flyBank * 0.2f, -0.3f),
                    tilt * Quaternion.Euler(0f, side * 80f, side * -90f));
                if (i == 0) left = hand;
                else right = hand;
            }
            float speed = FlySpeed * Speed;
            driveAt += SpinTurn * Vector3.forward * speed * dt;
            flexa.Held = new Pose(rootStart + driveAt + Vector3.up * flyHeight, SpinTurn);
            flexa.FlightVelocity = Vector3.forward * speed;
            flexa.FlightBank = flyBank;
            flexa.FlightWeight = Mathf.MoveTowards(flexa.FlightWeight, BirdFlightWeight(speed), dt * 2f);
        }

        /// <summary>The app's lean for a flight speed (BirdFlightBodyPose.Weight with the default settings: from 2 m/s, full at 12).</summary>
        static float BirdFlightWeight(float speed) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(2f, 12f, speed));

        /// <summary>Sitting on a seat (the default seat pose): head and hands keep the motion picked, the seat holds the rest. A move key stands up.</summary>
        internal bool Seated
        {
            get => seated;
            set
            {
                if (seated == value) return;
                if (value && flying) Flying = false;
                ResetDrive();
                seated = value;
                SitFlexa();
            }
        }

        void SitFlexa()
        {
            if (flexa == null) return;
            flexa.Sit(seated);
            flexa.SeatMaterial(groundMaterial);
            flexa.SetLegs(legAnkles, legKnees, legFeet, 0f);
        }

        /// <summary>A seated head: the motion's head turns and the hands' reach about it, at sitting eye height.</summary>
        void SeatHead(ref Pose head, ref Pose left, ref Pose right)
        {
            if (!seated) return;
            var sitting = new Vector3(0f, FlexaPreview.SeatHeight + 0.04f + PlayerHeight * 0.36f, 0.06f);
            var shift = sitting - head.position;
            head.position = sitting;
            left.position += shift;
            right.position += shift;
        }

        internal void KeyDown(KeyCode key)
        {
            if (flying)
            {
                if (key == KeyCode.A || key == KeyCode.D) keys.Add(key);
                return;
            }
            if (seated)
            {
                Seated = false;
                SeatChanged?.Invoke();
            }
            if (key == KeyCode.Space) jumpAsked = true;
            else if (key == KeyCode.C) Crouch = !Crouch;
            else keys.Add(key);
            driving = true;
            ShowSlot = null;
        }

        internal void KeyUp(KeyCode key) => keys.Remove(key);

        /// <summary>Stood up by a key: the window shows it.</summary>
        internal event Action SeatChanged;

        /// <summary>Lets go of every key (the view lost focus).</summary>
        internal void ReleaseKeys() => keys.Clear();

        /// <summary>A new copy of the avatar starts standing where it started.</summary>
        void ForgetDrive()
        {
            keys.Clear();
            driving = jumpAsked = false;
            driveAt = driveVelocity = Vector3.zero;
            airHeight = airSpeed = crouchAmount = slotTime = 0f;
            air = Air.Ground;
            speeds.Clear();
            StopSlots();
        }

        /// <summary>Back to where it started, standing.</summary>
        internal void ResetDrive()
        {
            keys.Clear();
            driving = jumpAsked = Crouch = false;
            ShowSlot = null;
            driveAt = driveVelocity = Vector3.zero;
            airHeight = airSpeed = crouchAmount = slotTime = 0f;
            air = Air.Ground;
            jumpHeld = offGround = 0f;
            if (flexa != null)
            {
                flexa.Move = flexa.Turn = Vector2.zero;
                flexa.Jump = false;
                flexa.PlaceAt(rootStart, Quaternion.identity);
                flexa.SetLegs(legAnkles, legKnees, legFeet, 0f);
            }
        }

        /// <summary>Shows one slot's clip on the moving avatar; null stops.</summary>
        internal void ShowSlotClip(Slot? slot)
        {
            ResetDrive();
            ShowSlot = slot;
            driving = slot != null;
        }

        /// <summary>
        /// How fast <paramref name="clip"/> travels at human scale 1 (m/s): the stance foot sweeping back on this avatar, as
        /// the app measures its styles. A turn's speed is its turn rate (degrees/s).
        /// </summary>
        internal float SpeedOf(AnimationClip clip, Slot slot)
        {
            if (clip == null) return 0f;
            if (BSAvatarLocomotion.Turns(slot)) return Mathf.Abs(clip.averageAngularSpeed) * Mathf.Rad2Deg;
            if (!BSAvatarLocomotion.Travels(slot)) return 0f;
            if (speeds.TryGetValue(clip, out var known)) return known;
            var measured = Measure(clip);
            speeds[clip] = measured;
            return measured;
        }

        float HumanScale => Mathf.Max(0.01f, (animator != null ? animator.humanScale : 1f) * instance.transform.lossyScale.y);

        float Measure(AnimationClip clip)
        {
            if (animator == null || animator.avatar == null || !animator.avatar.isHuman) return clip.averageSpeed.magnitude;
            var lf = animator.GetBoneTransform(HumanBodyBones.LeftFoot);
            var rf = animator.GetBoneTransform(HumanBodyBones.RightFoot);
            if (lf == null || rf == null) return clip.averageSpeed.magnitude;
            const int n = 90;
            var l = new Vector3[n + 1];
            var r = new Vector3[n + 1];
            var bones = HumanBones();
            var saved = new Quaternion[bones.Length];
            for (int i = 0; i < bones.Length; i++) saved[i] = bones[i].localRotation;
            var hips = animator.GetBoneTransform(HumanBodyBones.Hips);
            var savedHips = hips != null ? hips.localPosition : Vector3.zero;
            var graph = PlayableGraph.Create("Avatar Creator measure");
            try
            {
                graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
                var playable = AnimationClipPlayable.Create(graph, clip);
                playable.SetApplyFootIK(false);
                AnimationPlayableOutput.Create(graph, "Measure", animator).SetSourcePlayable(playable);
                for (int i = 0; i <= n; i++)
                {
                    playable.SetTime(clip.length * i / n);
                    graph.Evaluate();
                    l[i] = lf.position;
                    r[i] = rf.position;
                }
            }
            finally
            {
                graph.Destroy();
                for (int i = 0; i < bones.Length; i++) bones[i].localRotation = saved[i];
                if (hips != null) hips.localPosition = savedHips;
            }
            float dt = clip.length / n;
            var found = new List<float>();
            foreach (var (foot, other) in new[] { (l, r), (r, l) })
            {
                float lo = float.MaxValue;
                foreach (var p in foot) lo = Mathf.Min(lo, p.y);
                for (int i = 1; i < foot.Length; i++)
                    if (foot[i].y < lo + 0.05f && foot[i - 1].y < lo + 0.05f && foot[i].y < other[i].y - 0.01f)
                    {
                        var d = foot[i] - foot[i - 1];
                        found.Add(new Vector2(d.x, d.z).magnitude / dt);
                    }
            }
            if (found.Count == 0) return new Vector2(clip.averageSpeed.x, clip.averageSpeed.z).magnitude;
            found.Sort();
            return found[found.Count / 2] / HumanScale;
        }

        Transform[] HumanBones()
        {
            if (humanBones == null)
            {
                var list = new List<Transform>();
                for (int b = 0; b < (int)HumanBodyBones.LastBone; b++)
                {
                    var t = animator.GetBoneTransform((HumanBodyBones)b);
                    if (t != null) list.Add(t);
                }
                humanBones = list.ToArray();
                savedRotations = new Quaternion[humanBones.Length];
            }
            return humanBones;
        }

        /// <summary>The head and hands of the picked motion, lowered while crouching.</summary>
        void DriveHead(ref Pose head, ref Pose left, ref Pose right, float dt)
        {
            crouchAmount = Mathf.MoveTowards(crouchAmount, driving && Crouch ? 1f : 0f, dt * 3f);
            if (crouchAmount <= 0f) return;
            var down = Vector3.down * (crouchAmount * CrouchDrop * PlayerHeight);
            head.position += down;
            left.position += down * 0.8f;
            right.position += down * 0.8f;
        }

        /// <summary>A desktop (2D) player: no headset, the slot clips pose the whole body as the app's locomotion does in 2D.</summary>
        internal bool Desktop
        {
            get => desktop;
            set
            {
                if (desktop == value) return;
                desktop = value;
                ResetDrive();
            }
        }

        bool desktop;

        /// <summary>One desktop frame: the slot clip on the whole body, moved by the keys. False: no humanoid to play it on.</summary>
        bool DriveDesktop(float dt)
        {
            if (SlotClip == null || animator == null || animator.avatar == null || !animator.avatar.isHuman) return false;
            driving = true;
            if (!Step(dt, out var clip, out var time)) return false;
            instance.transform.SetPositionAndRotation(rootStart + driveAt + Vector3.up * airHeight, SpinTurn);
            EvaluateSlot(clip, time, dt);
            return true;
        }

        /// <summary>
        /// One frame of driving in VR: the keys are the stick FlexaBody's locomotion moves the body with, as in the app; the
        /// slot clip follows what the body does (its speed, direction, the ground) and hands FlexaBody the legs. False: not driving.
        /// </summary>
        bool Drive(float dt)
        {
            flexa.Move = flexa.Turn = Vector2.zero;
            flexa.Run = Run;
            if (!driving || SlotClip == null || animator == null || animator.avatar == null || !animator.avatar.isHuman)
            {
                flexa.Jump = false;
                return false;
            }
            float x = (keys.Contains(KeyCode.D) ? 1f : 0f) - (keys.Contains(KeyCode.A) ? 1f : 0f);
            float z = (keys.Contains(KeyCode.W) ? 1f : 0f) - (keys.Contains(KeyCode.S) ? 1f : 0f);
            float turn = (keys.Contains(KeyCode.E) ? 1f : 0f) - (keys.Contains(KeyCode.Q) ? 1f : 0f);
            if (ShowSlot is Slot shown && x == 0f && z == 0f && turn == 0f)
            {
                // A slot's ▶: the stick that plays it.
                var d = Direction(shown);
                x = d.x;
                z = d.z;
                if (BSAvatarLocomotion.Turns(shown)) turn = shown == Slot.TurnRight ? 1f : -1f;
                flexa.Run = shown == Slot.Run || shown == Slot.StrafeRunLeft || shown == Slot.StrafeRunRight;
                if (shown == Slot.CrouchIdle || shown == Slot.CrouchWalk) Crouch = true;
            }
            flexa.Move = new Vector2(x, z);
            flexa.Turn = new Vector2(turn, 0f);
            if (jumpAsked && air == Air.Ground)
            {
                air = Air.TakeOff;
                slotTime = 0f;
                jumpHeld = 0.15f;
            }
            jumpAsked = false;
            jumpHeld -= dt;
            flexa.Jump = jumpHeld > 0f;

            var facing = flexa.RigRotation;
            var velocity = Quaternion.Inverse(facing) * flexa.BodyVelocity;
            velocity.y = 0f;
            float speed = velocity.magnitude;
            bool grounded = flexa.Grounded;
            switch (air)
            {
                case Air.TakeOff:
                    if (!grounded) { air = Air.Falling; slotTime = 0f; }
                    else if (slotTime > 0.5f) air = Air.Ground;
                    break;
                case Air.Falling:
                    if (grounded) { air = Air.Landing; slotTime = 0f; }
                    break;
                case Air.Landing:
                    if (slotTime > 0.35f) air = Air.Ground;
                    break;
                default:
                    offGround = grounded ? 0f : offGround + dt;
                    if (offGround > 0.2f) { air = Air.Falling; slotTime = 0f; }
                    break;
            }
            bool moving = speed > 0.3f;
            var slot = PickSlot(moving ? velocity.x / speed : 0f, moving ? velocity.z / speed : 0f, turn, moving, flexa.Run || speed > 2.6f * HumanScale);
            if (slot != driveSlot)
            {
                bool cycle = BSAvatarLocomotion.Travels(slot) && BSAvatarLocomotion.Travels(driveSlot);
                var before = SlotClip(driveSlot);
                var after = SlotClip(slot);
                slotTime = cycle && before != null && after != null ? slotTime / Mathf.Max(0.01f, before.length) * after.length : 0f;
                driveSlot = slot;
            }
            if (slot == Slot.Idle && air == Air.Ground)
            {
                // Standing: FlexaBody's own feet, as when the stick is idle in the app.
                slotTime += dt;
                flexa.SetLegs(legAnkles, legKnees, legFeet, 0f);
                return true;
            }
            var clip = SlotClip(slot) ?? SlotClip(Slot.Idle);
            if (clip == null) return false;
            // The clip keeps pace with the body: its stride at the body's speed.
            float rate = 1f;
            if (BSAvatarLocomotion.Travels(slot))
            {
                float clipSpeed = SpeedOf(clip, slot) * HumanScale;
                if (clipSpeed > 0.1f) rate = Mathf.Clamp(speed / clipSpeed, 0.3f, 2.5f);
            }
            slotTime += dt * rate;
            bool once = slot == Slot.JumpStart || slot == Slot.Land;
            float time = once ? Mathf.Min(slotTime, clip.length) : Mathf.Repeat(slotTime, Mathf.Max(0.01f, clip.length));
            // The clip plays at the play space's centre, but the hips hang under the head: its feet go under FlexaBody's hips
            // (last frame's pose), as in the app, or a head 50 cm to the side swings both legs out 50 cm.
            var legsAt = UpperLegs();
            SampleSlot(clip, time, dt, () =>
            {
                var shift = legsAt - UpperLegs();
                shift.y = 0f;
                Legs(p => p + shift, r => r, facing * Vector3.forward);
            });
            return true;
        }

        /// <summary>The middle of the two hip joints, in the world.</summary>
        Vector3 UpperLegs()
        {
            var left = animator.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
            var right = animator.GetBoneTransform(HumanBodyBones.RightUpperLeg);
            return left != null && right != null ? (left.position + right.position) * 0.5f : Vector3.zero;
        }

        float jumpHeld, offGround;

        /// <summary>Picks the slot from the keys, moves the play space; the slot's clip and where in it.</summary>
        bool Step(float dt, out AnimationClip clip, out float time)
        {
            time = 0f;
            float x = (keys.Contains(KeyCode.D) ? 1f : 0f) - (keys.Contains(KeyCode.A) ? 1f : 0f);
            float z = (keys.Contains(KeyCode.W) ? 1f : 0f) - (keys.Contains(KeyCode.S) ? 1f : 0f);
            float turn = (keys.Contains(KeyCode.E) ? 1f : 0f) - (keys.Contains(KeyCode.Q) ? 1f : 0f);
            bool moving = x != 0f || z != 0f;
            // Turned with the mouse since the last frame: standing, the turn clips play as the app's do on a turn in place.
            bool keyTurn = turn != 0f;
            float mouseRate = dt > 0f ? Mathf.DeltaAngle(stepSpin, Spin) / dt : 0f;
            mouseTurn = Mathf.Abs(mouseRate) > 25f ? 0.25f : Mathf.Max(0f, mouseTurn - dt);
            if (mouseTurn > 0f && Mathf.Abs(mouseRate) > 25f) mouseSign = Mathf.Sign(mouseRate);
            if (!keyTurn && mouseTurn > 0f) turn = mouseSign;

            if (jumpAsked && air == Air.Ground)
            {
                air = Air.TakeOff;
                slotTime = 0f;
            }
            jumpAsked = false;

            var slot = PickSlot(x, z, turn, moving);
            if (slot != driveSlot)
            {
                // Walk, run and strafe keep their step phase; the rest start at their beginning.
                bool cycle = BSAvatarLocomotion.Travels(slot) && BSAvatarLocomotion.Travels(driveSlot);
                var before = SlotClip(driveSlot);
                var after = SlotClip(slot);
                slotTime = cycle && before != null && after != null ? slotTime / Mathf.Max(0.01f, before.length) * after.length : 0f;
                driveSlot = slot;
            }
            clip = SlotClip(slot) ?? SlotClip(Slot.Idle);
            if (clip == null) return false;
            slotTime += dt * Speed;

            var facing = SpinTurn;
            if (air == Air.Ground || air == Air.Landing)
            {
                Vector3 direction = Vector3.zero;
                if (ShowSlot != null && !moving) direction = Direction(slot);
                else if (moving) direction = new Vector3(x, 0f, z).normalized;
                float speed = direction == Vector3.zero ? 0f : SpeedOf(clip, slot) * HumanScale;
                if (speed <= 0.05f && direction != Vector3.zero) speed = (Run ? 3.5f : 1.3f) * HumanScale;
                driveVelocity = facing * direction * speed * Speed;
                if (BSAvatarLocomotion.Turns(slot) && keyTurn)
                    Spin += (slot == Slot.TurnRight ? 1f : -1f) * Mathf.Max(30f, SpeedOf(clip, slot)) * dt * Speed;
            }
            driveAt += driveVelocity * dt;
            stepSpin = Spin;
            Fly(clip, dt);
            bool once = slot == Slot.JumpStart || slot == Slot.Land;
            time = once ? Mathf.Min(slotTime, clip.length) : Mathf.Repeat(slotTime, Mathf.Max(0.01f, clip.length));
            return true;
        }

        void Fly(AnimationClip clip, float dt)
        {
            switch (air)
            {
                case Air.TakeOff:
                    if (slotTime >= Mathf.Min(TakeOffTime, clip.length))
                    {
                        air = Air.Falling;
                        airSpeed = JumpSpeed * Mathf.Sqrt(HumanScale);
                        slotTime = 0f;
                    }
                    break;
                case Air.Falling:
                    airSpeed -= Gravity * dt * Speed;
                    airHeight += airSpeed * dt * Speed;
                    if (airHeight <= 0f)
                    {
                        airHeight = 0f;
                        air = Air.Landing;
                        slotTime = 0f;
                        driveVelocity *= 0.3f;
                    }
                    break;
                case Air.Landing:
                    if (slotTime >= Mathf.Min(0.45f, clip.length)) air = Air.Ground;
                    break;
            }
        }

        Slot PickSlot(float x, float z, float turn, bool moving) => PickSlot(x, z, turn, moving, Run);

        Slot PickSlot(float x, float z, float turn, bool moving, bool run)
        {
            switch (air)
            {
                case Air.TakeOff: return Slot.JumpStart;
                case Air.Falling: return Slot.Fall;
                case Air.Landing: return Slot.Land;
            }
            if (!moving && turn == 0f && ShowSlot != null) return ShowSlot.Value;
            if (Crouch) return moving ? Slot.CrouchWalk : Slot.CrouchIdle;
            if (!moving) return turn > 0f ? Slot.TurnRight : turn < 0f ? Slot.TurnLeft : Slot.Idle;
            if (Mathf.Abs(z) >= Mathf.Abs(x)) return z > 0f ? (run ? Slot.Run : Slot.Walk) : Slot.WalkBack;
            if (x > 0f) return run ? Slot.StrafeRunRight : Slot.StrafeWalkRight;
            return run ? Slot.StrafeRunLeft : Slot.StrafeWalkLeft;
        }

        static Vector3 Direction(Slot slot) => slot switch
        {
            Slot.Walk or Slot.Jog or Slot.Run or Slot.CrouchWalk => Vector3.forward,
            Slot.WalkBack => Vector3.back,
            Slot.StrafeWalkLeft or Slot.StrafeRunLeft => Vector3.left,
            Slot.StrafeWalkRight or Slot.StrafeRunRight => Vector3.right,
            _ => Vector3.zero,
        };

        // The slot clips cross-fade as the app's locomotion blends them: the clip left fades out while the new one fades in.
        PlayableGraph slotGraph;
        AnimationMixerPlayable slotMixer;
        AnimationClip slotFrom, slotTo;
        float slotFromTime, slotFade = 1f;
        const float SlotBlend = 0.25f;

        /// <summary>Poses the avatar with <paramref name="clip"/> at <paramref name="time"/>, faded in from the clip before it.</summary>
        void EvaluateSlot(AnimationClip clip, float time, float dt)
        {
            if (!slotGraph.IsValid() || clip != slotTo)
            {
                var from = slotGraph.IsValid() ? slotTo : null;
                float fromTime = from == slotFrom ? slotFromTime : slotGraph.IsValid() ? (float)slotMixer.GetInput(1).GetTime() : 0f;
                StopSlots();
                slotFrom = from;
                slotFromTime = fromTime;
                slotTo = clip;
                slotFade = from == null ? 1f : 0f;
                slotGraph = PlayableGraph.Create("Avatar Creator slots");
                slotGraph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
                slotMixer = AnimationMixerPlayable.Create(slotGraph, 2);
                for (int i = 0; i < 2; i++)
                {
                    var playable = AnimationClipPlayable.Create(slotGraph, i == 0 && from != null ? from : clip);
                    playable.SetApplyFootIK(true);
                    slotGraph.Connect(playable, 0, slotMixer, i);
                }
                AnimationPlayableOutput.Create(slotGraph, "Slots", animator).SetSourcePlayable(slotMixer);
            }
            else if (slotFrom != null) slotFromTime += dt * Speed;
            slotFade = Mathf.MoveTowards(slotFade, 1f, dt * Speed / SlotBlend);
            if (slotFade >= 1f) slotFrom = null;
            if (slotFrom != null)
                slotMixer.GetInput(0).SetTime(slotFrom.isLooping ? Mathf.Repeat(slotFromTime, Mathf.Max(0.01f, slotFrom.length)) : Mathf.Min(slotFromTime, slotFrom.length));
            slotMixer.GetInput(1).SetTime(time);
            slotMixer.SetInputWeight(0, slotFrom != null ? 1f - slotFade : 0f);
            slotMixer.SetInputWeight(1, slotFrom != null ? slotFade : 1f);
            slotGraph.Evaluate();
        }

        /// <summary><see cref="EvaluateSlot"/> read and put back: the legs FlexaBody gets.</summary>
        void SampleSlot(AnimationClip clip, float time, float dt, Action read)
        {
            var bones = HumanBones();
            for (int i = 0; i < bones.Length; i++) savedRotations[i] = bones[i].localRotation;
            var hips = animator.GetBoneTransform(HumanBodyBones.Hips);
            var hipsAt = hips != null ? hips.localPosition : Vector3.zero;
            EvaluateSlot(clip, time, dt);
            read();
            for (int i = 0; i < bones.Length; i++) bones[i].localRotation = savedRotations[i];
            if (hips != null) hips.localPosition = hipsAt;
        }

        void StopSlots()
        {
            if (slotGraph.IsValid()) slotGraph.Destroy();
            slotFrom = slotTo = null;
        }
    }
}
