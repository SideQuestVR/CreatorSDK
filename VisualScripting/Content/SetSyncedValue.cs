using Unity.VisualScripting;

namespace BS.VisualScripting
{
    /// <summary>
    /// Sets a synced value of this object or avatar, and sends it to every other copy. Runs only on the owner's copy: on
    /// anyone else's it does nothing and ends the flow. Values: true/false, numbers, text up to 256 characters, Vectors,
    /// Quaternions and Colors; up to 32 names, set up to 10 times a second.
    /// </summary>
    [UnitTitle("Set Synced Value")]
    [UnitShortTitle("Set Synced Value")]
    [UnitCategory("BS\\Content")]
    [TypeIcon(typeof(BSObjectId))]
    public class SetSyncedValue : Unit
    {
        [DoNotSerialize]
        [PortLabelHidden]
        public ControlInput enter;

        [DoNotSerialize]
        [PortLabelHidden]
        public ControlOutput exit;

        [DoNotSerialize]
        public ValueInput key;

        [DoNotSerialize]
        public ValueInput value;

        protected override void Definition()
        {
            enter = ControlInput("", flow =>
            {
                ContentSync.Set(flow, flow.GetValue<string>(key), flow.GetValue<object>(value));
                return exit;
            });
            exit = ControlOutput("");
            key = ValueInput<string>("Name", "");
            value = ValueInput<object>("Value", null);
            Requirement(key, enter);
            Requirement(value, enter);
            Succession(enter, exit);
        }
    }
}
