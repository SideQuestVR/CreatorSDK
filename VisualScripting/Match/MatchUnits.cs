using System.Collections.Generic;
using Unity.VisualScripting;
using BS;

namespace BS.VisualScripting
{
    /// <summary>
    /// The match this world is being played in, as the app last said: its status, its seats and who is here.
    /// </summary>
    /// <remarks>
    /// <c>In Match</c> is false outside a match's room (and always in SDK Play Mode), and once the match is over.
    /// <c>Status</c> is <c>lobby</c> (filling), <c>inProgress</c> or <c>ended</c>; <c>Kind</c> is <c>matchmade</c>, <c>custom</c> or <c>solo</c>.
    /// <c>Player Uids</c> lists everybody with a seat, and <c>Present Uids</c> those in the room now: the same uids as
    /// the scene's users. Port keys are serialized into saved graphs: never rename them.
    /// </remarks>
    [UnitTitle("Get Match")]
    [UnitShortTitle("Get Match")]
    [UnitCategory("BS\\Match")]
    [TypeIcon(typeof(BSObjectId))]
    public class GetMatch : Unit
    {
        [DoNotSerialize] public ControlInput inputTrigger;
        [DoNotSerialize] public ControlOutput outputTrigger;

        [DoNotSerialize] public ValueOutput inMatch;
        [DoNotSerialize] public ValueOutput matchKey;
        [DoNotSerialize] public ValueOutput status;
        [DoNotSerialize] public ValueOutput kind;
        [DoNotSerialize] public ValueOutput playerCount;
        [DoNotSerialize] public ValueOutput acceptedSeats;
        [DoNotSerialize] public ValueOutput openSeats;
        [DoNotSerialize] public ValueOutput isHost;
        [DoNotSerialize] public ValueOutput playerUids;
        [DoNotSerialize] public ValueOutput presentUids;
        [DoNotSerialize] public ValueOutput hostUid;

        protected override void Definition()
        {
            inputTrigger = ControlInput("", flow =>
            {
                var m = WorldMatch.Current;
                var players = new List<string>();
                var present = new List<string>();
                string host = "";
                if (m?.seats != null)
                    foreach (var seat in m.seats)
                    {
                        if (seat == null) continue;
                        players.Add(seat.uid ?? "");
                        if (seat.isPresent) present.Add(seat.uid ?? "");
                        if (seat.isHost) host = seat.uid ?? "";
                    }
                flow.SetValue(inMatch, MatchUnitSupport.IsInMatch(m));
                flow.SetValue(matchKey, m?.key ?? "");
                flow.SetValue(status, m?.status ?? "");
                flow.SetValue(kind, m?.kind ?? "");
                flow.SetValue(playerCount, m?.playerCount ?? 0);
                flow.SetValue(acceptedSeats, m?.acceptedSeats ?? 0);
                flow.SetValue(openSeats, m?.openSeats ?? 0);
                flow.SetValue(isHost, m != null && m.isHost);
                flow.SetValue(playerUids, players);
                flow.SetValue(presentUids, present);
                flow.SetValue(hostUid, host);
                return outputTrigger;
            });
            outputTrigger = ControlOutput("");

            inMatch = ValueOutput<bool>("In Match");
            matchKey = ValueOutput<string>("Match Key");
            status = ValueOutput<string>("Status");
            kind = ValueOutput<string>("Kind");
            playerCount = ValueOutput<int>("Player Count");
            acceptedSeats = ValueOutput<int>("Accepted Seats");
            openSeats = ValueOutput<int>("Open Seats");
            isHost = ValueOutput<bool>("Is Host");
            playerUids = ValueOutput<List<string>>("Player Uids");
            presentUids = ValueOutput<List<string>>("Present Uids");
            hostUid = ValueOutput<string>("Host Uid");

            Succession(inputTrigger, outputTrigger);
            Assignment(inputTrigger, inMatch);
            Assignment(inputTrigger, matchKey);
            Assignment(inputTrigger, status);
            Assignment(inputTrigger, kind);
            Assignment(inputTrigger, playerCount);
            Assignment(inputTrigger, acceptedSeats);
            Assignment(inputTrigger, openSeats);
            Assignment(inputTrigger, isHost);
            Assignment(inputTrigger, playerUids);
            Assignment(inputTrigger, presentUids);
            Assignment(inputTrigger, hostUid);
        }
    }

    /// <summary>The host starts the match now, with whoever is here. The answer arrives on <see cref="OnMatchResult"/>.</summary>
    [UnitTitle("Start Match")]
    [UnitShortTitle("Start Match")]
    [UnitCategory("BS\\Match")]
    [TypeIcon(typeof(BSObjectId))]
    public class StartMatch : Unit
    {
        [DoNotSerialize] public ControlInput inputTrigger;
        [DoNotSerialize] public ControlOutput outputTrigger;

        protected override void Definition()
        {
            inputTrigger = ControlInput("", flow =>
            {
                WorldMatch.Start(reply => MatchUnitSupport.Raise("start", reply));
                return outputTrigger;
            });
            outputTrigger = ControlOutput("");
            Succession(inputTrigger, outputTrigger);
        }
    }

    /// <summary>
    /// Asks for a rematch once the match has started: a new match in a new room, which the local player is taken to
    /// (the world reloads); the others are offered a seat. The answer arrives on <see cref="OnMatchResult"/>.
    /// </summary>
    [UnitTitle("Request Rematch")]
    [UnitShortTitle("Request Rematch")]
    [UnitCategory("BS\\Match")]
    [TypeIcon(typeof(BSObjectId))]
    public class RequestRematch : Unit
    {
        [DoNotSerialize] public ControlInput inputTrigger;
        [DoNotSerialize] public ControlOutput outputTrigger;

        protected override void Definition()
        {
            inputTrigger = ControlInput("", flow =>
            {
                WorldMatch.RequestRematch(reply => MatchUnitSupport.Raise("rematch", reply));
                return outputTrigger;
            });
            outputTrigger = ControlOutput("");
            Succession(inputTrigger, outputTrigger);
        }
    }

    /// <summary>Gives up the local player's seat now. The answer arrives on <see cref="OnMatchResult"/>.</summary>
    [UnitTitle("Leave Match")]
    [UnitShortTitle("Leave Match")]
    [UnitCategory("BS\\Match")]
    [TypeIcon(typeof(BSObjectId))]
    public class LeaveMatch : Unit
    {
        [DoNotSerialize] public ControlInput inputTrigger;
        [DoNotSerialize] public ControlOutput outputTrigger;

        protected override void Definition()
        {
            inputTrigger = ControlInput("", flow =>
            {
                WorldMatch.Leave(reply => MatchUnitSupport.Raise("leave", reply));
                return outputTrigger;
            });
            outputTrigger = ControlOutput("");
            Succession(inputTrigger, outputTrigger);
        }
    }
}
