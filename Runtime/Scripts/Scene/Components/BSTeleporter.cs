using System;
using System.Collections.Generic;
using BS.Utilities.Async;
using UnityEngine;

namespace BS
{
    /*
    #### Banter Teleporter
    Teleport the local player when they walk into this object's trigger collider. They land on the
    destination transform, facing its Y rotation. Needs a collider with `isTrigger` set on the same object.
    Set a local landing position and exit facing, or override them with a destination transform.

    **Properties**
    - `stopVelocity` - Stop the player's movement when they arrive.
    - `cooldown` - Seconds before the teleporter can fire again.
    - `walkThrough` - Walk through it like a doorway: the player keeps where they stand, which way they look and their speed, and passes as their head crosses the portal from the front. Two teleporters landing on each other make a two-way portal.

    **Code Example**
    ```js
        const stopVelocity = true;
        const cooldown = 0.5;
        const gameObject = new BS.GameObject("MyTeleporter");
        const teleporter = await gameObject.AddComponent(new BS.Teleporter(stopVelocity, cooldown));
    ```

    */
    [DefaultExecutionOrder(-1)]
    [RequireComponent(typeof(BSObjectId))]
    [WatchComponent]
    public partial class BSTeleporter : BSComponentBase
    {
        [Tooltip("Where the player lands: this transform's position, facing its Y rotation.")]
        [SerializeField] internal Transform destination;

        [SerializeField] BSTeleporter linkedPortal;
        [SerializeField] internal bool useDestinationPosition;
        [SerializeField] internal Vector3 destinationPosition = new Vector3(0f, 0f, 5f);
        [SerializeField] internal float destinationYaw;
        [SerializeField] internal bool portalPreviewEnabled;
        [SerializeField] internal bool showRuntimeVisual = true;
        [SerializeField] internal bool realtimeWhenNearby;
        [SerializeField] internal int portalResolution = 256;
        [SerializeField] internal bool matchViewerResolution;
        [SerializeField] internal float realtimeDistance = 8f;
        [SerializeField] internal float realtimeRefreshRate;

        public Transform Destination { get => destination; set { destination = value; RefreshPortalPreview(); } }
        public bool UseDestinationPosition { get => useDestinationPosition; set { useDestinationPosition = value; RefreshPortalPreview(); } }
        public Vector3 DestinationPosition { get => destinationPosition; set { destinationPosition = value; useDestinationPosition = true; RefreshPortalPreview(); } }
        public float DestinationYaw { get => destinationYaw; set { destinationYaw = value; useDestinationPosition = true; RefreshPortalPreview(); } }
        public bool ShowRuntimeVisual { get => showRuntimeVisual; set { showRuntimeVisual = value; ApplyRuntimePortalVisibility(); RefreshPortalPreview(); } }
        public bool RealtimeWhenNearby { get => realtimeWhenNearby; set { realtimeWhenNearby = value; RefreshPortalPreview(); } }
        public bool HasDestination => destination != null || LinkedPortal != null || useDestinationPosition;
        public Pose DestinationPose
        {
            get
            {
                var other = LinkedPortal;
                if (other != null)
                    return new Pose(other.transform.position, other.transform.rotation * PortalExitTurn);
                return destination != null
                    ? new Pose(destination.position, Quaternion.Euler(0f, destination.eulerAngles.y, 0f))
                    : new Pose(transform.TransformPoint(destinationPosition), Quaternion.Euler(0f, transform.eulerAngles.y + destinationYaw, 0f));
            }
        }

        static readonly Quaternion PortalExitTurn = Quaternion.Euler(0f, 180f, 0f);

        public BSTeleporter LinkedPortal
        {
            get
            {
                if (!walkThrough) return null;
                if (destination == null)
                    return linkedPortal != null && linkedPortal != this && linkedPortal.walkThrough ? linkedPortal : null;

                // Preserve authored offsets, while recognizing the unmodified Exit on older pairs.
                if (destination.name != "Exit" || destination.parent == null
                    || destination.localPosition.sqrMagnitude > .000001f
                    || Quaternion.Angle(destination.localRotation, PortalExitTurn) > .01f)
                    return null;
                var other = destination.parent.GetComponent<BSTeleporter>();
                return other != null && other != this && other.walkThrough ? other : null;
            }
        }

        [Tooltip("Stop the player's movement when they arrive.")]
        [See(initial = "true")][SerializeField] internal bool stopVelocity = true;

        [Tooltip("Seconds before the teleporter can fire again.")]
        [See(initial = "0.5")][SerializeField] internal float cooldown = 0.5f;

        [Tooltip("Walk through it like a doorway: the player keeps where they stand, which way they look and their speed, " +
                 "and passes as their head crosses the portal from the front (not on entering the trigger). Two teleporters " +
                 "landing on each other make a two-way portal.")]
        [See(initial = "false")][SerializeField] internal bool walkThrough = false;

        // The local player's torso carries this tag: Banter's, and the SDK's Play-mode player (the same FlexaBody rig).
        internal const string LocalPlayerTag = "BSLocalCharacter";

        float readyAt;
        bool warnedNoDestination;

        void OnTriggerEnter(Collider other)
        {
            if (!isActiveAndEnabled || walkThrough || !other.CompareTag(LocalPlayerTag) || Time.time < readyAt)
            {
                return;
            }
            if (!HasDestination)
            {
                if (!warnedNoDestination)
                {
                    warnedNoDestination = true;
                    Debug.LogWarning($"[BSTeleporter] '{name}' has no destination, so it doesn't teleport.", this);
                }
                return;
            }
            readyAt = Time.time + Mathf.Max(0f, cooldown);
            var pose = DestinationPose;
            var position = pose.position;
            var rotation = pose.rotation.eulerAngles;
            var stop = stopVelocity;
            // Out of the physics callback, as the TeleportTo unit does.
            UnityMainThreadTaskScheduler.Default.Enqueue(TaskRunner.Track(() =>
            {
                scene.events.OnTeleport.Invoke(position, rotation, stop, false);
            }, $"{nameof(BSTeleporter)}.{nameof(OnTriggerEnter)}"));
        }

        internal override void StartStuff()
        {
            RefreshPortalPreview();
            SetLoadedIfNot();
        }

        internal override void UpdateStuff()
        {
            // Cached capture runs in LateUpdate; live capture uses the viewer's current render pose.
        }

        internal override void DestroyStuff()
        {
            ReleasePortalPreview();
            RestoreRuntimePortalVisibility();
        }

        internal void UpdateCallback(List<PropertyName> changedProperties)
        {

        }

#if UNITY_EDITOR
        void Reset()
        {
            if (GetComponent<Collider>() == null)
            {
                var trigger = UnityEditor.Undo.AddComponent<BoxCollider>(gameObject);
                trigger.isTrigger = true;
                trigger.size = new Vector3(2f, 3f, 1f);
                trigger.center = new Vector3(0f, 1.5f, 0f);
            }
            useDestinationPosition = true;
            portalPreviewEnabled = true;
            if (GetComponent<MeshFilter>() == null)
            {
                var filter = UnityEditor.Undo.AddComponent<MeshFilter>(gameObject);
                filter.sharedMesh = Resources.Load<Mesh>("CreatorConveniences/Models/TeleporterPortal");
                var renderer = GetComponent<MeshRenderer>();
                if (renderer == null) renderer = UnityEditor.Undo.AddComponent<MeshRenderer>(gameObject);
                renderer.sharedMaterial = Resources.Load<Material>("CreatorConveniences/Materials/TeleporterPortal");
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }
            RefreshPortalPreview();
        }
#endif
    }
}
