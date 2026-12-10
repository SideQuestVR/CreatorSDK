using Unity.VisualScripting;
using BS;

namespace BS.VisualScripting
{
    /// <summary>
    /// Whether the local player can still earn XP for an event key in this world: false once its limit is used up (a
    /// weekly reward claimed this week, a once-only reward claimed before) and while the player is at their weekly XP
    /// limit. Read when the world loads and again from On XP Status Changed. See <see cref="WorldXp"/>.
    /// The app only reports on keys the world names, and the first read of a key names it: until the answer comes back
    /// (On XP Status Changed fires), Can Earn is false and State "none".
    /// </summary>
    /// <remarks>
    /// App only: in SDK Play Mode nothing answers, so Loaded and Can Earn stay false. Port keys are serialized into
    /// saved graphs: never rename them.
    /// </remarks>
    [UnitTitle("Get XP Status")]
    [UnitShortTitle("Get XP Status")]
    [UnitCategory("BS\\User")]
    [TypeIcon(typeof(BSObjectId))]
    public class GetXpStatus : Unit
    {
        [DoNotSerialize] public ControlInput inputTrigger;
        [DoNotSerialize] public ControlOutput outputTrigger;

        [DoNotSerialize] [PortLabel("Event Key")] public ValueInput eventKey;

        [DoNotSerialize] public ValueOutput canEarn;
        [DoNotSerialize] public ValueOutput state;
        [DoNotSerialize] public ValueOutput xp;
        [DoNotSerialize] public ValueOutput claimed;
        [DoNotSerialize] public ValueOutput limit;
        [DoNotSerialize] public ValueOutput resetsAt;
        [DoNotSerialize] public ValueOutput xpLimitReached;
        [DoNotSerialize] public ValueOutput weeklyLimitResetsAt;
        [DoNotSerialize] public ValueOutput loaded;

        protected override void Definition()
        {
            inputTrigger = ControlInput("", flow =>
            {
                var status = WorldXp.Current;
                var key = WorldXp.GetKey(flow.GetValue<string>(eventKey));
                flow.SetValue(canEarn, key?.canEarn ?? false);
                flow.SetValue(state, key?.state ?? WorldXp.StateNone);
                flow.SetValue(xp, key?.xp ?? 0);
                flow.SetValue(claimed, key?.claimed ?? 0);
                flow.SetValue(limit, key?.limit ?? 0);
                flow.SetValue(resetsAt, key?.resetsAt ?? "");
                flow.SetValue(xpLimitReached, status != null && status.xpLimitReached);
                flow.SetValue(weeklyLimitResetsAt, status?.weeklyLimit?.resetsAt ?? "");
                flow.SetValue(loaded, status != null && status.loaded);
                return outputTrigger;
            });
            outputTrigger = ControlOutput("");
            eventKey = ValueInput("Event Key", "");
            canEarn = ValueOutput<bool>("Can Earn");
            state = ValueOutput<string>("State");
            xp = ValueOutput<int>("XP");
            claimed = ValueOutput<int>("Claimed");
            limit = ValueOutput<int>("Limit");
            resetsAt = ValueOutput<string>("Resets At");
            xpLimitReached = ValueOutput<bool>("XP Limit Reached");
            weeklyLimitResetsAt = ValueOutput<string>("Weekly Limit Resets At");
            loaded = ValueOutput<bool>("Loaded");
            Requirement(eventKey, inputTrigger);
            Succession(inputTrigger, outputTrigger);
        }
    }

    /// <summary>
    /// Fires when what the local player can still earn in this world changes: the status first read after the world
    /// loads, a reward claimed, a limit refilling, the weekly XP limit reached or refilled. Follow with Get XP Status.
    /// </summary>
    /// <remarks>App only: it never fires in SDK Play Mode. Port keys are serialized into saved graphs: never rename them.</remarks>
    [UnitTitle("On XP Status Changed")]
    [UnitShortTitle("On XP Status Changed")]
    [UnitCategory("Events\\BS\\User")]
    [TypeIcon(typeof(BSObjectId))]
    public class OnXpStatusChanged : EventUnit<CustomEventArgs>
    {
        internal const string Hook = "OnXpStatusChanged";

        [DoNotSerialize] public ValueOutput loaded;
        [DoNotSerialize] public ValueOutput xpLimitReached;

        protected override bool register => true;

        public override EventHook GetHook(GraphReference reference) => new EventHook(Hook);

        protected override void Definition()
        {
            base.Definition();
            loaded = ValueOutput<bool>("Loaded");
            xpLimitReached = ValueOutput<bool>("XP Limit Reached");
        }

        protected override void AssignArguments(Flow flow, CustomEventArgs eventData)
        {
            flow.SetValue(loaded, eventData.arguments[0]);
            flow.SetValue(xpLimitReached, eventData.arguments[1]);
        }

        // WorldXp subscribes at the same point; this follows its cache, after it took the status in.
        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void HookEvents()
        {
            WorldXp.Changed -= OnChanged;
            WorldXp.Changed += OnChanged;
        }

        // Main thread (BSHostExtensions guarantees it), which EventBus requires. Positional; AssignArguments reads by index.
        private static void OnChanged(XpStatusInfo status)
            => EventBus.Trigger(Hook, new CustomEventArgs(Hook, new object[] { status != null && status.loaded, status != null && status.xpLimitReached }));
    }
}
