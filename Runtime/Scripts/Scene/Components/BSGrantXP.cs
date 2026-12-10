using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.Events;

namespace BS
{
    /// <summary>
    /// Gives the local player XP for something they did in this world. Set an <b>Event Key</b>, then call
    /// <see cref="Grant"/> from a UnityEvent, a Visual Scripting unit, a page script or your own code.
    ///
    /// <para><b>The world never decides the XP.</b> It sends only the key. An admin binds one or more XP hooks
    /// to the world and writes rules per key; the key goes to every bound hook, and the rules written for it
    /// decide whether it pays, how much, and how often. A world that fires a key with no rule earns nothing,
    /// and a world with no bound hook sends nothing at all. Outside the Altspace app (a creator project, play mode in the editor) nothing listens, so the
    /// call is a no-op and only logs.</para>
    ///
    /// <para><b>Who earns:</b> the player on the client where <see cref="Grant"/> runs. Call it only on the
    /// client of the player who did it; calling it on every client pays everyone present, which is right for
    /// a shared moment and wrong for a personal one.</para>
    ///
    /// <para><b>What can still be earned:</b> <see cref="CanEarn"/> / <see cref="CanEarnKey"/> say whether the next
    /// grant would pay the local player: false once a key's limit is used up (a weekly reward claimed this week, a
    /// once-only reward claimed before) and while the player is at their weekly XP limit
    /// (<see cref="XpLimitReached"/>). <see cref="onStatusChanged"/> fires when that changes. See <see cref="WorldXp"/>.</para>
    /// </summary>
    [AddComponentMenu("BS/Grant XP")]
    public class BSGrantXP : MonoBehaviour
    {
        /// <summary>
        /// What a key may contain. The same rule as the app's own gate, which rejects anything else before a
        /// request is sent; kept here so a creator sees the problem in the Inspector instead of silence at
        /// runtime. The two must stay in step.
        /// </summary>
        static readonly Regex KeyPattern = new Regex("^[a-z0-9_.-]{1,64}$", RegexOptions.Compiled);

        [Tooltip("The key the server rule matches, e.g. basketball_win. Lowercase letters, digits, _ . - (1-64).")]
        [SerializeField] string eventKey = "";

        [Tooltip("Smallest gap between two grants of this key from this component, in seconds. Stops a key " +
                 "fired every frame from flooding; 0 sends every call. The app and the server cap it again.")]
        [SerializeField] float minimumSeconds = 1f;

        [Tooltip("Raised locally after a grant is handed to the app. Not a confirmation of XP: the rule decides that.")]
        public UnityEvent onGranted = new UnityEvent();

        [Tooltip("Raised when what the local player can still earn in this world changes: a reward claimed, a limit " +
                 "refilled, the weekly XP limit reached. Read Can Earn or Can Earn Key then.")]
        public UnityEvent onStatusChanged = new UnityEvent();

        float _lastSentAt = float.NegativeInfinity;

        /// <summary>
        /// True when the next <see cref="Grant"/> would pay the local player XP: a rule pays for <see cref="EventKey"/>,
        /// its limit isn't used up, and the player isn't at their weekly XP limit. False until the app knows, and
        /// always outside the Altspace app.
        /// </summary>
        public bool CanEarn => WorldXp.CanEarn(eventKey);

        /// <summary><see cref="CanEarn"/> for any key.</summary>
        public bool CanEarnKey(string key) => WorldXp.CanEarn(key);

        /// <summary>
        /// "available", "claimed" (used up: until it refills, or for good), "not_yet" (needs more tries, or another hour
        /// or day), "unknown", or "none" when no rule in this world pays for <paramref name="key"/>.
        /// </summary>
        public string GetKeyState(string key) => WorldXp.GetKey(key)?.state ?? WorldXp.StateNone;

        /// <summary>Times <paramref name="key"/> has paid this period (or ever, for a once-only reward); 0 when unknown.</summary>
        public int GetClaimCount(string key) => WorldXp.GetKey(key)?.claimed ?? 0;

        /// <summary>The limit <see cref="GetClaimCount"/> counts against; 0 for none or unknown.</summary>
        public int GetClaimLimit(string key) => WorldXp.GetKey(key)?.limit ?? 0;

        /// <summary>True while the local player is at their weekly XP limit: no grant pays anything until it refills.</summary>
        public bool XpLimitReached => WorldXp.XpLimitReached;

        void OnEnable()
        {
            WorldXp.Changed += OnXpStatus;
            // The status lists only keys the world names: name this one, so CanEarn and onStatusChanged cover it.
            if (KeyIsValid) WorldXp.Watch(eventKey);
        }

        void OnDisable() => WorldXp.Changed -= OnXpStatus;

        void OnXpStatus(XpStatusInfo _) => onStatusChanged.Invoke();

        /// <summary>The key this component grants. Settable from a page script or a Visual Scripting unit.</summary>
        public string EventKey
        {
            get => eventKey;
            set => eventKey = value ?? "";
        }

        /// <summary>Whether <see cref="EventKey"/> is a key the app would accept.</summary>
        public bool KeyIsValid => IsValidKey(eventKey);

        /// <summary>Whether <paramref name="key"/> is a key the app would accept.</summary>
        public static bool IsValidKey(string key) => !string.IsNullOrEmpty(key) && KeyPattern.IsMatch(key);

        /// <summary>
        /// The local player earned <see cref="EventKey"/>. Safe to call from a UnityEvent, a Visual Scripting
        /// unit, a page script or your own code; safe to call when nothing is listening.
        /// </summary>
        public void Grant() => GrantKey(eventKey);

        /// <summary>
        /// The local player earned <paramref name="key"/>, ignoring <see cref="EventKey"/>. For one component
        /// serving several actions. The cooldown is shared with <see cref="Grant"/>.
        /// </summary>
        public void GrantKey(string key)
        {
            if (!isActiveAndEnabled) return;
            if (!IsValidKey(key))
            {
                Debug.LogWarning($"[BSGrantXP] '{key}' on {name} is not a valid event key " +
                                 "(lowercase letters, digits, _ . - and 1-64 characters); nothing sent.", this);
                return;
            }
            if (minimumSeconds > 0f && Time.unscaledTime - _lastSentAt < minimumSeconds) return;
            _lastSentAt = Time.unscaledTime;

            var scene = BSScene.Instance();
            if (scene == null || scene.events == null)
            {
                Debug.Log($"[BSGrantXP] '{key}' fired with no scene to send it to.", this);
                return;
            }
            scene.events.OnGrantXp.Invoke(key);
            onGranted.Invoke();
        }

        void OnValidate()
        {
            if (minimumSeconds < 0f) minimumSeconds = 0f;
            if (!string.IsNullOrEmpty(eventKey) && !IsValidKey(eventKey))
                Debug.LogWarning($"[BSGrantXP] '{eventKey}' on {name} is not a valid event key " +
                                 "(lowercase letters, digits, _ . - and 1-64 characters).", this);
        }
    }
}
