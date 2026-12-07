using System.Collections.Generic;
using UnityEngine;

namespace BS
{
    public partial class BSTeleporter
    {
        // Every walk-through portal ignores the viewer this long after it was moved (the camera follows a frame late).
        const float WalkSettleSeconds = 0.2f;
        // Where the viewer lands past the entrance plane, before the portal mesh (it sits a few centimetres behind it).
        const float WalkLanding = 0.005f;
        // After any move, a portal takes the viewer early (before the plane clips the view) only once they stood this
        // far in front of it, so head sway at a landing spot never sends them straight back.
        const float WalkArmDepth = 0.15f;
        // Until then, the head going this far through still counts: leaning back out the way you came.
        const float WalkBackDepth = 0.03f;
        // Head moves faster than this are jumps (teleports, respawns), not walking.
        const float WalkMaxSpeed = 12f;
        const float WalkMinStep = 0.75f;
        static float s_walkedAt = float.NegativeInfinity;
        static readonly List<Collider> s_colliders = new List<Collider>();
        float walkPrevious;
        Vector3 walkPreviousHead;
        bool walkHasPrevious;
        float walkArmedAt = float.NegativeInfinity;
        float walkInFrontAt = float.NegativeInfinity;
        Collider walkAperture;
        [SerializeField] MeshCollider backstop;
        Camera backstopArrivalViewer;
        List<Collider> backstopArrivalColliders;
        float backstopArrivalSettleUntil;

        void UpdatePortalBackstop()
        {
            if (backstop == null) return;
            if (walkAperture == null || !walkAperture.enabled || !walkAperture.isTrigger) walkAperture = FindAperture();
            if (!walkThrough || !showRuntimeVisual || !HasDestination || walkAperture is not BoxCollider box
                || box.attachedRigidbody is { isKinematic: false } || BackstopArrivalPending(box))
            {
                if (backstop.enabled) backstop.enabled = false;
                return;
            }

            var backing = backstop.transform;
            var center = new Vector3(box.center.x, box.center.y, backing.localPosition.z);
            var size = new Vector3(box.size.x, box.size.y, 1f);
            if (backing.localPosition != center) backing.localPosition = center;
            if (backing.localScale != size) backing.localScale = size;
            if (!backstop.enabled) backstop.enabled = true;
        }

        void KeepBackstopOpenForArrival(Camera viewer)
        {
            if (backstop == null) return;
            backstopArrivalViewer = viewer;
            backstopArrivalSettleUntil = Time.unscaledTime + WalkSettleSeconds;
            backstopArrivalColliders ??= new List<Collider>();
            viewer.transform.root.GetComponentsInChildren(false, backstopArrivalColliders);
            backstop.enabled = false;
        }

        bool BackstopArrivalPending(BoxCollider aperture)
        {
            if (backstopArrivalViewer == null) return false;
            // The destination may run its update before the camera follows the teleported body.
            if (Time.unscaledTime < backstopArrivalSettleUntil) return true;
            var nearby = aperture.bounds;
            nearby.Expand(1.2f);
            var head = backstopArrivalViewer.transform.position;
            if (nearby.Contains(head))
            {
                var normal = transform.forward;
                var worldToAperture = aperture.transform.worldToLocalMatrix;
                var halfSize = aperture.size * .5f;
                bool InFootprint(Vector3 position, float width, float height)
                {
                    var local = worldToAperture.MultiplyPoint3x4(position) - aperture.center;
                    return Mathf.Abs(local.x) <= halfSize.x + width && Mathf.Abs(local.y) <= halfSize.y + height;
                }

                if (InFootprint(head, 0f, 0f) && Vector3.Dot(normal, head - transform.position) >= 0f) return true;
                var absoluteNormal = Absolute(normal);
                var absoluteLateral = Absolute(worldToAperture.GetRow(0));
                var absoluteVertical = Absolute(worldToAperture.GetRow(1));
                var plane = backstop.transform.position;
                foreach (var collider in backstopArrivalColliders)
                {
                    if (collider == null || !collider.enabled || !collider.gameObject.activeInHierarchy || collider.isTrigger
                        || Physics.GetIgnoreLayerCollision(collider.gameObject.layer, backstop.gameObject.layer)) continue;
                    var bounds = collider.bounds;
                    bounds.Expand(2f * (collider.contactOffset + backstop.contactOffset));
                    if (!InFootprint(bounds.center, Vector3.Dot(absoluteLateral, bounds.extents),
                            Vector3.Dot(absoluteVertical, bounds.extents))) continue;
                    var trailingEdge = Vector3.Dot(normal, bounds.center - plane) + Vector3.Dot(absoluteNormal, bounds.extents);
                    if (trailingEdge >= 0f) return true;
                }
            }
            backstopArrivalViewer = null;
            backstopArrivalColliders.Clear();
            return false;
        }

        static Vector3 Absolute(Vector3 value) => new Vector3(Mathf.Abs(value.x), Mathf.Abs(value.y), Mathf.Abs(value.z));

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetWalked() => s_walkedAt = float.NegativeInfinity;

        /// <summary>The player was moved: every walk-through portal settles and re-arms before taking them.</summary>
        public static void ViewerJumped() => s_walkedAt = Time.unscaledTime;

        /// <summary>
        /// Walk Through: the viewer (the main camera, the player's head) passing the entrance plane from the front, inside
        /// the trigger, travels before the plane can clip the view. It is placed a few millimetres past the plane and
        /// mapped to the destination as the portal's live view is, so the picture carries on.
        /// </summary>
        void UpdateWalkThrough()
        {
            if (!walkThrough || !Application.isPlaying || !isActiveAndEnabled || !HasDestination)
            {
                walkHasPrevious = false;
                return;
            }
            var viewer = Camera.main;
            if (viewer == null || Time.unscaledTime < s_walkedAt + WalkSettleSeconds)
            {
                walkHasPrevious = false;
                return;
            }
            if (walkAperture == null || !walkAperture.enabled || !walkAperture.isTrigger) walkAperture = FindAperture();
            if (walkAperture == null)
            {
                walkHasPrevious = false;
                return;
            }
            var head = viewer.transform.position;
            var normal = transform.forward;
            var depth = Vector3.Dot(normal, head - transform.position);
            var previous = walkPrevious;
            var previousHead = walkPreviousHead;
            var hadPrevious = walkHasPrevious;
            walkPrevious = depth;
            walkPreviousHead = head;
            walkHasPrevious = true;
            if (!hadPrevious) return;
            if ((head - previousHead).sqrMagnitude > Sqr(Mathf.Max(WalkMinStep, WalkMaxSpeed * Time.unscaledDeltaTime)))
                return;
            if (depth < -WalkArmDepth) walkArmedAt = Time.unscaledTime;
            if (depth < 0f) walkInFrontAt = Time.unscaledTime;
            // From the front (the -Z side) and moving in.
            if (depth <= previous) return;
            Vector3 crossing;
            if (walkArmedAt > s_walkedAt && previous < 0f)
            {
                var reach = Mathf.Max(.05f, viewer.nearClipPlane * 2f) + Mathf.Min(depth - previous, .1f);
                if (depth < -reach) return;
                // Where the head's path meets the plane, or where it is about to.
                crossing = depth >= 0f ? Vector3.Lerp(previousHead, head, -previous / (depth - previous)) : head;
            }
            else if (walkInFrontAt > s_walkedAt && previous < WalkBackDepth && depth >= WalkBackDepth)
                crossing = head;
            else return;
            crossing -= normal * Vector3.Dot(normal, crossing - transform.position);
            if ((walkAperture.ClosestPoint(crossing) - crossing).sqrMagnitude > .0004f) return;

            walkHasPrevious = false;
            var push = normal * (WalkLanding - depth);
            var to = DestinationPose;
            var linked = LinkedPortal;
            // Linked doorways use the same rigid mapping as the live view.
            var from = linked != null ? transform.rotation : Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
            // The head can reach the exit before the rest of the player clears the plane.
            if (linked != null) linked.KeepBackstopOpenForArrival(viewer);
            ViewerJumped();
            scene.events.OnPortalTravel.Invoke(transform.position - push, from, to.position, to.rotation);
        }

        static float Sqr(float value) => value * value;

        // The trigger the player walks through: its extent is the doorway. No enabled trigger, no doorway.
        Collider FindAperture()
        {
            GetComponents(s_colliders);
            foreach (var c in s_colliders)
                if (c.isTrigger && c.enabled) return c;
            return null;
        }
    }
}
