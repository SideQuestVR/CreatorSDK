// <mirror source="Packages/com.sidequest.greenfield.ui/Runtime/Pointers/XRPointerProvider.cs" sha256="2e6da2540ca3e2600735be81808a301e5b8d2124e16b7ee68cf44ed6607394d6" mode="port" />
// <mirror source="Packages/com.sidequest.greenfield.ui/Runtime/Pointers/XRPointerInputModule.cs" sha256="bb39d1334c3f4f8c686deb98f4a8006f381719ad7131430e5bc82d5259f95469" mode="port" />
// <mirror source="Packages/com.sidequest.greenfield.ui/Runtime/Pointers/BanterSceneClickDispatcher.cs" sha256="989a7090567281fb0edd889cf9ce98aeefa42841bb053d1ff180098874024507" mode="port" />
// The app's controller pointers on world objects, for the SDK's Play-mode player in a headset:
//   XRPointerProvider          -> each hand's ray (FlexaBody's UI line's last segment when the line hits something, else
//                                 straight out of the hand) and trigger (down past 0.5, up again under 0.35)
//   XRPointerInputModule       -> what a hand points at (its physics fallback, BSWorldRaycaster.NearestHit, the player's own
//                                 colliders skipped), and letting go of a press clicks what the hand points at then
//   BanterSceneClickDispatcher -> the click to BSScene.Click, the hover to BSScene.ReportPointerHover (pointer 1 the left
//                                 hand, 2 the right, as the app numbers them)
// Left out: canvases and UI Toolkit panels (the app's module tries them first, and a click aimed at one is not the world's),
// On Pointer Over UI for the hands, bare-hand pinches, the radial hand switch (both hands point), the preference for a
// seated player over their seat, haptics and the drag rule.
#if !GREENFIELD_PROJECT
using SideQuest.FlexaBody;
using UnityEngine;

namespace BS
{
    /// <summary>
    /// In a headset, each hand's trigger clicks the world collider it points at, as the app's controllers do: a seat
    /// sits the player, a page or a graph hears On Click, pointer enter and exit follow the hand.
    /// <see cref="BSSceneClickDispatcher"/> is the mouse's counterpart on desktop.
    /// </summary>
    [AddComponentMenu("")]
    public class BSXRClickDispatcher : MonoBehaviour
    {
        /// <summary>The trigger is down past this (XRPointerProvider's press threshold).</summary>
        internal const float PressThreshold = 0.5f;
        /// <summary>Once down, it stays down until it falls under this, so a finger resting on it doesn't chatter.</summary>
        internal const float ReleaseThreshold = 0.35f;

        BSFlexaPlayer _player;
        UILineSystem _lines;
        InputData _input;
        readonly bool[] _down = new bool[2];
        readonly bool[] _pressed = new bool[2];
        readonly RaycastHit[] _hits = new RaycastHit[32];

        static int PointerId(int hand) => hand + 1;
        static HandSide SideOf(int hand) => hand == 0 ? HandSide.LEFT : HandSide.RIGHT;

        void Start()
        {
            _player = GetComponent<BSFlexaPlayer>();
            _lines = GetComponentInChildren<UILineSystem>(true);
            _input = GetComponentInChildren<InputData>(true);
        }

        // After FlexaBody has posed the hands and cast their lines this frame.
        void LateUpdate()
        {
            for (int hand = 0; hand < 2; hand++)
                Step(hand, Trigger(hand), TryGetRay(hand, out var ray) ? ray : (Ray?)null);
        }

        // The headset is off or Play is ending: nothing is under the hands any more.
        void OnDisable()
        {
            for (int hand = 0; hand < 2; hand++)
            {
                _pressed[hand] = false;
                BSScene.ReportPointerHover(PointerId(hand), SideOf(hand), null, default, default);
            }
        }

        /// <summary>
        /// One hand's frame: <paramref name="ray"/> is where it points (null: it doesn't point now, which cancels a press),
        /// <paramref name="trigger"/> its trigger, 0 to 1. A press is the trigger going down; letting it go clicks what the
        /// hand points at then.
        /// </summary>
        internal void Step(int hand, float trigger, Ray? ray)
        {
            RaycastHit hit = default;
            var ignore = _player != null ? _player.transform : transform;
            var target = ray.HasValue && BSWorldRaycaster.NearestHit(ray.Value, _hits, ignore, out hit) ? hit.collider.gameObject : null;
            BSScene.ReportPointerHover(PointerId(hand), SideOf(hand), target, hit.point, hit.normal);

            bool wasDown = _down[hand];
            bool down = wasDown ? trigger > ReleaseThreshold : trigger > PressThreshold;
            _down[hand] = down;
            if (!ray.HasValue)
            {
                _pressed[hand] = false;
                return;
            }
            if (down && !wasDown)
            {
                _pressed[hand] = true;
            }
            else if (!down && wasDown)
            {
                if (_pressed[hand] && target != null)
                    BSScene.Current?.Click(target, hit.point, hit.normal);
                _pressed[hand] = false;
            }
        }

        float Trigger(int hand)
        {
            if (_input == null) return 0f;
            return hand == 0 ? _input.LeftController.Trigger : _input.RightController.Trigger;
        }

        bool TryGetRay(int hand, out Ray ray)
        {
            // The line's last segment when it reaches something: it starts past the hand's own fingers.
            if (_lines != null && _lines.isActiveAndEnabled && _lines.HasHit(hand))
            {
                ray = _lines.Raycast(hand);
                return true;
            }
            // Otherwise straight out of the hand, from the pose it is drawn at (the transform, not the body's).
            var hands = _player != null && _player.Hands != null ? _player.Hands.PhysHands : null;
            var body = hands != null && hands.Length > hand && hands[hand] != null ? hands[hand].RB : null;
            if (body == null)
            {
                ray = default;
                return false;
            }
            ray = new Ray(body.transform.position, body.transform.forward);
            return true;
        }
    }
}
#endif
