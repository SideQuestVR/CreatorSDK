using Unity.VisualScripting;

namespace BS.VisualScripting
{
    /// <summary>A synced value of this object or avatar, as its owner's copy last set it. Has Value is false until it is set.</summary>
    [UnitTitle("Get Synced Value")]
    [UnitShortTitle("Get Synced Value")]
    [UnitCategory("BS\\Content")]
    [TypeIcon(typeof(BSObjectId))]
    public class GetSyncedValue : Unit
    {
        [DoNotSerialize]
        public ValueInput key;

        [DoNotSerialize]
        public ValueOutput value;

        [DoNotSerialize]
        public ValueOutput hasValue;

        protected override void Definition()
        {
            key = ValueInput<string>("Name", "");
            value = ValueOutput<object>("Value", flow => ContentSync.Get(flow, flow.GetValue<string>(key), out _));
            hasValue = ValueOutput<bool>("Has Value", flow =>
            {
                ContentSync.Get(flow, flow.GetValue<string>(key), out var has);
                return has;
            });
            Requirement(key, value);
            Requirement(key, hasValue);
        }
    }
}
