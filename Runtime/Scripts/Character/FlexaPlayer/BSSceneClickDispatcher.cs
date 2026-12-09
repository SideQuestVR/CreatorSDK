// <mirror source="Packages/com.sidequest.greenfield.ui/Runtime/Pointers/BanterSceneClickDispatcher.cs" sha256="989a7090567281fb0edd889cf9ce98aeefa42841bb053d1ff180098874024507" mode="port" />
// BanterSceneClickDispatcher for the mouse in SDK Play mode, fed by Unity's stock InputSystemUIInputModule instead of the
// app's XRPointerInputModule. Substitutions:
//   PointerClicked        -> the left button let go after a press, with the module's last raycast for the mouse
//                            (GetLastRaycastResult) on something
//   PointerOverUIChanged  -> that raycast's module, tested as XRPointerInputModule.UpdateOverUI tests it, on a change
//   PointerHoverUpdated   -> that raycast, every frame
//   IsScreenPointer, SideOf -> always the mouse, as the right hand (pointer id -1, as MousePointerProvider's)
//   BSScene.Instance()    -> BSScene.Current, which makes no scene when there is none (this also runs as Play ends)
// Left out: the app module's drag rule (a press that became a drag is no click), which the stock module keeps to itself.
#if !GREENFIELD_PROJECT
using SideQuest.FlexaBody;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;

namespace BS
{
    /// <summary>
    /// Turns mouse clicks on world colliders into <see cref="BSScene.Click"/> (a seat's click to sit, a page's click
    /// events) and a 2D pickup (<see cref="ScreenGrabSystem.RequestPickupAt"/>). Canvases and UI Toolkit handle their own
    /// clicks through the EventSystem. Also tells the scene when the mouse moves onto or off UI, and which object it is
    /// on. The world hits come from <see cref="BSWorldRaycaster"/>.
    /// </summary>
    [AddComponentMenu("")]
    public class BSSceneClickDispatcher : MonoBehaviour
    {
        // The app's mouse pointer id (MousePointerProvider.PointerId).
        const int MousePointerId = -1;

        bool _overUI;
        bool _pressed;

        // After the EventSystem's Update has raycast this frame.
        void LateUpdate()
        {
            var mouse = Mouse.current;
            var eventSystem = EventSystem.current;
            var module = eventSystem != null ? eventSystem.currentInputModule as InputSystemUIInputModule : null;
            if (mouse == null || module == null)
            {
                EndPointing();
                return;
            }

            var hit = module.GetLastRaycastResult(mouse.deviceId);
            // Only UI raycasters' hits are UI: the world's come from a PhysicsRaycaster.
            HandleOverUI(hit.gameObject != null && hit.module != null && !(hit.module is PhysicsRaycaster));
            HandleHover(hit);

            if (mouse.leftButton.wasPressedThisFrame)
                _pressed = true;
            if (mouse.leftButton.wasReleasedThisFrame)
            {
                if (_pressed && hit.gameObject != null)
                    HandleClick(hit);
                _pressed = false;
            }
        }

        // The mouse stops pointing (2D ends, Play ends): nothing is under it any more.
        void OnDisable() => EndPointing();

        void EndPointing()
        {
            _pressed = false;
            HandleOverUI(false);
            BSScene.ReportPointerHover(MousePointerId, HandSide.RIGHT, null, default, default);
        }

        static void HandleClick(RaycastResult hit)
        {
            if (!IsWorldHit(hit))
                return;
            // A 2D click on something grabbable picks it up too (the world still gets the click).
            ScreenGrabSystem.RequestPickupAt(hit.worldPosition);
            BSScene.Current?.Click(hit.gameObject, hit.worldPosition, hit.worldNormal);
        }

        void HandleOverUI(bool overUI)
        {
            if (_overUI == overUI)
                return;
            _overUI = overUI;
            ScreenGrabSystem.PointerOverUI = overUI;
            BSScene.Current?.PointerOverUI(HandSide.RIGHT, overUI);
        }

        // The world's pointer enter / move / exit go to exactly what a click would go to.
        static void HandleHover(RaycastResult hit)
        {
            BSScene.ReportPointerHover(MousePointerId, HandSide.RIGHT,
                IsWorldHit(hit) ? hit.gameObject : null, hit.worldPosition, hit.worldNormal);
        }

        // Only physics hits go to BSScene: canvases and UI Toolkit dispatch their own clicks.
        static bool IsWorldHit(RaycastResult hit)
        {
            return hit.gameObject != null &&
                !(hit.module is UnityEngine.UI.GraphicRaycaster ||
                  hit.module is UnityEngine.UIElements.PanelRaycaster ||
                  hit.module is UnityEngine.UIElements.WorldDocumentRaycaster);
        }
    }
}
#endif
