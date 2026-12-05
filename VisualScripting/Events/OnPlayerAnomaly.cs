using Unity.VisualScripting;
using UnityEngine;
using BS;

namespace BS.VisualScripting
{
    /// <summary>
    /// Fires when a player moved in a way the world's settings don't allow, with a BS Movement Watch in the world (see
    /// Settings > Anti-cheat in the docs). Source is "self" when the player's own app noticed, "seen" when other
    /// players' apps did; Seen By is how many apps saw it. The app punishes nobody: what a report is worth is the
    /// world's choice.
    /// </summary>
    [UnitTitle("On Player Anomaly")]
    [UnitShortTitle("Player Anomaly")]
    [UnitCategory("Events\\BS\\User")]
    [TypeIcon(typeof(BSObjectId))]
    public class OnPlayerAnomaly : EventUnit<CustomEventArgs>
    {
        [DoNotSerialize] public ValueOutput user;
        [DoNotSerialize] public ValueOutput kind;
        [DoNotSerialize] public ValueOutput value;
        [DoNotSerialize] public ValueOutput limit;
        [DoNotSerialize] public ValueOutput seconds;
        [DoNotSerialize] public ValueOutput source;
        [DoNotSerialize] public ValueOutput seenBy;

        protected override bool register => true;

        public override EventHook GetHook(GraphReference reference)
        {
            return new EventHook("OnPlayerAnomaly");
        }

        protected override void Definition()
        {
            base.Definition();
            user = ValueOutput<UserData>("User");
            kind = ValueOutput<string>("Kind");
            value = ValueOutput<float>("Value");
            limit = ValueOutput<float>("Limit");
            seconds = ValueOutput<float>("Seconds");
            source = ValueOutput<string>("Source");
            seenBy = ValueOutput<int>("Seen By");
        }

        protected override bool ShouldTrigger(Flow flow, CustomEventArgs data)
        {
            return data.arguments != null && data.arguments.Length >= 7;
        }

        protected override void AssignArguments(Flow flow, CustomEventArgs data)
        {
            flow.SetValue(user, data.arguments[0]);
            flow.SetValue(kind, data.arguments[1]);
            flow.SetValue(value, data.arguments[2]);
            flow.SetValue(limit, data.arguments[3]);
            flow.SetValue(seconds, data.arguments[4]);
            flow.SetValue(source, data.arguments[5]);
            flow.SetValue(seenBy, data.arguments[6]);
        }
    }
}
