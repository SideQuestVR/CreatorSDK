// <mirror source="Packages/com.sidequest.greenfield.ui/Runtime/Pointers/XRPointerInputModule.cs" sha256="bb39d1334c3f4f8c686deb98f4a8006f381719ad7131430e5bc82d5259f95469" mode="port" />
// XRPointerInputModule's physics fallback (its pointers' world raycast) as a raycaster for Unity's stock EventSystem, for
// the mouse in SDK Play mode. As the app: its layers (the PointerSystem prefab's _physicsLayers: UI, Menu, ClientUI), its
// reach (Reach: 30 m, or the player's pointer range when that is further), each target held to its own range
// (BSPointerRange.IsInRange), and a world UI Toolkit panel's collider skipped (the panel's own raycaster has it).
// Left out: the seated-occupant preference (PointerHoverTarget is the app's), and the app's order, where a world hit is
// only looked for when no UI is hit: the EventSystem sorts this hit with the UI raycasters' hits, nearest first.
#if !GREENFIELD_PROJECT
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UIDocument = UnityEngine.UIElements.UIDocument;

namespace BS
{
    /// <summary>
    /// The mouse's world hits in SDK Play mode, as the app's pointer finds them: the nearest collider on the UI, Menu and
    /// ClientUI layers within reach. A PhysicsRaycaster, so the EventSystem's pointer events (a seat's hover, a browser on
    /// a mesh) reach what it hits, and <see cref="BSSceneClickDispatcher"/> tells world hits from UI ones.
    /// </summary>
    [AddComponentMenu("")]
    public class BSWorldRaycaster : PhysicsRaycaster
    {
        /// <summary>The app's pointer layers: UI (5), Menu (22) and ClientUI (28).</summary>
        public const int Layers = (1 << 5) | (1 << 22) | (1 << 28);

        /// <summary>The app pointer's reach, m, when the player's pointer range is shorter.</summary>
        public const float MaxDistance = 30f;

        readonly RaycastHit[] _hits = new RaycastHit[32];

        public override void Raycast(PointerEventData eventData, List<RaycastResult> resultAppendList)
        {
            var ray = new Ray();
            int displayIndex = 0;
            float distanceToClipPlane = 0f;
            if (!ComputeRayAndDistance(eventData, ref ray, ref displayIndex, ref distanceToClipPlane))
                return;
            if (!NearestHit(ray, _hits, null, out var nearest))
                return;

            resultAppendList.Add(new RaycastResult
            {
                gameObject = nearest.collider.gameObject,
                module = this,
                distance = nearest.distance,
                worldPosition = nearest.point,
                worldNormal = nearest.normal,
                screenPosition = eventData.position,
                displayIndex = displayIndex,
                index = resultAppendList.Count,
            });
        }

        /// <summary>
        /// The nearest world target along <paramref name="ray"/>, as the app's pointers find it: the mouse here, a hand
        /// in a headset (<see cref="BSXRClickDispatcher"/>). Colliders under <paramref name="ignore"/> (the player's own
        /// rig) don't count.
        /// </summary>
        internal static bool NearestHit(Ray ray, RaycastHit[] buffer, Transform ignore, out RaycastHit nearest)
        {
            int count = Physics.RaycastNonAlloc(ray, buffer, Mathf.Max(MaxDistance, BSPointerRange.DefaultDistance), Layers);
            float bestDistance = float.MaxValue;
            int best = -1;
            for (int i = 0; i < count; i++)
            {
                var hit = buffer[i];
                if (hit.collider == null) continue;
                if (ignore != null && hit.collider.transform.IsChildOf(ignore)) continue;
                if (!BSPointerRange.IsInRange(hit.collider.gameObject, hit.point)) continue;
                // A world UI Toolkit panel's collider: its raycaster declined it (no pickable element there), so the
                // pointer passes through the empty part of the panel.
                if (hit.collider.GetComponentInParent<UIDocument>() != null) continue;
                if (hit.distance >= bestDistance) continue;
                bestDistance = hit.distance;
                best = i;
            }
            nearest = best >= 0 ? buffer[best] : default;
            return best >= 0;
        }
    }
}
#endif
