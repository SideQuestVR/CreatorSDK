using Unity.VisualScripting;

namespace BS.VisualScripting
{
    /// <summary>Makes this player about this tall (head to sole, in metres), whatever their own height. Only this player.</summary>
    [UnitTitle("Set Player Height")]
    [UnitShortTitle("Set Player Height")]
    [UnitCategory("BS\\Player")]
    [TypeIcon(typeof(BSObjectId))]
    public class SetPlayerHeight : Unit
    {
        [DoNotSerialize]
        public ControlInput inputTrigger;

        [DoNotSerialize]
        public ControlOutput outputTrigger;

        [DoNotSerialize]
        public ValueInput metres;

        protected override void Definition()
        {
            inputTrigger = ControlInput("", (flow) =>
            {
                var settings = BSScene.Instance()?.settings;
                // A rule for players, so the settings lock keeps it out, as it does a page's.
                if (settings != null && !settings.IsSettingsLocked) settings.PlayerHeight = flow.GetValue<float>(metres);
                return outputTrigger;
            });
            outputTrigger = ControlOutput("");
            metres = ValueInput("Metres", 1.75f);
            Succession(inputTrigger, outputTrigger);
        }
    }
}
