using Unity.VisualScripting;
using BS;

namespace BS.VisualScripting
{

    [UnitTitle("On BullSchript Callback Received")]
    [UnitShortTitle("On BS Callback")]
    [UnitCategory("Events\\BS\\Browser")]
    [TypeIcon(typeof(BSObjectId))]
    public class OnJsReturnValue : EventUnit<CustomEventArgs>
    {
        [DoNotSerialize]
        [PortLabelHidden]
        public ValueInput id { get; private set; }

        [DoNotSerialize]
        public ValueOutput result;

        protected override bool register => true;

        public const string HookName = "OnJsReturnValue";

        /// <summary>
        /// A graph loaded so far has a listener that a reply with no Return ID can reach: its ID is blank or comes from
        /// a connection. From then on Inject JS asks for its replies (SdkPerf.InjectJsNoReplyWithoutId).
        /// </summary>
        public static bool BlankIdCanMatch { get; private set; }

        // Noted when the graph loads, not when it starts listening: Inject JS can run before the listener's object is
        // active or its graph has started, and the reply still has to reach it. Connections load after the nodes.
        public override void AfterAdd()
        {
            base.AfterAdd();
            if (!TryGetLiteralId(out var literal) || literal.Length == 0) BlankIdCanMatch = true;
            graph.valueConnections.ItemAdded += NoteConnection;
        }

        public override void BeforeRemove()
        {
            graph.valueConnections.ItemAdded -= NoteConnection;
            base.BeforeRemove();
        }

        void NoteConnection(ValueConnection connection)
        {
            if (connection.destination == id) BlankIdCanMatch = true;
        }

        bool TryGetLiteralId(out string literal)
        {
            literal = id != null && !id.hasValidConnection && id.hasDefaultValue
                && defaultValues.TryGetValue(id.key, out var v) ? (v as string)?.Trim() : null;
            return literal != null;
        }

        public override EventHook GetHook(GraphReference reference)
        {
            // BS (perf): a literal Return ID (no connection) registers under that ID, so a callback runs only its own
            // listeners instead of a flow in every OnJsReturnValue of every graph (SdkPerf.KeyedJsCallbacks; BSLink
            // triggers both the keyed hook and the plain one, which listeners with a connected ID still use).
            if (SdkPerf.KeyedJsCallbacks && TryGetLiteralId(out var literal))
            {
                return new EventHook(HookName, null, literal);
            }
            return new EventHook(HookName);
        }

        protected override void Definition()
        {
            base.Definition();
            // Setting the value on our port.
            id = ValueInput("Return ID", string.Empty);

            result = ValueOutput<string>("Data");
        }

        protected override bool ShouldTrigger(Flow flow, CustomEventArgs data)
        {
            return data.name == flow.GetValue<string>(id)?.Trim();
        }

        // Setting the value on our port.
        protected override void AssignArguments(Flow flow, CustomEventArgs data)
        {
            flow.SetValue(result, data.arguments[0]);
        }
    }
}
