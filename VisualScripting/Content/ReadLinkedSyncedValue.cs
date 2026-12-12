using Unity.VisualScripting;

namespace BS.VisualScripting
{
    /// <summary>
    /// A synced value of a linked object (from Find Linked Objects), as its owner's copy last set it. Read only: Has Value is
    /// false until it is set, and once the object is gone.
    /// </summary>
    [UnitTitle("Read Linked Synced Value")]
    [UnitShortTitle("Read Linked Synced Value")]
    [UnitCategory("BS\\Content")]
    [TypeIcon(typeof(BSObjectId))]
    public class ReadLinkedSyncedValue : Unit
    {
        [DoNotSerialize]
        public ValueInput linked;

        [DoNotSerialize]
        public ValueInput key;

        [DoNotSerialize]
        public ValueOutput value;

        [DoNotSerialize]
        public ValueOutput hasValue;

        protected override void Definition()
        {
            linked = ValueInput<LinkedObject>("Object");
            key = ValueInput<string>("Name", "");
            value = ValueOutput<object>("Value", flow =>
                ContentLinks.GetSyncedValue(flow, flow.GetValue<LinkedObject>(linked), flow.GetValue<string>(key), out _));
            hasValue = ValueOutput<bool>("Has Value", flow =>
            {
                ContentLinks.GetSyncedValue(flow, flow.GetValue<LinkedObject>(linked), flow.GetValue<string>(key), out var has);
                return has;
            });
            Requirement(linked, value);
            Requirement(key, value);
            Requirement(linked, hasValue);
            Requirement(key, hasValue);
        }
    }
}
