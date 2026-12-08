using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace BS
{
    /// <summary>
    /// The match this world is being played in, for a matchmade game (a world its creator set up as one on
    /// altvr.app): players come in through matches, each in a room of its own. A match fills its seats in the room
    /// (from the queue, the host's party and invitations, a portal), then starts once every seat is taken and
    /// everyone is there, or when its host starts it early. No new room is made when it starts: a game shows its own
    /// "waiting for players" until <see cref="StartedEvent"/>.
    ///
    /// <para>The app provides this through the "match" host extension (<see cref="BSHostExtensions"/>): events
    /// <see cref="ChangedEvent"/> (any change: a seat taken, somebody arriving or leaving), <see cref="StartedEvent"/>
    /// and <see cref="EndedEvent"/>, each with the match as JSON (<see cref="MatchInfo"/>, or null outside a match
    /// room); and ops for the host to start it early, to ask for a rematch, and to give up the player's seat. Page
    /// scripts reach it as <c>scene.match</c>, <c>scene.On("match-changed" | "match-started" | "match-ended")</c>,
    /// <c>scene.StartMatch()</c>, <c>scene.RequestRematch()</c> and <c>scene.LeaveMatch()</c>. In SDK Play Mode, and in
    /// an app without matches, there is never a match and every op answers <c>app_unavailable</c>.</para>
    /// </summary>
    public static class WorldMatch
    {
        /// <summary>The host extension's name. A contract with the app and the page API: never changes.</summary>
        public const string Extension = "match";

        /// <summary>The match changed (or there is none any more): the match as JSON, or null.</summary>
        public const string ChangedEvent = "changed";
        /// <summary>The match started: everyone seated and there, or its host started it early.</summary>
        public const string StartedEvent = "started";
        /// <summary>The match is over: nobody has a seat any more.</summary>
        public const string EndedEvent = "ended";

        /// <summary><see cref="MatchInfo.status"/> values.</summary>
        public const string StatusLobby = "lobby";
        public const string StatusInProgress = "inProgress";
        public const string StatusEnded = "ended";

        /// <summary><see cref="MatchInfo.kind"/> values.</summary>
        public const string KindMatchmade = "matchmade";
        public const string KindCustom = "custom";
        public const string KindSolo = "solo";

        /// <summary>The match this client is in now, as the app last said; null outside a match room. Main thread.</summary>
        public static MatchInfo Current { get; private set; }

        /// <summary>
        /// For C#: any of the three events, after <see cref="Current"/> took it in (the event name, and the match or
        /// null). Visual Scripting's match events ride this.
        /// </summary>
        public static event Action<string, MatchInfo> Changed;

        /// <summary>
        /// The host starts the match now, with whoever is there (host only, while it is in the lobby). Errors:
        /// <c>not_in_match</c>, <c>not_host</c>, <c>match_started</c>, <c>app_unavailable</c>...
        /// </summary>
        public static void Start(Action<MatchReply> onReply) => Send("start", onReply);

        /// <summary>
        /// Asks for a rematch, once the match has started: a new match in a new room, with this player seated and
        /// taken there; the others are offered a seat in it. Errors: <c>not_in_match</c>, <c>match_not_started</c>...
        /// </summary>
        public static void RequestRematch(Action<MatchReply> onReply) => Send("rematch", onReply);

        /// <summary>Gives up the player's seat at once (leaving the room alone keeps it a couple of minutes).</summary>
        public static void Leave(Action<MatchReply> onReply) => Send("leave", onReply);

        private static void Send(string op, Action<MatchReply> onReply)
        {
            BSHostExtensions.Request(Extension, op, "{}", json =>
            {
                if (onReply == null) return;
                MatchReply reply = null;
                try { reply = JsonConvert.DeserializeObject<MatchReply>(json); }
                catch (JsonException) { }
                onReply(reply ?? new MatchReply { ok = false, error = "internal_error" });
            });
        }

        // BSHostExtensions clears its listeners at SubsystemRegistration, which always runs before this.
        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void HookEvents()
        {
            Current = null;
            BSHostExtensions.Emitted -= OnEmitted;
            BSHostExtensions.Emitted += OnEmitted;
        }

        // Main thread (BSHostExtensions guarantees it).
        private static void OnEmitted(string extension, string evt, string json)
        {
            if (extension != Extension) return;
            MatchInfo match = null;
            try { match = JsonConvert.DeserializeObject<MatchInfo>(json ?? "null"); }
            catch (JsonException) { }
            // As the page does: "changed" comes first and says what is true now. "ended" can carry the match that was left.
            if (evt == ChangedEvent) Current = match;
            Changed?.Invoke(evt, match);
        }
    }

    /// <summary>The "match" host extension's match. Field names are the wire names: never rename them.</summary>
    public class MatchInfo
    {
        /// <summary>The match's id (a UUID): the same on every player's client.</summary>
        public string key;
        /// <summary>"matchmade" (from the queue), "custom" (a lobby a player made) or "solo".</summary>
        public string kind;
        /// <summary>"lobby" (filling), "inProgress" (started) or "ended".</summary>
        public string status;
        /// <summary>The game: the world's id on SideQuest, and its name.</summary>
        public long worldsId;
        public string worldName;
        /// <summary>How many players it is for, and its seats: taken, offered to somebody not yet answering, free.</summary>
        public int playerCount;
        public int acceptedSeats;
        public int pendingSeats;
        public int openSeats;
        /// <summary>Whether the local player hosts it (a custom lobby's maker, or whoever took over).</summary>
        public bool isHost;
        /// <summary>A rematch of an earlier match.</summary>
        public bool isRematch;
        /// <summary>When it started (ISO 8601, UTC), or null in the lobby.</summary>
        public string startedAt;
        /// <summary>Everybody with a seat, the local player included.</summary>
        public List<MatchSeatInfo> seats = new List<MatchSeatInfo>();
    }

    /// <summary>A seat in a <see cref="MatchInfo"/>. Field names are the wire names: never rename them.</summary>
    public class MatchSeatInfo
    {
        /// <summary>The player's uid: the same as their <c>BSUser</c> / page user's uid once they are in the room.</summary>
        public string uid;
        public string name;
        public bool isHost;
        /// <summary>In the match's room now. A player who drops out keeps their seat a couple of minutes.</summary>
        public bool isPresent;
        /// <summary>The local player's own seat.</summary>
        public bool isLocal;
    }

    /// <summary>The "match" host extension's reply to an op. Field names are the wire names.</summary>
    public class MatchReply
    {
        public bool ok;
        /// <summary>When <see cref="ok"/> is false: why (<c>app_unavailable</c>, <c>not_in_match</c>, <c>not_host</c>...).</summary>
        public string error;
        /// <summary>A sentence about <see cref="error"/> for the log; not for showing to players.</summary>
        public string message;
        /// <summary>The match after the op (null when there is none).</summary>
        public JToken match;
    }
}
