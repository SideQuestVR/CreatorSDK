using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BS.AvatarCreator
{
    /// <summary>
    /// Test posing in VR mode, like the app's seat pose editor: dots on the head, controllers, feet and knees, dragged in the view
    /// while FlexaBody solves the body. A clicked head, hand or foot shows two direction dots: the far one aims it, the near one
    /// rolls it. Feet and knees stay FlexaBody's (standing on the idle clip) until one is dragged.
    /// </summary>
    internal sealed partial class AvatarPreviewStage
    {
        /// <summary>Dots: head, left and right controller, left and right foot, left and right knee; then the aim and roll dots.</summary>
        internal const int Head = 0, LeftFoot = 3, LeftKnee = 5, Dots = 7, AimDot = 7, RollDot = 8;
        const float AimLength = 0.16f, RollLength = 0.09f;
        static readonly Color CoreColor = new Color(0.45f, 0.92f, 0.72f), LeftColor = new Color(0.35f, 0.62f, 1f),
            RightColor = new Color(1f, 0.45f, 0.72f), AimColor = new Color(1f, 0.85f, 0.25f), RollColor = new Color(1f, 0.55f, 0.2f);

        /// <summary>Posed feet and knees in the play space (floor at y 0), and whether each leg is posed by hand.</summary>
        internal readonly Vector3[] LegAnkle = new Vector3[2], LegKnee = new Vector3[2];
        internal readonly Quaternion[] LegFoot = { Quaternion.identity, Quaternion.identity };
        internal readonly bool[] LegPosed = new bool[2];
        /// <summary>The clicked dot (its direction dots show), or -1.</summary>
        internal int Selected = -1;
        int hoverHandle = -1;
        bool legsLive;
        readonly List<TestPose> undo = new List<TestPose>();

        bool ShowsHandles => Handles && mode == PreviewMode.VR && !desktop && flexa != null;
        bool HasRotation(int i) => i >= 0 && i < LeftKnee;
        internal bool CanUndo => undo.Count > 0;

        /// <summary>Puts the head and controllers where a standing player's are, and gives the legs back to FlexaBody.</summary>
        internal void ResetHandles()
        {
            MotionTracks.Evaluate(0, 0f, PlayerHeight * EyeShare, out HandlePoses[0], out HandlePoses[1], out HandlePoses[2]);
            LegPosed[0] = LegPosed[1] = false;
            Selected = -1;
        }

        /// <summary>
        /// Idle: each controller under its shoulder at the avatar's own arm length (a touch short of straight), just outside
        /// FlexaBody's torso capsule, which the physics hands can't enter; so the arms hang straight along the body whatever
        /// its proportions. The track's sway stays as the forward offset.
        /// </summary>
        const float HandClear = 0.04f;   // m: half a physics hand's width, and a little

        // How far each controller sits from the hand FlexaBody holds at it (the grip), learnt frame by frame.
        readonly Vector3[] hangGrip = new Vector3[2];

        void HangHands(ref Pose left, ref Pose right, float dt)
        {
            if (flexa == null) return;
            var toRig = Quaternion.Inverse(flexa.RigRotation);
            for (int side = 0; side < 2; side++)
            {
                var upper = Bone(side == 0 ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm);
                var lower = Bone(side == 0 ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
                var hand = Bone(side == 0 ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
                if (upper == null || lower == null || hand == null) continue;
                float reach = 0.97f * (Vector3.Distance(upper.position, lower.position) + Vector3.Distance(lower.position, hand.position));
                var shoulder = toRig * (upper.position - flexa.RigPosition);
                ref var pose = ref side == 0 ? ref left : ref right;
                float x = Mathf.Max(Mathf.Abs(shoulder.x), flexa.TorsoRadius + HandClear) * (side == 0 ? -1f : 1f);
                float drop = Mathf.Sqrt(Mathf.Max(0f, reach * reach - (x - shoulder.x) * (x - shoulder.x)));
                var wanted = new Vector3(x, shoulder.y - drop, shoulder.z + pose.position.z);
                // The hand is held a grip away from the controller: aim the controller so the hand lands on the spot.
                var landed = toRig * (hand.position - flexa.RigPosition);
                // Learnt over about a second, and only from misses a grip can explain (about 12 cm): a bigger one is the body
                // in the hand's way, and learning from it winds the controller off until the arms swing. A big miss lets the
                // correction fade instead, so it learns again from near nothing.
                var miss = wanted - landed;
                if (miss.magnitude < 0.15f) hangGrip[side] += miss * Mathf.Min(1f, 4f * dt);
                else hangGrip[side] *= 1f - Mathf.Min(1f, 2f * dt);
                hangGrip[side] = Vector3.ClampMagnitude(hangGrip[side], 0.15f);
                pose.position = wanted + hangGrip[side];
            }
        }

        Transform Bone(HumanBodyBones bone) =>
            animator != null && animator.avatar != null && animator.avatar.isHuman ? animator.GetBoneTransform(bone) : null;

        Transform FootBone(int side) => Bone(side == 0 ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot);
        Transform KneeBone(int side) => Bone(side == 0 ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg);

        // The dots are kept in the play space's frame, so turning the avatar (the play space) carries them along.
        Quaternion RigTurn => flexa.RigRotation;
        Vector3 RigPoint(Vector3 local) => flexa.RigPosition + RigTurn * local;
        Vector3 RigLocal(Vector3 world) => Quaternion.Inverse(RigTurn) * (world - flexa.RigPosition);

        Vector3 HandleWorld(int i)
        {
            var rig = flexa.RigPosition;
            if (i < LeftFoot) return RigPoint(HandlePoses[i].position);
            if (i < LeftKnee)
            {
                int side = i - LeftFoot;
                return LegPosed[side] ? RigPoint(LegAnkle[side]) : FootBone(side) is Transform f ? f.position : rig;
            }
            if (i < Dots) return KneeBone(i - LeftKnee) is Transform k ? k.position : rig;
            var centre = HandleWorld(Selected);
            return centre + RotationOf(Selected) * (i == AimDot ? Vector3.forward * AimLength : Vector3.up * RollLength);
        }

        Quaternion RotationOf(int i)
        {
            if (i < LeftFoot) return RigTurn * HandlePoses[i].rotation;
            int side = i - LeftFoot;
            if (LegPosed[side]) return RigTurn * LegFoot[side];
            return FootBone(side) is Transform f ? f.rotation * footFrames[side] : Quaternion.identity;
        }

        void SetRotation(int i, Quaternion rotation)
        {
            rotation = Quaternion.Inverse(RigTurn) * rotation;
            if (i < LeftFoot) HandlePoses[i] = new Pose(HandlePoses[i].position, rotation);
            else
            {
                int side = i - LeftFoot;
                CaptureLeg(side);
                LegFoot[side] = rotation;
            }
        }

        /// <summary>Takes a leg over from FlexaBody where it stands now: from here on its foot and knee are posed by hand.</summary>
        void CaptureLeg(int side)
        {
            if (LegPosed[side]) return;
            var foot = FootBone(side);
            var knee = KneeBone(side);
            var hip = Bone(side == 0 ? HumanBodyBones.LeftUpperLeg : HumanBodyBones.RightUpperLeg);
            if (foot == null || knee == null || hip == null) return;
            LegAnkle[side] = RigLocal(foot.position);
            // The knee hint sits out past the knee, so a near-straight leg still bends the way it bends now.
            var bend = knee.position - Vector3.Lerp(hip.position, foot.position, 0.5f);
            var push = bend.sqrMagnitude > 1e-6f ? bend.normalized : instance.transform.forward;
            LegKnee[side] = RigLocal(knee.position + push * 0.4f * instance.transform.localScale.x);
            LegFoot[side] = Quaternion.Inverse(RigTurn) * foot.rotation * footFrames[side];
            LegPosed[side] = true;
        }

        /// <summary>Hands FlexaBody the posed legs over the idle clip's.</summary>
        void PosedLegs()
        {
            if (!LegPosed[0] && !LegPosed[1]) return;
            for (int side = 0; side < 2; side++)
            {
                if (!LegPosed[side] && !legsLive)
                {
                    // No idle clip: this leg stays where it stands.
                    CaptureLeg(side);
                }
                if (!LegPosed[side]) continue;
                legAnkles[side] = RigPoint(LegAnkle[side]);
                legKnees[side] = RigPoint(LegKnee[side]);
                legFeet[side] = RigTurn * LegFoot[side];
            }
            flexa.SetLegs(legAnkles, legKnees, legFeet, 1f);
        }

        /// <summary>The dot under the cursor, within 18 pixels (the direction dots first); -1 when none.</summary>
        internal int HandleAt(Vector2 at, Rect rect)
        {
            if (!ShowsHandles) return -1;
            int best = -1;
            var bestDistance = 18f;
            foreach (var i in Enumerable.Range(0, Dots).Concat(HasRotation(Selected) ? new[] { AimDot, RollDot } : Array.Empty<int>()))
            {
                var screen = ToScreen(HandleWorld(i), rect);
                if (!screen.HasValue) continue;
                // The direction dots win a tie: they sit close to their own dot.
                var d = Vector2.Distance(screen.Value, at) - (i >= Dots ? 6f : 0f);
                if (d < bestDistance) { bestDistance = d; best = i; }
            }
            return best;
        }

        /// <summary>Remembers the pose before a drag, a mirror or a load, for <see cref="UndoPose"/>.</summary>
        internal void BeginEdit()
        {
            undo.Add(Snapshot());
            if (undo.Count > 50) undo.RemoveAt(0);
        }

        internal void UndoPose()
        {
            if (undo.Count == 0) return;
            Apply(undo[undo.Count - 1]);
            undo.RemoveAt(undo.Count - 1);
        }

        /// <summary>Moves dot <paramref name="i"/> with the cursor, in the plane facing the camera.</summary>
        internal void DragHandle(int i, Vector2 delta, Rect rect)
        {
            var camera = utility.camera;
            var depth = Vector3.Dot(HandleWorld(i) - camera.transform.position, camera.transform.forward);
            var metresPerPixel = 2f * Mathf.Max(0.1f, depth) * Mathf.Tan(camera.fieldOfView * 0.5f * Mathf.Deg2Rad) / Mathf.Max(1f, rect.height);
            var move = (camera.transform.right * delta.x - camera.transform.up * delta.y) * metresPerPixel;
            if (i >= Dots)
            {
                Aim(i, move);
                return;
            }
            move = Quaternion.Inverse(RigTurn) * move;
            if (i < LeftFoot)
            {
                var p = HandlePoses[i].position + move;
                p.y = Mathf.Max(i == Head ? 0.4f : 0.05f, p.y);
                HandlePoses[i] = new Pose(p, HandlePoses[i].rotation);
                return;
            }
            int side = (i - LeftFoot) % 2;
            CaptureLeg(side);
            if (!LegPosed[side]) return;
            if (i < LeftKnee)
            {
                // The knee comes half along, so the leg keeps its bend.
                LegAnkle[side] += move;
                LegAnkle[side].y = Mathf.Max(0.02f, LegAnkle[side].y);
                LegKnee[side] += move * 0.5f;
            }
            else LegKnee[side] += move;
        }

        /// <summary>The far direction dot aims the selected dot at the cursor; the near one rolls it about that aim.</summary>
        void Aim(int dot, Vector3 move)
        {
            if (!HasRotation(Selected)) return;
            var centre = HandleWorld(Selected);
            var tip = HandleWorld(dot);
            var rotation = RotationOf(Selected);
            var to = tip + move - centre;
            if (dot == AimDot)
            {
                var forward = rotation * Vector3.forward;
                if (to.sqrMagnitude > 1e-6f) SetRotation(Selected, Quaternion.FromToRotation(forward, to) * rotation);
            }
            else
            {
                var forward = rotation * Vector3.forward;
                var up = rotation * Vector3.up;
                var wanted = Vector3.ProjectOnPlane(to, forward);
                if (wanted.sqrMagnitude > 1e-6f) SetRotation(Selected, Quaternion.AngleAxis(Vector3.SignedAngle(up, wanted, forward), forward) * rotation);
            }
        }

        /// <summary>Turns dot <paramref name="i"/> about the vertical (the head looks round, a controller twists, a foot turns out).</summary>
        internal void TurnHandle(int i, float degrees)
        {
            if (HasRotation(i)) SetRotation(i, Quaternion.Euler(0f, degrees, 0f) * RotationOf(i));
        }

        /// <summary>Copies one side's controller, foot and knee to the other, mirrored through the head.</summary>
        internal void Mirror(int from)
        {
            BeginEdit();
            int to = 1 - from;
            float centre = HandlePoses[Head].position.x;
            Vector3 Flip(Vector3 p) => new Vector3(2f * centre - p.x, p.y, p.z);
            Quaternion Turn(Quaternion q) => new Quaternion(q.x, -q.y, -q.z, q.w);
            var hand = HandlePoses[1 + from];
            HandlePoses[1 + to] = new Pose(Flip(hand.position), Turn(hand.rotation));
            if (!LegPosed[from]) CaptureLeg(from);
            if (LegPosed[from])
            {
                LegAnkle[to] = Flip(LegAnkle[from]);
                LegKnee[to] = Flip(LegKnee[from]);
                LegFoot[to] = Turn(LegFoot[from]);
                LegPosed[to] = true;
            }
        }

        internal TestPose Snapshot() => new TestPose
        {
            Handles = (Pose[])HandlePoses.Clone(),
            Ankles = (Vector3[])LegAnkle.Clone(),
            Knees = (Vector3[])LegKnee.Clone(),
            Feet = (Quaternion[])LegFoot.Clone(),
            Posed = (bool[])LegPosed.Clone(),
        };

        internal void Apply(TestPose pose)
        {
            for (int i = 0; i < 3 && i < pose.Handles.Length; i++) HandlePoses[i] = pose.Handles[i];
            for (int side = 0; side < 2; side++)
            {
                LegPosed[side] = pose.Posed != null && side < pose.Posed.Length && pose.Posed[side];
                if (!LegPosed[side]) continue;
                LegAnkle[side] = pose.Ankles[side];
                LegKnee[side] = pose.Knees[side];
                LegFoot[side] = pose.Feet[side];
            }
        }

        void DrawHandles()
        {
            if (!ShowsHandles) return;
            var sphere = Resources.GetBuiltinResource<Mesh>("Sphere.fbx");
            var cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            dotColor ??= new MaterialPropertyBlock();
            // Sizes are in screen points: the dots stay small however close the camera comes.
            var cam = utility.camera;
            void Dot(Mesh mesh, Vector3 at, Quaternion turn, float points, Color color)
            {
                float perPixel = cam.orthographic
                    ? 2f * cam.orthographicSize / Mathf.Max(1, cam.pixelHeight)
                    : 2f * Vector3.Distance(cam.transform.position, at) * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) / Mathf.Max(1, cam.pixelHeight);
                dotColor.SetColor("_Color", color);
                utility.DrawMesh(mesh, Matrix4x4.TRS(at, turn, Vector3.one * (points * EditorGUIUtility.pixelsPerPoint * perPixel)), chainMaterial, 0, dotColor);
            }
            for (int i = 0; i < Dots; i++)
            {
                bool left = i == 1 || i == LeftFoot || i == LeftKnee;
                var color = i == Head ? CoreColor : left ? LeftColor : RightColor;
                if (i == hoverHandle) color = Color.Lerp(color, Color.white, 0.6f);
                color.a = i == Selected ? 1f : 0.82f;
                var size = (i == Head ? 13f : i >= LeftKnee ? 8f : 10f) * (i == hoverHandle || i == Selected ? 1.3f : 1f);
                var at = HandleWorld(i);
                // The head is a diamond, like the seat editor's core dots; the rest are beads.
                if (i == Head) Dot(cube, at, Quaternion.Euler(45f, 0f, 45f), size * 0.75f, color);
                else Dot(sphere, at, Quaternion.identity, size, color);
                // A white band shows a leg posed by hand.
                if (i >= LeftFoot && i < LeftKnee && LegPosed[i - LeftFoot]) Dot(sphere, at, Quaternion.identity, size * 0.45f, Color.white);
                if (i == Selected) Dot(sphere, at, Quaternion.identity, size * 1.6f, new Color(color.r, color.g, color.b, 0.18f));
            }
            if (!HasRotation(Selected)) return;
            var centre = HandleWorld(Selected);
            foreach (var dot in new[] { AimDot, RollDot })
            {
                var tip = HandleWorld(dot);
                var color = dot == AimDot ? AimColor : RollColor;
                for (int k = 1; k < 5; k++) Dot(sphere, Vector3.Lerp(centre, tip, k / 5f), Quaternion.identity, 2.5f, color);
                if (dot == hoverHandle) color = Color.Lerp(color, Color.white, 0.5f);
                Dot(sphere, tip, Quaternion.identity, dot == AimDot ? 8f : 6.5f, color);
            }
        }
    }

    /// <summary>A test pose: head and controllers, and the legs posed by hand, in the play space (floor at y 0, eyes at 1.63 m).</summary>
    [Serializable]
    internal sealed class TestPose
    {
        public string Name;
        public Pose[] Handles;
        public Vector3[] Ankles, Knees;
        public Quaternion[] Feet;
        public bool[] Posed;
    }

    /// <summary>Test poses kept on this computer (EditorPrefs), for every avatar.</summary>
    internal static class TestPoses
    {
        const string Key = "Greenfield.AvatarCreator.TestPoses";

        [Serializable]
        sealed class Store { public List<TestPose> Poses = new List<TestPose>(); }

        internal static List<TestPose> All()
        {
            try { return JsonUtility.FromJson<Store>(EditorPrefs.GetString(Key, "{}"))?.Poses ?? new List<TestPose>(); }
            catch (ArgumentException) { return new List<TestPose>(); }
        }

        internal static void Save(TestPose pose)
        {
            var all = All();
            all.RemoveAll(p => p.Name == pose.Name);
            all.Add(pose);
            EditorPrefs.SetString(Key, JsonUtility.ToJson(new Store { Poses = all }));
        }

        internal static void Delete(string name)
        {
            var all = All();
            all.RemoveAll(p => p.Name == name);
            EditorPrefs.SetString(Key, JsonUtility.ToJson(new Store { Poses = all }));
        }
    }
}
