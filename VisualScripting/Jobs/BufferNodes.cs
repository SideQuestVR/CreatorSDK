using System;
using BS;
using BS.Jobs;
using Unity.VisualScripting;

namespace BS.VisualScripting
{
    /// <summary>
    /// Makes a buffer of zeros: a fixed-length array of numbers or vectors that jobs work on. It lives as long as the
    /// object this graph is on. With a name, pages and other graphs find the same buffer by it, and creating it again
    /// with the same kind and length gives the one that exists, which then lives as long as any object that created it.
    /// Port keys: enter, exit, name, length, buffer.
    /// </summary>
    [UnitTitle("Create Buffer")]
    [UnitShortTitle("Create Buffer")]
    [UnitCategory("BS\\Jobs")]
    [TypeIcon(typeof(BSObjectId))]
    public sealed class CreateBuffer : Unit
    {
        [Serialize, Inspectable, UnitHeaderInspectable("Kind")]
        public BSBufferKind kind { get; set; } = BSBufferKind.Vector3;

        [DoNotSerialize, PortLabelHidden]
        public ControlInput enter { get; private set; }

        [DoNotSerialize, PortLabelHidden]
        public ControlOutput exit { get; private set; }

        [DoNotSerialize]
        public ValueInput name { get; private set; }

        [DoNotSerialize]
        public ValueInput length { get; private set; }

        [DoNotSerialize]
        public ValueOutput buffer { get; private set; }

        protected override void Definition()
        {
            enter = ControlInput("enter", Enter);
            exit = ControlOutput("exit");
            length = ValueInput<int>("length", 1000);
            name = ValueInput<string>("name", "");
            buffer = ValueOutput<BSBuffer>("buffer");
            Succession(enter, exit);
            Requirement(length, enter);
            Assignment(enter, buffer);
        }

        ControlOutput Enter(Flow flow)
        {
            var made = BSJobWorld.CreateBuffer(kind, flow.GetValue<int>(length), flow.GetValue<string>(name), flow.stack.gameObject, out string error);
            if (made == null) throw new InvalidOperationException("Create Buffer: " + error);
            flow.SetValue(buffer, made);
            return exit;
        }
    }

    /// <summary>
    /// Finds a named buffer, made by a Create Buffer node or by the world's page. Gives nothing when there is none.
    /// Port keys: name, buffer, found.
    /// </summary>
    [UnitTitle("Find Buffer")]
    [UnitShortTitle("Find Buffer")]
    [UnitCategory("BS\\Jobs")]
    [TypeIcon(typeof(BSObjectId))]
    public sealed class FindBuffer : Unit
    {
        [DoNotSerialize]
        public ValueInput name { get; private set; }

        [DoNotSerialize]
        public ValueOutput buffer { get; private set; }

        [DoNotSerialize]
        public ValueOutput found { get; private set; }

        protected override void Definition()
        {
            name = ValueInput<string>("name", "");
            buffer = ValueOutput<BSBuffer>("buffer", flow => BSJobWorld.FindBuffer(flow.GetValue<string>(name)));
            found = ValueOutput<bool>("found", flow => BSJobWorld.FindBuffer(flow.GetValue<string>(name)) != null);
            Requirement(name, buffer);
            Requirement(name, found);
        }
    }

    /// <summary>
    /// Reads one element on the main thread. It first waits for a job that is still writing the buffer, so read in
    /// Done where you can.
    /// Port keys: buffer, index, value.
    /// </summary>
    [UnitTitle("Get Buffer Element")]
    [UnitShortTitle("Get Element")]
    [UnitCategory("BS\\Jobs")]
    [TypeIcon(typeof(BSObjectId))]
    public sealed class GetBufferElement : Unit
    {
        [Serialize, Inspectable, UnitHeaderInspectable("Kind")]
        public BSBufferKind kind { get; set; } = BSBufferKind.Vector3;

        [DoNotSerialize, PortLabelHidden]
        public ValueInput buffer { get; private set; }

        [DoNotSerialize]
        public ValueInput index { get; private set; }

        [DoNotSerialize, PortLabelHidden]
        public ValueOutput value { get; private set; }

        protected override void Definition()
        {
            buffer = ValueInput<BSBuffer>("buffer");
            index = ValueInput<int>("index", 0);
            value = ValueOutput(BSJobValues.TypeOf(kind), "value", Get);
            Requirement(buffer, value);
            Requirement(index, value);
        }

        object Get(Flow flow)
        {
            var from = JobNodeSupport.Buffer(flow, buffer);
            if (from == null) throw new InvalidOperationException("Get Element: there is no buffer.");
            if (!BSJobValues.SameShape(from.Kind, kind))
                throw new InvalidOperationException("Get Element is set to " + kind + ", but the buffer holds " + from.Kind + ".");
            return from.Get(flow.GetValue<int>(index), kind);
        }
    }

    /// <summary>
    /// Writes one element on the main thread, after the jobs that are using the buffer.
    /// Port keys: enter, exit, buffer, index, value.
    /// </summary>
    [UnitTitle("Set Buffer Element")]
    [UnitShortTitle("Set Element")]
    [UnitCategory("BS\\Jobs")]
    [TypeIcon(typeof(BSObjectId))]
    public sealed class SetBufferElement : Unit
    {
        [Serialize, Inspectable, UnitHeaderInspectable("Kind")]
        public BSBufferKind kind { get; set; } = BSBufferKind.Vector3;

        [DoNotSerialize, PortLabelHidden]
        public ControlInput enter { get; private set; }

        [DoNotSerialize, PortLabelHidden]
        public ControlOutput exit { get; private set; }

        [DoNotSerialize, PortLabelHidden]
        public ValueInput buffer { get; private set; }

        [DoNotSerialize]
        public ValueInput index { get; private set; }

        [DoNotSerialize]
        public ValueInput value { get; private set; }

        protected override void Definition()
        {
            enter = ControlInput("enter", Enter);
            exit = ControlOutput("exit");
            buffer = ValueInput<BSBuffer>("buffer");
            index = ValueInput<int>("index", 0);
            var type = BSJobValues.TypeOf(kind);
            value = ValueInput(type, "value");
            value.SetDefaultValue(Activator.CreateInstance(type));
            Succession(enter, exit);
            Requirement(buffer, enter);
            Requirement(index, enter);
            Requirement(value, enter);
        }

        ControlOutput Enter(Flow flow)
        {
            var to = JobNodeSupport.Buffer(flow, buffer);
            if (to == null) throw new InvalidOperationException("Set Element: there is no buffer.");
            if (!BSJobValues.SameShape(to.Kind, kind))
                throw new InvalidOperationException("Set Element is set to " + kind + ", but the buffer holds " + to.Kind + ".");
            if (!BSJobValues.TryStore(flow.GetValue(value), out var stored, out _))
                throw new InvalidOperationException("Set Element: the value is not a number or a vector.");
            to.SetStored(flow.GetValue<int>(index), stored);
            return exit;
        }
    }
}
