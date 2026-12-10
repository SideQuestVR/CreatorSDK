using Unity.VisualScripting;

namespace BS.VisualScripting
{
    /// <summary>
    /// A synced value of this object or avatar changed: on every copy, the owner's included. Leave Name empty to hear every
    /// value.
    /// </summary>
    [UnitTitle("On Synced Value Changed")]
    [UnitShortTitle("On Synced Value Changed")]
    [UnitCategory("Events\\BS\\Content")]
    [TypeIcon(typeof(BSObjectId))]
    public class OnSyncedValueChanged : EventUnit<SyncedValueArgs>
    {
        [DoNotSerialize]
        public ValueInput key;

        [DoNotSerialize]
        public ValueOutput changedKey;

        [DoNotSerialize]
        public ValueOutput value;

        protected override bool register => true;

        /// <summary>Hears its own copy's values only (the target is the copy's id), so other copies' changes cost it nothing.</summary>
        public override EventHook GetHook(GraphReference reference) => new EventHook(ContentSync.ChangedHook, ContentSync.CopyOf(reference));

        protected override void Definition()
        {
            base.Definition();
            key = ValueInput<string>("Name", "");
            changedKey = ValueOutput<string>("Changed Name");
            value = ValueOutput<object>("Value");
        }

        protected override bool ShouldTrigger(Flow flow, SyncedValueArgs data)
        {
            if (data == null || data.CopyId != ContentSync.CopyOf(flow)) return false;
            var wanted = flow.GetValue<string>(key);
            return string.IsNullOrEmpty(wanted) || wanted == data.Key;
        }

        protected override void AssignArguments(Flow flow, SyncedValueArgs data)
        {
            flow.SetValue(changedKey, data.Key);
            flow.SetValue(value, data.Value);
        }
    }
}
