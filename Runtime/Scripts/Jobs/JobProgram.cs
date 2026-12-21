using System;
using System.Collections.Generic;
using Unity.Collections;
using UnityEngine;

namespace BS.Jobs
{
    /// <summary>
    /// A verified straight-line program for the job interpreter. Only <see cref="JobProgramBuilder"/> makes one, on
    /// this device: a program is never read from a world file or from a page.
    /// </summary>
    public sealed class JobProgram
    {
        internal JobInstruction[] instructions;
        /// <summary>How many instructions at the front only load constants. They run once per batch, not per chunk.</summary>
        internal int prologue;
        internal int registers;
        internal int uniformCount;
        /// <summary>Fixed constants. In a run's constants they follow the uniforms.</summary>
        internal Vector4[] constants;
        /// <summary>Bit i: the program loads from read slot i.</summary>
        internal int readSlots;
        /// <summary>Bit j: the program stores to write slot j.</summary>
        internal int writeSlots;

        internal NativeArray<JobInstruction> native;
        internal UnityEngine.Object owner;
        internal bool owned;
        /// <summary>Set by <see cref="JobVerifier.Verify"/> when every check passed. Nothing else is ever run.</summary>
        internal bool verified;
        /// <summary>Scheduled runs of it that have not been finished yet.</summary>
        internal int pending;
        /// <summary>Its node has let go of it: the native copy is freed once nothing is running it.</summary>
        internal bool released;

        public int InstructionCount => instructions.Length;
        /// <summary>Values the caller passes with every run, in the order the builder handed them out.</summary>
        public int UniformCount => uniformCount;
        public int Registers => registers;
        public bool ReadsSlot(int slot) => (readSlots & (1 << slot)) != 0;
        public bool WritesSlot(int slot) => (writeSlots & (1 << slot)) != 0;
    }

    /// <summary>
    /// Builds a <see cref="JobProgram"/>. Values are named by the number each call returns. Build() orders the
    /// constant loads first and the stores last, packs the values into as few registers as their lifetimes allow,
    /// and verifies the result.
    /// </summary>
    public sealed class JobProgramBuilder
    {
        const ushort FixedFlag = 0x8000;

        readonly List<JobInstruction> loads = new List<JobInstruction>();
        readonly List<JobInstruction> code = new List<JobInstruction>();
        readonly List<JobInstruction> stores = new List<JobInstruction>();
        readonly List<Vector4> constants = new List<Vector4>();
        readonly Dictionary<Vector4, int> constantValue = new Dictionary<Vector4, int>();
        readonly int[] slotValue = new int[JobOps.ReadSlots];
        int indexValue = -1;
        int uniforms;
        int values;
        string problem;

        public JobProgramBuilder()
        {
            for (int i = 0; i < slotValue.Length; i++) slotValue[i] = -1;
        }

        /// <summary>The instructions so far, without the stores.</summary>
        public int Count => loads.Count + code.Count;

        int NewValue()
        {
            if (values >= JobLimits.MaxInstructions) { problem = problem ?? JobLimits.TooLong; return 0; }
            return values++;
        }

        /// <summary>A value the caller supplies with every run. uniformIndex is its place in the run's uniforms.</summary>
        public int Uniform(out int uniformIndex)
        {
            uniformIndex = uniforms++;
            int v = NewValue();
            loads.Add(new JobInstruction { op = (ushort)JobOp.LoadConst, dst = (ushort)v, a = (ushort)uniformIndex });
            return v;
        }

        public int Constant(float x) => Constant(new Vector4(x, x, x, x));

        public int Constant(Vector4 value)
        {
            if (constantValue.TryGetValue(value, out int known)) return known;
            if (constants.Count >= JobLimits.MaxConstants) { problem = problem ?? JobLimits.TooLong; return 0; }
            int index = constants.Count;
            constants.Add(value);
            int v = NewValue();
            loads.Add(new JobInstruction { op = (ushort)JobOp.LoadConst, dst = (ushort)v, a = (ushort)(FixedFlag | index) });
            constantValue[value] = v;
            return v;
        }

        /// <summary>The element of the buffer in a read slot (0 to 7).</summary>
        public int Load(int readSlot)
        {
            if (readSlot < 0 || readSlot >= JobOps.ReadSlots) { problem = problem ?? "read slot out of range"; return 0; }
            if (slotValue[readSlot] >= 0) return slotValue[readSlot];
            int v = NewValue();
            code.Add(new JobInstruction { op = (ushort)JobOp.LoadBuffer, dst = (ushort)v, a = (ushort)readSlot });
            slotValue[readSlot] = v;
            return v;
        }

        public int Index()
        {
            if (indexValue >= 0) return indexValue;
            int v = NewValue();
            code.Add(new JobInstruction { op = (ushort)JobOp.LoadIndex, dst = (ushort)v });
            indexValue = v;
            return v;
        }

        /// <summary>An instruction that produces a value. Fields that hold lane counts or lane numbers take the number itself.</summary>
        public int Op(JobOp op, int a = 0, int b = 0, int c = 0, int d = 0)
        {
            if (!JobOps.TryGet((ushort)op, out var sig) || !sig.writes || op == JobOp.LoadConst || op == JobOp.LoadBuffer || op == JobOp.LoadIndex)
            {
                problem = problem ?? ("not a value instruction: " + op);
                return 0;
            }
            if (!FieldFits(sig.a, a) || !FieldFits(sig.b, b) || !FieldFits(sig.c, c) || !FieldFits(sig.d, d))
            {
                problem = problem ?? ("bad operand for " + op);
                return 0;
            }
            int v = NewValue();
            code.Add(new JobInstruction { op = (ushort)op, dst = (ushort)v, a = (ushort)a, b = (ushort)b, c = (ushort)c, d = (ushort)d });
            return v;
        }

        bool FieldFits(JobField field, int value)
        {
            switch (field)
            {
                case JobField.None: return value == 0;
                case JobField.Reg: return value >= 0 && value < values;
                case JobField.Lanes: return value >= 1 && value <= 4;
                case JobField.Lane: return value >= 0 && value <= 3;
                default: return false;
            }
        }

        /// <summary>Writes a value to the element of the buffer in a write slot (0 to 3), keeping the first lanes and zeroing the rest.</summary>
        public void Store(int writeSlot, int value, int lanes)
        {
            if (writeSlot < 0 || writeSlot >= JobOps.WriteSlots) { problem = problem ?? "write slot out of range"; return; }
            if (value < 0 || value >= values || lanes < 1 || lanes > 4) { problem = problem ?? "bad store"; return; }
            for (int i = 0; i < stores.Count; i++)
                if (stores[i].a == writeSlot) { problem = problem ?? "two stores to one slot"; return; }
            stores.Add(new JobInstruction { op = (ushort)JobOp.Store, a = (ushort)writeSlot, b = (ushort)value, c = (ushort)lanes });
        }

        public JobProgram Build(out string error)
        {
            error = problem;
            if (error != null) return null;

            int total = loads.Count + code.Count + stores.Count;
            if (total > JobLimits.MaxInstructions) { error = JobLimits.TooLong; return null; }

            var all = new JobInstruction[total];
            loads.CopyTo(all, 0);
            code.CopyTo(all, loads.Count);
            stores.CopyTo(all, loads.Count + code.Count);

            // Where each value is read last.
            var lastRead = new int[values];
            for (int v = 0; v < values; v++) lastRead[v] = -1;
            for (int k = 0; k < total; k++)
            {
                JobOps.TryGet(all[k].op, out var sig);
                for (int f = 0; f < 4; f++)
                    if (sig.Field(f) == JobField.Reg) lastRead[JobOps.Field(all[k], f)] = k;
            }

            // Registers: one each for the constants (they are filled once per batch, so nothing else may use them),
            // then the smallest free one for every other value. A value's register is free again after its last read,
            // and an instruction may write the register it has just read: every instruction reads an element's
            // operands before it writes that element.
            var register = new int[values];
            int next = 0;
            for (int k = 0; k < loads.Count; k++) register[all[k].dst] = next++;
            var free = new Stack<int>();
            var freed = new List<int>(4);
            for (int k = loads.Count; k < total; k++)
            {
                JobOps.TryGet(all[k].op, out var sig);
                var ins = all[k];
                freed.Clear();
                for (int f = 0; f < 4; f++)
                {
                    if (sig.Field(f) != JobField.Reg) continue;
                    int v = JobOps.Field(ins, f);
                    int r = register[v];
                    SetField(ref ins, f, (ushort)r);
                    bool constant = r < loads.Count;
                    if (!constant && lastRead[v] == k && !freed.Contains(r)) freed.Add(r);
                }
                for (int i = 0; i < freed.Count; i++) free.Push(freed[i]);
                if (sig.writes)
                {
                    int r = free.Count > 0 ? free.Pop() : next++;
                    register[ins.dst] = r;
                    if (lastRead[ins.dst] < 0) free.Push(r); // never read
                    ins.dst = (ushort)r;
                }
                all[k] = ins;
            }
            for (int k = 0; k < loads.Count; k++)
            {
                var ins = all[k];
                ins.dst = (ushort)register[ins.dst];
                if ((ins.a & FixedFlag) != 0) ins.a = (ushort)(uniforms + (ins.a & ~FixedFlag));
                all[k] = ins;
            }

            var program = new JobProgram
            {
                instructions = all,
                prologue = loads.Count,
                registers = Math.Max(next, 1),
                uniformCount = uniforms,
                constants = constants.ToArray(),
            };
            if (!JobVerifier.Verify(program, out error)) return null;
            return program;
        }

        static void SetField(ref JobInstruction i, int field, ushort value)
        {
            switch (field)
            {
                case 0: i.a = value; break;
                case 1: i.b = value; break;
                case 2: i.c = value; break;
                default: i.d = value; break;
            }
        }
    }

    /// <summary>
    /// Checks a program before it may run. Player builds have no bounds checks on native arrays, so this is what keeps
    /// the interpreter inside its registers, its constants and its buffer slots. It also fills in which slots the
    /// program uses.
    /// </summary>
    public static class JobVerifier
    {
        public static bool Verify(JobProgram program, out string error)
        {
            error = null;
            if (program == null || program.instructions == null) { error = "no program"; return false; }
            program.verified = false;
            var code = program.instructions;
            if (code.Length == 0) { error = "the program is empty"; return false; }
            if (code.Length > JobLimits.MaxInstructions) { error = JobLimits.TooLong; return false; }
            if (program.registers < 1 || program.registers > JobLimits.MaxRegisters) { error = JobLimits.TooManyRegisters; return false; }
            if (program.prologue < 0 || program.prologue > code.Length) { error = "bad prologue"; return false; }
            if (program.uniformCount < 0 || program.constants == null) { error = "bad constants"; return false; }
            int constantCount = program.uniformCount + program.constants.Length;
            if (constantCount > JobLimits.MaxConstants * 2) { error = JobLimits.TooLong; return false; }

            var written = new bool[program.registers];
            var constantRegister = new bool[program.registers];
            int readSlots = 0, writeSlots = 0;
            bool stored = false;

            for (int k = 0; k < code.Length; k++)
            {
                var ins = code[k];
                if (!JobOps.TryGet(ins.op, out var sig)) { error = "unknown instruction at " + k; return false; }
                bool inPrologue = k < program.prologue;
                if (inPrologue != (ins.op == (ushort)JobOp.LoadConst)) { error = "constant loads must be the prologue, at " + k; return false; }
                if (stored && ins.op != (ushort)JobOp.Store) { error = "stores must come last, at " + k; return false; }

                for (int f = 0; f < 4; f++)
                {
                    int value = JobOps.Field(ins, f);
                    switch (sig.Field(f))
                    {
                        case JobField.None:
                            if (value != 0) { error = "unused field set at " + k; return false; }
                            break;
                        case JobField.Reg:
                            if (value >= program.registers || !written[value]) { error = "register read before it is written at " + k; return false; }
                            break;
                        case JobField.Const:
                            if (value >= constantCount) { error = "constant out of range at " + k; return false; }
                            break;
                        case JobField.ReadSlot:
                            if (value >= JobOps.ReadSlots) { error = "read slot out of range at " + k; return false; }
                            readSlots |= 1 << value;
                            break;
                        case JobField.WriteSlot:
                            if (value >= JobOps.WriteSlots) { error = "write slot out of range at " + k; return false; }
                            if ((writeSlots & (1 << value)) != 0) { error = "two stores to one slot at " + k; return false; }
                            writeSlots |= 1 << value;
                            break;
                        case JobField.Lanes:
                            if (value < 1 || value > 4) { error = "lane count out of range at " + k; return false; }
                            break;
                        case JobField.Lane:
                            if (value > 3) { error = "lane out of range at " + k; return false; }
                            break;
                    }
                }

                if (sig.writes)
                {
                    if (ins.dst >= program.registers) { error = "register out of range at " + k; return false; }
                    // A constant's register is filled once per batch, so nothing may write it again.
                    if (constantRegister[ins.dst]) { error = "constant register written at " + k; return false; }
                    if (inPrologue) constantRegister[ins.dst] = true;
                    written[ins.dst] = true;
                }
                else
                {
                    if (ins.dst != 0) { error = "unused field set at " + k; return false; }
                    stored = true;
                }
            }

            program.readSlots = readSlots;
            program.writeSlots = writeSlots;
            program.verified = true;
            return true;
        }
    }

    /// <summary>
    /// The limits a world's jobs live within, in one place. A refusal starts with "LIMIT:" (as BSAssetDatabase's do).
    /// PROVISIONAL: the numbers are placeholders until the Stage 1 measurements set them.
    /// </summary>
    public static class JobLimits
    {
        public const int MaxInstructions = 1024;
        public const int MaxRegisters = 256;
        public const int MaxConstants = 512;
        public const int MaxBufferLength = 1 << 20;
        public const int MaxBuffers = 256;
        public const long MaxBufferBytes = 64L << 20;
        public const int MaxTransformsPerGroup = 1 << 16;
        public const int MaxTransformGroups = 64;
        /// <summary>Over all groups together.</summary>
        public const int MaxGroupedTransforms = 1 << 18;
        /// <summary>Programs with a native copy: one for each job node of each graph instance that has run.</summary>
        public const int MaxPrograms = 2048;
        /// <summary>Runs waiting for their completion point.</summary>
        public const int MaxPendingRuns = 4096;
        /// <summary>Elements times instructions, and objects times (buffers + 1) for transform reads and writes, over every run scheduled in one frame. Every job is finished within a frame, so this also bounds the longest wait.</summary>
        public const long MaxWorkPerFrame = 1L << 24;
        /// <summary>Elements a frame may put through Parallel For Each's main-thread loop.</summary>
        public const int MaxLoopElementsPerFrame = 1 << 14;
        /// <summary>Spare arrays kept for the next runs' constants. More than this are freed as they come back.</summary>
        public const int MaxSpareConstants = 32;

        public const string TooLong = "LIMIT: the maths behind this node is too long for one job";
        public const string TooManyRegisters = "LIMIT: the maths behind this node keeps too many values at once for one job";
        public const string BufferTooLong = "LIMIT: a buffer may hold at most 1,048,576 elements";
        public const string TooManyBuffers = "LIMIT: this world holds as many buffers as it may";
        public const string TooManyBytes = "LIMIT: this world's buffers hold as much memory as they may";
        public const string GroupTooLarge = "LIMIT: a transform group may hold at most 65,536 objects";
        public const string TooManyGroups = "LIMIT: this world holds as many transform groups as it may";
        public const string TooManyGrouped = "LIMIT: this world's transform groups hold as many objects as they may (262,144)";
        public const string TooManyPrograms = "LIMIT: this world has as many job nodes running as it may";
        public const string TooManyRuns = "LIMIT: too many job runs are waiting to finish; this one was not started";
        public const string TooMuchWork = "LIMIT: this frame's jobs already hold as much work as a frame may (elements times maths nodes, and objects times buffers for transform reads and writes); this run was not started";
        public const string TooManyLoopElements = "LIMIT: this frame's main-thread loops already cover as many elements as a frame may (16,384); this run was not started";
    }
}
