using SideQuest.FlexaBody;
using UnityEngine;

namespace BS.AvatarCreator
{
    /// <summary>
    /// Placing the eye point (where the player's view sits; FlexaBody also sizes the avatar by eye-to-sole): a dot at rest,
    /// dragged in the view, kept in the head bone's frame until it is saved as a <see cref="HumanoidAvatarBinder.EyePointName"/>
    /// transform under the head.
    /// </summary>
    internal sealed partial class AvatarPreviewStage
    {
        static readonly Color EyeColor = new Color(1f, 0.35f, 0.2f), GazeColor = new Color(1f, 0.6f, 0.35f, 0.7f);

        /// <summary>The eye dot shows and can be dragged; the view frames the head.</summary>
        internal bool EyeEdit;
        /// <summary>The eye point in the head bone's frame, as found (or as dragged), and whether a transform sets it.</summary>
        internal Vector3 EyeLocal { get; private set; }
        internal bool EyeAuthored { get; private set; }
        internal bool EyeFound { get; private set; }
        /// <summary>Where the mesh finder found it, when neither an eye point nor eye bones set it.</summary>
        internal EyeFinder.Source EyeSource { get; private set; }
        bool eyeHover;

        Transform HeadBone => Bone(HumanBodyBones.Head);

        Vector3? EyeWorld => EyeFound && HeadBone is Transform head ? head.TransformPoint(EyeLocal) : (Vector3?)null;

        /// <summary>Finds the eye point on the shown copy again, as FlexaBody will (call at rest).</summary>
        internal void FindEye()
        {
            EyeFound = false;
            if (instance == null || HeadBone == null) return;
            if (!HumanoidAvatarBinder.TryFindEye(instance, out var world, out var authored)) return;
            // Without an eye point or eye bones, the mesh tells better than FlexaBody's head guess; Save stores it.
            EyeSource = EyeFinder.Source.None;
            if (!authored && Bone(HumanBodyBones.LeftEye) == null && Bone(HumanBodyBones.RightEye) == null)
            {
                EyeSource = EyeFinder.Find(instance, HeadBone, out var found);
                if (EyeSource != EyeFinder.Source.None) world = found;
            }
            EyeLocal = HeadBone.InverseTransformPoint(world);
            EyeAuthored = authored;
            EyeFound = true;
        }

        /// <summary>The eye point's height over the soles, as a share of the copy's height (people: about 0.93).</summary>
        internal float EyeHeightShare
        {
            get
            {
                if (!(EyeWorld is Vector3 eye)) return 0f;
                var bounds = AvatarRigCheck.MeshBounds(instance);
                return bounds.size.y > 1e-4f ? (eye.y - bounds.min.y) / bounds.size.y : 0f;
            }
        }

        internal bool EyeAt(Vector2 at, Rect rect)
        {
            if (!EyeEdit || !(EyeWorld is Vector3 eye)) return false;
            // The eye point or either googly eye.
            var side = instance.transform.right * 0.033f * height / PlayerHeight;
            foreach (var point in new[] { eye, eye - side, eye + side })
                if (ToScreen(point, rect) is Vector2 screen && Vector2.Distance(screen, at) < 22f) return true;
            return false;
        }

        internal void HoverEye(Vector2 at, Rect rect) => eyeHover = EyeAt(at, rect);

        /// <summary>
        /// Moves the eye point with the cursor: only up, down, forward and back, on the avatar's centre line (it is between
        /// the eyes). The googly eyes' pupils get the jolt.
        /// </summary>
        internal void DragEye(Vector2 delta, Rect rect)
        {
            if (!(EyeWorld is Vector3 eye)) return;
            var camera = utility.camera;
            var metresPerPixel = camera.orthographic
                ? 2f * camera.orthographicSize / Mathf.Max(1f, rect.height)
                : 2f * Mathf.Max(0.05f, Vector3.Dot(eye - camera.transform.position, camera.transform.forward)) * Mathf.Tan(camera.fieldOfView * 0.5f * Mathf.Deg2Rad) / Mathf.Max(1f, rect.height);
            var move = (camera.transform.right * delta.x - camera.transform.up * delta.y) * metresPerPixel;
            var right = instance.transform.right;
            move = Vector3.ProjectOnPlane(move, right);
            EyeLocal = HeadBone.InverseTransformPoint(Centred(eye + move));
            Jolt(move);
        }

        /// <summary>The point moved sideways onto the avatar's centre line (through the head bone).</summary>
        Vector3 Centred(Vector3 world)
        {
            var right = instance.transform.right;
            return world - right * Vector3.Dot(world - HeadBone.position, right);
        }

        // Googly eyes: each pupil rolls loose in its eye, falls to the bottom and bounces off the rim.
        readonly Vector2[] pupil = { new Vector2(0f, -0.6f), new Vector2(0f, -0.6f) }, pupilSpeed = new Vector2[2];
        double pupilTime;
        Material pupilMaterial;

        void Jolt(Vector3 move)
        {
            if (instance == null) return;
            var s = height / PlayerHeight;
            // The pupils lag behind: a move one way throws them the other way (plus a little spin from forward moves).
            var kick = new Vector2(Vector3.Dot(move, instance.transform.forward), Vector3.Dot(move, instance.transform.up)) / (0.004f * s);
            for (int i = 0; i < 2; i++) pupilSpeed[i] -= new Vector2(kick.x * (i == 0 ? 1f : -1f) * 0.5f, kick.y);
        }

        void StepPupils()
        {
            var now = UnityEditor.EditorApplication.timeSinceStartup;
            var dt = Mathf.Clamp((float)(now - pupilTime), 0f, 0.05f);
            pupilTime = now;
            for (int i = 0; i < 2; i++)
            {
                pupilSpeed[i] += Vector2.down * 30f * dt;
                pupilSpeed[i] *= Mathf.Pow(0.25f, dt);
                pupil[i] += pupilSpeed[i] * dt;
                if (pupil[i].magnitude > 1f)
                {
                    var n = pupil[i].normalized;
                    pupil[i] = n;
                    var into = Vector2.Dot(pupilSpeed[i], n);
                    if (into > 0f) pupilSpeed[i] -= (1f + 0.6f) * into * n;
                }
            }
        }

        void DrawEye()
        {
            if (!EyeEdit || !(EyeWorld is Vector3 eye)) return;
            StepPupils();
            var sphere = Resources.GetBuiltinResource<Mesh>("Sphere.fbx");
            if (pupilMaterial == null)
            {
                pupilMaterial = new Material(chainMaterial) { hideFlags = HideFlags.HideAndDontSave, renderQueue = 4001 };
            }
            dotColor ??= new MaterialPropertyBlock();
            void Ball(Vector3 at, Quaternion turn, Vector3 size, Color color, Material material)
            {
                dotColor.SetColor("_Color", color);
                utility.DrawMesh(sphere, Matrix4x4.TRS(at, turn, size), material, 0, dotColor);
            }
            float s = height / PlayerHeight;
            var t = instance.transform;
            var turn = Quaternion.LookRotation(t.forward, t.up);
            float radius = (eyeHover ? 0.019f : 0.016f) * s;
            for (int i = 0; i < 2; i++)
            {
                var centre = eye + t.right * ((i == 0 ? -1f : 1f) * 0.033f * s);
                Ball(centre, turn, new Vector3(2f, 2f, 1.2f) * radius, eyeHover ? new Color(1f, 1f, 0.85f) : Color.white, chainMaterial);
                var p = pupil[i] * 0.45f;
                var at = centre + turn * new Vector3(p.x * radius * (i == 0 ? -1f : 1f), p.y * radius, 0.62f * radius);
                Ball(at, turn, new Vector3(1.05f, 1.05f, 0.3f) * radius, new Color(0.08f, 0.08f, 0.1f), pupilMaterial);
            }
            // The eye point itself, and where the view looks: straight ahead of the avatar.
            Ball(eye, turn, Vector3.one * 0.006f * s, EyeColor, pupilMaterial);
            for (int k = 2; k <= 7; k++) Ball(eye + t.forward * (0.035f * k * s), turn, Vector3.one * 0.005f * s, GazeColor, chainMaterial);
        }
    }
}
