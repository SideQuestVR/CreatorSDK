using Unity.VisualScripting;
using BS;

namespace BS.VisualScripting
{
    /// <summary>
    /// Fires whenever the match this world is being played in changes: a seat taken or given up, somebody arriving
    /// or dropping out, its status changing. Also once after the world has loaded in a match's room, and with
    /// <c>In Match</c> false when the player is no longer in one or it is over.
    /// </summary>
    /// <remarks>
    /// For a matchmade game (one its creator set up as one on altvr.app). Use <see cref="GetMatch"/> for the seats.
    /// App only: it never fires in SDK Play Mode. Port keys are serialized into saved graphs: never rename them.
    /// </remarks>
    [UnitTitle("On Match Changed")]
    [UnitShortTitle("On Match Changed")]
    [UnitCategory("Events\\BS\\Match")]
    [TypeIcon(typeof(BSObjectId))]
    public class OnMatchChanged : MatchEventUnit
    {
        public override EventHook GetHook(GraphReference reference) => new EventHook(MatchUnitSupport.ChangedHook);
    }

    /// <summary>
    /// Fires when the match starts: every seat taken and everybody here, or its host started it early. The game's
    /// round begins here; before it, players are still arriving in the same room.
    /// </summary>
    [UnitTitle("On Match Started")]
    [UnitShortTitle("On Match Started")]
    [UnitCategory("Events\\BS\\Match")]
    [TypeIcon(typeof(BSObjectId))]
    public class OnMatchStarted : MatchEventUnit
    {
        public override EventHook GetHook(GraphReference reference) => new EventHook(MatchUnitSupport.StartedHook);
    }

    /// <summary>Fires when the match is over: nobody has a seat in it any more (or the local player's seat is gone).</summary>
    [UnitTitle("On Match Ended")]
    [UnitShortTitle("On Match Ended")]
    [UnitCategory("Events\\BS\\Match")]
    [TypeIcon(typeof(BSObjectId))]
    public class OnMatchEnded : MatchEventUnit
    {
        public override EventHook GetHook(GraphReference reference) => new EventHook(MatchUnitSupport.EndedHook);
    }

    /// <summary>The match events' outputs: the match as it is now.</summary>
    public abstract class MatchEventUnit : EventUnit<CustomEventArgs>
    {
        [DoNotSerialize] public ValueOutput inMatch;
        [DoNotSerialize] public ValueOutput status;
        [DoNotSerialize] public ValueOutput playerCount;
        [DoNotSerialize] public ValueOutput acceptedSeats;
        [DoNotSerialize] public ValueOutput openSeats;
        [DoNotSerialize] public ValueOutput isHost;
        [DoNotSerialize] public ValueOutput matchKey;

        protected override bool register => true;

        protected override void Definition()
        {
            base.Definition();
            inMatch = ValueOutput<bool>("In Match");
            status = ValueOutput<string>("Status");
            playerCount = ValueOutput<int>("Player Count");
            acceptedSeats = ValueOutput<int>("Accepted Seats");
            openSeats = ValueOutput<int>("Open Seats");
            isHost = ValueOutput<bool>("Is Host");
            matchKey = ValueOutput<string>("Match Key");
        }

        protected override void AssignArguments(Flow flow, CustomEventArgs eventData)
        {
            flow.SetValue(inMatch, eventData.arguments[0]);
            flow.SetValue(status, eventData.arguments[1]);
            flow.SetValue(playerCount, eventData.arguments[2]);
            flow.SetValue(acceptedSeats, eventData.arguments[3]);
            flow.SetValue(openSeats, eventData.arguments[4]);
            flow.SetValue(isHost, eventData.arguments[5]);
            flow.SetValue(matchKey, eventData.arguments[6]);
        }
    }

    /// <summary>
    /// Fires when a <see cref="StartMatch"/>, <see cref="RequestRematch"/> or <see cref="LeaveMatch"/> is answered:
    /// <c>Op</c> is "start", "rematch" or "leave", and <c>Error</c> says why when <c>Success</c> is false
    /// (<c>not_host</c>, <c>match_started</c>, <c>match_not_started</c>, <c>not_in_match</c>, <c>app_unavailable</c>...).
    /// </summary>
    [UnitTitle("On Match Result")]
    [UnitShortTitle("On Match Result")]
    [UnitCategory("Events\\BS\\Match")]
    [TypeIcon(typeof(BSObjectId))]
    public class OnMatchResult : EventUnit<CustomEventArgs>
    {
        [DoNotSerialize] public ValueOutput op;
        [DoNotSerialize] public ValueOutput success;
        [DoNotSerialize] public ValueOutput error;

        protected override bool register => true;

        public override EventHook GetHook(GraphReference reference) => new EventHook(MatchUnitSupport.ResultHook);

        protected override void Definition()
        {
            base.Definition();
            op = ValueOutput<string>("Op");
            success = ValueOutput<bool>("Success");
            error = ValueOutput<string>("Error");
        }

        protected override void AssignArguments(Flow flow, CustomEventArgs eventData)
        {
            flow.SetValue(op, eventData.arguments[0]);
            flow.SetValue(success, eventData.arguments[1]);
            flow.SetValue(error, eventData.arguments[2]);
        }
    }

    /// <summary>What the match units share: turning the app's events and replies into event-bus events.</summary>
    static class MatchUnitSupport
    {
        internal const string ChangedHook = "OnMatchChanged";
        internal const string StartedHook = "OnMatchStarted";
        internal const string EndedHook = "OnMatchEnded";
        internal const string ResultHook = "OnMatchResult";

        // WorldMatch subscribes at the same point; this follows its cache, after it took the event in.
        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void HookEvents()
        {
            WorldMatch.Changed -= OnChanged;
            WorldMatch.Changed += OnChanged;
        }

        // Main thread (BSHostExtensions guarantees it), which EventBus requires.
        private static void OnChanged(string evt, MatchInfo match)
        {
            string hook = evt == WorldMatch.StartedEvent ? StartedHook
                : evt == WorldMatch.EndedEvent ? EndedHook
                : evt == WorldMatch.ChangedEvent ? ChangedHook
                : null;
            if (hook == null) return;
            // Positional; MatchEventUnit reads them by index.
            EventBus.Trigger(hook, new CustomEventArgs(hook, new object[]
            {
                evt != WorldMatch.EndedEvent && IsInMatch(match),
                match?.status ?? "",
                match?.playerCount ?? 0,
                match?.acceptedSeats ?? 0,
                match?.openSeats ?? 0,
                match != null && match.isHost,
                match?.key ?? "",
            }));
        }

        /// <summary>What <c>In Match</c> says: a match that is over is still read, but the player is not in it.</summary>
        internal static bool IsInMatch(MatchInfo match) => match != null && match.status != WorldMatch.StatusEnded;

        // Positional; OnMatchResult reads them by index. Main thread (BSHostExtensions replies there).
        internal static void Raise(string op, MatchReply reply)
        {
            EventBus.Trigger(ResultHook, new CustomEventArgs(ResultHook, new object[]
            {
                op,
                reply != null && reply.ok,
                reply == null ? "internal_error" : reply.ok ? "" : reply.error ?? "internal_error",
            }));
        }
    }
}
