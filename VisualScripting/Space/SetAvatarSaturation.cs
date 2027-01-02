using Unity.VisualScripting;

namespace BS.VisualScripting
{
    /// <summary>Sets how much colour every avatar keeps on this player's screen: 1 full colour, 0 black and white.</summary>
    [UnitTitle("Set Avatar Saturation")]
    [UnitShortTitle("Set Avatar Saturation")]
    [UnitCategory("BS\\Space")]
    [TypeIcon(typeof(BSObjectId))]
    public class SetAvatarSaturation : Unit
    {
        [DoNotSerialize]
        public ControlInput inputTrigger;

        [DoNotSerialize]
        public ControlOutput outputTrigger;

        [DoNotSerialize]
        public ValueInput saturation;

        [DoNotSerialize]
        public ValueInput fadeSeconds;

        protected override void Definition()
        {
            inputTrigger = ControlInput("", (flow) =>
            {
                BSScene.Instance()?.settings?.SetAvatarSaturation(flow.GetValue<float>(saturation), flow.GetValue<float>(fadeSeconds));
                return outputTrigger;
            });
            outputTrigger = ControlOutput("");
            saturation = ValueInput("Saturation", 0f);
            fadeSeconds = ValueInput("Fade Seconds", 0f);
            Succession(inputTrigger, outputTrigger);
        }
    }
}
