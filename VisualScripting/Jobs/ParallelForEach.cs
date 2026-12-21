using System;
using System.Collections.Generic;
using BS;
using BS.Jobs;
using Unity.VisualScripting;
using UnityEngine;

namespace BS.VisualScripting
{
    /// <summary>
    /// Runs the maths wired between its element outputs and its Result inputs once for every element of its buffers,
    /// on worker threads. The maths nodes are turned into a small program on the device and a Burst-compiled
    /// interpreter runs it; if a node in the chain cannot be turned into one, the same maths runs as a plain loop on
    /// the main thread and a warning names the node. Either way the results are the same.
    /// <para>Every element reads its inputs before any of its results is written, so a buffer may be both an In and an
    /// Out. Values that do not depend on the element (time, a variable, a position) are read once per run.</para>
    /// <para>Scheduled continues at once, so more jobs can be chained. Done fires when the results are in the buffers:
    /// before LateUpdate for This Frame, at the start of the next frame for Next Frame. Done wired back into this
    /// node makes a loop that steps once a frame: a node whose Done has already fired at a point in the frame, started
    /// again at that same point (from its own Done or from another node's), waits for the start of the next frame, and
    /// its Done comes then. A run that is refused (a missing buffer, a limit) warns and does not
    /// fire Done, and neither does a run whose object or Script Machine was switched off meanwhile. Done starts a flow
    /// of its own, as a Timer's does, that is not a coroutine: a Wait node after it does not wait.</para>
    /// <para>A buffer must hold what its In or Out is set to: Float, Integer and Boolean are not interchangeable
    /// (Vector4, Quaternion and Color are). Whole numbers are exact up to 16,777,216, in buffers and in the maths in
    /// between; past that the job rounds where the main-thread loop would not.</para>
    /// Port keys are a contract (graphs are built from scripts): enter, start, count, inA to inH, elementA to elementH,
    /// index, out1 to out4, result1 to result4, scheduled, done. Settings: inputKinds, outputKinds, when.
    /// </summary>
    [UnitTitle("Parallel For Each")]
    [UnitShortTitle("Parallel For Each")]
    [UnitCategory("BS\\Jobs")]
    [TypeIcon(typeof(BSObjectId))]
    public sealed class ParallelForEach : Unit, IGraphElementWithData
    {
        public const int MaxInputs = 8;
        public const int MaxOutputs = 4;
        const string Title = "Parallel For Each";

        public sealed class Data : JobNodeData
        {
            internal JobTranslation translation;
            internal readonly BSBuffer[] ins = new BSBuffer[MaxInputs];
            internal readonly BSBuffer[] outs = new BSBuffer[MaxOutputs];
            internal readonly Vector4[] staged = new Vector4[MaxOutputs];
        }

        /// <summary>What each In buffer holds, in order (up to 8). Each gets an In port and an element output.</summary>
        [Serialize, Inspectable]
        public List<BSBufferKind> inputKinds { get; set; } = new List<BSBufferKind> { BSBufferKind.Vector3 };

        /// <summary>What each Out buffer holds, in order (1 to 4). Each gets an Out port and a Result input.</summary>
        [Serialize, Inspectable]
        public List<BSBufferKind> outputKinds { get; set; } = new List<BSBufferKind> { BSBufferKind.Vector3 };

        [Serialize, Inspectable, UnitHeaderInspectable("When")]
        public BSJobWhen when { get; set; } = BSJobWhen.ThisFrame;

        [DoNotSerialize, PortLabelHidden]
        public ControlInput enter { get; private set; }

        /// <summary>The first element to work on.</summary>
        [DoNotSerialize]
        public ValueInput start { get; private set; }

        /// <summary>How many elements; negative for all that follow Start.</summary>
        [DoNotSerialize]
        public ValueInput count { get; private set; }

        [DoNotSerialize]
        public List<ValueInput> inBuffers { get; private set; }

        [DoNotSerialize]
        public List<ValueOutput> elements { get; private set; }

        [DoNotSerialize]
        public List<ValueInput> outBuffers { get; private set; }

        [DoNotSerialize]
        public List<ValueInput> results { get; private set; }

        [DoNotSerialize]
        public ValueOutput index { get; private set; }

        [DoNotSerialize]
        public ControlOutput scheduled { get; private set; }

        [DoNotSerialize]
        public ControlOutput done { get; private set; }

        public IGraphElementData CreateData() => new Data();

        int InputCount => Mathf.Clamp(inputKinds != null ? inputKinds.Count : 0, 0, MaxInputs);
        int OutputCount => Mathf.Clamp(outputKinds != null ? outputKinds.Count : 0, 0, MaxOutputs);

        protected override void Definition()
        {
            enter = ControlInput("enter", Enter);
            scheduled = ControlOutput("scheduled");
            done = ControlOutput("done");
            Succession(enter, scheduled);
            Succession(enter, done);

            inBuffers = new List<ValueInput>();
            elements = new List<ValueOutput>();
            outBuffers = new List<ValueInput>();
            results = new List<ValueInput>();

            for (int i = 0; i < InputCount; i++)
            {
                char letter = (char)('A' + i);
                var buffer = ValueInput<BSBuffer>("in" + letter);
                var element = ValueOutput(BSJobValues.TypeOf(inputKinds[i]), "element" + letter);
                inBuffers.Add(buffer);
                elements.Add(element);
                Requirement(buffer, enter);
                Assignment(enter, element);
            }
            for (int j = 0; j < OutputCount; j++)
            {
                var buffer = ValueInput<BSBuffer>("out" + (j + 1));
                var result = ValueInput(BSJobValues.TypeOf(outputKinds[j]), "result" + (j + 1));
                outBuffers.Add(buffer);
                results.Add(result);
                Requirement(buffer, enter);
                Requirement(result, enter);
            }

            start = ValueInput<int>("start", 0);
            count = ValueInput<int>("count", -1);
            index = ValueOutput<int>("index");
            Assignment(enter, index);
        }

        internal JobTranslation Translate(Flow flow, Dictionary<ValueInput, object> read = null)
        {
            var translator = new JobGraphTranslator(this, flow, read);
            for (int i = 0; i < elements.Count; i++) translator.Element(elements[i], i, inputKinds[i]);
            translator.Index(index);
            for (int j = 0; j < results.Count; j++)
                if (results[j].hasValidConnection) translator.Result(results[j], j, outputKinds[j]);
            return translator.Finish();
        }

        ControlOutput Enter(Flow flow)
        {
            var data = flow.stack.GetElementData<Data>(this);
            var target = JobNodeSupport.Target(flow, data, done);

            // The buffers. An In is needed when something reads its element, an Out when something is wired to its Result.
            int length = int.MaxValue;
            bool any = false;
            for (int i = 0; i < MaxInputs; i++) data.ins[i] = null;
            for (int j = 0; j < MaxOutputs; j++) data.outs[j] = null;

            for (int i = 0; i < inBuffers.Count; i++)
            {
                if (!elements[i].hasValidConnection) continue;
                var buffer = JobNodeSupport.Buffer(flow, inBuffers[i]);
                string name = "In " + (char)('A' + i);
                if (!Usable(buffer, inputKinds[i], name)) return scheduled;
                data.ins[i] = buffer;
                length = Math.Min(length, buffer.Length);
            }
            for (int j = 0; j < outBuffers.Count; j++)
            {
                if (!results[j].hasValidConnection) continue;
                var buffer = JobNodeSupport.Buffer(flow, outBuffers[j]);
                string name = "Out " + (j + 1);
                if (!Usable(buffer, outputKinds[j], name)) return scheduled;
                data.outs[j] = buffer;
                length = Math.Min(length, buffer.Length);
                any = true;
            }
            for (int j = 1; j < MaxOutputs; j++)
            {
                if (data.outs[j] == null) continue;
                for (int k = 0; k < j; k++)
                {
                    if (!ReferenceEquals(data.outs[k], data.outs[j])) continue;
                    JobNodeSupport.Warn(this, Title, "Out " + (k + 1) + " and Out " + (j + 1) + " are the same buffer.");
                    return scheduled;
                }
            }

            int first = Math.Max(flow.GetValue<int>(start), 0);
            int wanted = flow.GetValue<int>(count);
            int n = any ? length - first : 0;
            if (wanted >= 0) n = Math.Min(n, wanted);

            var callback = JobNodeSupport.DoneCallback(done);
            if (n <= 0)
            {
                Finished(callback, target);
                return scheduled;
            }

            var translation = data.translation;
            if (translation == null || translation.epoch != JobGraphTranslator.Epoch || translation.valueDependent || translation.stale)
                translation = Retranslate(flow, data, null);
            if (translation.blocked)
            {
                translation.ForgetFirsts();
                JobNodeSupport.Warn(this, Title, "not run, because " + translation.reason + ".");
                return scheduled;
            }

            if (translation.program != null && !BSJobSwitches.RunOnMainThread)
            {
                bool read = translation.ReadUniforms(flow, out var readSoFar);
                if (!read)
                {
                    // A value changed shape or kind (a variable that held a number now holds a vector, or a whole
                    // number where it held a decimal): translate for what it is now, with what was read.
                    translation = Retranslate(flow, data, readSoFar);
                    read = translation.program != null && translation.ReadUniforms(flow, out _);
                }
                if (read)
                {
                    var run = new BSProgramRun
                    {
                        program = translation.program,
                        inputs = data.ins,
                        outputs = data.outs,
                        uniforms = translation.values,
                        start = first,
                        count = n,
                        when = when,
                        done = callback,
                        state = target,
                        owner = flow.stack.gameObject,
                    };
                    if (!BSJobWorld.Schedule(run, out string error)) JobNodeSupport.Warn(this, Title, error);
                    return scheduled;
                }
            }

            if (translation.reason != null && !BSJobSwitches.RunOnMainThread)
                JobNodeSupport.Warn(this, Title, "running on the main thread, because " + translation.reason + ".");

            // The loop costs the main thread what a job would have spread over the others, so a frame is given only so
            // much of it. Past that the run is refused: the world's maths stops, the app does not.
            if (!BSJobWorld.TakeLoopBudget(n))
            {
                JobNodeSupport.Warn(this, Title, JobLimits.TooManyLoopElements + ".");
                return scheduled;
            }
            Loop(flow, data, translation, target, first, n);
            Finished(callback, target);
            return scheduled;
        }

        void Finished(Action<object> callback, JobDoneTarget target)
        {
            if (!BSJobWorld.AddFinishedRun(when, callback, target)) JobNodeSupport.Warn(this, Title, JobLimits.TooManyRuns + ".");
        }

        /// <summary>
        /// Translates the chain again, and lets go of the program the last translation made. read: values this run
        /// already read, by input, so they are not asked for again.
        /// </summary>
        JobTranslation Retranslate(Flow flow, Data data, Dictionary<ValueInput, object> read)
        {
            var old = data.translation;
            if (old != null && old.program != null) BSJobWorld.Release(old.program);
            var made = Translate(flow, read);
            data.translation = made;
            return made;
        }

        bool Usable(BSBuffer buffer, BSBufferKind kind, string name)
        {
            if (buffer == null || !buffer.IsCreated)
            {
                JobNodeSupport.Warn(this, Title, name + " has no buffer.");
                return false;
            }
            // The job converts by the node's kind and the main-thread loop by the buffer's, so the two must agree where
            // it matters: a Float, an Integer and a Boolean are stored differently. Vector4, Quaternion and Color are not.
            bool fits = BSJobValues.IsOneLane(kind) || BSJobValues.IsOneLane(buffer.Kind) ? buffer.Kind == kind : BSJobValues.SameShape(buffer.Kind, kind);
            if (!fits)
            {
                JobNodeSupport.Warn(this, Title, name + " is set to " + kind + ", but its buffer holds " + buffer.Kind + ".");
                return false;
            }
            return true;
        }

        /// <summary>
        /// The same work as the job, element by element on the main thread. It runs in a flow of its own: the values
        /// that do not depend on the element are read once from the calling flow and pinned in this one, which is what
        /// the job does too, and nothing is left behind in the calling flow.
        /// </summary>
        void Loop(Flow outer, Data data, JobTranslation translation, JobDoneTarget target, int first, int n)
        {
            var loop = Flow.New(target.reference);
            try
            {
                var pins = translation.pins;
                for (int p = 0; p < pins.Length; p++)
                {
                    var input = pins[p];
                    if (!input.hasValidConnection) continue;
                    // Read already this run (translating), or read now: either way once.
                    if (!translation.TakeFirst(input, out object value)) value = outer.GetValue(input);
                    translation.NotePinned(input, value);
                    if (value != null) loop.SetValue(input.connection.source, value);
                }

                int ins = inBuffers.Count, outs = outBuffers.Count;
                int end = first + n;
                for (int e = first; e < end; e++)
                {
                    for (int i = 0; i < ins; i++)
                    {
                        var buffer = data.ins[i];
                        if (buffer != null) loop.SetValue(elements[i], buffer.Get(e, inputKinds[i]));
                    }
                    loop.SetValue(index, e);

                    for (int j = 0; j < outs; j++)
                    {
                        if (data.outs[j] == null) continue;
                        if (!BSJobValues.TryStore(loop.GetValue(results[j]), out data.staged[j], out _))
                            throw new InvalidOperationException("Result " + (j + 1) + " is not a number or a vector.");
                    }
                    for (int j = 0; j < outs; j++)
                    {
                        var buffer = data.outs[j];
                        if (buffer != null) buffer.SetStored(e, data.staged[j]);
                    }
                }
            }
            finally
            {
                translation.ForgetFirsts();
                loop.Dispose();
            }
        }
    }
}
