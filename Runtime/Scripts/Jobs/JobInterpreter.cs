using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace BS.Jobs
{
    /// <summary>
    /// Runs a <see cref="JobProgram"/> over a range of elements. Burst compiles this interpreter with the app; the
    /// program is data. It works a chunk of elements at a time: each instruction loops over the chunk, so the cost of
    /// reading an instruction is shared by the whole chunk.
    /// Only programs that passed <see cref="JobVerifier"/> may be given to it: it does no checks of its own.
    /// </summary>
    internal static class JobInterpreter
    {
        /// <summary>
        /// True once a batch has run as managed code and not as Burst's (Burst leaves the call out of what it compiles).
        /// For tests and measurements: a number taken while this is true is not a Burst number.
        /// </summary>
        internal static bool RanManaged;

        [BurstDiscard]
        internal static void NoteManaged() => RanManaged = true;

        /// <summary>What every variant of the job carries. The write buffers are fields of the variants.</summary>
        internal struct Shared
        {
            [ReadOnly] public NativeArray<JobInstruction> program;
            [ReadOnly] public NativeArray<float4> constants;
            [ReadOnly] public NativeArray<float4> r0;
            [ReadOnly] public NativeArray<float4> r1;
            [ReadOnly] public NativeArray<float4> r2;
            [ReadOnly] public NativeArray<float4> r3;
            [ReadOnly] public NativeArray<float4> r4;
            [ReadOnly] public NativeArray<float4> r5;
            [ReadOnly] public NativeArray<float4> r6;
            [ReadOnly] public NativeArray<float4> r7;
            /// <summary>Byte i: where read slot i's elements come from. 0 to 7 is a read field, 8 to 11 a write field (a buffer the run both reads and writes is bound once, as a write field).</summary>
            public ulong readMap;
            /// <summary>Byte j: the write field for write slot j.</summary>
            public uint writeMap;
            public int prologue;
            public int registers;
            public int chunk;
            /// <summary>Added to the position in the bound range to give the element's index in its buffer.</summary>
            public int indexBase;
        }

        const float MinNormal = 1.17549435E-38f;
        const float Degrees = 57.29578f;

        static bool4 LaneMask(int lanes) => new bool4(lanes > 0, lanes > 1, lanes > 2, lanes > 3);

        static float4 Approximately(float4 x, float4 y)
        {
            // Mathf.Approximately. Its floor is 8 of the smallest float, which a flush-to-zero processor mode makes 0;
            // the smallest normal float keeps "0 is about 0" true everywhere.
            var close = math.abs(y - x) < math.max(1E-06f * math.max(math.abs(x), math.abs(y)), MinNormal * 8f);
            return math.select(float4.zero, new float4(1f), close);
        }

        public static void Run(ref Shared s, NativeArray<float4> w0, NativeArray<float4> w1, NativeArray<float4> w2,
            NativeArray<float4> w3, int start, int count)
        {
            int chunk = s.chunk;
            var program = s.program;
            var constants = s.constants;
            var regs = new NativeArray<float4>(s.registers * chunk, Allocator.Temp, NativeArrayOptions.UninitializedMemory);

            for (int pc = 0; pc < s.prologue; pc++)
            {
                var ins = program[pc];
                var value = constants[ins.a];
                int d = ins.dst * chunk;
                for (int i = 0; i < chunk; i++) regs[d + i] = value;
            }

            int length = program.Length;
            for (int offset = 0; offset < count; offset += chunk)
            {
                int n = math.min(chunk, count - offset);
                int first = start + offset;

                for (int pc = s.prologue; pc < length; pc++)
                {
                    var ins = program[pc];
                    int d = ins.dst * chunk;
                    int a = ins.a * chunk;
                    int b = ins.b * chunk;
                    int c = ins.c * chunk;

                    switch ((JobOp)ins.op)
                    {
                        case JobOp.LoadBuffer:
                        {
                            int from = (int)((s.readMap >> (ins.a * 8)) & 0xFF);
                            NativeArray<float4> source;
                            switch (from)
                            {
                                case 0: source = s.r0; break;
                                case 1: source = s.r1; break;
                                case 2: source = s.r2; break;
                                case 3: source = s.r3; break;
                                case 4: source = s.r4; break;
                                case 5: source = s.r5; break;
                                case 6: source = s.r6; break;
                                case 7: source = s.r7; break;
                                case 8: source = w0; break;
                                case 9: source = w1; break;
                                case 10: source = w2; break;
                                default: source = w3; break;
                            }
                            NativeArray<float4>.Copy(source, first, regs, d, n);
                            break;
                        }
                        case JobOp.LoadIndex:
                        {
                            int index = s.indexBase + first;
                            for (int i = 0; i < n; i++) regs[d + i] = new float4((float)(index + i));
                            break;
                        }
                        case JobOp.Store:
                        {
                            int to = (int)((s.writeMap >> (ins.a * 8)) & 0xFF);
                            NativeArray<float4> target;
                            switch (to)
                            {
                                case 0: target = w0; break;
                                case 1: target = w1; break;
                                case 2: target = w2; break;
                                default: target = w3; break;
                            }
                            if (ins.c >= 4)
                            {
                                NativeArray<float4>.Copy(regs, b, target, first, n);
                            }
                            else
                            {
                                var keep = LaneMask(ins.c);
                                for (int i = 0; i < n; i++) target[first + i] = math.select(float4.zero, regs[b + i], keep);
                            }
                            break;
                        }

                        case JobOp.Add: for (int i = 0; i < n; i++) regs[d + i] = regs[a + i] + regs[b + i]; break;
                        case JobOp.Sub: for (int i = 0; i < n; i++) regs[d + i] = regs[a + i] - regs[b + i]; break;
                        case JobOp.Mul: for (int i = 0; i < n; i++) regs[d + i] = regs[a + i] * regs[b + i]; break;
                        case JobOp.Div: for (int i = 0; i < n; i++) regs[d + i] = regs[a + i] / regs[b + i]; break;
                        case JobOp.Mod: for (int i = 0; i < n; i++) regs[d + i] = math.fmod(regs[a + i], regs[b + i]); break;
                        case JobOp.IntDiv:
                            for (int i = 0; i < n; i++)
                            {
                                var y = regs[b + i];
                                regs[d + i] = math.select(math.trunc(regs[a + i] / y), float4.zero, y == 0f);
                            }
                            break;
                        case JobOp.IntMod:
                            for (int i = 0; i < n; i++)
                            {
                                var y = regs[b + i];
                                regs[d + i] = math.select(math.fmod(regs[a + i], y), float4.zero, y == 0f);
                            }
                            break;
                        case JobOp.Min: for (int i = 0; i < n; i++) regs[d + i] = math.min(regs[a + i], regs[b + i]); break;
                        case JobOp.Max: for (int i = 0; i < n; i++) regs[d + i] = math.max(regs[a + i], regs[b + i]); break;
                        case JobOp.Pow: for (int i = 0; i < n; i++) regs[d + i] = math.pow(regs[a + i], regs[b + i]); break;
                        case JobOp.Atan2: for (int i = 0; i < n; i++) regs[d + i] = math.atan2(regs[a + i], regs[b + i]); break;

                        case JobOp.Neg: for (int i = 0; i < n; i++) regs[d + i] = -regs[a + i]; break;
                        case JobOp.Abs: for (int i = 0; i < n; i++) regs[d + i] = math.abs(regs[a + i]); break;
                        case JobOp.Floor: for (int i = 0; i < n; i++) regs[d + i] = math.floor(regs[a + i]); break;
                        case JobOp.Ceil: for (int i = 0; i < n; i++) regs[d + i] = math.ceil(regs[a + i]); break;
                        case JobOp.Round: for (int i = 0; i < n; i++) regs[d + i] = math.round(regs[a + i]); break;
                        case JobOp.Trunc: for (int i = 0; i < n; i++) regs[d + i] = math.trunc(regs[a + i]); break;
                        case JobOp.Sign: for (int i = 0; i < n; i++) regs[d + i] = math.select(new float4(-1f), new float4(1f), regs[a + i] >= 0f); break;
                        case JobOp.Sqrt: for (int i = 0; i < n; i++) regs[d + i] = math.sqrt(regs[a + i]); break;
                        case JobOp.Sin: for (int i = 0; i < n; i++) regs[d + i] = math.sin(regs[a + i]); break;
                        case JobOp.Cos: for (int i = 0; i < n; i++) regs[d + i] = math.cos(regs[a + i]); break;
                        case JobOp.Tan: for (int i = 0; i < n; i++) regs[d + i] = math.tan(regs[a + i]); break;
                        case JobOp.Asin: for (int i = 0; i < n; i++) regs[d + i] = math.asin(regs[a + i]); break;
                        case JobOp.Acos: for (int i = 0; i < n; i++) regs[d + i] = math.acos(regs[a + i]); break;
                        case JobOp.Atan: for (int i = 0; i < n; i++) regs[d + i] = math.atan(regs[a + i]); break;
                        case JobOp.Exp: for (int i = 0; i < n; i++) regs[d + i] = math.exp(regs[a + i]); break;
                        case JobOp.Log: for (int i = 0; i < n; i++) regs[d + i] = math.log(regs[a + i]); break;
                        case JobOp.Saturate: for (int i = 0; i < n; i++) regs[d + i] = math.saturate(regs[a + i]); break;

                        case JobOp.Clamp:
                            for (int i = 0; i < n; i++)
                            {
                                var x = regs[a + i];
                                var low = regs[b + i];
                                var high = regs[c + i];
                                // Mathf.Clamp: below the low bound first, then above the high one.
                                regs[d + i] = math.select(math.select(x, high, x > high), low, x < low);
                            }
                            break;
                        case JobOp.Lerp:
                            for (int i = 0; i < n; i++)
                            {
                                var x = regs[a + i];
                                regs[d + i] = x + (regs[b + i] - x) * math.saturate(regs[c + i]);
                            }
                            break;
                        case JobOp.LerpUnclamped:
                            for (int i = 0; i < n; i++)
                            {
                                var x = regs[a + i];
                                regs[d + i] = x + (regs[b + i] - x) * regs[c + i];
                            }
                            break;
                        case JobOp.Select:
                            for (int i = 0; i < n; i++) regs[d + i] = math.select(regs[b + i], regs[a + i], regs[c + i] != 0f);
                            break;

                        case JobOp.Lane:
                        {
                            int lane = ins.b;
                            for (int i = 0; i < n; i++) regs[d + i] = new float4(regs[a + i][lane]);
                            break;
                        }
                        case JobOp.Mask:
                        {
                            var keep = LaneMask(ins.b);
                            for (int i = 0; i < n; i++) regs[d + i] = math.select(float4.zero, regs[a + i], keep);
                            break;
                        }
                        case JobOp.Make:
                        {
                            int e = ins.d * chunk;
                            for (int i = 0; i < n; i++)
                                regs[d + i] = new float4(regs[a + i].x, regs[b + i].x, regs[c + i].x, regs[e + i].x);
                            break;
                        }

                        case JobOp.Dot:
                        {
                            var keep = LaneMask(ins.c);
                            for (int i = 0; i < n; i++)
                                regs[d + i] = new float4(math.dot(math.select(float4.zero, regs[a + i], keep), math.select(float4.zero, regs[b + i], keep)));
                            break;
                        }
                        case JobOp.Length:
                        {
                            var keep = LaneMask(ins.b);
                            for (int i = 0; i < n; i++) regs[d + i] = new float4(math.length(math.select(float4.zero, regs[a + i], keep)));
                            break;
                        }
                        case JobOp.LengthSq:
                        {
                            var keep = LaneMask(ins.b);
                            for (int i = 0; i < n; i++) regs[d + i] = new float4(math.lengthsq(math.select(float4.zero, regs[a + i], keep)));
                            break;
                        }
                        case JobOp.Distance:
                        {
                            var keep = LaneMask(ins.c);
                            for (int i = 0; i < n; i++)
                                regs[d + i] = new float4(math.length(math.select(float4.zero, regs[a + i] - regs[b + i], keep)));
                            break;
                        }
                        case JobOp.Normalize:
                        {
                            if (ins.b == 1)
                            {
                                for (int i = 0; i < n; i++)
                                {
                                    var x = regs[a + i];
                                    regs[d + i] = math.select(x / math.abs(x), float4.zero, x == 0f);
                                }
                            }
                            else
                            {
                                var keep = LaneMask(ins.b);
                                for (int i = 0; i < n; i++)
                                {
                                    var v = math.select(float4.zero, regs[a + i], keep);
                                    float magnitude = math.length(v);
                                    regs[d + i] = magnitude > 1E-05f ? v / magnitude : float4.zero;
                                }
                            }
                            break;
                        }
                        case JobOp.Cross:
                            for (int i = 0; i < n; i++) regs[d + i] = new float4(math.cross(regs[a + i].xyz, regs[b + i].xyz), 0f);
                            break;
                        case JobOp.Angle:
                        {
                            var keep = LaneMask(ins.c);
                            for (int i = 0; i < n; i++)
                            {
                                var from = math.select(float4.zero, regs[a + i], keep);
                                var to = math.select(float4.zero, regs[b + i], keep);
                                float scale = math.sqrt(math.lengthsq(from) * math.lengthsq(to));
                                float angle = scale < 1E-15f ? 0f : math.acos(math.clamp(math.dot(from, to) / scale, -1f, 1f)) * Degrees;
                                regs[d + i] = new float4(angle);
                            }
                            break;
                        }
                        case JobOp.Project:
                        {
                            var keep = LaneMask(ins.c);
                            for (int i = 0; i < n; i++)
                            {
                                var v = math.select(float4.zero, regs[a + i], keep);
                                var on = math.select(float4.zero, regs[b + i], keep);
                                float size = math.dot(on, on);
                                regs[d + i] = size < MinNormal ? float4.zero : on * math.dot(v, on) / size;
                            }
                            break;
                        }
                        case JobOp.MoveTowards:
                        {
                            int lanes = ins.d;
                            if (lanes == 1)
                            {
                                for (int i = 0; i < n; i++)
                                {
                                    var current = regs[a + i];
                                    var target = regs[b + i];
                                    var step = regs[c + i];
                                    var difference = target - current;
                                    var moved = current + math.select(new float4(-1f), new float4(1f), difference >= 0f) * step;
                                    regs[d + i] = math.select(moved, target, math.abs(difference) <= step);
                                }
                            }
                            else if (lanes == 4)
                            {
                                for (int i = 0; i < n; i++)
                                {
                                    var current = regs[a + i];
                                    var target = regs[b + i];
                                    float step = regs[c + i].x;
                                    var to = target - current;
                                    float magnitude = math.length(to);
                                    regs[d + i] = (magnitude <= step || magnitude == 0f) ? target : current + to / magnitude * step;
                                }
                            }
                            else
                            {
                                var keep = LaneMask(lanes);
                                for (int i = 0; i < n; i++)
                                {
                                    var current = regs[a + i];
                                    var target = regs[b + i];
                                    float step = regs[c + i].x;
                                    var to = math.select(float4.zero, target - current, keep);
                                    float squared = math.dot(to, to);
                                    regs[d + i] = (squared == 0f || (step >= 0f && squared <= step * step))
                                        ? target
                                        : current + to / math.sqrt(squared) * step;
                                }
                            }
                            break;
                        }

                        case JobOp.Less: for (int i = 0; i < n; i++) regs[d + i] = math.select(float4.zero, new float4(1f), regs[a + i] < regs[b + i]); break;
                        case JobOp.Greater: for (int i = 0; i < n; i++) regs[d + i] = math.select(float4.zero, new float4(1f), regs[a + i] > regs[b + i]); break;
                        case JobOp.LessOrApprox:
                            for (int i = 0; i < n; i++)
                            {
                                var x = regs[a + i];
                                var y = regs[b + i];
                                regs[d + i] = math.select(Approximately(x, y), new float4(1f), x < y);
                            }
                            break;
                        case JobOp.GreaterOrApprox:
                            for (int i = 0; i < n; i++)
                            {
                                var x = regs[a + i];
                                var y = regs[b + i];
                                regs[d + i] = math.select(Approximately(x, y), new float4(1f), x > y);
                            }
                            break;
                        case JobOp.Approx: for (int i = 0; i < n; i++) regs[d + i] = Approximately(regs[a + i], regs[b + i]); break;
                        case JobOp.NotApprox: for (int i = 0; i < n; i++) regs[d + i] = 1f - Approximately(regs[a + i], regs[b + i]); break;
                        case JobOp.Equal: for (int i = 0; i < n; i++) regs[d + i] = math.select(float4.zero, new float4(1f), regs[a + i] == regs[b + i]); break;
                        case JobOp.NotEqual: for (int i = 0; i < n; i++) regs[d + i] = math.select(float4.zero, new float4(1f), regs[a + i] != regs[b + i]); break;
                        case JobOp.LessOrEqual: for (int i = 0; i < n; i++) regs[d + i] = math.select(float4.zero, new float4(1f), regs[a + i] <= regs[b + i]); break;
                        case JobOp.GreaterOrEqual: for (int i = 0; i < n; i++) regs[d + i] = math.select(float4.zero, new float4(1f), regs[a + i] >= regs[b + i]); break;
                        case JobOp.And: for (int i = 0; i < n; i++) regs[d + i] = math.select(float4.zero, new float4(1f), (regs[a + i] != 0f) & (regs[b + i] != 0f)); break;
                        case JobOp.Or: for (int i = 0; i < n; i++) regs[d + i] = math.select(float4.zero, new float4(1f), (regs[a + i] != 0f) | (regs[b + i] != 0f)); break;
                        case JobOp.Xor: for (int i = 0; i < n; i++) regs[d + i] = math.select(float4.zero, new float4(1f), (regs[a + i] != 0f) ^ (regs[b + i] != 0f)); break;
                        case JobOp.Not: for (int i = 0; i < n; i++) regs[d + i] = math.select(new float4(1f), float4.zero, regs[a + i] != 0f); break;
                        default:
                            // The verifier lets nothing else through. Should an instruction ever be added to the table
                            // and not here, its result is zeros and not whatever the register happened to hold.
                            for (int i = 0; i < n; i++) regs[d + i] = float4.zero;
                            break;
                    }
                }
            }

            regs.Dispose();
        }
    }

    // One job per number of written buffers: an unused write field would need a stand-in array, and two runs at once
    // may not share a writable one. Unused read fields share a read-only stand-in.

    [BurstCompile]
    internal struct InterpreterJob1 : IJobParallelForBatch
    {
        public JobInterpreter.Shared shared;
        public NativeArray<float4> w0;

        public void Execute(int startIndex, int count)
        {
            JobInterpreter.NoteManaged();
            JobInterpreter.Run(ref shared, w0, default, default, default, startIndex, count);
        }
    }

    [BurstCompile]
    internal struct InterpreterJob2 : IJobParallelForBatch
    {
        public JobInterpreter.Shared shared;
        public NativeArray<float4> w0;
        public NativeArray<float4> w1;

        public void Execute(int startIndex, int count)
        {
            JobInterpreter.NoteManaged();
            JobInterpreter.Run(ref shared, w0, w1, default, default, startIndex, count);
        }
    }

    [BurstCompile]
    internal struct InterpreterJob3 : IJobParallelForBatch
    {
        public JobInterpreter.Shared shared;
        public NativeArray<float4> w0;
        public NativeArray<float4> w1;
        public NativeArray<float4> w2;

        public void Execute(int startIndex, int count)
        {
            JobInterpreter.NoteManaged();
            JobInterpreter.Run(ref shared, w0, w1, w2, default, startIndex, count);
        }
    }

    [BurstCompile]
    internal struct InterpreterJob4 : IJobParallelForBatch
    {
        public JobInterpreter.Shared shared;
        public NativeArray<float4> w0;
        public NativeArray<float4> w1;
        public NativeArray<float4> w2;
        public NativeArray<float4> w3;

        public void Execute(int startIndex, int count)
        {
            JobInterpreter.NoteManaged();
            JobInterpreter.Run(ref shared, w0, w1, w2, w3, startIndex, count);
        }
    }
}
