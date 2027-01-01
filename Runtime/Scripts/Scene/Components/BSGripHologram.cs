using SideQuest.FlexaBody;
using UnityEngine;
using UnityEngine.Rendering;

namespace BS
{
    /// <summary>One local hand's grip hint, fitted to the actual grab collider.</summary>
    public sealed class BSGripHologram : System.IDisposable
    {
        static readonly int OpacityProperty = Shader.PropertyToID("_Opacity");
        static Material material, depthMaterial;
        GripHandPose fitter;
        Collider fittedCollider;
        Vector3 fittedPosition, fittedBounds, fittedCenter, fittedScale;
        Quaternion fittedRotation;
        float fittedSize = 1f;
        bool fittedLeft, fittedTrigger;
        int fittedCustomHash;
        bool fittedCustom;
        readonly BSPointHandPose resolvedPose = new BSPointHandPose();
        double lastFit;
        MaterialPropertyBlock properties;
        Pose wrist;
        Mesh mesh;
        bool left;
        GrabHandle target;
        GrabHandle visualTarget;
        float opacity;
        float size = 1f;

        public GrabHandle Target => target;
        public float Opacity => opacity;
        public bool IsVisible => opacity > 0f && mesh != null;

        public static Material SharedMaterial
        {
            get
            {
                if (material == null)
                    material = Resources.Load<Material>("CreatorConveniences/Materials/GripHologram");
                return material;
            }
        }

        internal static Material SharedDepthMaterial
        {
            get
            {
                if (depthMaterial == null)
                    depthMaterial = Resources.Load<Material>("CreatorConveniences/Materials/GripHologramDepth");
                return depthMaterial;
            }
        }

        internal Mesh Fit(Pose pose, bool isLeft, Collider collider, bool triggerReady, BSPointHandPose customPose = null,
            float handSize = 1f)
        {
            var position = collider.transform.InverseTransformPoint(pose.position);
            var rotation = Quaternion.Inverse(collider.transform.rotation) * pose.rotation;
            var bounds = collider.bounds.size;
            var center = collider.transform.InverseTransformPoint(collider.bounds.center);
            var scale = collider.transform.lossyScale;
            var changed = mesh == null || fittedCollider != collider || fittedLeft != isLeft || fittedSize != handSize
                || customPose == null && fittedTrigger != triggerReady;
            var customHash = customPose != null ? customPose.FingerHash() : 0;
            changed |= fittedCustom != (customPose != null) || customHash != fittedCustomHash;
            var moved = (position - fittedPosition).sqrMagnitude > .000004f || Quaternion.Angle(rotation, fittedRotation) > 2f
                || (bounds - fittedBounds).sqrMagnitude > .000001f || (center - fittedCenter).sqrMagnitude > .000001f || scale != fittedScale;
            if (changed || customPose == null && moved && Time.realtimeSinceStartupAsDouble - lastFit >= .05)
            {
                if (fitter == null) fitter = new GripHandPose();
                mesh = fitter.Fit(pose, isLeft, collider, triggerReady, customPose, handSize);
                fittedSize = handSize;
                fittedCustom = customPose != null;
                fittedCustomHash = customHash;
                fittedCollider = collider;
                fittedPosition = position;
                fittedRotation = rotation;
                fittedBounds = bounds;
                fittedCenter = center;
                fittedScale = scale;
                fittedLeft = isLeft;
                fittedTrigger = triggerReady;
                lastFit = Time.realtimeSinceStartupAsDouble;
            }
            return mesh;
        }

        /// <summary>Where the wrist goes for the palm (<paramref name="grabPoint"/>, in the hand at normal size) to be on the
        /// handle's grab point, for a hand of <paramref name="handSize"/> (the player's size in the world).</summary>
        public static Pose GetWristPose(GrabHandle handle, PhysicsHand hand, Vector3 grabPoint, float handSize = 1f)
        {
            var pose = handle.GetGrabPose(hand, grabPoint);
            var body = handle.RB;
            var rotation = (body != null ? body.rotation : handle.transform.rotation) * Quaternion.Inverse(pose.rotation);
            var anchor = body != null ? body.transform.TransformPoint(pose.position) : pose.position;
            return new Pose(anchor - rotation * (grabPoint * handSize), rotation);
        }

        /// <summary>The hint for a hand over <paramref name="candidate"/>, drawn at <paramref name="handSize"/>, the player's
        /// size in the world (PlayerScale.Value).</summary>
        public void Update(GrabHandle candidate, PhysicsHand hand, Vector3 grabPoint, float deltaTime, float handSize = 1f)
        {
            if (candidate != null && (hand == null || hand.RB == null || !Usable(candidate)))
                candidate = null;
            Pose at = candidate != null ? GetWristPose(candidate, hand, grabPoint, handSize) : default;
            Show(candidate, at, hand != null && hand.HandId == HandID.Left, deltaTime, false, handSize);
        }

        /// <summary>
        /// The hint for a hand that would grab <paramref name="candidate"/> with its wrist at <paramref name="wristPose"/>
        /// (2D: where the aimed grab will put the hand). <paramref name="showAlways"/> ignores the objects' Show Runtime
        /// Visual (2D players have no other sign of what they can grab). <paramref name="handSize"/> is the player's size in
        /// the world (PlayerScale.Value).
        /// </summary>
        public void UpdateAt(GrabHandle candidate, Pose wristPose, bool leftHand, float deltaTime, bool showAlways,
            float handSize = 1f)
            => Show(candidate, wristPose, leftHand, deltaTime, showAlways, handSize);

        void Show(GrabHandle candidate, Pose wristPose, bool leftHand, float deltaTime, bool showAlways, float handSize)
        {
            size = handSize; // a hint fading out follows the player's size too
            if (candidate != null && !Usable(candidate))
                candidate = null;
            // Keep the fading source so disabling its hint also removes a departing hand immediately.
            var visualSource = candidate != null ? candidate : visualTarget;
            if (!showAlways && visualSource != null && !RuntimeVisualEnabled(visualSource))
            {
                Clear();
                return;
            }
            if (candidate != null)
            {
                if (candidate != target) opacity = 0f;
                visualTarget = candidate;
                wrist = wristPose;
                left = leftHand;
                HandID handId = leftHand ? HandID.Left : HandID.Right;
                var held = candidate.GetComponent<BSHeldEvents>();
                var nativePose = candidate.GetCustomPointHandPose(handId);
                BSPointHandPose custom = null;
                if (nativePose != null)
                {
                    resolvedPose.thumb = nativePose.thumb;
                    resolvedPose.index = nativePose.index;
                    resolvedPose.middle = nativePose.mid;
                    resolvedPose.ring = nativePose.ring;
                    resolvedPose.little = nativePose.pinky;
                    custom = resolvedPose;
                }
                Fit(wrist, left, candidate.Col, held != null && (left ? held.blockLeftTrigger : held.blockRightTrigger), custom, handSize);
            }
            target = candidate;
            opacity = Mathf.MoveTowards(opacity, candidate != null ? 1f : 0f, Mathf.Max(0f, deltaTime) * 8f);
            if (opacity == 0f) visualTarget = null;
            if (!IsVisible || SharedMaterial == null || SharedDepthMaterial == null) return;
            if (properties == null) properties = new MaterialPropertyBlock();
            properties.SetFloat(OpacityProperty, opacity);
            var parameters = new RenderParams(SharedMaterial)
            {
                layer = 0,
                matProps = properties,
                shadowCastingMode = ShadowCastingMode.Off,
                receiveShadows = false,
                lightProbeUsage = LightProbeUsage.Off,
                reflectionProbeUsage = ReflectionProbeUsage.Off
            };
            var matrix = Matrix(wrist, left, size);
            Graphics.RenderMesh(parameters, mesh, 0, matrix);
            // Populate depth after the world renders, then blend only the nearest hand surface.
            // shortcut: Custom transparency after queue 3100 can be masked; use a private depth target if required.
            parameters.material = SharedDepthMaterial;
            Graphics.RenderMesh(parameters, mesh, 0, matrix);
        }

        public void Clear()
        {
            target = null;
            visualTarget = null;
            opacity = 0f;
            mesh = null;
        }

        static bool Usable(GrabHandle candidate) =>
            candidate.Col != null && candidate.Col.enabled && candidate.gameObject.activeInHierarchy
            && !(candidate.WorldObj != null && candidate.RB == null);

        static bool RuntimeVisualEnabled(GrabHandle handle)
        {
            var settings = handle.GetComponent<BSGrabHandle>();
            var grabbable = handle.GetComponent<BSGrababble>();
            return (settings == null || settings.ShowRuntimeVisual)
                && (grabbable == null || grabbable.ShowRuntimeVisual);
        }

        public void Dispose()
        {
            Clear();
            fitter?.Dispose();
            fitter = null;
            fittedCollider = null;
        }

        internal static Matrix4x4 Matrix(Pose pose, bool left, float handSize = 1f) =>
            Matrix4x4.TRS(pose.position, pose.rotation, new Vector3(left ? -handSize : handSize, handSize, handSize));

#if UNITY_EDITOR
        public struct JointHandle
        {
            public Vector3 position, curlAxis, spreadAxis;
        }

        public JointHandle[] EditorJointHandles(Pose wrist, bool left, Collider collider, BSPointHandPose custom)
        {
            Fit(wrist, left, collider, false, custom);
            return fitter?.JointHandles(wrist, left);
        }

        public Vector3[] EditorFingerTips(Pose wrist, bool left) => fitter?.FingerTips(wrist, left);

        public void DrawEditorPreview(Pose pose, bool left, Collider collider, bool triggerReady = false, BSPointHandPose customPose = null)
        {
            var mesh = Fit(pose, left, collider, triggerReady, customPose);
            if (mesh == null || SharedMaterial == null || SharedDepthMaterial == null) return;
            SharedDepthMaterial.SetPass(0);
            Graphics.DrawMeshNow(mesh, Matrix(pose, left));
            SharedMaterial.SetPass(0);
            Graphics.DrawMeshNow(mesh, Matrix(pose, left));
        }

        public static BSPointHandPose FitAuthoringPose(Pose wrist, bool left, Collider collider,
            System.Func<Vector3, float, bool> surface = null)
        {
            using (var pose = new GripHandPose())
            {
                pose.FitForAuthoring(wrist, left, collider, surface);
                return pose.Capture();
            }
        }
#endif
    }
}
