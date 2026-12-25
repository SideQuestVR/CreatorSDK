using Unity.VisualScripting;

namespace BS.VisualScripting
{
    /// <summary>Sets how big this player is in the world: 1 their normal size, 0.5 half of it, 2 double (0.25 to 4). Only this player.</summary>
    [UnitTitle("Set Player Scale")]
    [UnitShortTitle("Set Player Scale")]
    [UnitCategory("BS\\Player")]
    [TypeIcon(typeof(BSObjectId))]
    public class SetPlayerScale : Unit
    {
        [DoNotSerialize]
        public ControlInput inputTrigger;

        [DoNotSerialize]
        public ControlOutput outputTrigger;

        [DoNotSerialize]
        public ValueInput scale;

        protected override void Definition()
        {
            inputTrigger = ControlInput("", (flow) =>
            {
                var settings = BSScene.Instance()?.settings;
                // A rule for players, so the settings lock keeps it out, as it does a page's.
                if (settings != null && !settings.IsSettingsLocked) settings.PlayerScale = flow.GetValue<float>(scale);
                return outputTrigger;
            });
            outputTrigger = ControlOutput("");
            scale = ValueInput("Scale", 1f);
            Succession(inputTrigger, outputTrigger);
        }
    }
}
