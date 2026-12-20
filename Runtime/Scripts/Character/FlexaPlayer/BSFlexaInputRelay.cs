// <mirror source="Assets/Systems/SceneEvents/LocalInputRelay.cs" sha256="f772938604a468acc8e2eeb02823d579b8d3c0da3f10e975eaa1a1e736e73306" mode="port" />
// LocalInputRelay on the SDK's FlexaBody player. Substitutions: the Inspector bindings -> the standard OpenXR bindings its
// Reset seeds, made at start (the component is added at runtime); the scene-wide lookups of ActionsData and
// SettingsInstance -> the player's own; BSScene.Instance() -> BSScene.Current, which makes no scene when there is none
// (releases are also sent as Play ends). Left out: the profiling builds' input playback, and UIInputLock (the app's own
// text fields, which the SDK doesn't have).
#if !GREENFIELD_PROJECT
using System.Collections.Generic;
using SideQuest.FlexaBody;
using UnityEngine;
using UnityEngine.InputSystem;
using CustomEventArgs = Unity.VisualScripting.CustomEventArgs;
using EventBus = Unity.VisualScripting.EventBus;

namespace BS
{
    /// <summary>
    /// Feeds the local player's controller and keyboard input into the SDK's input contract, as the app does, so page
    /// scripts and Visual Scripting can read it:
    /// <list type="bullet">
    ///   <item>the raw XR controller buttons and axes (<c>button-pressed</c> / <c>button-released</c> /
    ///   <c>controller-axis-update</c> / <c>trigger-axis-update</c>, and the On Controller … nodes);</item>
    ///   <item>each hand's grab and trigger as FlexaBody acts on them, from any device (ButtonType.GRAB_ACTION /
    ///   TRIGGER_ACTION), the left mouse button's use of what a 2D hand holds included;</item>
    ///   <item>a gamepad's or touchscreen's simulated controller in 2D;</item>
    ///   <item>keys and mouse buttons (<c>key-press</c> / <c>key-release</c>).</item>
    /// </list>
    /// Nothing is sent before a page is up (<c>BSScene.link</c>).
    /// </summary>
    [AddComponentMenu("")]
    public sealed class BSFlexaInputRelay : MonoBehaviour
    {
        /// <summary>The raw per-hand controller bindings. Buttons fire on press/release; the two axes are polled and sent
        /// on change past <see cref="AxisDeadzone"/>.</summary>
        sealed class HandBindings
        {
            public InputAction trigger;         // Button → ButtonType.TRIGGER
            public InputAction grip;            // Button → ButtonType.GRIP
            public InputAction primary;         // Button → ButtonType.PRIMARY
            public InputAction secondary;       // Button → ButtonType.SECONDARY
            public InputAction thumbstickClick; // Button → ButtonType.THUMBSTICKCLICK
            public InputAction thumbstick;      // Value Vector2 → OnControllerAxisUpdate
            public InputAction triggerAxis;     // Value float   → OnTriggerAxisUpdate

            public void Enable()
            {
                trigger.Enable(); grip.Enable(); primary.Enable(); secondary.Enable();
                thumbstickClick.Enable(); thumbstick.Enable(); triggerAxis.Enable();
            }

            public void Disable()
            {
                trigger.Disable(); grip.Disable(); primary.Disable(); secondary.Disable();
                thumbstickClick.Disable(); thumbstick.Disable(); triggerAxis.Disable();
            }

            public void Dispose()
            {
                trigger.Dispose(); grip.Dispose(); primary.Dispose(); secondary.Dispose();
                thumbstickClick.Dispose(); thumbstick.Dispose(); triggerAxis.Dispose();
            }
        }

        // Minimum change (thumbstick magnitude / trigger delta) before an axis update is sent.
        const float AxisDeadzone = 0.01f;

        readonly HandBindings _left = MakeHand("LeftHand");
        readonly HandBindings _right = MakeHand("RightHand");

        // Last values sent, so axes only broadcast on meaningful change (matches Banter's Controls.cs).
        Vector2 _lastLeftStick, _lastRightStick;
        float _lastLeftTrigger, _lastRightTrigger;
        // Whether each hand's last stick-click PRESS reached the page, so its release is sent (or held back) to match even
        // if the UI claim flips mid-press.
        readonly bool[] _stickClickSent = new bool[2];
        // Keys whose press reached the page and whose release hasn't yet, and the link they went to.
        readonly HashSet<int> _keysSent = new HashSet<int>();
        BSLink _keysLink;

        ActionsData _actions;
        SettingsInstance _settings;

        void Awake()
        {
            // Subscribe button edges once; actions only fire while enabled, so this never double-subscribes.
            WireButtons(_left, HandSide.LEFT);
            WireButtons(_right, HandSide.RIGHT);
            _actions = GetComponentInChildren<ActionsData>(true);
            _settings = GetComponentInChildren<SettingsInstance>(true);
        }

        void OnEnable()
        {
            _left.Enable();
            _right.Enable();
        }

        void OnDisable()
        {
            _left.Disable();
            _right.Disable();
            ReleaseAllKeys();
            ReleaseHandActions();
        }

        void OnDestroy()
        {
            _left.Dispose();
            _right.Dispose();
        }

        // Keys held while the editor loses focus never report their release; release them now.
        void OnApplicationFocus(bool hasFocus)
        {
            if (!hasFocus) ReleaseAllKeys();
        }

        void WireButtons(HandBindings b, HandSide side)
        {
            Bind(b.trigger, ButtonType.TRIGGER, side);
            Bind(b.grip, ButtonType.GRIP, side);
            Bind(b.primary, ButtonType.PRIMARY, side);
            Bind(b.secondary, ButtonType.SECONDARY, side);
            Bind(b.thumbstickClick, ButtonType.THUMBSTICKCLICK, side);
        }

        void Bind(InputAction action, ButtonType button, HandSide side)
        {
            action.started += _ => EmitButton(button, side, pressed: true);
            action.canceled += _ => EmitButton(button, side, pressed: false);
        }

        void Update()
        {
            bool simulated = SimulatedController();
            RelaySimulatedController(simulated);
            if (!simulated)
            {
                PollAxes(_left, HandSide.LEFT, ref _lastLeftStick, ref _lastLeftTrigger);
                PollAxes(_right, HandSide.RIGHT, ref _lastRightStick, ref _lastRightTrigger);
            }
            PollKeyboard();
            PollHandActions();
        }

        // GRAB_ACTION / TRIGGER_ACTION: each hand's grab and trigger as FlexaBody acts on them, from whatever the player is
        // using, on top of the raw controller buttons above. Pressed past half way, let go below HandActionReleaseAt, so a
        // value hovering at half way does not chatter.
        const float HandActionPressAt = 0.5f;
        const float HandActionReleaseAt = 0.35f;
        // [hand, index in HandActionButtons]: held as last sent.
        readonly bool[,] _handActionHeld = new bool[2, 4];
        static readonly ButtonType[] HandActionButtons =
            { ButtonType.GRAB_ACTION, ButtonType.TRIGGER_ACTION, ButtonType.GRIP, ButtonType.TRIGGER };
        // [hand]: the 2D trigger axis as last sent.
        readonly float[] _screenTrigger = new float[2];
        // [hand]: the trigger has been up since something was held, so its next press is sent raw.
        readonly bool[] _rawTriggerReady = new bool[2];

        void PollHandActions()
        {
            var interaction = _actions != null ? _actions.Interaction : null;
            if (interaction == null) return;
            // 2D with something held: also the raw grip and trigger a VR controller would send, so worlds that listen to
            // those work. Only then: an empty-handed 2D player has no controller.
            bool raw = ScreenGrabSystem.HoldingHand >= 0 ||
                       (ScreenGrabSystem.IsClimbing && (interaction.LeftGrab > 0f || interaction.RightGrab > 0f));
            RelayHand(0, interaction.LeftGrab, interaction.LeftTrigger, raw);
            RelayHand(1, interaction.RightGrab, interaction.RightTrigger, raw);
        }

        void RelayHand(int hand, float grab, float trigger, bool raw)
        {
            // A trigger already down at the pickup is not a press on what was picked up.
            if (!raw) _rawTriggerReady[hand] = false;
            else if (trigger < HandActionReleaseAt) _rawTriggerReady[hand] = true;
            float rawTrigger = _rawTriggerReady[hand] ? trigger : 0f;
            RelayHandAction(hand, 2, raw ? grab : 0f);
            RelayHandAction(hand, 3, rawTrigger);
            RelayScreenTriggerAxis(hand, rawTrigger);
            RelayHandAction(hand, 0, grab);
            RelayHandAction(hand, 1, trigger);
        }

        void RelayScreenTriggerAxis(int hand, float value)
        {
            float last = _screenTrigger[hand];
            if (Mathf.Abs(value - last) <= AxisDeadzone && !(value == 0f && last != 0f)) return;
            _screenTrigger[hand] = value;
            EmitTriggerAxis(hand == 0 ? HandSide.LEFT : HandSide.RIGHT, value);
        }

        void RelayHandAction(int hand, int action, float value)
        {
            bool held = _handActionHeld[hand, action];
            bool now = held ? value >= HandActionReleaseAt : value >= HandActionPressAt;
            if (now == held) return;
            _handActionHeld[hand, action] = now;
            EmitButton(HandActionButtons[action], hand == 0 ? HandSide.LEFT : HandSide.RIGHT, now);
        }

        // ── 2D with a gamepad or a touchscreen: FlexaBody's simulated controller as the controller ──────────
        // No VR controller is there, so the raw bindings above read nothing. The sticks, stick clicks and primary /
        // secondary FlexaBody simulates from the pad or the on-screen controls go out as the controller's. Desktop keyboard
        // and mouse is left out: its simulated right stick is the mouse's movement, which would flood worlds with stick
        // events (keys and mouse buttons go out as keys).
        bool _simulatedWasOn;
        Vector2 _simLeftStick, _simRightStick;
        // [hand, 0 primary / 1 secondary / 2 stick click]: held as last sent.
        readonly bool[,] _simHeld = new bool[2, 3];
        static readonly ButtonType[] SimButtons = { ButtonType.PRIMARY, ButtonType.SECONDARY, ButtonType.THUMBSTICKCLICK };

        bool SimulatedController()
        {
            var player = _settings != null ? _settings.PlayerSettings : null;
            if (player == null || player.DeviceMode == PlayerDeviceMode.XR) return false;
            return player.UsingGamepad ||
                   (player.DeviceMode == PlayerDeviceMode.Mobile && player.MobileControlMode == PlayerMobileControlMode.Touchscreen);
        }

        void RelaySimulatedController(bool on)
        {
            if (!on)
            {
                if (!_simulatedWasOn) return;
                _simulatedWasOn = false;
                // Leaving it (a VR controller, keyboard and mouse): let go of what it holds, centre its sticks.
                for (int hand = 0; hand < 2; hand++)
                    for (int b = 0; b < 3; b++)
                        SetSimButton(hand, b, false);
                if (_simLeftStick != Vector2.zero) { _simLeftStick = Vector2.zero; EmitControllerAxis(HandSide.LEFT, 0f, 0f); }
                if (_simRightStick != Vector2.zero) { _simRightStick = Vector2.zero; EmitControllerAxis(HandSide.RIGHT, 0f, 0f); }
                return;
            }
            _simulatedWasOn = true;
            var c = _actions != null ? _actions.Controller : null;
            if (c == null) return;
            RelaySimStick(HandSide.LEFT, c.LeftThumbstick, ref _simLeftStick);
            RelaySimStick(HandSide.RIGHT, c.RightThumbstick, ref _simRightStick);
            SetSimButton(0, 0, c.LeftPrimary);
            SetSimButton(0, 1, c.LeftSecondary);
            SetSimButton(0, 2, c.LeftThumbstickClick);
            SetSimButton(1, 0, c.RightPrimary);
            SetSimButton(1, 1, c.RightSecondary);
            SetSimButton(1, 2, c.RightThumbstickClick);
        }

        void RelaySimStick(HandSide side, Vector2 stick, ref Vector2 last)
        {
            if (UiClaimsStick(side)) return;
            if ((stick - last).sqrMagnitude <= AxisDeadzone * AxisDeadzone && !(stick == Vector2.zero && last != Vector2.zero))
                return;
            last = stick;
            EmitControllerAxis(side, stick.x, stick.y);
        }

        void SetSimButton(int hand, int button, bool down)
        {
            if (_simHeld[hand, button] == down) return;
            _simHeld[hand, button] = down;
            EmitButton(SimButtons[button], hand == 0 ? HandSide.LEFT : HandSide.RIGHT, down);
        }

        // Disabled mid-press: every press sent gets its release.
        void ReleaseHandActions()
        {
            RelaySimulatedController(false);
            for (int hand = 0; hand < 2; hand++)
                RelayHand(hand, 0f, 0f, false);
        }

        void PollKeyboard()
        {
            // A new space's page never saw the old page's presses: start it with nothing held.
            var link = BSScene.Current?.link;
            if (link != _keysLink)
            {
                _keysSent.Clear();
                _keysLink = link;
            }

            var keyboard = Keyboard.current;
            if (keyboard == null)
            {
                ReleaseAllKeys();
                return;
            }
            // A press needs a key that went down this frame, so the keyboard took input this frame; a release needs a key
            // the page holds. With neither there is nothing to send. Same for the mouse below.
            if (_keysSent.Count > 0 || keyboard.wasUpdatedThisFrame)
            {
                foreach (var control in keyboard.allKeys)
                {
                    if (!BSKeyCodeMap.TryMap(control.keyCode, out int keyCode)) continue;
                    bool held = _keysSent.Contains(keyCode);
                    // Release on "no longer pressed" rather than the release edge, so a release the Input System never
                    // reported (device reset, focus change) still reaches the page.
                    if (control.isPressed && !held && control.wasPressedThisFrame) EmitKey(keyCode, pressed: true);
                    else if (!control.isPressed && held) EmitKey(keyCode, pressed: false);
                }
            }

            // The mouse buttons go the same way, as KeyCode.Mouse0 / Mouse1 / Mouse2 (left / right / middle).
            var mouse = Mouse.current;
            if (mouse == null) return;
            if (_keysSent.Count == 0 && !mouse.wasUpdatedThisFrame) return;
            RelayMouseButton(mouse.leftButton, (int)UnityEngine.KeyCode.Mouse0);
            RelayMouseButton(mouse.rightButton, (int)UnityEngine.KeyCode.Mouse1);
            RelayMouseButton(mouse.middleButton, (int)UnityEngine.KeyCode.Mouse2);
        }

        void RelayMouseButton(UnityEngine.InputSystem.Controls.ButtonControl button, int keyCode)
        {
            bool held = _keysSent.Contains(keyCode);
            if (button.isPressed && !held && button.wasPressedThisFrame) EmitKey(keyCode, pressed: true);
            else if (!button.isPressed && held) EmitKey(keyCode, pressed: false);
        }

        void ReleaseAllKeys()
        {
            if (_keysSent.Count == 0) return;
            foreach (int keyCode in new List<int>(_keysSent))
                EmitKey(keyCode, pressed: false);
            _keysSent.Clear();
        }

        // A hand-mounted radial owns a stick while it uses it (ActionsSystem.UiStick*Claim): those aren't world input.
        static bool UiClaimsStickClick(HandSide side)
        {
            int h = side == HandSide.LEFT ? 0 : 1;
            return ActionsSystem.UiStickClickClaim[h] || ActionsSystem.UiStickClaim[h];
        }

        static bool UiClaimsStick(HandSide side) => ActionsSystem.UiStickClaim[side == HandSide.LEFT ? 0 : 1];

        void PollAxes(HandBindings b, HandSide side, ref Vector2 lastStick, ref float lastTrigger)
        {
            if (b.thumbstick.enabled && !UiClaimsStick(side))
            {
                Vector2 v = b.thumbstick.ReadValue<Vector2>();
                // A bare hand's pinch joystick is its thumbstick (no device has it).
                HandIntents hand = BareHands.Active ? BareHands.Of(side == HandSide.LEFT ? 0 : 1) : null;
                if (hand != null && hand.StickActive) v = hand.Stick;
                // Centred is always told: a joystick that dies away must not leave its last small push on.
                if ((v - lastStick).sqrMagnitude > AxisDeadzone * AxisDeadzone || v == Vector2.zero && lastStick != Vector2.zero)
                {
                    lastStick = v;
                    EmitControllerAxis(side, v.x, v.y);
                }
            }

            if (b.triggerAxis.enabled)
            {
                float t = b.triggerAxis.ReadValue<float>();
                if (Mathf.Abs(t - lastTrigger) > AxisDeadzone)
                {
                    lastTrigger = t;
                    EmitTriggerAxis(side, t);
                }
            }
        }

        // ── Emit to both consumers (the page link + the VS EventBus), gated on a live space ──────────

        void EmitButton(ButtonType button, HandSide side, bool pressed)
        {
            if (button == ButtonType.THUMBSTICKCLICK)
            {
                int h = side == HandSide.LEFT ? 0 : 1;
                if (pressed) _stickClickSent[h] = !UiClaimsStickClick(side);
                bool send = _stickClickSent[h];
                if (!pressed) _stickClickSent[h] = false;
                if (!send) return;
            }

            var link = BSScene.Current?.link;
            if (link == null) return; // no live space/page — don't broadcast (and VS graphs aren't loaded)

            if (pressed)
            {
                link.OnButtonPressed(button, side);
                EventBus.Trigger("OnControllerButtonPressed", new CustomEventArgs("", new object[] { (int)button, (int)side }));
            }
            else
            {
                link.OnButtonReleased(button, side);
                EventBus.Trigger("OnControllerButtonReleased", new CustomEventArgs("", new object[] { (int)button, (int)side }));
            }
        }

        void EmitControllerAxis(HandSide side, float x, float y)
        {
            var link = BSScene.Current?.link;
            if (link == null) return;
            link.OnControllerAxisUpdate(side, x, y);
            EventBus.Trigger("OnControllerAxisUpdate", new CustomEventArgs("", new object[] { (int)side, x, y }));
        }

        void EmitTriggerAxis(HandSide side, float value)
        {
            var link = BSScene.Current?.link;
            if (link == null) return;
            link.OnTriggerAxisUpdate(side, value);
            EventBus.Trigger("OnTriggerAxisUpdate", new CustomEventArgs("", new object[] { (int)side, value }));
        }

        // Keyboard is page-only by the existing contract (key-press / key-release; there is no VS key node). The wire value
        // is (int)KeyCode, which the page's BS.KeyCode resolves. A key only counts as held once its press reached a live
        // page, so every release sent matches a press.
        void EmitKey(int keyCode, bool pressed)
        {
            var link = BSScene.Current?.link;
            if (pressed)
            {
                if (link == null) return;
                link.OnKeyPress((UnityEngine.KeyCode)keyCode);
                _keysSent.Add(keyCode);
            }
            else
            {
                _keysSent.Remove(keyCode);
                link?.OnKeyRelease((UnityEngine.KeyCode)keyCode);
            }
        }

        // The standard OpenXR controller paths.
        static HandBindings MakeHand(string hand)
        {
            string dev = "<XRController>{" + hand + "}/";
            return new HandBindings
            {
                trigger = new InputAction(hand + ".trigger", InputActionType.Button, dev + "triggerPressed"),
                grip = new InputAction(hand + ".grip", InputActionType.Button, dev + "gripPressed"),
                primary = new InputAction(hand + ".primary", InputActionType.Button, dev + "primaryButton"),
                secondary = new InputAction(hand + ".secondary", InputActionType.Button, dev + "secondaryButton"),
                thumbstickClick = new InputAction(hand + ".thumbstickClick", InputActionType.Button, dev + "thumbstickClicked"),
                thumbstick = new InputAction(hand + ".thumbstick", InputActionType.Value, dev + "thumbstick"),
                triggerAxis = new InputAction(hand + ".triggerAxis", InputActionType.Value, dev + "trigger"),
            };
        }
    }
}
#endif
