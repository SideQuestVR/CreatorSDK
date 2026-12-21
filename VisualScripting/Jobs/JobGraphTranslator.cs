using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using BS.Jobs;
using Unity.VisualScripting;
using UnityEngine;

namespace BS.VisualScripting
{
    /// <summary>A value while a chain is translated: the builder's number for it, and what it holds.</summary>
    internal struct JobValue
    {
        public int reg;
        public BSBufferKind kind;
        public bool ok;
    }

    /// <summary>A value the chain reads that does not depend on the element: read once per run, on the main thread.</summary>
    internal sealed class JobUniform
    {
        /// <summary>The input it is read through. Null for the frame's delta time.</summary>
        public ValueInput port;
        public int lanes;
        public BSBufferKind kind;
        /// <summary>
        /// The kind was learned from the value, because the ports do not give it (a variable). The program was made
        /// for that kind (whole numbers divide and compare differently from decimals), so another kind arriving means
        /// translating again. A typed port's kind cannot change.
        /// </summary>
        public bool learned;
    }

    /// <summary>What translating the chain behind a job node gave.</summary>
    internal sealed class JobTranslation
    {
        /// <summary>Null when the chain cannot run in a job.</summary>
        public JobProgram program;
        /// <summary>Why not, naming the node. Null when it can.</summary>
        public string reason;
        public JobUniform[] uniforms;
        /// <summary>This run's uniform values, reused from run to run.</summary>
        public Vector4[] values;
        /// <summary>The same as read, while a run reads them; cleared after.</summary>
        object[] raw;
        /// <summary>
        /// The wired inputs whose value does not depend on the element. The main-thread loop pins their sources for the
        /// length of a run, so both paths read them once.
        /// </summary>
        public ValueInput[] pins;
        public int epoch;
        /// <summary>
        /// It failed because of what a value was when it was made (a variable that held nothing yet), not because of a
        /// node: the next run translates again.
        /// </summary>
        public bool valueDependent;
        /// <summary>The chain is wired in a loop. It cannot run at all, in a job or on the main thread.</summary>
        public bool blocked;
        /// <summary>
        /// The main-thread loop was given a value of another kind than this translation learned: the next run
        /// translates again, since the chain may now run as a job (see <see cref="NotePinned"/>).
        /// </summary>
        public bool stale;
        /// <summary>
        /// Values already read in the run that made this translation, by input: that run uses them instead of asking
        /// their sources again. Null or empty after it.
        /// </summary>
        public Dictionary<ValueInput, object> firsts;

        /// <summary>
        /// Reads this run's uniforms. False when one changed shape or kind since the translation: translate again,
        /// handing over readSoFar, so no source is asked twice in one run.
        /// </summary>
        public bool ReadUniforms(Flow flow, out Dictionary<ValueInput, object> readSoFar)
        {
            readSoFar = null;
            if (raw == null || raw.Length != uniforms.Length) raw = new object[uniforms.Length];
            try
            {
                for (int i = 0; i < uniforms.Length; i++)
                {
                    var u = uniforms[i];
                    if (u.port == null)
                    {
                        float dt = Time.deltaTime;
                        values[i] = new Vector4(dt, dt, dt, dt);
                        continue;
                    }
                    if (!TakeFirst(u.port, out object value)) value = flow.GetValue(u.port);
                    raw[i] = value;
                    bool fits = BSJobValues.TryStore(value, out var stored, out var kind)
                        && BSJobValues.Lanes(kind) == u.lanes
                        && !(u.learned && kind != u.kind);
                    if (!fits)
                    {
                        readSoFar = new Dictionary<ValueInput, object>();
                        for (int k = 0; k <= i; k++)
                            if (uniforms[k].port != null) readSoFar[uniforms[k].port] = raw[k];
                        return false;
                    }
                    values[i] = stored;
                }
                return true;
            }
            finally
            {
                // A first value is for the run that translated; one this run did not reach must not reach a later run.
                ForgetFirsts();
                Array.Clear(raw, 0, raw.Length);
            }
        }

        /// <summary>The value read for an input while translating in this run, once. The main-thread loop pins it instead of asking its source again.</summary>
        public bool TakeFirst(ValueInput input, out object value)
        {
            if (firsts != null && firsts.TryGetValue(input, out value))
            {
                firsts.Remove(input);
                return true;
            }
            value = null;
            return false;
        }

        public void ForgetFirsts() => firsts = null;

        /// <summary>
        /// A value the main-thread loop pinned for an input. A chain that could not be made into a program may have
        /// failed for the kind a value had (a variable holding a whole number where a decimal now is): when a learned
        /// kind changes, the next run translates again. Nothing is read for this but what the loop reads anyway.
        /// </summary>
        public void NotePinned(ValueInput input, object value)
        {
            if (program != null) return; // a program's run checks its kinds itself, in ReadUniforms
            for (int i = 0; i < uniforms.Length; i++)
            {
                var u = uniforms[i];
                if (!u.learned || !ReferenceEquals(u.port, input)) continue;
                if (BSJobValues.TryStore(value, out _, out var kind) && kind != u.kind) stale = true;
                return;
            }
        }
    }

    /// <summary>
    /// Turns the maths nodes wired behind a job node into a <see cref="JobProgram"/>. From each result it walks back
    /// along the value connections:
    /// <list type="bullet">
    /// <item>the job node's own outputs (an element, the index) become loads;</item>
    /// <item>anything that does not depend on those outputs is a uniform, whatever nodes compute it: it is read once
    /// per run with the normal graph machinery;</item>
    /// <item>a node it knows becomes instructions;</item>
    /// <item>any other node that does depend on the element stops the translation, and the job node then loops on
    /// the main thread.</item>
    /// </list>
    /// It uses only Visual Scripting's public API, so it works on the stock package in creators' projects and on the
    /// app's fork alike.
    /// </summary>
    internal sealed class JobGraphTranslator
    {
        /// <summary>Goes up whenever a graph holding a job node, or a node in a translated chain, changes. A translation from an older epoch is made again.</summary>
        public static int Epoch;

        static readonly ConditionalWeakTable<object, object> watched = new ConditionalWeakTable<object, object>();
        static readonly object mark = new object();
        static readonly Action bump = () => Epoch++;

        struct Self
        {
            public int slot; // -1: the index
            public BSBufferKind kind;
        }

        readonly IUnit self;
        readonly Flow flow;
        readonly JobProgramBuilder builder = new JobProgramBuilder();
        readonly Dictionary<ValueOutput, Self> selfOutputs = new Dictionary<ValueOutput, Self>();
        readonly Dictionary<ValueOutput, JobValue> known = new Dictionary<ValueOutput, JobValue>();
        readonly Dictionary<object, JobValue> uniformByKey = new Dictionary<object, JobValue>();
        readonly Dictionary<IUnit, bool> depends = new Dictionary<IUnit, bool>();
        readonly HashSet<IUnit> asking = new HashSet<IUnit>();
        readonly HashSet<IUnit> visiting = new HashSet<IUnit>();
        readonly List<JobUniform> uniforms = new List<JobUniform>();
        readonly List<ValueInput> pins = new List<ValueInput>();
        /// <summary>Every value read in this run, handed over or read here. Made when the first is.</summary>
        Dictionary<ValueInput, object> firsts;
        JobValue deltaTime;
        string failure;
        string ring;
        bool failedOnAValue;
        int depth;

        /// <summary>How many nodes deep a chain may go. Visual Scripting itself runs out of stack on longer ones.</summary>
        const int MaxDepth = 512;

        /// <param name="self">The job node.</param>
        /// <param name="flow">The running flow, used to look at a value whose type the ports do not give. Null when only checking a graph.</param>
        /// <param name="read">Values this run already read, by input: used instead of asking their sources again. May be null.</param>
        public JobGraphTranslator(IUnit self, Flow flow, Dictionary<ValueInput, object> read = null)
        {
            this.self = self;
            this.flow = flow;
            if (read != null && read.Count > 0) firsts = new Dictionary<ValueInput, object>(read);
            Watch(self);
        }

        static void Watch(IUnit unit)
        {
            if (unit is Unit u && !watched.TryGetValue(u, out _))
            {
                watched.Add(u, mark);
                u.onPortsChanged += bump;
            }
            var graph = unit.graph;
            if (graph != null && !watched.TryGetValue(graph, out _))
            {
                watched.Add(graph, mark);
                graph.elements.CollectionChanged += bump;
            }
        }

        /// <summary>One of the job node's outputs that gives the element of the buffer in a read slot.</summary>
        public void Element(ValueOutput output, int readSlot, BSBufferKind kind)
        {
            selfOutputs[output] = new Self { slot = readSlot, kind = kind };
        }

        /// <summary>The job node's output that gives the element's index.</summary>
        public void Index(ValueOutput output)
        {
            selfOutputs[output] = new Self { slot = -1, kind = BSBufferKind.Integer };
        }

        /// <summary>The value wired to an input of the job node is stored to a write slot, as a buffer of a kind.</summary>
        public void Result(ValueInput input, int writeSlot, BSBufferKind kind)
        {
            var v = To(Visit(input), kind);
            if (!v.ok) return;
            int reg = v.reg;
            // What reaches an Integer or Boolean buffer is whole, or 1 or 0, whatever was wired.
            if (kind == BSBufferKind.Integer && v.kindBefore != BSBufferKind.Integer) reg = builder.Op(JobOp.Trunc, reg);
            if (kind == BSBufferKind.Boolean && v.kindBefore != BSBufferKind.Boolean) reg = builder.Op(JobOp.Not, builder.Op(JobOp.Not, reg));
            builder.Store(writeSlot, reg, BSJobValues.IsOneLane(kind) ? 4 : BSJobValues.Lanes(kind));
        }

        public JobTranslation Finish()
        {
            var t = new JobTranslation
            {
                uniforms = uniforms.ToArray(),
                values = new Vector4[uniforms.Count],
                pins = pins.ToArray(),
                epoch = Epoch,
                firsts = firsts,
                reason = ring ?? failure,
                blocked = ring != null,
                valueDependent = ring == null && failedOnAValue,
            };
            if (t.reason == null)
            {
                t.program = builder.Build(out string error);
                if (t.program == null) t.reason = error;
            }
            return t;
        }

        // ---------------------------------------------------------------- the walk

        static JobValue Bad => default;

        static JobValue V(int reg, BSBufferKind kind) => new JobValue { reg = reg, kind = kind, ok = true };

        static int L(BSBufferKind kind) => BSJobValues.Lanes(kind);

        void Fail(IUnit unit, string what = null)
        {
            if (failure != null) return;
            failure = "'" + Describe(unit) + "' " + (what ?? "cannot run in a job");
        }

        public static string Describe(IUnit unit)
        {
            if (unit is MemberUnit m && m.member != null && m.member.targetType != null) return m.member.targetType.Name + "." + m.member.name;
            return unit.GetType().Name;
        }

        struct Coerced
        {
            public int reg;
            public BSBufferKind kind;
            public BSBufferKind kindBefore;
            public bool ok;
        }

        /// <summary>
        /// A value as another kind, as Visual Scripting's own conversions would give it: a shorter vector made longer
        /// gets zeros, a longer one made shorter just loses its last lanes, a number stays a number.
        /// </summary>
        Coerced To(JobValue v, BSBufferKind kind)
        {
            if (!v.ok) return default;
            int from = L(v.kind), to = L(kind);
            int reg = v.reg;
            if (from != to && from != 1)
            {
                if (to == 1) reg = builder.Op(JobOp.Lane, reg, 0);
                else if (from < to) reg = builder.Op(JobOp.Mask, reg, from);
            }
            return new Coerced { reg = reg, kind = kind, kindBefore = v.kind, ok = true };
        }

        JobValue As(JobValue v, BSBufferKind kind)
        {
            // Visual Scripting has no conversion between a Boolean and a number or vector, either way: the node itself
            // would throw on the main thread, so the job does not quietly make it 1 or 0.
            if (v.ok && (v.kind == BSBufferKind.Boolean) != (kind == BSBufferKind.Boolean)) return Bad;
            var c = To(v, kind);
            return c.ok ? V(c.reg, kind) : Bad;
        }

        /// <summary>
        /// Whether a node's value depends on the element. Everything behind the node is looked at, once, so a ring of
        /// connections anywhere behind the chain is found here, before any value is asked for: Visual Scripting would
        /// follow it until the stack ran out.
        /// </summary>
        bool Depends(IUnit unit)
        {
            if (ReferenceEquals(unit, self)) return true;
            if (depends.TryGetValue(unit, out bool yes)) return yes;
            if (!asking.Add(unit))
            {
                Ring(unit);
                return false;
            }
            if (asking.Count > MaxDepth) TooDeep(unit);
            else
            {
                foreach (var input in unit.valueInputs)
                {
                    if (!input.hasValidConnection) continue;
                    if (Depends(input.connection.source.unit)) yes = true;
                }
            }
            asking.Remove(unit);
            depends[unit] = yes;
            return yes;
        }

        void Ring(IUnit unit)
        {
            if (ring == null) ring = "'" + Describe(unit) + "' is wired in a loop";
        }

        void TooDeep(IUnit unit)
        {
            if (ring == null) ring = "'" + Describe(unit) + "' is behind too long a chain of nodes";
        }

        public JobValue Visit(ValueInput input)
        {
            if (!input.hasValidConnection)
            {
                if (!input.hasDefaultValue) { Fail(input.unit, "has an input with nothing wired to it"); return Bad; }
                return Uniform(input, null);
            }

            var source = input.connection.source;
            var unit = source.unit;
            if (ReferenceEquals(unit, self))
            {
                if (!selfOutputs.TryGetValue(source, out var own)) { Fail(unit); return Bad; }
                return V(own.slot < 0 ? builder.Index() : builder.Load(own.slot), own.kind);
            }
            bool depending = Depends(unit);
            if (ring != null) return Bad;
            if (!depending) return Uniform(input, source);
            if (known.TryGetValue(source, out var done)) return done;
            if (!visiting.Add(unit))
            {
                Ring(unit);
                return Bad;
            }
            if (++depth > MaxDepth)
            {
                TooDeep(unit);
                depth--;
                visiting.Remove(unit);
                return Bad;
            }

            Watch(unit);
            JobValue v = Rules.TryGetValue(unit.GetType(), out var rule) ? rule(this, unit, source) : Bad;
            if (!v.ok && ring == null)
            {
                Fail(unit);
                // Still walk what feeds it, so the main-thread loop knows every value it has to pin.
                foreach (var feeding in unit.valueInputs)
                    if (feeding.hasValidConnection) Visit(feeding);
            }
            depth--;
            visiting.Remove(unit);
            known[source] = v;
            return v;
        }

        JobValue Uniform(ValueInput input, ValueOutput source)
        {
            object key = source != null ? (object)source : input;
            if (uniformByKey.TryGetValue(key, out var have)) return have;

            // Whatever becomes of the translation, the main-thread loop reads a wired one once per run.
            if (source != null) pins.Add(input);
            if (failure != null)
            {
                // Only the pins are still wanted: no need to look at the value.
                uniformByKey[key] = Bad;
                return Bad;
            }

            // The value is read as its source gives it, so its kind is the source's.
            BSBufferKind kind;
            var type = source != null ? source.type : input.type;
            bool typed = BSJobValues.TryKindOf(type, out kind);
            bool learned = false;
            if (!typed && type.IsValueType)
            {
                // A Color32, a long, a Vector3Int: the type cannot change, so neither can the answer. Visual Scripting
                // converts it where a port wants another, so the main-thread loop runs it.
                Fail(input.unit, "is given a " + type.Name + ", which a job cannot hold");
                uniformByKey[key] = Bad;
                return Bad;
            }
            if (!typed)
            {
                if (flow != null)
                {
                    if (firsts == null || !firsts.TryGetValue(input, out object first))
                    {
                        first = flow.GetValue(input);
                        (firsts ??= new Dictionary<ValueInput, object>())[input] = first;
                    }
                    if (!BSJobValues.TryStore(first, out _, out kind))
                    {
                        // What the value is now, not what the node is: the next run looks again.
                        failedOnAValue = true;
                        Fail(input.unit, "is given a value that is not a number or a vector");
                        uniformByKey[key] = Bad;
                        return Bad;
                    }
                    learned = true;
                }
                else if (!BSJobValues.TryKindOf(input.type, out kind)) kind = BSBufferKind.Float;
            }

            int reg = builder.Uniform(out _);
            uniforms.Add(new JobUniform { port = input, lanes = L(kind), kind = kind, learned = learned });
            var v = V(reg, kind);
            uniformByKey[key] = v;
            return v;
        }

        JobValue DeltaTime()
        {
            if (deltaTime.ok) return deltaTime;
            int reg = builder.Uniform(out _);
            uniforms.Add(new JobUniform { port = null, lanes = 1, kind = BSBufferKind.Float });
            deltaTime = V(reg, BSBufferKind.Float);
            return deltaTime;
        }

        // ---------------------------------------------------------------- rule helpers

        JobValue In(IUnit u, string key) => Visit(u.valueInputs[key]);
        JobValue In(IUnit u, string key, BSBufferKind kind) => As(In(u, key), kind);

        JobValue Unary(IUnit u, JobOp op, string a, BSBufferKind kind, BSBufferKind result)
        {
            var x = In(u, a, kind);
            return x.ok ? V(builder.Op(op, x.reg), result) : Bad;
        }

        JobValue Binary(IUnit u, JobOp op, string a, string b, BSBufferKind kind, BSBufferKind result)
        {
            var x = In(u, a, kind);
            var y = In(u, b, kind);
            return x.ok && y.ok ? V(builder.Op(op, x.reg, y.reg), result) : Bad;
        }

        /// <summary>A lanes-taking instruction over two vectors that gives one number (dot, distance, angle).</summary>
        JobValue Measure(IUnit u, JobOp op, BSBufferKind kind)
        {
            var x = In(u, "a", kind);
            var y = In(u, "b", kind);
            return x.ok && y.ok ? V(builder.Op(op, x.reg, y.reg, L(kind)), BSBufferKind.Float) : Bad;
        }

        JobValue Fold(IUnit u, JobOp op, BSBufferKind kind, bool average = false)
        {
            var inputs = ((IMultiInputUnit)u).multiInputs;
            bool ok = inputs.Count > 0;
            int reg = 0;
            for (int i = 0; i < inputs.Count; i++)
            {
                var x = As(Visit(inputs[i]), kind);
                if (!x.ok) ok = false;
                if (!ok) continue;
                reg = i == 0 ? x.reg : builder.Op(op, reg, x.reg);
            }
            if (!ok) return Bad;
            if (average) reg = builder.Op(JobOp.Div, reg, builder.Constant(inputs.Count));
            return V(reg, kind);
        }

        JobValue Rounded(IUnit u, BSBufferKind kind)
        {
            int mode;
            if (u is Round<float, int> r1) mode = (int)r1.rounding;
            else if (u is Round<Vector2, Vector2> r2) mode = (int)r2.rounding;
            else if (u is Round<Vector3, Vector3> r3) mode = (int)r3.rounding;
            else if (u is Round<Vector4, Vector4> r4) mode = (int)r4.rounding;
            else return Bad;
            // Floor = 0, Ceiling = 1, AwayFromZero = 2 (which is Mathf.Round: halves go to the even number).
            var op = mode == 0 ? JobOp.Floor : mode == 1 ? JobOp.Ceil : JobOp.Round;
            return Unary(u, op, "input", kind, kind == BSBufferKind.Float ? BSBufferKind.Integer : kind);
        }

        JobValue Moved(IUnit u, BSBufferKind kind)
        {
            bool perSecond;
            if (u is MoveTowards<float> m1) perSecond = m1.perSecond;
            else if (u is MoveTowards<Vector2> m2) perSecond = m2.perSecond;
            else if (u is MoveTowards<Vector3> m3) perSecond = m3.perSecond;
            else if (u is MoveTowards<Vector4> m4) perSecond = m4.perSecond;
            else return Bad;
            var current = In(u, "current", kind);
            var target = In(u, "target", kind);
            var step = In(u, "maxDelta", BSBufferKind.Float);
            if (!current.ok || !target.ok || !step.ok) return Bad;
            int by = perSecond ? builder.Op(JobOp.Mul, step.reg, DeltaTime().reg) : step.reg;
            return V(builder.Op(JobOp.MoveTowards, current.reg, target.reg, by, L(kind)), kind);
        }

        JobValue Lerped(IUnit u, BSBufferKind kind)
        {
            var a = In(u, "a", kind);
            var b = In(u, "b", kind);
            var t = In(u, "t", BSBufferKind.Float);
            return a.ok && b.ok && t.ok ? V(builder.Op(JobOp.Lerp, a.reg, b.reg, t.reg), kind) : Bad;
        }

        /// <summary>The untyped maths nodes: what they do follows from the kinds wired in, as C#'s operators would.</summary>
        JobValue Generic(IUnit u, JobOp op, JobValue x, JobValue y)
        {
            if (!x.ok || !y.ok) return Bad;
            bool xo = BSJobValues.IsOneLane(x.kind), yo = BSJobValues.IsOneLane(y.kind);
            bool whole = x.kind == BSBufferKind.Integer && y.kind == BSBufferKind.Integer;
            bool refused = x.kind == BSBufferKind.Boolean || y.kind == BSBufferKind.Boolean
                || x.kind == BSBufferKind.Quaternion || y.kind == BSBufferKind.Quaternion;
            if (refused) return Bad;

            if (xo && yo)
            {
                if (whole && op == JobOp.Div) op = JobOp.IntDiv;
                if (whole && op == JobOp.Mod) op = JobOp.IntMod;
                return V(builder.Op(op, x.reg, y.reg), whole ? BSBufferKind.Integer : BSBufferKind.Float);
            }
            switch (op)
            {
                case JobOp.Add:
                case JobOp.Sub:
                    return !xo && !yo && x.kind == y.kind ? V(builder.Op(op, x.reg, y.reg), x.kind) : Bad;
                case JobOp.Mul:
                    if (xo != yo) return V(builder.Op(op, x.reg, y.reg), xo ? y.kind : x.kind);
                    return x.kind == y.kind && (x.kind == BSBufferKind.Vector2 || x.kind == BSBufferKind.Color)
                        ? V(builder.Op(op, x.reg, y.reg), x.kind) : Bad;
                case JobOp.Div:
                    if (!xo && yo) return V(builder.Op(op, x.reg, y.reg), x.kind);
                    return x.kind == y.kind && x.kind == BSBufferKind.Vector2 ? V(builder.Op(op, x.reg, y.reg), x.kind) : Bad;
                default:
                    return Bad;
            }
        }

        JobValue GenericFold(IUnit u, JobOp op)
        {
            var inputs = ((IMultiInputUnit)u).multiInputs;
            JobValue acc = Bad;
            bool ok = inputs.Count > 0;
            for (int i = 0; i < inputs.Count; i++)
            {
                var x = Visit(inputs[i]);
                if (!x.ok) { ok = false; continue; }
                if (!ok) continue;
                acc = i == 0 ? x : Generic(u, op, acc, x);
                if (!acc.ok) ok = false;
            }
            return ok ? acc : Bad;
        }

        static bool IsNumber(BSBufferKind kind) => kind == BSBufferKind.Float || kind == BSBufferKind.Integer;

        /// <summary>
        /// A comparison node. With its Numeric setting on, both inputs are made numbers and compared as
        /// <paramref name="numeric"/> does. With it off (how Equal and Not Equal start out) the two are compared as what
        /// they are, by Visual Scripting's operator rules: two decimals by <paramref name="numeric"/>, anything with a
        /// whole number by <paramref name="exact"/>, two vectors of one kind by Unity's own == for that kind.
        /// </summary>
        JobValue Compared(IUnit u, JobOp numeric, JobOp exact)
        {
            if (!(u is BinaryComparisonUnit c)) return Bad;
            if (c.numeric) return Binary(u, numeric, "a", "b", BSBufferKind.Float, BSBufferKind.Boolean);

            var a = In(u, "a");
            var b = In(u, "b");
            if (!a.ok || !b.ok) return Bad;
            if (IsNumber(a.kind) && IsNumber(b.kind))
            {
                bool decimals = a.kind == BSBufferKind.Float && b.kind == BSBufferKind.Float;
                return V(builder.Op(decimals ? numeric : exact, a.reg, b.reg), BSBufferKind.Boolean);
            }

            // Only "equal" and "not equal" mean anything for the rest.
            if (exact != JobOp.Equal && exact != JobOp.NotEqual) return Bad;
            if (a.kind != b.kind) return Bad;
            int same;
            if (a.kind == BSBufferKind.Boolean) same = builder.Op(JobOp.Equal, a.reg, b.reg);
            else if (a.kind == BSBufferKind.Quaternion)
                same = builder.Op(JobOp.Greater, builder.Op(JobOp.Dot, a.reg, b.reg, 4), builder.Constant(0.999999f));
            else
                same = builder.Op(JobOp.Less, builder.Op(JobOp.LengthSq, builder.Op(JobOp.Sub, a.reg, b.reg), L(a.kind)), builder.Constant(9.99999944E-11f));
            return V(exact == JobOp.Equal ? same : builder.Op(JobOp.Not, same), BSBufferKind.Boolean);
        }

        JobValue Selected(IUnit u)
        {
            var condition = In(u, "condition", BSBufferKind.Boolean);
            var yes = In(u, "ifTrue");
            var no = In(u, "ifFalse");
            if (!condition.ok || !yes.ok || !no.ok) return Bad;
            if (L(yes.kind) != L(no.kind)) return Bad;
            // A whole number on one side and a decimal on the other: which it is decides how what follows divides and
            // compares, and that is only known per element. Left to the main-thread loop.
            if (yes.kind != no.kind && BSJobValues.IsOneLane(yes.kind)) return Bad;
            return V(builder.Op(JobOp.Select, yes.reg, no.reg, condition.reg), yes.kind);
        }

        // ---------------------------------------------------------------- members

        JobValue Got(GetMember u)
        {
            var m = u.member;
            if (m == null || !m.requiresTarget || !BSJobValues.TryKindOf(m.targetType, out var kind) || BSJobValues.IsOneLane(kind)) return Bad;
            var target = As(Visit(u.target), kind);
            if (!target.ok) return Bad;
            int lanes = L(kind);
            int lane = -1;
            switch (m.name)
            {
                case "x": case "r": lane = 0; break;
                case "y": case "g": lane = 1; break;
                case "z": case "b": lane = 2; break;
                case "w": case "a": lane = 3; break;
            }
            if (lane >= 0) return lane < lanes ? V(builder.Op(JobOp.Lane, target.reg, lane), BSBufferKind.Float) : Bad;
            if (kind == BSBufferKind.Color || kind == BSBufferKind.Quaternion) return Bad;
            switch (m.name)
            {
                case "magnitude": return V(builder.Op(JobOp.Length, target.reg, lanes), BSBufferKind.Float);
                case "sqrMagnitude": return V(builder.Op(JobOp.LengthSq, target.reg, lanes), BSBufferKind.Float);
                case "normalized": return V(builder.Op(JobOp.Normalize, target.reg, lanes), kind);
                default: return Bad;
            }
        }

        /// <summary>
        /// A value as a member's parameter takes it. A decimal wired to a whole-number parameter is rounded to the
        /// nearest (halves to the even one), which is the conversion Visual Scripting makes there; a true-or-false
        /// value and a number do not stand in for each other.
        /// </summary>
        JobValue Argument(JobValue v, BSBufferKind kind)
        {
            if (!v.ok) return Bad;
            if (v.kind != kind && BSJobValues.IsOneLane(v.kind) && BSJobValues.IsOneLane(kind))
            {
                if (v.kind == BSBufferKind.Boolean || kind == BSBufferKind.Boolean) return Bad;
                if (kind == BSBufferKind.Integer) return V(builder.Op(JobOp.Round, v.reg), kind);
            }
            return As(v, kind);
        }

        JobValue Invoked(InvokeMember u, ValueOutput source)
        {
            var m = u.member;
            // With its flow input wired the node runs when the flow reaches it; its output is then what that left behind.
            if (m == null || !ReferenceEquals(source, u.result) || u.enter.hasValidConnection || m.requiresTarget) return Bad;
            var types = m.parameterTypes;
            int n = types.Length;
            if (n < 1 || n > 4 || u.inputParameters.Count != n) return Bad;

            // Every argument is walked, also when the member turns out not to be known, so nothing is missed for pinning.
            var args = new JobValue[n];
            var kinds = new BSBufferKind[n];
            bool ok = true, numbers = true, whole = true;
            for (int i = 0; i < n; i++)
            {
                if (!BSJobValues.TryKindOf(types[i], out kinds[i]) || types[i] == typeof(double)) { ok = false; continue; }
                if (!u.inputParameters.TryGetValue(i, out var port)) { ok = false; continue; }
                args[i] = Argument(Visit(port), kinds[i]);
                ok &= args[i].ok;
                numbers &= kinds[i] == BSBufferKind.Float || kinds[i] == BSBufferKind.Integer;
                whole &= kinds[i] == BSBufferKind.Integer;
            }
            if (!ok) return Bad;

            var type = m.targetType;
            string name = m.name;
            int a = args[0].reg, b = n > 1 ? args[1].reg : 0, c = n > 2 ? args[2].reg : 0, d = n > 3 ? args[3].reg : 0;

            if (m.isConstructor)
            {
                if (!numbers || !BSJobValues.TryKindOf(type, out var made)) return Bad;
                int zero = builder.Constant(0f);
                if (made == BSBufferKind.Vector2 && n == 2) return V(builder.Op(JobOp.Make, a, b, zero, zero), made);
                if (made == BSBufferKind.Vector3 && n == 2) return V(builder.Op(JobOp.Make, a, b, zero, zero), made);
                if (made == BSBufferKind.Vector3 && n == 3) return V(builder.Op(JobOp.Make, a, b, c, zero), made);
                if (made == BSBufferKind.Vector4 && n == 2) return V(builder.Op(JobOp.Make, a, b, zero, zero), made);
                if (made == BSBufferKind.Vector4 && n == 3) return V(builder.Op(JobOp.Make, a, b, c, zero), made);
                if (made == BSBufferKind.Vector4 && n == 4) return V(builder.Op(JobOp.Make, a, b, c, d), made);
                if (made == BSBufferKind.Quaternion && n == 4) return V(builder.Op(JobOp.Make, a, b, c, d), made);
                if (made == BSBufferKind.Color && n == 3) return V(builder.Op(JobOp.Make, a, b, c, builder.Constant(1f)), made);
                if (made == BSBufferKind.Color && n == 4) return V(builder.Op(JobOp.Make, a, b, c, d), made);
                return Bad;
            }
            if (!m.isMethod) return Bad;

            if (type == typeof(Mathf))
            {
                if (!numbers) return Bad;
                var number = whole ? BSBufferKind.Integer : BSBufferKind.Float;
                if (n == 1)
                {
                    switch (name)
                    {
                        case "Abs": return V(builder.Op(JobOp.Abs, a), number);
                        case "Sign": return whole ? Bad : V(builder.Op(JobOp.Sign, a), number);
                    }
                    if (whole) return Bad;
                    switch (name)
                    {
                        case "Sin": return V(builder.Op(JobOp.Sin, a), number);
                        case "Cos": return V(builder.Op(JobOp.Cos, a), number);
                        case "Tan": return V(builder.Op(JobOp.Tan, a), number);
                        case "Asin": return V(builder.Op(JobOp.Asin, a), number);
                        case "Acos": return V(builder.Op(JobOp.Acos, a), number);
                        case "Atan": return V(builder.Op(JobOp.Atan, a), number);
                        case "Sqrt": return V(builder.Op(JobOp.Sqrt, a), number);
                        case "Exp": return V(builder.Op(JobOp.Exp, a), number);
                        case "Log": return V(builder.Op(JobOp.Log, a), number);
                        case "Floor": return V(builder.Op(JobOp.Floor, a), number);
                        case "Ceil": return V(builder.Op(JobOp.Ceil, a), number);
                        case "Round": return V(builder.Op(JobOp.Round, a), number);
                        case "Clamp01": return V(builder.Op(JobOp.Saturate, a), number);
                        case "FloorToInt": return V(builder.Op(JobOp.Floor, a), BSBufferKind.Integer);
                        case "CeilToInt": return V(builder.Op(JobOp.Ceil, a), BSBufferKind.Integer);
                        case "RoundToInt": return V(builder.Op(JobOp.Round, a), BSBufferKind.Integer);
                        default: return Bad;
                    }
                }
                if (n == 2)
                {
                    switch (name)
                    {
                        case "Min": return V(builder.Op(JobOp.Min, a, b), number);
                        case "Max": return V(builder.Op(JobOp.Max, a, b), number);
                        case "Pow": return whole ? Bad : V(builder.Op(JobOp.Pow, a, b), number);
                        case "Atan2": return whole ? Bad : V(builder.Op(JobOp.Atan2, a, b), number);
                        default: return Bad;
                    }
                }
                if (n == 3)
                {
                    switch (name)
                    {
                        case "Clamp": return V(builder.Op(JobOp.Clamp, a, b, c), number);
                        case "Lerp": return whole ? Bad : V(builder.Op(JobOp.Lerp, a, b, c), number);
                        case "LerpUnclamped": return whole ? Bad : V(builder.Op(JobOp.LerpUnclamped, a, b, c), number);
                        case "MoveTowards": return whole ? Bad : V(builder.Op(JobOp.MoveTowards, a, b, c, 1), number);
                        default: return Bad;
                    }
                }
                return Bad;
            }

            if (!BSJobValues.TryKindOf(type, out var vector) || BSJobValues.IsOneLane(vector) || vector == BSBufferKind.Quaternion) return Bad;
            int lanes = L(vector);
            bool colour = vector == BSBufferKind.Color;
            bool first = kinds[0] == vector, second = n > 1 && kinds[1] == vector;
            bool firstNumber = kinds[0] == BSBufferKind.Float, secondNumber = n > 1 && kinds[1] == BSBufferKind.Float;
            bool thirdNumber = n > 2 && kinds[2] == BSBufferKind.Float;

            if (n == 1 && first)
            {
                switch (name)
                {
                    case "op_UnaryNegation": return colour ? Bad : V(builder.Op(JobOp.Neg, a), vector);
                    case "Normalize": return colour ? Bad : V(builder.Op(JobOp.Normalize, a, lanes), vector);
                    case "Magnitude": return colour ? Bad : V(builder.Op(JobOp.Length, a, lanes), BSBufferKind.Float);
                    case "SqrMagnitude": return colour ? Bad : V(builder.Op(JobOp.LengthSq, a, lanes), BSBufferKind.Float);
                    default: return Bad;
                }
            }
            if (n == 2 && first && second)
            {
                switch (name)
                {
                    case "op_Addition": return V(builder.Op(JobOp.Add, a, b), vector);
                    case "op_Subtraction": return V(builder.Op(JobOp.Sub, a, b), vector);
                    case "op_Multiply": return vector == BSBufferKind.Vector2 || colour ? V(builder.Op(JobOp.Mul, a, b), vector) : Bad;
                    case "op_Division": return vector == BSBufferKind.Vector2 ? V(builder.Op(JobOp.Div, a, b), vector) : Bad;
                }
                if (colour) return Bad;
                switch (name)
                {
                    case "Scale": return V(builder.Op(JobOp.Mul, a, b), vector);
                    case "Min": return V(builder.Op(JobOp.Min, a, b), vector);
                    case "Max": return V(builder.Op(JobOp.Max, a, b), vector);
                    case "Dot": return V(builder.Op(JobOp.Dot, a, b, lanes), BSBufferKind.Float);
                    case "Distance": return V(builder.Op(JobOp.Distance, a, b, lanes), BSBufferKind.Float);
                    case "Angle": return lanes <= 3 ? V(builder.Op(JobOp.Angle, a, b, lanes), BSBufferKind.Float) : Bad;
                    case "Cross": return lanes == 3 ? V(builder.Op(JobOp.Cross, a, b), vector) : Bad;
                    case "Project": return lanes == 3 ? V(builder.Op(JobOp.Project, a, b, lanes), vector) : Bad;
                    default: return Bad;
                }
            }
            if (n == 2 && first && secondNumber)
            {
                switch (name)
                {
                    case "op_Multiply": return V(builder.Op(JobOp.Mul, a, b), vector);
                    case "op_Division": return V(builder.Op(JobOp.Div, a, b), vector);
                    default: return Bad;
                }
            }
            if (n == 2 && firstNumber && second && name == "op_Multiply") return V(builder.Op(JobOp.Mul, a, b), vector);
            if (n == 3 && first && second && thirdNumber)
            {
                switch (name)
                {
                    case "Lerp": return V(builder.Op(JobOp.Lerp, a, b, c), vector);
                    case "LerpUnclamped": return V(builder.Op(JobOp.LerpUnclamped, a, b, c), vector);
                    case "MoveTowards": return colour ? Bad : V(builder.Op(JobOp.MoveTowards, a, b, c, lanes), vector);
                    default: return Bad;
                }
            }
            return Bad;
        }

        // ---------------------------------------------------------------- the known nodes

        delegate JobValue Rule(JobGraphTranslator t, IUnit unit, ValueOutput source);

        static readonly Dictionary<Type, Rule> Rules = BuildRules();

        static Dictionary<Type, Rule> BuildRules()
        {
            var r = new Dictionary<Type, Rule>();
            const BSBufferKind F = BSBufferKind.Float, V2 = BSBufferKind.Vector2, V3 = BSBufferKind.Vector3, V4 = BSBufferKind.Vector4;

            Family(r, F, typeof(ScalarSum), typeof(ScalarSubtract), typeof(ScalarMultiply), typeof(ScalarDivide), typeof(ScalarModulo),
                typeof(ScalarAbsolute), typeof(ScalarMinimum), typeof(ScalarMaximum), typeof(ScalarAverage), typeof(ScalarLerp),
                typeof(ScalarMoveTowards), typeof(ScalarNormalize), typeof(ScalarRound), typeof(ScalarPerSecond));
            Family(r, V2, typeof(Vector2Sum), typeof(Vector2Subtract), typeof(Vector2Multiply), typeof(Vector2Divide), typeof(Vector2Modulo),
                typeof(Vector2Absolute), typeof(Vector2Minimum), typeof(Vector2Maximum), typeof(Vector2Average), typeof(Vector2Lerp),
                typeof(Vector2MoveTowards), typeof(Vector2Normalize), typeof(Vector2Round), typeof(Vector2PerSecond));
            Family(r, V3, typeof(Vector3Sum), typeof(Vector3Subtract), typeof(Vector3Multiply), typeof(Vector3Divide), typeof(Vector3Modulo),
                typeof(Vector3Absolute), typeof(Vector3Minimum), typeof(Vector3Maximum), typeof(Vector3Average), typeof(Vector3Lerp),
                typeof(Vector3MoveTowards), typeof(Vector3Normalize), typeof(Vector3Round), typeof(Vector3PerSecond));
            Family(r, V4, typeof(Vector4Sum), typeof(Vector4Subtract), typeof(Vector4Multiply), typeof(Vector4Divide), typeof(Vector4Modulo),
                typeof(Vector4Absolute), typeof(Vector4Minimum), typeof(Vector4Maximum), typeof(Vector4Average), typeof(Vector4Lerp),
                typeof(Vector4MoveTowards), typeof(Vector4Normalize), typeof(Vector4Round), typeof(Vector4PerSecond));

            r[typeof(Vector2Distance)] = (t, u, o) => t.Measure(u, JobOp.Distance, V2);
            r[typeof(Vector3Distance)] = (t, u, o) => t.Measure(u, JobOp.Distance, V3);
            r[typeof(Vector4Distance)] = (t, u, o) => t.Measure(u, JobOp.Distance, V4);
            r[typeof(Vector2DotProduct)] = (t, u, o) => t.Measure(u, JobOp.Dot, V2);
            r[typeof(Vector3DotProduct)] = (t, u, o) => t.Measure(u, JobOp.Dot, V3);
            r[typeof(Vector4DotProduct)] = (t, u, o) => t.Measure(u, JobOp.Dot, V4);
            r[typeof(Vector2Angle)] = (t, u, o) => t.Measure(u, JobOp.Angle, V2);
            r[typeof(Vector3Angle)] = (t, u, o) => t.Measure(u, JobOp.Angle, V3);
            r[typeof(Vector3CrossProduct)] = (t, u, o) => t.Binary(u, JobOp.Cross, "a", "b", V3, V3);
            r[typeof(Vector3Project)] = (t, u, o) =>
            {
                var x = t.In(u, "a", V3);
                var y = t.In(u, "b", V3);
                return x.ok && y.ok ? V(t.builder.Op(JobOp.Project, x.reg, y.reg, 3), V3) : Bad;
            };
            // Vector2's node is its own formula: dot(a, b) times b normalised.
            r[typeof(Vector2Project)] = (t, u, o) =>
            {
                var x = t.In(u, "a", V2);
                var y = t.In(u, "b", V2);
                if (!x.ok || !y.ok) return Bad;
                int dot = t.builder.Op(JobOp.Dot, x.reg, y.reg, 2);
                return V(t.builder.Op(JobOp.Mul, dot, t.builder.Op(JobOp.Normalize, y.reg, 2)), V2);
            };
            r[typeof(ScalarExponentiate)] = (t, u, o) => t.Binary(u, JobOp.Pow, "base", "exponent", F, F);
            r[typeof(ScalarRoot)] = (t, u, o) =>
            {
                var radicand = t.In(u, "radicand", F);
                var degree = t.In(u, "degree", F);
                if (!radicand.ok || !degree.ok) return Bad;
                var b = t.builder;
                int power = b.Op(JobOp.Pow, radicand.reg, b.Op(JobOp.Div, b.Constant(1f), degree.reg));
                int square = b.Op(JobOp.Equal, degree.reg, b.Constant(2f));
                return V(b.Op(JobOp.Select, b.Op(JobOp.Sqrt, radicand.reg), power, square), F);
            };

            r[typeof(GenericSum)] = (t, u, o) => t.GenericFold(u, JobOp.Add);
            r[typeof(GenericSubtract)] = (t, u, o) => t.Generic(u, JobOp.Sub, t.In(u, "minuend"), t.In(u, "subtrahend"));
            r[typeof(GenericMultiply)] = (t, u, o) => t.Generic(u, JobOp.Mul, t.In(u, "a"), t.In(u, "b"));
            r[typeof(GenericDivide)] = (t, u, o) => t.Generic(u, JobOp.Div, t.In(u, "dividend"), t.In(u, "divisor"));
            r[typeof(GenericModulo)] = (t, u, o) => t.Generic(u, JobOp.Mod, t.In(u, "dividend"), t.In(u, "divisor"));

            r[typeof(Less)] = (t, u, o) => t.Compared(u, JobOp.Less, JobOp.Less);
            r[typeof(LessOrEqual)] = (t, u, o) => t.Compared(u, JobOp.LessOrApprox, JobOp.LessOrEqual);
            r[typeof(Greater)] = (t, u, o) => t.Compared(u, JobOp.Greater, JobOp.Greater);
            r[typeof(GreaterOrEqual)] = (t, u, o) => t.Compared(u, JobOp.GreaterOrApprox, JobOp.GreaterOrEqual);
            r[typeof(Equal)] = (t, u, o) => t.Compared(u, JobOp.Approx, JobOp.Equal);
            r[typeof(NotEqual)] = (t, u, o) => t.Compared(u, JobOp.NotApprox, JobOp.NotEqual);
            r[typeof(And)] = (t, u, o) => t.Binary(u, JobOp.And, "a", "b", BSBufferKind.Boolean, BSBufferKind.Boolean);
            r[typeof(Or)] = (t, u, o) => t.Binary(u, JobOp.Or, "a", "b", BSBufferKind.Boolean, BSBufferKind.Boolean);
            r[typeof(ExclusiveOr)] = (t, u, o) => t.Binary(u, JobOp.Xor, "a", "b", BSBufferKind.Boolean, BSBufferKind.Boolean);
            r[typeof(Negate)] = (t, u, o) => t.Unary(u, JobOp.Not, "input", BSBufferKind.Boolean, BSBufferKind.Boolean);
            r[typeof(SelectUnit)] = (t, u, o) => t.Selected(u);

            r[typeof(GetMember)] = (t, u, o) => t.Got((GetMember)u);
            r[typeof(InvokeMember)] = (t, u, o) => t.Invoked((InvokeMember)u, o);
            return r;
        }

        static void Family(Dictionary<Type, Rule> r, BSBufferKind k, Type sum, Type subtract, Type multiply, Type divide, Type modulo,
            Type absolute, Type minimum, Type maximum, Type average, Type lerp, Type moveTowards, Type normalize, Type round, Type perSecond)
        {
            int lanes = BSJobValues.Lanes(k);
            r[sum] = (t, u, o) => t.Fold(u, JobOp.Add, k);
            r[subtract] = (t, u, o) => t.Binary(u, JobOp.Sub, "minuend", "subtrahend", k, k);
            r[multiply] = (t, u, o) => t.Binary(u, JobOp.Mul, "a", "b", k, k);
            r[divide] = (t, u, o) => t.Binary(u, JobOp.Div, "dividend", "divisor", k, k);
            r[modulo] = (t, u, o) => t.Binary(u, JobOp.Mod, "dividend", "divisor", k, k);
            r[absolute] = (t, u, o) => t.Unary(u, JobOp.Abs, "input", k, k);
            r[minimum] = (t, u, o) => t.Fold(u, JobOp.Min, k);
            r[maximum] = (t, u, o) => t.Fold(u, JobOp.Max, k);
            r[average] = (t, u, o) => t.Fold(u, JobOp.Add, k, true);
            r[lerp] = (t, u, o) => t.Lerped(u, k);
            r[moveTowards] = (t, u, o) => t.Moved(u, k);
            r[normalize] = (t, u, o) =>
            {
                var x = t.In(u, "input", k);
                return x.ok ? V(t.builder.Op(JobOp.Normalize, x.reg, lanes), k) : Bad;
            };
            r[round] = (t, u, o) => t.Rounded(u, k);
            r[perSecond] = (t, u, o) =>
            {
                var x = t.In(u, "input", k);
                return x.ok ? V(t.builder.Op(JobOp.Mul, x.reg, t.DeltaTime().reg), k) : Bad;
            };
        }
    }
}
