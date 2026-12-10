using System;
using System.Collections.Generic;
using Newtonsoft.Json;

namespace BS
{
    /// <summary>
    /// What the local player can still earn in this world: for each event key a rule pays for, whether the next grant
    /// of it would pay (<see cref="XpKeyInfo.canEarn"/>), how often it has paid and when a used-up limit refills; and
    /// whether the player has reached their weekly XP limit, when no grant pays anything until the week ends.
    ///
    /// <para>Read only, and only about the local player: a world can't see anyone else's. The app provides it through
    /// the "xp" host extension (<see cref="BSHostExtensions"/>): the event <see cref="StatusEvent"/> with the status
    /// as JSON (<see cref="XpStatusInfo"/>) whenever it changes, and the op <see cref="StatusOp"/> that answers it.
    /// Page scripts reach it as <c>scene.HostExtension("xp", "status")</c> and the <c>host-ext</c> event; Visual
    /// Scripting as Get XP Status and On XP Status Changed; C# and UnityEvents through <see cref="BSGrantXP"/>.</para>
    ///
    /// <para>Only keys the world names are in the status: the server never lists a world's keys, so the app asks it about
    /// each key the world names (which rules a grant of it reaches) and the key joins the status once it knows. A key
    /// is named by granting it, by <see cref="Watch"/>, by asking about it with <see cref="GetKey"/> or
    /// <see cref="CanEarn"/> (the first time, the answer is null until <see cref="Changed"/> brings the key), and by
    /// every enabled <see cref="BSGrantXP"/> for its own key.</para>
    ///
    /// <para>The app counts a grant at once, then confirms with the server, which pays out about once a minute. Until
    /// the app has read the status (<see cref="XpStatusInfo.loaded"/>), for a signed-out visitor, in SDK Play Mode and
    /// in an app without it, nothing can be earned as far as this says: <see cref="CanEarn"/> is false.</para>
    /// </summary>
    public static class WorldXp
    {
        /// <summary>The host extension's name. A contract with the app and the page API: never changes.</summary>
        public const string Extension = "xp";
        /// <summary>The status changed: the status as JSON.</summary>
        public const string StatusEvent = "status";
        /// <summary>Answers <c>{ok: true, ...status}</c>.</summary>
        public const string StatusOp = "status";

        /// <summary><see cref="XpKeyInfo.state"/> values.</summary>
        public const string StateAvailable = "available";
        public const string StateClaimed = "claimed";
        public const string StateNotYet = "not_yet";
        public const string StateUnknown = "unknown";
        public const string StateNone = "none";

        /// <summary>The status as the app last said; null until it has. Main thread.</summary>
        public static XpStatusInfo Current { get; private set; }

        /// <summary>For C#: the status changed, after <see cref="Current"/> took it in. Visual Scripting's event rides this.</summary>
        public static event Action<XpStatusInfo> Changed;

        /// <summary>True when the next grant of <paramref name="key"/> would pay the local player XP.</summary>
        public static bool CanEarn(string key) => GetKey(key)?.canEarn ?? false;

        /// <summary>
        /// The standing on one key (state "none" when no rule in this world pays for it); null until the app has
        /// reported on the key. The first ask names the key to the app, and <see cref="Changed"/> follows with it.
        /// </summary>
        public static XpKeyInfo GetKey(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            var keys = Current?.keys;
            if (keys != null && keys.TryGetValue(key, out var info)) return info;
            AskOnce(key);
            return null;
        }

        /// <summary>
        /// Names <paramref name="keys"/> to the app, so the status reports on them from now on (<see cref="Changed"/>
        /// follows). Keys must be valid event keys; others are ignored.
        /// </summary>
        public static void Watch(params string[] keys) => Ask(keys, null);

        /// <summary>True while the player's weekly XP limit (or another global XP cap) is reached: no grant pays until it refills.</summary>
        public static bool XpLimitReached => Current != null && Current.xpLimitReached;

        /// <summary>Asks the app for the status now (it is pushed on every change anyway). The reply is null when there is none.</summary>
        public static void Refresh(Action<XpStatusInfo> onReply) => Ask(null, onReply);

        // Keys already asked about by GetKey, for the world the status was about then: asked once per world visit.
        private static readonly HashSet<string> _asked = new HashSet<string>();
        private static long? _askedWorld;

        private static void AskOnce(string key)
        {
            var world = Current?.worldsId;
            if (world != _askedWorld)
            {
                _asked.Clear();
                _askedWorld = world;
            }
            if (BSGrantXP.IsValidKey(key) && _asked.Add(key)) Ask(new[] { key }, null);
        }

        private static void Ask(IEnumerable<string> keys, Action<XpStatusInfo> onReply)
        {
            var named = new List<string>();
            if (keys != null)
                foreach (var k in keys)
                    if (BSGrantXP.IsValidKey(k) && !named.Contains(k)) named.Add(k);
            if (keys != null && named.Count == 0 && onReply == null) return;
            var body = JsonConvert.SerializeObject(new Dictionary<string, object> { ["keys"] = named });
            BSHostExtensions.Request(Extension, StatusOp, body, json =>
            {
                XpStatusInfo status = null;
                try
                {
                    // The status itself is read as an XpStatusInfo, so it compares equal to the same status pushed as an event.
                    var reply = JsonConvert.DeserializeObject<XpStatusReply>(json);
                    if (reply != null && reply.ok) status = JsonConvert.DeserializeObject<XpStatusInfo>(json);
                }
                catch (JsonException) { }
                if (status != null) Take(status);
                onReply?.Invoke(status);
            });
        }

        // BSHostExtensions clears its listeners at SubsystemRegistration, which always runs before this.
        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void HookEvents()
        {
            Current = null;
            _currentJson = null;
            _asked.Clear();
            _askedWorld = null;
            BSHostExtensions.Emitted -= OnEmitted;
            BSHostExtensions.Emitted += OnEmitted;
        }

        // Main thread (BSHostExtensions guarantees it).
        private static void OnEmitted(string extension, string evt, string json)
        {
            if (extension != Extension || evt != StatusEvent) return;
            XpStatusInfo status = null;
            try { status = JsonConvert.DeserializeObject<XpStatusInfo>(json ?? "null"); }
            catch (JsonException) { }
            Take(status);
        }

        private static string _currentJson;

        private static void Take(XpStatusInfo status)
        {
            var json = status != null ? JsonConvert.SerializeObject(status) : null;
            // Another world, or the same one read afresh (a return visit, a reload, a sign-in): the app has forgotten
            // the keys named before, so GetKey names them again.
            var isNewVisit = status?.worldsId != Current?.worldsId || (status?.loaded ?? false) != (Current?.loaded ?? false);
            if (isNewVisit)
            {
                _asked.Clear();
                _askedWorld = status?.worldsId;
            }
            Current = status;
            // Only a change is news: a Refresh that finds the same status raises nothing.
            if (json == _currentJson) return;
            _currentJson = json;
            var handlers = Changed;
            if (handlers == null) return;
            // One listener that throws must not keep the status from the others (Visual Scripting's event among them).
            foreach (Action<XpStatusInfo> handler in handlers.GetInvocationList())
            {
                try { handler(status); }
                catch (Exception e) { UnityEngine.Debug.LogException(e); }
            }
        }

        private sealed class XpStatusReply
        {
            public bool ok;
        }
    }

    /// <summary>The "xp" host extension's status. Field names are the wire names: never rename them.</summary>
    public class XpStatusInfo
    {
        /// <summary>False for a signed-out visitor, who earns no XP.</summary>
        public bool signedIn;
        /// <summary>True once the app has read the player's standing in this world.</summary>
        public bool loaded;
        /// <summary>The world's id on altvr.app; null outside a listed world.</summary>
        public long? worldsId;
        /// <summary>True while a global XP cap (the weekly XP limit) is reached: every grant pays nothing until it refills.</summary>
        public bool xpLimitReached;
        /// <summary>The weekly XP limit and where the player stands; null when unknown.</summary>
        public XpWeeklyLimit weeklyLimit;
        /// <summary>One entry per event key the world has named (granted or asked about), once the app has looked it up; "none" when no rule pays for it.</summary>
        public Dictionary<string, XpKeyInfo> keys;
    }

    /// <summary>The player's weekly XP limit: one counter across everything that pays XP, worlds and SideQuest alike.</summary>
    public class XpWeeklyLimit
    {
        public bool reached;
        /// <summary>XP earned this week.</summary>
        public long earned;
        /// <summary>The most XP anyone can earn in a week.</summary>
        public long max;
        public long remaining;
        /// <summary>When the week ends and the limit refills (ISO 8601, UTC).</summary>
        public string resetsAt;
    }

    /// <summary>Where the player stands on one event key.</summary>
    public class XpKeyInfo
    {
        /// <summary>"available", "claimed" (used up, until resetsAt or for good), "not_yet" (needs more tries, or another hour or day) or "unknown".</summary>
        public string state;
        /// <summary>The one to act on: the next grant of the key pays, and no XP limit swallows it.</summary>
        public bool canEarn;
        /// <summary>XP the next grant pays, before the weekly XP limit.</summary>
        public int xp;
        /// <summary>Times it has paid this period (or ever, for a once-only reward).</summary>
        public int claimed;
        /// <summary>The limit <see cref="claimed"/> counts against; null for none.</summary>
        public int? limit;
        /// <summary>When a claimed key pays again (ISO 8601, UTC); null when it isn't claimed, or is claimed for good.</summary>
        public string resetsAt;
        /// <summary>When the current period (day, week...) ends (ISO 8601, UTC); null without one.</summary>
        public string periodEndsAt;
    }
}
