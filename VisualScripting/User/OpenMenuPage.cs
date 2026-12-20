using Unity.VisualScripting;
using BS;

namespace BS.VisualScripting
{
    // The app's own pages for a group, a world and an event, shown to the local player (BSScene.OpenGroup, OpenWorld,
    // OpenEvent). The app shows one only just after the player clicks something in the world: call these from a click.
    // Ids are ints on the nodes, so the inspector edits them; the API's ids are well inside that range.

    [UnitTitle("Open Group Page")]
    [UnitShortTitle("Open Group Page")]
    [UnitCategory("BS\\User")]
    [TypeIcon(typeof(BSObjectId))]
    public class OpenGroupPage : Unit
    {
        [DoNotSerialize]
        public ControlInput inputTrigger;

        [DoNotSerialize]
        public ControlOutput outputTrigger;

        [DoNotSerialize]
        public ValueInput groupId;

        protected override void Definition()
        {
            inputTrigger = ControlInput("", (flow) =>
            {
                BSScene.Instance().OpenGroup(flow.GetValue<int>(groupId));
                return outputTrigger;
            });
            outputTrigger = ControlOutput("");
            groupId = ValueInput("Group Id", 0);
            Succession(inputTrigger, outputTrigger);
        }
    }

    [UnitTitle("Open World Page")]
    [UnitShortTitle("Open World Page")]
    [UnitCategory("BS\\User")]
    [TypeIcon(typeof(BSObjectId))]
    public class OpenWorldPage : Unit
    {
        [DoNotSerialize]
        public ControlInput inputTrigger;

        [DoNotSerialize]
        public ControlOutput outputTrigger;

        [DoNotSerialize]
        public ValueInput worldId;

        protected override void Definition()
        {
            inputTrigger = ControlInput("", (flow) =>
            {
                BSScene.Instance().OpenWorld(flow.GetValue<int>(worldId));
                return outputTrigger;
            });
            outputTrigger = ControlOutput("");
            worldId = ValueInput("World Id", 0);
            Succession(inputTrigger, outputTrigger);
        }
    }

    [UnitTitle("Open Event Page")]
    [UnitShortTitle("Open Event Page")]
    [UnitCategory("BS\\User")]
    [TypeIcon(typeof(BSObjectId))]
    public class OpenEventPage : Unit
    {
        [DoNotSerialize]
        public ControlInput inputTrigger;

        [DoNotSerialize]
        public ControlOutput outputTrigger;

        [DoNotSerialize]
        public ValueInput groupId;

        [DoNotSerialize]
        public ValueInput eventId;

        protected override void Definition()
        {
            inputTrigger = ControlInput("", (flow) =>
            {
                BSScene.Instance().OpenEvent(flow.GetValue<int>(groupId), flow.GetValue<string>(eventId));
                return outputTrigger;
            });
            outputTrigger = ControlOutput("");
            groupId = ValueInput("Group Id", 0);
            eventId = ValueInput("Event Id", string.Empty);
            Succession(inputTrigger, outputTrigger);
        }
    }
}
