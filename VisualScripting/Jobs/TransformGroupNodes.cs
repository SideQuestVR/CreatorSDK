using System;
using System.Collections;
using BS;
using BS.Jobs;
using Unity.VisualScripting;

namespace BS.VisualScripting
{
    /// <summary>
    /// Makes a transform group from a list of the world's objects, in the list's order, for the two transform job
    /// nodes. Element i of a buffer is object i. Each object may be in the list once. It lives as long as the object
    /// this graph is on.
    /// Objects under different roots are worked on by different threads; objects under one root share one.
    /// Port keys: enter, exit, objects, group.
    /// </summary>
    [UnitTitle("Create Transform Group")]
    [UnitShortTitle("Create Transform Group")]
    [UnitCategory("BS\\Jobs")]
    [TypeIcon(typeof(BSObjectId))]
    public sealed class CreateTransformGroup : Unit
    {
        [DoNotSerialize, PortLabelHidden]
        public ControlInput enter { get; private set; }

        [DoNotSerialize, PortLabelHidden]
        public ControlOutput exit { get; private set; }

        [DoNotSerialize]
        public ValueInput objects { get; private set; }

        [DoNotSerialize]
        public ValueOutput group { get; private set; }

        protected override void Definition()
        {
            enter = ControlInput("enter", Enter);
            exit = ControlOutput("exit");
            objects = ValueInput<IEnumerable>("objects");
            group = ValueOutput<BSTransformGroup>("group");
            Succession(enter, exit);
            Requirement(objects, enter);
            Assignment(enter, group);
        }

        ControlOutput Enter(Flow flow)
        {
            var made = BSJobWorld.CreateTransformGroup(flow.GetValue<IEnumerable>(objects), flow.stack.gameObject, out string error);
            if (made == null) throw new InvalidOperationException("Create Transform Group: " + error);
            flow.SetValue(group, made);
            return exit;
        }
    }

    /// <summary>
    /// Reads the group's transforms into buffers, in a job. Wire only the buffers you want; one that is wired but
    /// gives no buffer refuses the run with a warning. Scale is always the local scale.
    /// Port keys: enter, group, positions, rotations, scales, scheduled, done.
    /// </summary>
    [UnitTitle("Read Transforms")]
    [UnitShortTitle("Read Transforms")]
    [UnitCategory("BS\\Jobs")]
    [TypeIcon(typeof(BSObjectId))]
    public sealed class ReadTransforms : Unit, IGraphElementWithData
    {
        const string Title = "Read Transforms";

        /// <summary>Local position and rotation instead of world.</summary>
        [Serialize, Inspectable, UnitHeaderInspectable("Local"), InspectorToggleLeft]
        public bool local { get; set; }

        [Serialize, Inspectable, UnitHeaderInspectable("When")]
        public BSJobWhen when { get; set; } = BSJobWhen.ThisFrame;

        [DoNotSerialize, PortLabelHidden]
        public ControlInput enter { get; private set; }

        [DoNotSerialize]
        public ValueInput group { get; private set; }

        [DoNotSerialize]
        public ValueInput positions { get; private set; }

        [DoNotSerialize]
        public ValueInput rotations { get; private set; }

        [DoNotSerialize]
        public ValueInput scales { get; private set; }

        [DoNotSerialize]
        public ControlOutput scheduled { get; private set; }

        [DoNotSerialize]
        public ControlOutput done { get; private set; }

        public IGraphElementData CreateData() => new JobNodeData();

        protected override void Definition()
        {
            enter = ControlInput("enter", Enter);
            scheduled = ControlOutput("scheduled");
            done = ControlOutput("done");
            group = ValueInput<BSTransformGroup>("group");
            positions = ValueInput<BSBuffer>("positions");
            rotations = ValueInput<BSBuffer>("rotations");
            scales = ValueInput<BSBuffer>("scales");
            Succession(enter, scheduled);
            Succession(enter, done);
            Requirement(group, enter);
        }

        ControlOutput Enter(Flow flow)
        {
            var data = flow.stack.GetElementData<JobNodeData>(this);
            var target = JobNodeSupport.Target(flow, data, done);
            var of = group.hasValidConnection ? flow.GetValue<BSTransformGroup>(group) : null;
            if (!JobNodeSupport.OptionalBuffer(flow, positions, this, Title, "Positions", out var p)
                || !JobNodeSupport.OptionalBuffer(flow, rotations, this, Title, "Rotations", out var r)
                || !JobNodeSupport.OptionalBuffer(flow, scales, this, Title, "Scales", out var s))
                return scheduled;
            if (!BSJobWorld.ScheduleReadTransforms(of, p, r, s, local, when, JobNodeSupport.DoneCallback(done), target, out string error))
                JobNodeSupport.Warn(this, Title, error);
            return scheduled;
        }
    }

    /// <summary>
    /// Moves the group's objects from buffers, in a job. Wire only the buffers you want written; one that is wired
    /// but gives no buffer refuses the run with a warning. An element that is not a finite number is skipped, and so
    /// is an object that has been destroyed.
    /// Port keys: enter, group, positions, rotations, scales, scheduled, done.
    /// </summary>
    [UnitTitle("Write Buffers To Transforms")]
    [UnitShortTitle("Write Transforms")]
    [UnitCategory("BS\\Jobs")]
    [TypeIcon(typeof(BSObjectId))]
    public sealed class WriteBuffersToTransforms : Unit, IGraphElementWithData
    {
        const string Title = "Write Buffers To Transforms";

        /// <summary>Local position and rotation instead of world.</summary>
        [Serialize, Inspectable, UnitHeaderInspectable("Local"), InspectorToggleLeft]
        public bool local { get; set; }

        [Serialize, Inspectable, UnitHeaderInspectable("When")]
        public BSJobWhen when { get; set; } = BSJobWhen.ThisFrame;

        [DoNotSerialize, PortLabelHidden]
        public ControlInput enter { get; private set; }

        [DoNotSerialize]
        public ValueInput group { get; private set; }

        [DoNotSerialize]
        public ValueInput positions { get; private set; }

        [DoNotSerialize]
        public ValueInput rotations { get; private set; }

        [DoNotSerialize]
        public ValueInput scales { get; private set; }

        [DoNotSerialize]
        public ControlOutput scheduled { get; private set; }

        [DoNotSerialize]
        public ControlOutput done { get; private set; }

        public IGraphElementData CreateData() => new JobNodeData();

        protected override void Definition()
        {
            enter = ControlInput("enter", Enter);
            scheduled = ControlOutput("scheduled");
            done = ControlOutput("done");
            group = ValueInput<BSTransformGroup>("group");
            positions = ValueInput<BSBuffer>("positions");
            rotations = ValueInput<BSBuffer>("rotations");
            scales = ValueInput<BSBuffer>("scales");
            Succession(enter, scheduled);
            Succession(enter, done);
            Requirement(group, enter);
        }

        ControlOutput Enter(Flow flow)
        {
            var data = flow.stack.GetElementData<JobNodeData>(this);
            var target = JobNodeSupport.Target(flow, data, done);
            var of = group.hasValidConnection ? flow.GetValue<BSTransformGroup>(group) : null;
            if (!JobNodeSupport.OptionalBuffer(flow, positions, this, Title, "Positions", out var p)
                || !JobNodeSupport.OptionalBuffer(flow, rotations, this, Title, "Rotations", out var r)
                || !JobNodeSupport.OptionalBuffer(flow, scales, this, Title, "Scales", out var s))
                return scheduled;
            if (!BSJobWorld.ScheduleWriteTransforms(of, p, r, s, local, when, JobNodeSupport.DoneCallback(done), target, out string error))
                JobNodeSupport.Warn(this, Title, error);
            return scheduled;
        }
    }
}
