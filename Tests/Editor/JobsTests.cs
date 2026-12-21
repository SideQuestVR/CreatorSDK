using System;
using System.Collections.Generic;
using BS.Jobs;
using BS.VisualScripting;
using NUnit.Framework;
using Unity.VisualScripting;
using UnityEngine;
using UnityEngine.TestTools;

namespace BS.SDKEditor.Tests
{
    /// <summary>
    /// The BS\Jobs nodes: the interpreter's instructions against the same maths in plain C#, the verifier, the job
    /// runner's ordering and lifetime rules, and the translator on graphs built in code. The parity tests run every
    /// node the translator knows twice, as a job and as the main-thread loop, and compare.
    /// Unity's job safety system is on in the editor, so a dependency the runner misses throws here.
    /// </summary>
    public class JobsTests
    {
        const int N = 203; // not a multiple of any chunk size used

        [SetUp]
        public void SetUp()
        {
            BSJobWorld.DisposeAll();
            ResetSwitches();
            // The tests are small; without this every run would go straight through and no job would be scheduled.
            BSJobSwitches.InlineBelowWork = 0;
            // Edit mode has no frames, so one frame's budgets and one warning per five seconds would span every test.
            BSJobWorld.ResetFrameBudgets();
            BSJobLog.Forget();
        }

        [TearDown]
        public void TearDown()
        {
            BSJobWorld.DisposeAll();
            ResetSwitches();
        }

        static void ResetSwitches()
        {
            BSJobSwitches.RunOnMainThread = false;
            BSJobSwitches.InterpretInline = false;
            BSJobSwitches.Chunk = 64;
            BSJobSwitches.InlineBelowWork = BSJobSwitches.DefaultInlineBelowWork;
            BSJobSwitches.FrameBudgets = true;
        }

        // ------------------------------------------------------------------ helpers

        static bool Close(float expected, float actual)
        {
            if (float.IsNaN(expected) || float.IsNaN(actual)) return float.IsNaN(expected) && float.IsNaN(actual);
            if (float.IsInfinity(expected) || float.IsInfinity(actual)) return expected == actual;
            return Mathf.Abs(expected - actual) <= 1e-4f * Mathf.Max(1f, Mathf.Abs(expected));
        }

        static void AssertClose(Vector4 expected, Vector4 actual, int lanes, string what)
        {
            for (int l = 0; l < lanes; l++)
                if (!Close(expected[l], actual[l])) Assert.Fail(what + ": expected " + expected.ToString("R") + ", got " + actual.ToString("R"));
        }

        static BSBuffer Make(BSBufferKind kind, int length, string name = null, UnityEngine.Object owner = null)
        {
            var buffer = BSJobWorld.CreateBuffer(kind, length, name, owner, out string error);
            Assert.IsNotNull(buffer, error);
            return buffer;
        }

        static BSBuffer Filled(BSBufferKind kind, int seed, float low = -4f, float high = 4f)
        {
            var buffer = Make(kind, N);
            var random = new System.Random(seed);
            for (int i = 0; i < N; i++)
            {
                Vector4 v;
                if (kind == BSBufferKind.Integer)
                {
                    int whole = random.Next(1, 10) * (random.Next(2) == 0 ? -1 : 1);
                    v = new Vector4(whole, whole, whole, whole);
                }
                else
                {
                    v = new Vector4(Range(random, low, high), Range(random, low, high), Range(random, low, high), Range(random, low, high));
                }
                buffer.SetStored(i, v);
            }
            return buffer;
        }

        static float Range(System.Random random, float low, float high) => low + (float)random.NextDouble() * (high - low);

        static Vector4[] Read(BSBuffer buffer)
        {
            var values = new Vector4[buffer.Length];
            for (int i = 0; i < values.Length; i++) values[i] = buffer.GetStored(i);
            return values;
        }

        static void Run(JobProgram program, BSBuffer[] ins, BSBuffer[] outs, Vector4[] uniforms = null, int start = 0, int count = -1)
        {
            var run = new BSProgramRun { program = program, inputs = ins, outputs = outs, uniforms = uniforms, start = start, count = count };
            Assert.IsTrue(BSJobWorld.Schedule(run, out string error), error);
            BSJobWorld.CompleteAllNow();
        }

        // ------------------------------------------------------------------ the interpreter

        [TestCase(1)]
        [TestCase(7)]
        [TestCase(64)]
        public void AProgramAddsTwoBuffers_AtAnyChunkSize(int chunk)
        {
            BSJobSwitches.Chunk = chunk;
            var a = Filled(BSBufferKind.Vector4, 1);
            var b = Filled(BSBufferKind.Vector4, 2);
            var result = Make(BSBufferKind.Vector4, N);
            var builder = new JobProgramBuilder();
            builder.Store(0, builder.Op(JobOp.Add, builder.Load(0), builder.Load(1)), 4);
            var program = builder.Build(out string error);
            Assert.IsNotNull(program, error);

            Run(program, new[] { a, b }, new[] { result });

            for (int i = 0; i < N; i++) AssertClose(a.GetStored(i) + b.GetStored(i), result.GetStored(i), 4, "element " + i);
        }

        [Test]
        public void TheInterpreterRunsAsBurstCode_WhereTheRunSaysItMust()
        {
            // Only the scratch harness makes Burst compile before the first run; elsewhere the first runs may be managed.
            if (Environment.GetEnvironmentVariable("JOBS_EXPECT_BURST") != "1") Assert.Ignore("Checked by Tests~/Jobs/run.sh.");
            var a = Filled(BSBufferKind.Float, 5);
            var result = Make(BSBufferKind.Float, N);
            Run(Simple(), new[] { a }, new[] { result });
            Assert.IsFalse(JobInterpreter.RanManaged, "the interpreter ran as managed code, not as Burst's");
        }

        [Test]
        public void ABufferThatIsReadAndWritten_ReadsEachElementBeforeWritingIt()
        {
            var a = Filled(BSBufferKind.Vector4, 3);
            var before = Read(a);
            var builder = new JobProgramBuilder();
            int doubled = builder.Op(JobOp.Mul, builder.Load(0), builder.Constant(2f));
            builder.Store(0, builder.Op(JobOp.Add, doubled, builder.Index()), 4);
            var program = builder.Build(out string error);
            Assert.IsNotNull(program, error);

            Run(program, new[] { a }, new[] { a });

            for (int i = 0; i < N; i++)
                AssertClose(before[i] * 2f + new Vector4(i, i, i, i), a.GetStored(i), 4, "element " + i);
        }

        [Test]
        public void StartAndCount_TouchOnlyThatRange_AndIndexIsTheElementsOwn()
        {
            var result = Make(BSBufferKind.Float, N);
            var builder = new JobProgramBuilder();
            builder.Store(0, builder.Op(JobOp.Add, builder.Index(), builder.Constant(1000f)), 4);
            var program = builder.Build(out string error);
            Assert.IsNotNull(program, error);

            Run(program, null, new[] { result }, null, 50, 70);

            for (int i = 0; i < N; i++)
                Assert.AreEqual(i >= 50 && i < 120 ? 1000f + i : 0f, result.GetStored(i).x, "element " + i);
        }

        [Test]
        public void AStoreKeepsItsLanes_AndZeroesTheRest()
        {
            var a = Filled(BSBufferKind.Vector4, 4);
            var result = Make(BSBufferKind.Vector4, N);
            var builder = new JobProgramBuilder();
            builder.Store(0, builder.Load(0), 2);
            var program = builder.Build(out string error);
            Assert.IsNotNull(program, error);

            Run(program, new[] { a }, new[] { result });

            var v = a.GetStored(5);
            Assert.AreEqual(new Vector4(v.x, v.y, 0f, 0f), result.GetStored(5));
        }

        struct OpCase
        {
            public JobOp op;
            public int arity;
            public Func<float, float, float, float> expect;
            public float low, high;
        }

        static OpCase Op1(JobOp op, Func<float, float> f, float low = -4f, float high = 4f) =>
            new OpCase { op = op, arity = 1, expect = (a, b, c) => f(a), low = low, high = high };

        static OpCase Op2(JobOp op, Func<float, float, float> f, float low = -4f, float high = 4f) =>
            new OpCase { op = op, arity = 2, expect = (a, b, c) => f(a, b), low = low, high = high };

        static OpCase Op3(JobOp op, Func<float, float, float, float> f, float low = -4f, float high = 4f) =>
            new OpCase { op = op, arity = 3, expect = f, low = low, high = high };

        static float Truth(bool b) => b ? 1f : 0f;

        static IEnumerable<OpCase> NumberOps()
        {
            yield return Op2(JobOp.Add, (a, b) => a + b);
            yield return Op2(JobOp.Sub, (a, b) => a - b);
            yield return Op2(JobOp.Mul, (a, b) => a * b);
            yield return Op2(JobOp.Div, (a, b) => a / b);
            yield return Op2(JobOp.Mod, (a, b) => a % b);
            yield return Op2(JobOp.Min, Mathf.Min);
            yield return Op2(JobOp.Max, Mathf.Max);
            yield return Op2(JobOp.Pow, Mathf.Pow, 0.1f, 4f);
            yield return Op2(JobOp.Atan2, Mathf.Atan2);
            yield return Op1(JobOp.Neg, a => -a);
            yield return Op1(JobOp.Abs, Mathf.Abs);
            yield return Op1(JobOp.Floor, Mathf.Floor);
            yield return Op1(JobOp.Ceil, Mathf.Ceil);
            yield return Op1(JobOp.Round, Mathf.Round);
            yield return Op1(JobOp.Trunc, a => (float)Math.Truncate(a));
            yield return Op1(JobOp.Sign, Mathf.Sign);
            yield return Op1(JobOp.Sqrt, Mathf.Sqrt, 0f, 9f);
            yield return Op1(JobOp.Sin, Mathf.Sin);
            yield return Op1(JobOp.Cos, Mathf.Cos);
            yield return Op1(JobOp.Tan, Mathf.Tan, -1f, 1f);
            yield return Op1(JobOp.Asin, Mathf.Asin, -1f, 1f);
            yield return Op1(JobOp.Acos, Mathf.Acos, -1f, 1f);
            yield return Op1(JobOp.Atan, Mathf.Atan);
            yield return Op1(JobOp.Exp, Mathf.Exp);
            yield return Op1(JobOp.Log, Mathf.Log, 0.05f, 9f);
            yield return Op1(JobOp.Saturate, Mathf.Clamp01);
            yield return Op3(JobOp.Clamp, Mathf.Clamp);
            yield return Op3(JobOp.Lerp, Mathf.Lerp, -1f, 2f);
            yield return Op3(JobOp.LerpUnclamped, Mathf.LerpUnclamped, -1f, 2f);
            yield return Op3(JobOp.Select, (a, b, c) => c != 0f ? a : b);
            yield return Op2(JobOp.Less, (a, b) => Truth(a < b));
            yield return Op2(JobOp.Greater, (a, b) => Truth(a > b));
            yield return Op2(JobOp.LessOrApprox, (a, b) => Truth(a < b || Mathf.Approximately(a, b)));
            yield return Op2(JobOp.GreaterOrApprox, (a, b) => Truth(a > b || Mathf.Approximately(a, b)));
            yield return Op2(JobOp.Approx, (a, b) => Truth(Mathf.Approximately(a, b)));
            yield return Op2(JobOp.NotApprox, (a, b) => Truth(!Mathf.Approximately(a, b)));
            yield return Op2(JobOp.Equal, (a, b) => Truth(a == b));
            yield return Op2(JobOp.NotEqual, (a, b) => Truth(a != b));
            yield return Op2(JobOp.LessOrEqual, (a, b) => Truth(a <= b));
            yield return Op2(JobOp.GreaterOrEqual, (a, b) => Truth(a >= b));
            yield return Op2(JobOp.And, (a, b) => Truth(a != 0f && b != 0f));
            yield return Op2(JobOp.Or, (a, b) => Truth(a != 0f || b != 0f));
            yield return Op2(JobOp.Xor, (a, b) => Truth((a != 0f) != (b != 0f)));
            yield return Op1(JobOp.Not, a => Truth(a == 0f));
        }

        [Test]
        public void EveryNumberInstruction_GivesWhatTheSameMathsInCSharpGives()
        {
            int seed = 10;
            foreach (var c in NumberOps())
            {
                var a = Filled(BSBufferKind.Float, seed++, c.low, c.high);
                var b = Filled(BSBufferKind.Float, seed++, c.low, c.high);
                var third = Filled(BSBufferKind.Float, seed++, c.low, c.high);
                // Values the random ones would miss: halves for rounding, zero, equal operands.
                float[] special = { 0.5f, 1.5f, 2.5f, -0.5f, -1.5f, 0f, 1f, -1f };
                for (int i = 0; i < special.Length; i++)
                {
                    float x = Mathf.Clamp(special[i], c.low, c.high);
                    a.SetStored(i, new Vector4(x, x, x, x));
                    if (i >= 5) b.SetStored(i, new Vector4(x, x, x, x));
                }
                var result = Make(BSBufferKind.Float, N);

                var builder = new JobProgramBuilder();
                int value = c.arity == 1 ? builder.Op(c.op, builder.Load(0))
                    : c.arity == 2 ? builder.Op(c.op, builder.Load(0), builder.Load(1))
                    : builder.Op(c.op, builder.Load(0), builder.Load(1), builder.Load(2));
                builder.Store(0, value, 4);
                var program = builder.Build(out string error);
                Assert.IsNotNull(program, c.op + ": " + error);
                Run(program, new[] { a, b, third }, new[] { result });

                for (int i = 0; i < N; i++)
                {
                    float x = a.GetStored(i).x, y = b.GetStored(i).x, z = third.GetStored(i).x;
                    if ((c.op == JobOp.Div || c.op == JobOp.Mod) && y == 0f) continue;
                    var got = result.GetStored(i);
                    float expected = c.expect(x, y, z);
                    if (!Close(expected, got.x)) Assert.Fail(c.op + "(" + x + ", " + y + ", " + z + "): expected " + expected + ", got " + got.x);
                    Assert.IsTrue(got.x.Equals(got.y) && got.x.Equals(got.w), c.op + " must repeat a number in every lane");
                }
                BSJobWorld.DisposeAll();
            }
        }

        [Test]
        public void WholeNumberDivision_Truncates_AndGivesZeroForZero()
        {
            var a = Make(BSBufferKind.Integer, 4);
            var b = Make(BSBufferKind.Integer, 4);
            int[] xs = { 7, -7, 9, 5 }, ys = { 2, 2, 0, -3 };
            for (int i = 0; i < 4; i++)
            {
                a.SetStored(i, new Vector4(xs[i], 0, 0, 0));
                b.SetStored(i, new Vector4(ys[i], 0, 0, 0));
            }
            var quotient = Make(BSBufferKind.Integer, 4);
            var remainder = Make(BSBufferKind.Integer, 4);
            var builder = new JobProgramBuilder();
            builder.Store(0, builder.Op(JobOp.IntDiv, builder.Load(0), builder.Load(1)), 4);
            builder.Store(1, builder.Op(JobOp.IntMod, builder.Load(0), builder.Load(1)), 4);
            var program = builder.Build(out string error);
            Assert.IsNotNull(program, error);

            Run(program, new[] { a, b }, new[] { quotient, remainder });

            for (int i = 0; i < 4; i++)
            {
                Assert.AreEqual(ys[i] == 0 ? 0 : xs[i] / ys[i], (int)quotient.GetStored(i).x, "quotient " + i);
                Assert.AreEqual(ys[i] == 0 ? 0 : xs[i] % ys[i], (int)remainder.GetStored(i).x, "remainder " + i);
            }
        }

        static Vector4 Cut(Vector4 v, int lanes) => new Vector4(v.x, lanes > 1 ? v.y : 0f, lanes > 2 ? v.z : 0f, lanes > 3 ? v.w : 0f);

        [Test]
        public void TheVectorInstructions_GiveWhatUnitysVectorsGive()
        {
            var a = Filled(BSBufferKind.Vector4, 40);
            var b = Filled(BSBufferKind.Vector4, 41);
            var step = Filled(BSBufferKind.Float, 42, 0f, 3f);
            // Cases the random ones would miss.
            a.SetStored(0, Vector4.zero);
            b.SetStored(1, Vector4.zero);
            b.SetStored(2, a.GetStored(2));
            var result = Make(BSBufferKind.Vector4, N);

            for (int lanes = 2; lanes <= 4; lanes++)
            {
                foreach (var op in new[] { JobOp.Dot, JobOp.Length, JobOp.LengthSq, JobOp.Distance, JobOp.Normalize, JobOp.Angle, JobOp.Project, JobOp.MoveTowards, JobOp.Cross })
                {
                    if (op == JobOp.Cross && lanes != 3) continue;
                    if (op == JobOp.Angle && lanes == 4) continue;
                    if (op == JobOp.Project && lanes != 3) continue;
                    var builder = new JobProgramBuilder();
                    int x = builder.Load(0), y = builder.Load(1);
                    int value;
                    switch (op)
                    {
                        case JobOp.Length:
                        case JobOp.LengthSq:
                        case JobOp.Normalize: value = builder.Op(op, x, lanes); break;
                        case JobOp.Cross: value = builder.Op(op, x, y); break;
                        case JobOp.MoveTowards: value = builder.Op(op, x, y, builder.Load(2), lanes); break;
                        default: value = builder.Op(op, x, y, lanes); break;
                    }
                    builder.Store(0, value, 4);
                    var program = builder.Build(out string error);
                    Assert.IsNotNull(program, op + ": " + error);
                    Run(program, new[] { a, b, step }, new[] { result });

                    for (int i = 0; i < N; i++)
                    {
                        Vector4 p = Cut(a.GetStored(i), lanes), q = Cut(b.GetStored(i), lanes);
                        float d = step.GetStored(i).x;
                        Vector4 expected;
                        int compare = lanes;
                        float number = float.NaN;
                        switch (op)
                        {
                            case JobOp.Dot: number = Vector4.Dot(p, q); break;
                            case JobOp.Length: number = p.magnitude; break;
                            case JobOp.LengthSq: number = p.sqrMagnitude; break;
                            case JobOp.Distance: number = Vector4.Distance(p, q); break;
                            case JobOp.Angle: number = lanes == 2 ? Vector2.Angle(p, q) : Vector3.Angle(p, q); break;
                        }
                        if (!float.IsNaN(number)) { expected = new Vector4(number, number, number, number); compare = 4; }
                        else if (op == JobOp.Normalize) expected = lanes == 2 ? (Vector4)((Vector2)p).normalized : lanes == 3 ? (Vector4)((Vector3)p).normalized : p.normalized;
                        else if (op == JobOp.Cross) expected = Vector3.Cross(p, q);
                        else if (op == JobOp.Project) expected = Vector3.Project(p, q);
                        else expected = lanes == 2 ? (Vector4)Vector2.MoveTowards(p, q, d) : lanes == 3 ? (Vector4)Vector3.MoveTowards(p, q, d) : Vector4.MoveTowards(p, q, d);
                        AssertClose(expected, result.GetStored(i), compare, op + " over " + lanes + " lanes, element " + i);
                    }
                }
            }
        }

        [Test]
        public void LaneMaskAndMake_MoveNumbersBetweenLanes()
        {
            var a = Filled(BSBufferKind.Vector4, 50);
            var result = Make(BSBufferKind.Vector4, N);
            var masked = Make(BSBufferKind.Vector4, N);
            var builder = new JobProgramBuilder();
            int v = builder.Load(0);
            int made = builder.Op(JobOp.Make, builder.Op(JobOp.Lane, v, 3), builder.Op(JobOp.Lane, v, 2), builder.Op(JobOp.Lane, v, 1), builder.Op(JobOp.Lane, v, 0));
            builder.Store(0, made, 4);
            builder.Store(1, builder.Op(JobOp.Mask, v, 3), 4);
            var program = builder.Build(out string error);
            Assert.IsNotNull(program, error);

            Run(program, new[] { a }, new[] { result, masked });

            var s = a.GetStored(9);
            Assert.AreEqual(new Vector4(s.w, s.z, s.y, s.x), result.GetStored(9));
            Assert.AreEqual(new Vector4(s.x, s.y, s.z, 0f), masked.GetStored(9));
        }

        // ------------------------------------------------------------------ the verifier

        static JobProgram Raw(int registers, int prologue, int uniforms, params JobInstruction[] code)
        {
            return new JobProgram { instructions = code, registers = registers, prologue = prologue, uniformCount = uniforms, constants = new Vector4[0] };
        }

        static JobInstruction I(JobOp op, int dst = 0, int a = 0, int b = 0, int c = 0, int d = 0)
        {
            return new JobInstruction { op = (ushort)op, dst = (ushort)dst, a = (ushort)a, b = (ushort)b, c = (ushort)c, d = (ushort)d };
        }

        [Test]
        public void TheVerifier_RefusesEveryMalformedProgram()
        {
            var good = Raw(2, 1, 1, I(JobOp.LoadConst, 0, 0), I(JobOp.LoadBuffer, 1, 0), I(JobOp.Add, 1, 1, 0), I(JobOp.Store, 0, 0, 1, 4));
            Assert.IsTrue(JobVerifier.Verify(good, out string why), why);

            var bad = new Dictionary<string, JobProgram>
            {
                { "empty", Raw(1, 0, 0) },
                { "unknown instruction", Raw(1, 0, 0, I((JobOp)999, 0)) },
                { "instruction past the table", Raw(1, 0, 0, I(JobOp.Count, 0)) },
                { "register out of range (write)", Raw(1, 0, 0, I(JobOp.LoadIndex, 5), I(JobOp.Store, 0, 0, 0, 4)) },
                { "register out of range (read)", Raw(1, 0, 0, I(JobOp.LoadIndex, 0), I(JobOp.Store, 0, 0, 7, 4)) },
                { "register read before written", Raw(2, 0, 0, I(JobOp.Neg, 0, 1), I(JobOp.Store, 0, 0, 0, 4)) },
                { "constant out of range", Raw(1, 1, 1, I(JobOp.LoadConst, 0, 3), I(JobOp.Store, 0, 0, 0, 4)) },
                { "read slot out of range", Raw(1, 0, 0, I(JobOp.LoadBuffer, 0, 8), I(JobOp.Store, 0, 0, 0, 4)) },
                { "write slot out of range", Raw(1, 0, 0, I(JobOp.LoadIndex, 0), I(JobOp.Store, 0, 4, 0, 4)) },
                { "lane count zero", Raw(1, 0, 0, I(JobOp.LoadIndex, 0), I(JobOp.Store, 0, 0, 0, 0)) },
                { "lane count five", Raw(1, 0, 0, I(JobOp.LoadIndex, 0), I(JobOp.Store, 0, 0, 0, 5)) },
                { "lane number four", Raw(1, 0, 0, I(JobOp.LoadIndex, 0), I(JobOp.Lane, 0, 0, 4), I(JobOp.Store, 0, 0, 0, 4)) },
                { "constant load after the prologue", Raw(1, 0, 1, I(JobOp.LoadConst, 0, 0), I(JobOp.Store, 0, 0, 0, 4)) },
                { "prologue holds another instruction", Raw(1, 1, 0, I(JobOp.LoadIndex, 0), I(JobOp.Store, 0, 0, 0, 4)) },
                { "constant register written again", Raw(1, 1, 1, I(JobOp.LoadConst, 0, 0), I(JobOp.LoadIndex, 0), I(JobOp.Store, 0, 0, 0, 4)) },
                { "instruction after a store", Raw(1, 0, 0, I(JobOp.LoadIndex, 0), I(JobOp.Store, 0, 0, 0, 4), I(JobOp.LoadIndex, 0)) },
                { "two stores to one slot", Raw(1, 0, 0, I(JobOp.LoadIndex, 0), I(JobOp.Store, 0, 0, 0, 4), I(JobOp.Store, 0, 0, 0, 4)) },
                { "no registers", Raw(0, 0, 0, I(JobOp.LoadIndex, 0)) },
                { "too many registers", Raw(JobLimits.MaxRegisters + 1, 0, 0, I(JobOp.LoadIndex, 0)) },
                { "prologue longer than the program", Raw(1, 5, 0, I(JobOp.LoadIndex, 0)) },
                { "unused field set", Raw(1, 0, 0, I(JobOp.LoadIndex, 0, 3), I(JobOp.Store, 0, 0, 0, 4)) },
            };
            foreach (var pair in bad)
                Assert.IsFalse(JobVerifier.Verify(pair.Value, out _), pair.Key + " was accepted");

            var long_ = new JobInstruction[JobLimits.MaxInstructions + 1];
            for (int i = 0; i < long_.Length; i++) long_[i] = I(JobOp.LoadIndex, 0);
            Assert.IsFalse(JobVerifier.Verify(Raw(1, 0, 0, long_), out string limit));
            StringAssert.StartsWith("LIMIT:", limit);
        }

        [Test]
        public void TheBuilder_ReusesRegisters_AndRefusesAProgramThatIsTooLong()
        {
            var builder = new JobProgramBuilder();
            int v = builder.Load(0);
            for (int i = 0; i < 100; i++) v = builder.Op(JobOp.Add, v, builder.Constant(1f));
            builder.Store(0, v, 4);
            var program = builder.Build(out string error);
            Assert.IsNotNull(program, error);
            Assert.LessOrEqual(program.Registers, 3, "a chain needs the constant and one or two registers");

            var huge = new JobProgramBuilder();
            int w = huge.Load(0);
            for (int i = 0; i < JobLimits.MaxInstructions + 5; i++) w = huge.Op(JobOp.Neg, w);
            huge.Store(0, w, 4);
            Assert.IsNull(huge.Build(out string limit));
            StringAssert.StartsWith("LIMIT:", limit);
        }

        // ------------------------------------------------------------------ the runner

        static JobProgram Simple(JobOp op = JobOp.Neg)
        {
            var builder = new JobProgramBuilder();
            builder.Store(0, builder.Op(op, builder.Load(0)), 4);
            var program = builder.Build(out string error);
            Assert.IsNotNull(program, error);
            return program;
        }

        [Test]
        public void ARunIsRefused_WithoutItsBuffers_OrWithOneBufferAsTwoOutputs()
        {
            var a = Filled(BSBufferKind.Float, 60);
            var program = Simple();
            Assert.IsFalse(BSJobWorld.Schedule(new BSProgramRun { program = program, inputs = new BSBuffer[1], outputs = new[] { a }, count = -1 }, out string noInput));
            StringAssert.Contains("In A", noInput);
            Assert.IsFalse(BSJobWorld.Schedule(new BSProgramRun { program = program, inputs = new[] { a }, outputs = new BSBuffer[1], count = -1 }, out string noOutput));
            StringAssert.Contains("Out 1", noOutput);

            var builder = new JobProgramBuilder();
            builder.Store(0, builder.Load(0), 4);
            builder.Store(1, builder.Load(0), 4);
            var two = builder.Build(out string error);
            Assert.IsNotNull(two, error);
            Assert.IsFalse(BSJobWorld.Schedule(new BSProgramRun { program = two, inputs = new[] { a }, outputs = new[] { a, a }, count = -1 }, out string same));
            StringAssert.Contains("same buffer", same);
            Assert.AreEqual(0, BSJobWorld.PendingRuns);
        }

        [Test]
        public void RunsChainedThroughABuffer_HappenInOrder_WithoutWaitingInBetween()
        {
            var a = Filled(BSBufferKind.Float, 61);
            var b = Make(BSBufferKind.Float, N);
            var c = Make(BSBufferKind.Float, N);
            var before = Read(a);
            var negate = Simple(JobOp.Neg);
            var floor = Simple(JobOp.Floor);

            // a -> b, b -> c, then a is overwritten from c, and b read again: four runs, nothing completed in between.
            Assert.IsTrue(BSJobWorld.Schedule(new BSProgramRun { program = negate, inputs = new[] { a }, outputs = new[] { b }, count = -1 }, out _));
            Assert.IsTrue(BSJobWorld.Schedule(new BSProgramRun { program = floor, inputs = new[] { b }, outputs = new[] { c }, count = -1 }, out _));
            Assert.IsTrue(BSJobWorld.Schedule(new BSProgramRun { program = negate, inputs = new[] { c }, outputs = new[] { a }, count = -1 }, out _));
            Assert.IsTrue(BSJobWorld.Schedule(new BSProgramRun { program = negate, inputs = new[] { b }, outputs = new[] { c }, count = -1 }, out _));
            Assert.AreEqual(4, BSJobWorld.PendingRuns);

            // Reading on the main thread waits for the writer by itself.
            for (int i = 0; i < N; i++)
            {
                Assert.AreEqual(-Mathf.Floor(-before[i].x), a.GetStored(i).x, "a " + i);
                Assert.AreEqual(before[i].x, c.GetStored(i).x, "c " + i);
            }
            BSJobWorld.CompleteAllNow();
            Assert.AreEqual(0, BSJobWorld.PendingRuns);
        }

        [Test]
        public void Done_IsCalledOnce_InScheduleOrder_AndMayScheduleAgain()
        {
            var a = Filled(BSBufferKind.Float, 62);
            var b = Make(BSBufferKind.Float, N);
            var program = Simple();
            var order = new List<string>();
            Action<object> again = null;
            again = state =>
            {
                order.Add((string)state);
                if ((string)state == "first")
                    BSJobWorld.Schedule(new BSProgramRun { program = program, inputs = new[] { b }, outputs = new[] { a }, count = -1, done = again, state = "third" }, out _);
            };
            BSJobWorld.Schedule(new BSProgramRun { program = program, inputs = new[] { a }, outputs = new[] { b }, count = -1, done = again, state = "first" }, out _);
            BSJobWorld.AddFinishedRun(BSJobWhen.ThisFrame, again, "second");

            BSJobWorld.CompleteAllNow();

            CollectionAssert.AreEqual(new[] { "first", "second", "third" }, order);
            Assert.AreEqual(0, BSJobWorld.PendingRuns);
        }

        [Test]
        public void ARunOverNoElements_StillFinishes()
        {
            var a = Filled(BSBufferKind.Float, 63);
            bool done = false;
            Assert.IsTrue(BSJobWorld.Schedule(new BSProgramRun { program = Simple(), inputs = new[] { a }, outputs = new[] { a }, start = N + 5, count = -1, done = _ => done = true }, out string error), error);
            BSJobWorld.CompleteAllNow();
            Assert.IsTrue(done);
        }

        [Test]
        public void TheInlineSwitch_GivesTheSameResultWithoutAJob()
        {
            var a = Filled(BSBufferKind.Float, 64);
            var b = Make(BSBufferKind.Float, N);
            BSJobSwitches.InterpretInline = true;
            Assert.IsTrue(BSJobWorld.Schedule(new BSProgramRun { program = Simple(), inputs = new[] { a }, outputs = new[] { b }, count = -1 }, out string error), error);
            // Nothing was scheduled, so the result is there before anything is completed.
            for (int i = 0; i < N; i++) Assert.AreEqual(-a.GetStored(i).x, b.GetStored(i).x);
        }

        [Test]
        public void ASmallRun_GoesStraightThrough_AndABigOneBecomesAJob()
        {
            BSJobSwitches.InlineBelowWork = BSJobSwitches.DefaultInlineBelowWork;
            var program = Simple();
            var a = Filled(BSBufferKind.Float, 66);
            var b = Make(BSBufferKind.Float, N);
            int inline = BSJobWorld.RunsInline, scheduled = BSJobWorld.RunsScheduled;
            Assert.IsTrue(BSJobWorld.Schedule(new BSProgramRun { program = program, inputs = new[] { a }, outputs = new[] { b }, count = -1 }, out string error), error);
            Assert.AreEqual(inline + 1, BSJobWorld.RunsInline, "a small run");
            Assert.AreEqual(scheduled, BSJobWorld.RunsScheduled);

            int many = BSJobSwitches.DefaultInlineBelowWork;
            var big = Make(BSBufferKind.Float, many);
            var bigResult = Make(BSBufferKind.Float, many);
            for (int i = 0; i < many; i += 97) big.SetStored(i, new Vector4(i, i, i, i));
            Assert.IsTrue(BSJobWorld.Schedule(new BSProgramRun { program = program, inputs = new[] { big }, outputs = new[] { bigResult }, count = -1 }, out error), error);
            Assert.AreEqual(scheduled + 1, BSJobWorld.RunsScheduled, "a big run");

            // A small run that reads what the big one writes is right whichever way it went.
            var tail = Make(BSBufferKind.Float, many);
            Assert.IsTrue(BSJobWorld.Schedule(new BSProgramRun { program = program, inputs = new[] { bigResult }, outputs = new[] { tail }, start = 0, count = 98 }, out error), error);
            BSJobWorld.CompleteAllNow();
            Assert.AreEqual(-a.GetStored(5).x, b.GetStored(5).x);
            Assert.AreEqual(-97f, bigResult.GetStored(97).x);
            Assert.AreEqual(97f, tail.GetStored(97).x);
        }

        // ------------------------------------------------------------------ buffers, limits, lifetime

        [Test]
        public void ANamedBuffer_IsFoundByName_AndMadeOnlyOnce()
        {
            var a = Make(BSBufferKind.Vector3, 10, "units");
            Assert.AreSame(a, BSJobWorld.FindBuffer("units"));
            Assert.AreSame(a, Make(BSBufferKind.Vector3, 10, "units"));
            Assert.IsNull(BSJobWorld.CreateBuffer(BSBufferKind.Float, 10, "units", null, out string clash));
            StringAssert.Contains("already exists", clash);
            Assert.AreEqual(1, BSJobWorld.BufferCount);

            BSJobWorld.Dispose(a);
            Assert.IsFalse(a.IsCreated);
            Assert.IsNull(BSJobWorld.FindBuffer("units"));
            Assert.AreEqual(0, BSJobWorld.BufferBytes);
        }

        [Test]
        public void TheLimits_RefuseWithALimitMessage()
        {
            Assert.IsNull(BSJobWorld.CreateBuffer(BSBufferKind.Float, JobLimits.MaxBufferLength + 1, null, null, out string tooLong));
            StringAssert.StartsWith("LIMIT:", tooLong);

            int each = JobLimits.MaxBufferLength;
            string error = null;
            int made = 0;
            while (made < JobLimits.MaxBuffers + 1 && BSJobWorld.CreateBuffer(BSBufferKind.Float, each, null, null, out error) != null) made++;
            StringAssert.StartsWith("LIMIT:", error);
            Assert.LessOrEqual(BSJobWorld.BufferBytes, JobLimits.MaxBufferBytes);
            BSJobWorld.DisposeAll();

            for (int i = 0; i < JobLimits.MaxBuffers; i++) Assert.IsNotNull(BSJobWorld.CreateBuffer(BSBufferKind.Float, 1, null, null, out error), error);
            Assert.IsNull(BSJobWorld.CreateBuffer(BSBufferKind.Float, 1, null, null, out string tooMany));
            StringAssert.StartsWith("LIMIT:", tooMany);
        }

        [Test]
        public void ElementsAreKeptToTheirKind_AndIndexesAreChecked()
        {
            var whole = Make(BSBufferKind.Integer, 4);
            whole.SetStored(0, new Vector4(2.9f, 0, 0, 0));
            whole.SetStored(1, new Vector4(-2.9f, 0, 0, 0));
            Assert.AreEqual(2, whole.Get(0, BSBufferKind.Integer));
            Assert.AreEqual(-2, whole.Get(1, BSBufferKind.Integer));

            var flags = Make(BSBufferKind.Boolean, 4);
            flags.SetStored(0, new Vector4(7f, 0, 0, 0));
            Assert.AreEqual(new Vector4(1f, 1f, 1f, 1f), flags.GetStored(0));

            var points = Make(BSBufferKind.Vector3, 4);
            points.SetStored(0, new Vector4(1f, 2f, 3f, 4f));
            Assert.AreEqual(new Vector4(1f, 2f, 3f, 0f), points.GetStored(0));
            Assert.AreEqual(new Vector3(1f, 2f, 3f), points.Get(0, BSBufferKind.Vector3));

            Assert.Throws<IndexOutOfRangeException>(() => points.GetStored(4));
            Assert.Throws<IndexOutOfRangeException>(() => points.SetStored(-1, Vector4.zero));
            BSJobWorld.Dispose(points);
            Assert.Throws<InvalidOperationException>(() => points.GetStored(0));
        }

        [Test]
        public void ABufferDiesWithItsOwner_AndEverythingGoesWithTheWorld()
        {
            var owner = new GameObject("Jobs owner");
            var owned = Make(BSBufferKind.Float, 8, null, owner);
            var pageOwned = Make(BSBufferKind.Float, 8, "page");
            var a = Filled(BSBufferKind.Float, 65);
            // A run still going when its buffers are freed is finished first.
            BSJobWorld.Schedule(new BSProgramRun { program = Simple(), inputs = new[] { a }, outputs = new[] { a }, count = -1 }, out _);

            UnityEngine.Object.DestroyImmediate(owner);
            BSJobWorld.DisposeUnowned();

            Assert.IsFalse(owned.IsCreated, "the owner is gone");
            Assert.IsFalse(pageOwned.IsCreated, "it had no owner, and the page went");
            Assert.IsFalse(a.IsCreated);

            var later = Make(BSBufferKind.Float, 8);
            BSJobWorld.DisposeAll();
            Assert.IsFalse(later.IsCreated);
            Assert.AreEqual(0, BSJobWorld.BufferCount);
            Assert.AreEqual(0, BSJobWorld.BufferBytes);
            Assert.AreEqual(0, BSJobWorld.PendingRuns);
        }

        // ------------------------------------------------------------------ transforms

        [Test]
        public void TransformsAreRead_AndWritten_AndBadElementsAreSkipped()
        {
            var objects = new List<GameObject>();
            try
            {
                for (int i = 0; i < 5; i++)
                {
                    var go = new GameObject("Jobs transform " + i);
                    go.transform.position = new Vector3(i, 2 * i, 3 * i);
                    objects.Add(go);
                }
                var group = BSJobWorld.CreateTransformGroup(objects, null, out string error);
                Assert.IsNotNull(group, error);
                Assert.AreEqual(5, group.Length);

                var positions = Make(BSBufferKind.Vector3, 5);
                var rotations = Make(BSBufferKind.Quaternion, 5);
                Assert.IsTrue(BSJobWorld.ScheduleReadTransforms(group, positions, rotations, null, false, BSJobWhen.ThisFrame, null, null, out error), error);
                Assert.AreEqual(new Vector3(3f, 6f, 9f), positions.Get(3, BSBufferKind.Vector3));
                Assert.AreEqual(new Vector4(0f, 0f, 0f, 1f), rotations.GetStored(3));

                // Move them all up by ten in a job, then write back; one element is not a number, one object is gone.
                var builder = new JobProgramBuilder();
                builder.Store(0, builder.Op(JobOp.Add, builder.Load(0), builder.Constant(new Vector4(0f, 10f, 0f, 0f))), 3);
                var program = builder.Build(out error);
                Assert.IsNotNull(program, error);
                Assert.IsTrue(BSJobWorld.Schedule(new BSProgramRun { program = program, inputs = new[] { positions }, outputs = new[] { positions }, count = -1 }, out error), error);
                positions.SetStored(1, new Vector4(float.NaN, 0f, 0f, 0f));
                UnityEngine.Object.DestroyImmediate(objects[4]);
                var scales = Make(BSBufferKind.Vector3, 5);
                for (int i = 0; i < 5; i++) scales.SetStored(i, new Vector4(2f, 2f, 2f, 0f));
                Assert.IsTrue(BSJobWorld.ScheduleWriteTransforms(group, positions, null, scales, false, BSJobWhen.ThisFrame, null, null, out error), error);
                BSJobWorld.CompleteAllNow();

                Assert.AreEqual(new Vector3(0f, 10f, 0f), objects[0].transform.position);
                Assert.AreEqual(new Vector3(1f, 2f, 3f), objects[1].transform.position, "not a number: left alone");
                Assert.AreEqual(new Vector3(3f, 16f, 9f), objects[3].transform.position);
                Assert.AreEqual(new Vector3(2f, 2f, 2f), objects[3].transform.localScale);

                Assert.IsFalse(BSJobWorld.ScheduleWriteTransforms(group, rotations, null, null, false, BSJobWhen.ThisFrame, null, null, out string wrong));
                StringAssert.Contains("Vector3", wrong);
                Assert.IsNull(BSJobWorld.CreateTransformGroup(new object[] { objects[0], "not an object" }, null, out string notObject));
                StringAssert.Contains("Item 1", notObject);
            }
            finally
            {
                BSJobWorld.DisposeAll();
                foreach (var go in objects)
                    if (go != null) UnityEngine.Object.DestroyImmediate(go);
            }
        }

        // ------------------------------------------------------------------ graphs

        sealed class Begin : Unit
        {
            [DoNotSerialize] public ControlOutput trigger;

            protected override void Definition()
            {
                trigger = ControlOutput("trigger");
            }
        }

        /// <summary>Counts how often control reaches it.</summary>
        sealed class Probe : Unit
        {
            [DoNotSerialize] public ControlInput enter;
            [DoNotSerialize] public ValueInput read;
            public int hits;
            public object seen;

            protected override void Definition()
            {
                read = ValueInput<object>("read").AllowsNull();
                enter = ControlInput("enter", flow =>
                {
                    hits++;
                    if (read.hasValidConnection) seen = flow.GetValue(read);
                    return null;
                });
            }
        }

        /// <summary>A node the translator does not know, whose value depends on its input.</summary>
        sealed class Opaque : Unit
        {
            [DoNotSerialize] public ValueInput input;
            [DoNotSerialize] public ValueInput scale;
            [DoNotSerialize] public ValueOutput output;

            protected override void Definition()
            {
                input = ValueInput<float>("input", 0f);
                scale = ValueInput<float>("scale", 1f);
                output = ValueOutput<float>("output", flow => flow.GetValue<float>(input) * flow.GetValue<float>(scale) + 1f);
                Requirement(input, output);
                Requirement(scale, output);
            }
        }

        /// <summary>Gives whatever it holds, through an untyped port, and counts how often it is read.</summary>
        sealed class Holder : Unit
        {
            [DoNotSerialize] public ValueOutput output;
            public object value;
            public int reads;
            public bool counting;

            protected override void Definition()
            {
                output = ValueOutput<object>("output", flow =>
                {
                    reads++;
                    return counting ? (object)(float)reads : value;
                });
            }
        }

        sealed class Rig : IDisposable
        {
            public readonly FlowGraph graph = new FlowGraph();
            public readonly Begin begin = new Begin();
            readonly GameObject host = new GameObject("Jobs rig");
            GraphReference reference;

            public Rig()
            {
                graph.units.Add(begin);
            }

            public GameObject Host => host;

            public T Add<T>(T unit) where T : Unit
            {
                graph.units.Add(unit);
                return unit;
            }

            public void Wire(ValueOutput from, ValueInput to) => graph.valueConnections.Add(new ValueConnection(from, to));
            public void Wire(ControlOutput from, ControlInput to) => graph.controlConnections.Add(new ControlConnection(from, to));

            /// <summary>A value for an input: wired when it is an output, a default otherwise.</summary>
            public void Set(Unit unit, ValueInput input, object value)
            {
                if (value is ValueOutput output) Wire(output, input);
                else unit.defaultValues[input.key] = value;
            }

            public ValueOutput Hold(object value)
            {
                return Add(new Literal(value.GetType(), value)).output;
            }

            /// <summary>A unit of a type with its inputs given as key, value pairs; its one output by key.</summary>
            public ValueOutput Node<T>(string output, params object[] inputs) where T : Unit, new()
            {
                var unit = Add(new T());
                for (int i = 0; i < inputs.Length; i += 2) Set(unit, unit.valueInputs[(string)inputs[i]], inputs[i + 1]);
                return unit.valueOutputs[output];
            }

            /// <summary>The same for a unit made by the caller, when a setting has to be in place before its ports exist.</summary>
            public ValueOutput NodeOf(Unit unit, string output, params object[] inputs)
            {
                Add(unit);
                for (int i = 0; i < inputs.Length; i += 2) Set(unit, unit.valueInputs[(string)inputs[i]], inputs[i + 1]);
                return unit.valueOutputs[output];
            }

            public ValueOutput Many<T>(string output, params object[] values) where T : Unit, IMultiInputUnit, new()
            {
                var unit = new T();
                unit.inputCount = values.Length;
                Add(unit);
                for (int i = 0; i < values.Length; i++) Set(unit, unit.multiInputs[i], values[i]);
                return unit.valueOutputs[output];
            }

            public ValueOutput Call(Type type, string name, Type[] signature, params object[] arguments)
            {
                var unit = Add(new InvokeMember(new Member(type, name, signature)));
                for (int i = 0; i < arguments.Length; i++) Set(unit, unit.inputParameters[i], arguments[i]);
                return unit.result;
            }

            public ValueOutput New(Type type, Type[] signature, params object[] arguments)
            {
                var unit = Add(new InvokeMember(new Member(type, type.GetConstructor(signature))));
                for (int i = 0; i < arguments.Length; i++) Set(unit, unit.inputParameters[i], arguments[i]);
                return unit.result;
            }

            public ValueOutput Get(Type type, string name, ValueOutput target)
            {
                var unit = Add(new GetMember(new Member(type, name)));
                Wire(target, unit.target);
                return unit.value;
            }

            public ParallelForEach Each(BSBufferKind[] inputs, BSBufferKind[] outputs, BSBuffer[] ins, BSBuffer[] outs)
            {
                var each = Add(new ParallelForEach { inputKinds = new List<BSBufferKind>(inputs), outputKinds = new List<BSBufferKind>(outputs) });
                for (int i = 0; i < ins.Length; i++)
                    if (ins[i] != null) Wire(Hold(ins[i]), each.inBuffers[i]);
                for (int j = 0; j < outs.Length; j++)
                    if (outs[j] != null) Wire(Hold(outs[j]), each.outBuffers[j]);
                Wire(begin.trigger, each.enter);
                return each;
            }

            public GraphReference Reference
            {
                get
                {
                    if (reference == null)
                    {
                        var machine = host.AddComponent<ScriptMachine>();
                        machine.nest.SwitchToEmbed(graph);
                        reference = GraphReference.New(machine, true);
                        GraphInstances.Instantiate(reference);
                    }
                    return reference;
                }
            }

            /// <summary>Runs the graph from its start and finishes every job.</summary>
            public void Run()
            {
                var flow = Flow.New(Reference);
                flow.Run(begin.trigger);
                BSJobWorld.CompleteAllNow();
            }

            public JobTranslation Translation(ParallelForEach each) => Reference.GetElementData<ParallelForEach.Data>(each).translation;

            public void Dispose()
            {
                BSJobWorld.DisposeAll();
                if (reference != null) GraphInstances.Uninstantiate(reference);
                UnityEngine.Object.DestroyImmediate(host);
            }
        }

        static readonly BSBufferKind[] V3 = { BSBufferKind.Vector3 };
        static readonly BSBufferKind[] F = { BSBufferKind.Float };

        [Test]
        public void ASineWave_RunsAsAJob_AndGivesTheRightPositions()
        {
            using (var rig = new Rig())
            {
                var positions = Filled(BSBufferKind.Vector3, 70);
                var before = Read(positions);
                var each = rig.Each(V3, V3, new[] { positions }, new[] { positions });
                // y = sin(index * 0.3 + 1.5) * 2, x and z kept.
                var phase = rig.Node<ScalarMultiply>("product", "a", each.index, "b", 0.3f);
                var angle = rig.Many<ScalarSum>("sum", phase, rig.Hold(1.5f));
                var sine = rig.Call(typeof(Mathf), "Sin", new[] { typeof(float) }, angle);
                var y = rig.Node<ScalarMultiply>("product", "a", sine, "b", 2f);
                var made = rig.New(typeof(Vector3), new[] { typeof(float), typeof(float), typeof(float) },
                    rig.Get(typeof(Vector3), "x", each.elements[0]), y, rig.Get(typeof(Vector3), "z", each.elements[0]));
                rig.Wire(made, each.results[0]);

                rig.Run();

                var translation = rig.Translation(each);
                Assert.IsNotNull(translation.program, translation.reason);
                for (int i = 0; i < N; i++)
                    AssertClose(new Vector4(before[i].x, Mathf.Sin(i * 0.3f + 1.5f) * 2f, before[i].z, 0f), positions.GetStored(i), 4, "element " + i);
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void AValueThatDoesNotDependOnTheElement_IsReadOncePerRun(bool onMainThread)
        {
            using (var rig = new Rig())
            {
                BSJobSwitches.RunOnMainThread = onMainThread;
                var a = Filled(BSBufferKind.Float, 71);
                var before = Read(a);
                var result = Make(BSBufferKind.Float, N);
                var each = rig.Each(F, F, new[] { a }, new[] { result });
                var counter = rig.Add(new Holder { counting = true });
                // The counter feeds an Opaque (unknown, but not element dependent either), which feeds the sum.
                var through = rig.Node<Opaque>("output", "input", counter.output);
                rig.Wire(rig.Many<GenericSum>("sum", each.elements[0], through), each.results[0]);

                rig.Run();
                int afterFirst = counter.reads;
                float seen = result.GetStored(0).x - before[0].x;
                for (int i = 0; i < N; i++) Assert.IsTrue(Close(before[i].x + seen, result.GetStored(i).x), "every element saw the same value");

                rig.Run();
                int perRun = counter.reads - afterFirst;
                Assert.AreEqual(1, perRun, "read once per run");
                Assert.IsTrue(onMainThread || rig.Translation(each).program != null, rig.Translation(each).reason);
            }
        }

        [Test]
        public void ANodeTheTranslatorDoesNotKnow_MakesItLoopOnTheMainThread_AndTheWarningNamesIt()
        {
            using (var rig = new Rig())
            {
                var a = Filled(BSBufferKind.Float, 72);
                var before = Read(a);
                var result = Make(BSBufferKind.Float, N);
                var each = rig.Each(F, F, new[] { a }, new[] { result });
                var scale = rig.Add(new Holder { value = 3f });
                var opaque = rig.Node<Opaque>("output", "input", each.elements[0], "scale", scale.output);
                rig.Wire(rig.Node<ScalarMultiply>("product", "a", opaque, "b", 2f), each.results[0]);

                LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("Parallel For Each: running on the main thread, because 'Opaque'"));
                rig.Run();

                var translation = rig.Translation(each);
                Assert.IsNull(translation.program);
                StringAssert.Contains("Opaque", translation.reason);
                Assert.AreEqual(1, scale.reads, "the value feeding the unknown node is still read once");
                for (int i = 0; i < N; i++) Assert.IsTrue(Close((before[i].x * 3f + 1f) * 2f, result.GetStored(i).x), "element " + i);
            }
        }

        [Test]
        public void AnUntypedValue_ThatChangesShape_IsTranslatedAgain()
        {
            using (var rig = new Rig())
            {
                var c = Filled(BSBufferKind.Vector2, 73);
                var before = Read(c);
                var result = Make(BSBufferKind.Vector2, N);
                var each = rig.Each(new[] { BSBufferKind.Vector2 }, new[] { BSBufferKind.Vector2 }, new[] { c }, new[] { result });
                var held = rig.Add(new Holder { value = new Vector2(1f, 1f) });
                rig.Wire(rig.Many<Vector2Sum>("sum", each.elements[0], held.output), each.results[0]);

                rig.Run();
                var first = rig.Translation(each);
                Assert.IsNotNull(first.program, first.reason);
                AssertClose(new Vector4(before[3].x + 1f, before[3].y + 1f, 0f, 0f), result.GetStored(3), 4, "as a Vector2");

                // A Vector3 where a Vector2 is expected: Visual Scripting drops z, and so must the job.
                held.value = new Vector3(5f, 6f, 7f);
                rig.Run();
                Assert.AreNotSame(first, rig.Translation(each));
                Assert.IsNotNull(rig.Translation(each).program, rig.Translation(each).reason);
                AssertClose(new Vector4(before[3].x + 5f, before[3].y + 6f, 0f, 0f), result.GetStored(3), 4, "as a Vector3");
            }
        }

        [Test]
        public void ChangingTheGraph_ChangesWhatTheJobDoes()
        {
            using (var rig = new Rig())
            {
                var a = Filled(BSBufferKind.Float, 74);
                var before = Read(a);
                var result = Make(BSBufferKind.Float, N);
                var each = rig.Each(F, F, new[] { a }, new[] { result });
                var doubled = rig.Node<ScalarMultiply>("product", "a", each.elements[0], "b", 2f);
                rig.Wire(doubled, each.results[0]);
                rig.Run();
                Assert.IsTrue(Close(before[7].x * 2f, result.GetStored(7).x));

                // A default is read on every run, so changing one needs no new translation.
                var first = rig.Translation(each);
                doubled.unit.defaultValues["b"] = 5f;
                rig.Run();
                Assert.AreSame(first, rig.Translation(each));
                Assert.IsTrue(Close(before[7].x * 5f, result.GetStored(7).x));

                // A rewire does.
                rig.graph.valueConnections.Remove(each.results[0].connection);
                rig.Wire(rig.Node<ScalarAbsolute>("output", "input", each.elements[0]), each.results[0]);
                rig.Run();
                Assert.AreNotSame(first, rig.Translation(each));
                Assert.IsTrue(Close(Mathf.Abs(before[7].x), result.GetStored(7).x));
            }
        }

        [Test]
        public void Done_FiresAfterTheResultsAreIn_AndScheduledAtOnce()
        {
            using (var rig = new Rig())
            {
                var a = Filled(BSBufferKind.Float, 75);
                var before = Read(a);
                var result = Make(BSBufferKind.Float, N);
                var each = rig.Each(F, F, new[] { a }, new[] { result });
                rig.Wire(rig.Node<ScalarMultiply>("product", "a", each.elements[0], "b", 2f), each.results[0]);
                var scheduled = rig.Add(new Probe());
                var done = rig.Add(new Probe());
                rig.Wire(each.scheduled, scheduled.enter);
                rig.Wire(each.done, done.enter);
                var read = rig.Add(new GetBufferElement { kind = BSBufferKind.Float });
                rig.Wire(rig.Hold(result), read.buffer);
                read.defaultValues["index"] = 9;
                rig.Wire(read.value, done.read);

                var flow = Flow.New(rig.Reference);
                flow.Run(rig.begin.trigger);
                Assert.AreEqual(1, scheduled.hits);
                Assert.AreEqual(0, done.hits, "Done waits for the completion point");

                BSJobWorld.CompleteAllNow();
                Assert.AreEqual(1, done.hits);
                Assert.IsTrue(Close(before[9].x * 2f, (float)done.seen));
            }
        }

        [Test]
        public void TheBufferNodes_CreateSetAndGet()
        {
            using (var rig = new Rig())
            {
                var create = rig.Add(new CreateBuffer { kind = BSBufferKind.Vector3 });
                create.defaultValues["length"] = 16;
                create.defaultValues["name"] = "made in a graph";
                var set = rig.Add(new SetBufferElement { kind = BSBufferKind.Vector3 });
                set.defaultValues["index"] = 4;
                set.defaultValues["value"] = new Vector3(1f, 2f, 3f);
                var get = rig.Add(new GetBufferElement { kind = BSBufferKind.Vector3 });
                get.defaultValues["index"] = 4;
                var probe = rig.Add(new Probe());
                rig.Wire(rig.begin.trigger, create.enter);
                rig.Wire(create.exit, set.enter);
                rig.Wire(set.exit, probe.enter);
                rig.Wire(create.buffer, set.buffer);
                rig.Wire(create.buffer, get.buffer);
                rig.Wire(get.value, probe.read);

                rig.Run();

                Assert.AreEqual(new Vector3(1f, 2f, 3f), probe.seen);
                var made = BSJobWorld.FindBuffer("made in a graph");
                Assert.IsNotNull(made);
                Assert.AreEqual(16, made.Length);

                // It belongs to the object the graph is on.
                UnityEngine.Object.DestroyImmediate(rig.Host.GetComponent<ScriptMachine>());
            }
        }

        [Test]
        public void ABufferOfTheWrongShape_IsRefusedWithAWarning()
        {
            using (var rig = new Rig())
            {
                var a = Filled(BSBufferKind.Vector3, 76);
                var result = Make(BSBufferKind.Float, N);
                var each = rig.Each(F, F, new[] { a }, new[] { result });
                rig.Wire(rig.Node<ScalarAbsolute>("output", "input", each.elements[0]), each.results[0]);
                LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("In A is set to Float, but its buffer holds Vector3"));
                rig.Run();
                Assert.AreEqual(0f, result.GetStored(0).x);
            }
        }

        // ------------------------------------------------------------------ after the reviews of 2026-12-21

        /// <summary>Passes control on, counting.</summary>
        sealed class Pass : Unit
        {
            [DoNotSerialize] public ControlInput enter;
            [DoNotSerialize] public ControlOutput exit;
            public int hits;

            protected override void Definition()
            {
                enter = ControlInput("enter", flow =>
                {
                    hits++;
                    return exit;
                });
                exit = ControlOutput("exit");
                Succession(enter, exit);
            }
        }

        static System.Text.RegularExpressions.Regex Says(string text) => new System.Text.RegularExpressions.Regex(System.Text.RegularExpressions.Regex.Escape(text));

        static JobProgram Long(int negations)
        {
            var builder = new JobProgramBuilder();
            int v = builder.Load(0);
            for (int i = 0; i < negations; i++) v = builder.Op(JobOp.Neg, v);
            builder.Store(0, v, 4);
            var program = builder.Build(out string error);
            Assert.IsNotNull(program, error);
            return program;
        }

        [Test]
        public void EveryInstruction_HasAReferenceTest()
        {
            var covered = new HashSet<JobOp>
            {
                JobOp.None, JobOp.Count,
                // In every program the tests build.
                JobOp.LoadConst, JobOp.LoadBuffer, JobOp.LoadIndex, JobOp.Store,
                // WholeNumberDivision_Truncates_AndGivesZeroForZero
                JobOp.IntDiv, JobOp.IntMod,
                // LaneMaskAndMake_MoveNumbersBetweenLanes
                JobOp.Lane, JobOp.Mask, JobOp.Make,
                // TheVectorInstructions_GiveWhatUnitysVectorsGive
                JobOp.Dot, JobOp.Length, JobOp.LengthSq, JobOp.Distance, JobOp.Normalize, JobOp.Cross, JobOp.Angle, JobOp.Project, JobOp.MoveTowards,
            };
            foreach (var c in NumberOps()) covered.Add(c.op);
            // An instruction the interpreter has no case for gives zeros, which only a test of its results shows.
            foreach (JobOp op in Enum.GetValues(typeof(JobOp)))
                Assert.IsTrue(covered.Contains(op), op + " has no reference test: give it one, and a case in the interpreter");
        }

        struct CompareCase
        {
            public JobOp op;
            public Func<float, float, bool> rule;
        }

        static CompareCase Compare(JobOp op, Func<float, float, bool> rule) => new CompareCase { op = op, rule = rule };

        [Test]
        public void ComparingInfinitiesAndNotNumbers_GivesWhatVisualScriptingsOwnRulesGive()
        {
            float inf = float.PositiveInfinity, nan = float.NaN;
            float[] xs = { inf, -inf, inf, -inf, nan, 1f, nan, 0f }, ys = { inf, -inf, -inf, inf, 1f, nan, nan, 0f };
            var a = Make(BSBufferKind.Float, xs.Length);
            var b = Make(BSBufferKind.Float, xs.Length);
            for (int i = 0; i < xs.Length; i++)
            {
                a.SetStored(i, new Vector4(xs[i], xs[i], xs[i], xs[i]));
                b.SetStored(i, new Vector4(ys[i], ys[i], ys[i], ys[i]));
            }
            // The first four are the comparison nodes with Numeric on (two equal infinities are not "approximately
            // equal" to Unity, so they are not less-or-equal either); the rest are the nodes with it off.
            var cases = new[]
            {
                Compare(JobOp.LessOrApprox, (x, y) => x < y || Mathf.Approximately(x, y)),
                Compare(JobOp.GreaterOrApprox, (x, y) => x > y || Mathf.Approximately(x, y)),
                Compare(JobOp.Approx, (x, y) => Mathf.Approximately(x, y)),
                Compare(JobOp.NotApprox, (x, y) => !Mathf.Approximately(x, y)),
                Compare(JobOp.LessOrEqual, (x, y) => x <= y),
                Compare(JobOp.GreaterOrEqual, (x, y) => x >= y),
                Compare(JobOp.Equal, (x, y) => x == y),
                Compare(JobOp.NotEqual, (x, y) => x != y),
                Compare(JobOp.Less, (x, y) => x < y),
                Compare(JobOp.Greater, (x, y) => x > y),
            };
            foreach (var c in cases)
            {
                var result = Make(BSBufferKind.Float, xs.Length);
                var builder = new JobProgramBuilder();
                builder.Store(0, builder.Op(c.op, builder.Load(0), builder.Load(1)), 4);
                var program = builder.Build(out string error);
                Assert.IsNotNull(program, error);
                Run(program, new[] { a, b }, new[] { result });
                for (int i = 0; i < xs.Length; i++)
                    Assert.AreEqual(Truth(c.rule(xs[i], ys[i])), result.GetStored(i).x, c.op + "(" + xs[i] + ", " + ys[i] + ")");
                BSJobWorld.Dispose(result);
                BSJobWorld.Release(program);
            }
        }

        [Test]
        public void AProgramTheVerifierHasNotPassed_IsNotRun()
        {
            var a = Filled(BSBufferKind.Float, 80);
            var before = Read(a);
            // Reads a register nothing wrote: the verifier refuses it, and so does the runner, checked or not.
            var never = Raw(2, 0, 0, I(JobOp.Neg, 0, 1), I(JobOp.Store, 0, 0, 0, 4));
            Assert.IsFalse(BSJobWorld.Schedule(new BSProgramRun { program = never, inputs = new[] { a }, outputs = new[] { a }, count = -1 }, out string error));
            StringAssert.Contains("never checked", error);
            Assert.IsFalse(JobVerifier.Verify(never, out _));
            Assert.IsFalse(BSJobWorld.Schedule(new BSProgramRun { program = never, inputs = new[] { a }, outputs = new[] { a }, count = -1 }, out _));

            // One that passed and was then changed has to pass again.
            var good = Raw(1, 0, 0, I(JobOp.LoadBuffer, 0, 0), I(JobOp.Store, 0, 0, 0, 4));
            Assert.IsTrue(JobVerifier.Verify(good, out string why), why);
            good.instructions[0] = I(JobOp.LoadBuffer, 0, 99);
            Assert.IsFalse(JobVerifier.Verify(good, out _));
            Assert.IsFalse(BSJobWorld.Schedule(new BSProgramRun { program = good, inputs = new[] { a }, outputs = new[] { a }, count = -1 }, out _));
            Assert.AreEqual(0, BSJobWorld.PendingRuns);
            for (int i = 0; i < N; i++) Assert.AreEqual(before[i], a.GetStored(i));
        }

        [Test]
        public void AReleasedProgram_IsFreedOnceNoJobIsRunningIt_AndMayRunAgain()
        {
            var a = Filled(BSBufferKind.Float, 81);
            var before = Read(a);
            var b = Make(BSBufferKind.Float, N);
            var program = Simple();
            Assert.IsTrue(BSJobWorld.Schedule(new BSProgramRun { program = program, inputs = new[] { a }, outputs = new[] { b }, count = -1 }, out string error), error);
            Assert.AreEqual(1, BSJobWorld.ProgramCount);

            BSJobWorld.Release(program);
            Assert.AreEqual(1, BSJobWorld.ProgramCount, "a job is still running it");
            BSJobWorld.CompleteAllNow();
            Assert.AreEqual(0, BSJobWorld.ProgramCount);
            for (int i = 0; i < N; i++) Assert.AreEqual(-before[i].x, b.GetStored(i).x);

            Run(program, new[] { b }, new[] { a });
            Assert.AreEqual(1, BSJobWorld.ProgramCount);
            for (int i = 0; i < N; i++) Assert.AreEqual(before[i].x, a.GetStored(i).x);
            BSJobWorld.Release(program);
            Assert.AreEqual(0, BSJobWorld.ProgramCount);
        }

        [Test]
        public void RunsWaitingToFinish_AreCapped_AndSoAreTheSpareArraysTheyLeave()
        {
            var a = Filled(BSBufferKind.Float, 82);
            var before = Read(a);
            var program = Simple();
            const int many = JobLimits.MaxSpareConstants + 8;
            for (int i = 0; i < many; i++)
                Assert.IsTrue(BSJobWorld.Schedule(new BSProgramRun { program = program, inputs = new[] { a }, outputs = new[] { a }, count = -1 }, out string error), error);
            Assert.AreEqual(many, BSJobWorld.PendingRuns);
            BSJobWorld.CompleteAllNow();
            for (int i = 0; i < N; i++) Assert.AreEqual(before[i].x, a.GetStored(i).x, "an even number of negations");
            Assert.AreEqual(JobLimits.MaxSpareConstants, BSJobWorld.SpareConstantCount);

            Action<object> nothing = state => { };
            for (int i = 0; i < JobLimits.MaxPendingRuns; i++) Assert.IsTrue(BSJobWorld.AddFinishedRun(BSJobWhen.NextFrame, nothing, null));
            Assert.IsFalse(BSJobWorld.AddFinishedRun(BSJobWhen.NextFrame, nothing, null));
            Assert.IsTrue(BSJobWorld.AddFinishedRun(BSJobWhen.NextFrame, null, null), "with no Done there is nothing to wait for");
            Assert.IsFalse(BSJobWorld.Schedule(new BSProgramRun { program = program, inputs = new[] { a }, outputs = new[] { a }, count = -1 }, out string full));
            StringAssert.StartsWith("LIMIT:", full);
            Assert.AreEqual(JobLimits.MaxPendingRuns, BSJobWorld.PendingRuns);
            BSJobWorld.CompleteAllNow();
            Assert.AreEqual(0, BSJobWorld.PendingRuns);

            // The page going frees what belonged to no object, the spare arrays with it.
            BSJobWorld.DisposeUnowned();
            Assert.AreEqual(0, BSJobWorld.SpareConstantCount);
            Assert.AreEqual(0, BSJobWorld.ProgramCount);
        }

        [Test]
        public void AFrame_TakesOnlySoMuchJobWork_AndARefusedRunLeavesNothing()
        {
            var program = Long(1000);
            long each = 10000L * program.InstructionCount;
            Assert.Greater(2 * each, JobLimits.MaxWorkPerFrame, "the test needs two runs to pass the budget");
            Assert.Less(each, JobLimits.MaxWorkPerFrame);
            var a = Make(BSBufferKind.Float, 10000);
            for (int i = 0; i < a.Length; i += 997) a.SetStored(i, new Vector4(i, i, i, i));

            Assert.IsTrue(BSJobWorld.Schedule(new BSProgramRun { program = program, inputs = new[] { a }, outputs = new[] { a }, count = -1 }, out string error), error);
            Assert.IsFalse(BSJobWorld.Schedule(new BSProgramRun { program = program, inputs = new[] { a }, outputs = new[] { a }, count = -1 }, out string refused));
            StringAssert.StartsWith("LIMIT:", refused);
            Assert.AreEqual(1, BSJobWorld.PendingRuns);
            BSJobWorld.CompleteAllNow();
            Assert.AreEqual(997f, a.GetStored(997).x, "an even number of negations, once");

            // A smaller run still fits in what is left, and the next frame starts again.
            var small = Filled(BSBufferKind.Float, 83);
            Assert.IsTrue(BSJobWorld.Schedule(new BSProgramRun { program = Simple(), inputs = new[] { small }, outputs = new[] { small }, count = -1 }, out error), error);
            BSJobWorld.ResetFrameBudgets();
            Assert.IsTrue(BSJobWorld.Schedule(new BSProgramRun { program = program, inputs = new[] { a }, outputs = new[] { a }, count = -1 }, out error), error);

            // For measurements the budgets can be switched off.
            BSJobSwitches.FrameBudgets = false;
            Assert.IsTrue(BSJobWorld.Schedule(new BSProgramRun { program = program, inputs = new[] { a }, outputs = new[] { a }, count = -1 }, out error), error);
            Assert.IsTrue(BSJobWorld.TakeLoopBudget(JobLimits.MaxLoopElementsPerFrame + 1));
            BSJobWorld.CompleteAllNow();
        }

        [Test]
        public void AFrame_TakesOnlySoManyElementsOnTheMainThread()
        {
            using (var rig = new Rig())
            {
                BSJobSwitches.RunOnMainThread = true;
                var a = Filled(BSBufferKind.Float, 84);
                var before = Read(a);
                var result = Make(BSBufferKind.Float, N);
                var each = rig.Each(F, F, new[] { a }, new[] { result });
                rig.Wire(rig.Node<ScalarMultiply>("product", "a", each.elements[0], "b", 2f), each.results[0]);
                var done = rig.Add(new Probe());
                rig.Wire(each.done, done.enter);

                // Room is left for one run of N elements and not for two.
                Assert.IsTrue(BSJobWorld.TakeLoopBudget(JobLimits.MaxLoopElementsPerFrame - 2 * N + 1));
                rig.Run();
                Assert.AreEqual(1, done.hits);
                Assert.IsTrue(Close(before[5].x * 2f, result.GetStored(5).x));

                for (int i = 0; i < N; i++) result.SetStored(i, Vector4.zero);
                LogAssert.Expect(LogType.Warning, Says("Parallel For Each: LIMIT: this frame's main-thread loops"));
                rig.Run();
                Assert.AreEqual(0f, result.GetStored(5).x, "refused: nothing was written");
                Assert.AreEqual(1, done.hits, "and Done was not fired");
            }
        }

        [Test]
        public void ANamedBuffer_LivesWhileAnyObjectThatAskedForItDoes_AndIsNotHandedOutAfter()
        {
            var first = new GameObject("Jobs first owner");
            var second = new GameObject("Jobs second owner");
            var third = new GameObject("Jobs third owner");
            try
            {
                var alone = Make(BSBufferKind.Float, 8, "alone", first);
                var both = Make(BSBufferKind.Float, 8, "both", first);
                Assert.AreSame(both, Make(BSBufferKind.Float, 8, "both", second));
                var pages = Make(BSBufferKind.Float, 8, "pages", first);
                Assert.AreSame(pages, Make(BSBufferKind.Float, 8, "pages"));
                alone.SetStored(0, new Vector4(5f, 5f, 5f, 5f));

                UnityEngine.Object.DestroyImmediate(first);

                // Its only owner is gone: it is not found again, even before the sweep comes round.
                Assert.IsNull(BSJobWorld.FindBuffer("alone"));
                Assert.IsFalse(alone.IsCreated);
                Assert.AreSame(both, BSJobWorld.FindBuffer("both"), "another object asked for it too");
                Assert.AreSame(pages, BSJobWorld.FindBuffer("pages"), "the page asked for it too");

                // The name is free at once, for another kind and length too, and what it gives is new.
                var again = Make(BSBufferKind.Vector3, 4, "alone", third);
                Assert.AreNotSame(alone, again);
                Assert.AreEqual(Vector4.zero, again.GetStored(0));

                // Made again by a new object before the sweep (a respawn in the same frame), it is the new object's.
                var respawned = Make(BSBufferKind.Float, 8, "respawned", second);
                UnityEngine.Object.DestroyImmediate(second);
                var replacement = Make(BSBufferKind.Float, 8, "respawned", third);
                Assert.AreNotSame(respawned, replacement);
                Assert.IsFalse(respawned.IsCreated);
                Assert.IsNull(BSJobWorld.FindBuffer("both"), "its last owner went with the second object");

                // What belongs to the page goes with the page, and what belongs to an object with the object.
                BSJobWorld.DisposeUnowned();
                Assert.IsFalse(pages.IsCreated);
                Assert.IsTrue(replacement.IsCreated);
                Assert.IsTrue(again.IsCreated);
                UnityEngine.Object.DestroyImmediate(third);
                Assert.IsNull(BSJobWorld.FindBuffer("respawned"));
                Assert.IsNull(BSJobWorld.FindBuffer("alone"));
                Assert.AreEqual(0, BSJobWorld.BufferCount);
            }
            finally
            {
                foreach (var go in new[] { first, second, third })
                    if (go != null) UnityEngine.Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void WhatDestroyedObjectsLeft_DoesNotCountAgainstALimit_AndABufferMayBeEmpty()
        {
            var owner = new GameObject("Jobs limit owner");
            try
            {
                string error;
                for (int i = 0; i < JobLimits.MaxBuffers; i++) Assert.IsNotNull(BSJobWorld.CreateBuffer(BSBufferKind.Float, 1, null, owner, out error), error);
                Assert.IsNull(BSJobWorld.CreateBuffer(BSBufferKind.Float, 1, null, null, out string full));
                StringAssert.StartsWith("LIMIT:", full);

                UnityEngine.Object.DestroyImmediate(owner);
                Assert.IsNotNull(BSJobWorld.CreateBuffer(BSBufferKind.Float, 1, null, null, out error), error);
                Assert.AreEqual(1, BSJobWorld.BufferCount);

                // A buffer of no elements is a buffer: made, bound, and freed like any other.
                var empty = Make(BSBufferKind.Float, 0);
                Assert.IsTrue(empty.IsCreated);
                Assert.AreEqual(0, empty.Length);
                Run(Simple(), new[] { empty }, new[] { empty });
                Assert.Throws<IndexOutOfRangeException>(() => empty.GetStored(0));
                BSJobWorld.Dispose(empty);
                Assert.IsFalse(empty.IsCreated);
            }
            finally
            {
                if (owner != null) UnityEngine.Object.DestroyImmediate(owner);
            }
        }

        [Test]
        public void TransformGroups_AreCappedTogether_AndTwoOverOneObjectWriteInOrder()
        {
            var objects = new List<GameObject>();
            try
            {
                var parent = new GameObject("Jobs parent");
                var child = new GameObject("Jobs child");
                child.transform.SetParent(parent.transform, false);
                objects.Add(parent);
                objects.Add(child);

                // Two groups over one hierarchy, written one after the other in one frame: the second write is the one left.
                var one = BSJobWorld.CreateTransformGroup(new[] { parent, child }, null, out string error);
                Assert.IsNotNull(one, error);
                var two = BSJobWorld.CreateTransformGroup(new[] { child, parent }, null, out error);
                Assert.IsNotNull(two, error);
                var firstPositions = Make(BSBufferKind.Vector3, 2);
                var secondPositions = Make(BSBufferKind.Vector3, 2);
                for (int i = 0; i < 2; i++)
                {
                    firstPositions.SetStored(i, new Vector4(1f, 1f, 1f, 0f));
                    secondPositions.SetStored(i, new Vector4(7f + i, 0f, 0f, 0f));
                }
                var read = Make(BSBufferKind.Vector3, 2);
                for (int round = 0; round < 20; round++)
                {
                    Assert.IsTrue(BSJobWorld.ScheduleWriteTransforms(one, firstPositions, null, null, true, BSJobWhen.ThisFrame, null, null, out error), error);
                    Assert.IsTrue(BSJobWorld.ScheduleWriteTransforms(two, secondPositions, null, null, true, BSJobWhen.ThisFrame, null, null, out error), error);
                    Assert.IsTrue(BSJobWorld.ScheduleReadTransforms(one, read, null, null, true, BSJobWhen.ThisFrame, null, null, out error), error);
                }
                BSJobWorld.CompleteAllNow();
                Assert.AreEqual(new Vector3(8f, 0f, 0f), parent.transform.localPosition);
                Assert.AreEqual(new Vector3(7f, 0f, 0f), child.transform.localPosition);
                Assert.AreEqual(new Vector3(8f, 0f, 0f), read.Get(0, BSBufferKind.Vector3), "the read after both writes saw the second");

                // A rotation too large to measure is not a rotation: skipped, like one that is not a number.
                var rotations = Make(BSBufferKind.Quaternion, 2);
                rotations.SetStored(0, new Vector4(2e19f, 0f, 0f, 0f));
                rotations.SetStored(1, new Vector4(0f, 2f, 0f, 2f));
                Assert.IsTrue(BSJobWorld.ScheduleWriteTransforms(one, null, rotations, null, true, BSJobWhen.ThisFrame, null, null, out error), error);
                BSJobWorld.CompleteAllNow();
                Assert.AreEqual(Quaternion.identity, parent.transform.localRotation);
                Assert.IsTrue(Close(90f, Quaternion.Angle(Quaternion.identity, child.transform.localRotation)), "a long quaternion is brought to length 1");

                // An object may be in a group once: Unity frees an array that holds one object many times in time
                // that grows with the square of the count, which a world could use to stall a client as it leaves.
                Assert.IsNull(BSJobWorld.CreateTransformGroup(new[] { parent, child, parent }, null, out string twice));
                StringAssert.Contains("'Jobs parent' is in the list more than once (item 2)", twice);

                // Every group counts toward one total. One object may be in several groups.
                BSJobWorld.Dispose(one);
                BSJobWorld.Dispose(two);
                var many = new GameObject[JobLimits.MaxTransformsPerGroup];
                for (int i = 0; i < many.Length; i++)
                {
                    many[i] = new GameObject("Jobs many");
                    objects.Add(many[i]);
                }
                int groups = JobLimits.MaxGroupedTransforms / JobLimits.MaxTransformsPerGroup;
                for (int g = 0; g < groups; g++) Assert.IsNotNull(BSJobWorld.CreateTransformGroup(many, null, out error), error);
                Assert.IsNull(BSJobWorld.CreateTransformGroup(new[] { parent }, null, out string total));
                StringAssert.StartsWith("LIMIT:", total);
                var freeing = System.Diagnostics.Stopwatch.StartNew();
                BSJobWorld.DisposeAll();
                Assert.Less(freeing.Elapsed.TotalSeconds, 5.0, "freeing the most transform groups a world may hold");
            }
            finally
            {
                BSJobWorld.DisposeAll();
                foreach (var go in objects)
                    if (go != null) UnityEngine.Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void Warnings_AreKeptToOnePerKey_HoweverManyKeysThereAre()
        {
            for (int i = 0; i < 256; i++) LogAssert.Expect(LogType.Warning, Says("[BS.Jobs] key " + i + "."));
            LogAssert.Expect(LogType.Warning, Says("more different warnings than are kept track of"));
            for (int round = 0; round < 3; round++)
                for (int i = 0; i < 400; i++)
                    BSJobLog.Warn("key " + i, "key " + i + ".");
            // 256 keys once each and one line for the rest: a 257th key does not make the first 256 new again.
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void ANodeStartedAgainFromItsOwnDone_StepsOncePerCompletionPoint()
        {
            using (var rig = new Rig())
            {
                var a = Filled(BSBufferKind.Float, 85);
                var before = Read(a);
                var each = rig.Each(F, F, new[] { a }, new[] { a });
                rig.Wire(rig.Many<ScalarSum>("sum", each.elements[0], rig.Hold(1f)), each.results[0]);
                var again = rig.Add(new Pass());
                rig.Wire(each.done, again.enter);
                rig.Wire(again.exit, each.enter);

                Flow.New(rig.Reference).Run(rig.begin.trigger);
                Assert.AreEqual(1, BSJobWorld.PendingRuns);

                BSJobWorld.PumpForTests(false);
                Assert.AreEqual(1, again.hits, "one Done at this point");
                Assert.AreEqual(1, BSJobWorld.PendingRuns, "the run it started waits for the next frame");
                BSJobWorld.PumpForTests(false);
                Assert.AreEqual(1, again.hits, "and it is still the same frame");
                Assert.IsTrue(Close(before[3].x + 2f, a.GetStored(3).x), "reading finishes the second run: two steps so far");
            }
        }

        [Test]
        public void Done_FollowsTheNodeThroughARedefinition_AndIsNotFiredOnASwitchedOffObject()
        {
            using (var rig = new Rig())
            {
                var a = Filled(BSBufferKind.Float, 86);
                var result = Make(BSBufferKind.Float, N);
                var each = rig.Each(F, F, new[] { a }, new[] { result });
                rig.Wire(rig.Node<ScalarMultiply>("product", "a", each.elements[0], "b", 2f), each.results[0]);
                var done = rig.Add(new Probe());
                rig.Wire(each.done, done.enter);

                rig.Run();
                Assert.AreEqual(1, done.hits);

                // A setting changed while playing defines the node again: its ports are new objects.
                var old = each.done;
                each.when = BSJobWhen.NextFrame;
                each.Define();
                Assert.AreNotSame(old, each.done, "the test needs the redefinition to make new ports");
                rig.Run();
                Assert.AreEqual(2, done.hits);

                Flow.New(rig.Reference).Run(rig.begin.trigger);
                rig.Host.SetActive(false);
                BSJobWorld.CompleteAllNow();
                Assert.AreEqual(2, done.hits, "the object was switched off while the job ran");
                rig.Host.SetActive(true);

                Flow.New(rig.Reference).Run(rig.begin.trigger);
                rig.Host.GetComponent<ScriptMachine>().enabled = false;
                BSJobWorld.CompleteAllNow();
                Assert.AreEqual(2, done.hits, "the Script Machine was switched off while the job ran");
                rig.Host.GetComponent<ScriptMachine>().enabled = true;

                rig.Run();
                Assert.AreEqual(3, done.hits);
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void OneBufferAsTwoOuts_IsRefusedOnBothPaths(bool onMainThread)
        {
            using (var rig = new Rig())
            {
                BSJobSwitches.RunOnMainThread = onMainThread;
                var a = Filled(BSBufferKind.Float, 87);
                var result = Make(BSBufferKind.Float, N);
                var each = rig.Each(F, new[] { BSBufferKind.Float, BSBufferKind.Float }, new[] { a }, new[] { result, result });
                rig.Wire(rig.Node<ScalarMultiply>("product", "a", each.elements[0], "b", 2f), each.results[0]);
                rig.Wire(rig.Node<ScalarMultiply>("product", "a", each.elements[0], "b", 3f), each.results[1]);
                LogAssert.Expect(LogType.Warning, Says("Parallel For Each: Out 1 and Out 2 are the same buffer."));
                rig.Run();
                for (int i = 0; i < N; i++) Assert.AreEqual(0f, result.GetStored(i).x);
            }
        }

        [Test]
        public void ANumberBuffer_MustBeTheKindItsPortIsSetTo_AndTheFourLaneKindsAreInterchangeable()
        {
            using (var rig = new Rig())
            {
                var whole = Filled(BSBufferKind.Integer, 88);
                var result = Make(BSBufferKind.Float, N);
                var each = rig.Each(F, F, new[] { whole }, new[] { result });
                rig.Wire(rig.Node<ScalarMultiply>("product", "a", each.elements[0], "b", 0.5f), each.results[0]);
                LogAssert.Expect(LogType.Warning, Says("In A is set to Float, but its buffer holds Integer"));
                rig.Run();
                Assert.AreEqual(0f, result.GetStored(0).x);
            }
            using (var rig = new Rig())
            {
                var a = Filled(BSBufferKind.Float, 89);
                var flags = Make(BSBufferKind.Boolean, N);
                var each = rig.Each(F, F, new[] { a }, new[] { flags });
                rig.Wire(rig.Node<ScalarMultiply>("product", "a", each.elements[0], "b", 0.5f), each.results[0]);
                LogAssert.Expect(LogType.Warning, Says("Out 1 is set to Float, but its buffer holds Boolean"));
                rig.Run();
            }
            using (var rig = new Rig())
            {
                var colours = Filled(BSBufferKind.Color, 90);
                var before = Read(colours);
                var result = Make(BSBufferKind.Quaternion, N);
                var each = rig.Each(new[] { BSBufferKind.Vector4 }, new[] { BSBufferKind.Vector4 }, new[] { colours }, new[] { result });
                rig.Wire(rig.Many<Vector4Sum>("sum", each.elements[0], rig.Hold(new Vector4(1f, 2f, 3f, 4f))), each.results[0]);
                rig.Run();
                Assert.IsNotNull(rig.Translation(each).program, rig.Translation(each).reason);
                AssertClose(before[4] + new Vector4(1f, 2f, 3f, 4f), result.GetStored(4), 4, "a Color read as a Vector4 into a Quaternion");
            }
        }

        [Test]
        public void AnUntypedValue_ThatChangesFromWholeToDecimal_IsTranslatedAgain_AndTheOldProgramIsFreed()
        {
            using (var rig = new Rig())
            {
                var sevens = Make(BSBufferKind.Integer, N);
                for (int i = 0; i < N; i++) sevens.SetStored(i, new Vector4(7f, 7f, 7f, 7f));
                var result = Make(BSBufferKind.Float, N);
                var each = rig.Each(new[] { BSBufferKind.Integer }, F, new[] { sevens }, new[] { result });
                var held = rig.Add(new Holder { value = 2 });
                rig.Wire(rig.Node<GenericDivide>("quotient", "dividend", each.elements[0], "divisor", held.output), each.results[0]);

                rig.Run();
                var first = rig.Translation(each);
                Assert.IsNotNull(first.program, first.reason);
                Assert.AreEqual(3f, result.GetStored(5).x, "a whole number by a whole number");
                Assert.AreEqual(1, held.reads, "its first value is read once, not once to look and once to use");

                // Still one lane, but a decimal now: the division is a different one.
                held.value = 2f;
                rig.Run();
                Assert.AreNotSame(first, rig.Translation(each));
                Assert.IsNotNull(rig.Translation(each).program, rig.Translation(each).reason);
                Assert.AreEqual(3.5f, result.GetStored(5).x, "a whole number by a decimal");

                BSJobSwitches.RunOnMainThread = true;
                rig.Run();
                Assert.AreEqual(3.5f, result.GetStored(5).x, "and the loop agrees");
                BSJobSwitches.RunOnMainThread = false;

                // Back and forth: each translation lets go of the last one's program.
                for (int i = 0; i < 12; i++)
                {
                    held.value = i % 2 == 0 ? (object)2 : 2f;
                    rig.Run();
                    Assert.AreEqual(i % 2 == 0 ? 3f : 3.5f, result.GetStored(5).x);
                }
                Assert.AreEqual(1, BSJobWorld.ProgramCount);
            }
        }

        [Test]
        public void AValueThatWasNothingAtFirst_IsLookedAtAgainOnTheNextRun()
        {
            using (var rig = new Rig())
            {
                var a = Filled(BSBufferKind.Float, 91);
                var before = Read(a);
                var result = Make(BSBufferKind.Float, N);
                var each = rig.Each(F, F, new[] { a }, new[] { result });
                var held = rig.Add(new Holder { value = null });
                rig.Wire(rig.Many<GenericSum>("sum", each.elements[0], held.output), each.results[0]);

                // A variable nothing has set yet. The loop meets the same nothing, and Visual Scripting cannot add it.
                LogAssert.Expect(LogType.Warning, Says("is given a value that is not a number or a vector"));
                try { rig.Run(); }
                catch (Exception) { }
                var failed = rig.Translation(each);
                Assert.IsNull(failed.program);
                Assert.IsTrue(failed.valueDependent);

                held.value = 3f;
                rig.Run();
                Assert.AreNotSame(failed, rig.Translation(each));
                Assert.IsNotNull(rig.Translation(each).program, rig.Translation(each).reason);
                Assert.IsFalse(rig.Translation(each).valueDependent);
                for (int i = 0; i < N; i++) Assert.IsTrue(Close(before[i].x + 3f, result.GetStored(i).x), "element " + i);
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void NodesWiredInARing_AreRefused_InsteadOfFollowedUntilTheStackRunsOut(bool throughKnownNodes)
        {
            using (var rig = new Rig())
            {
                var a = Filled(BSBufferKind.Float, 92);
                var result = Make(BSBufferKind.Float, N);
                var each = rig.Each(F, F, new[] { a }, new[] { result });
                string named;
                if (throughKnownNodes)
                {
                    // sum = element + product; product = sum * 2.
                    var sum = rig.Add(new ScalarSum());
                    var product = rig.Add(new ScalarMultiply());
                    rig.Wire(each.elements[0], sum.multiInputs[0]);
                    rig.Wire(product.product, sum.multiInputs[1]);
                    rig.Wire(sum.sum, product.a);
                    product.defaultValues["b"] = 2f;
                    rig.Wire(sum.sum, each.results[0]);
                    named = "Scalar";
                }
                else
                {
                    var one = rig.Add(new Opaque());
                    var two = rig.Add(new Opaque());
                    rig.Wire(one.output, two.input);
                    rig.Wire(two.output, one.input);
                    rig.Wire(one.output, each.results[0]);
                    named = "Opaque";
                }
                var done = rig.Add(new Probe());
                rig.Wire(each.done, done.enter);

                LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("Parallel For Each: not run, because '" + named + ".*' is wired in a loop"));
                rig.Run();

                var translation = rig.Translation(each);
                Assert.IsTrue(translation.blocked);
                Assert.IsNull(translation.program);
                Assert.AreEqual(0, done.hits);
                Assert.AreEqual(0f, result.GetStored(0).x);

                // On the main thread it is no more runnable.
                BSJobSwitches.RunOnMainThread = true;
                rig.Run();
                Assert.AreEqual(0f, result.GetStored(0).x);
            }
        }

        [Test]
        public void ASelectBetweenAWholeNumberAndADecimal_LoopsOnTheMainThread()
        {
            using (var rig = new Rig())
            {
                var numbers = Filled(BSBufferKind.Float, 93);
                var whole = Filled(BSBufferKind.Integer, 94);
                var result = Make(BSBufferKind.Float, N);
                var each = rig.Each(new[] { BSBufferKind.Float, BSBufferKind.Integer }, F, new[] { numbers, whole }, new[] { result });
                // Which of the two it gives decides how the division after it divides, element by element.
                var picked = rig.Node<SelectUnit>("selection", "condition", rig.Node<Greater>("comparison", "a", each.elements[0], "b", 0f),
                    "ifTrue", each.elements[1], "ifFalse", each.elements[0]);
                rig.Wire(rig.Node<GenericDivide>("quotient", "dividend", picked, "divisor", rig.Hold(2)), each.results[0]);

                LogAssert.Expect(LogType.Warning, Says("running on the main thread, because 'SelectUnit'"));
                rig.Run();

                Assert.IsNull(rig.Translation(each).program);
                for (int i = 0; i < N; i++)
                {
                    float x = numbers.GetStored(i).x;
                    int w = (int)whole.GetStored(i).x;
                    float expected = x > 0f ? w / 2 : x / 2;
                    Assert.IsTrue(Close(expected, result.GetStored(i).x), "element " + i);
                }
            }
        }

        [Test]
        public void TheTransformNodes_RefuseABufferPortThatIsWiredButGivesNothing()
        {
            using (var rig = new Rig())
            {
                var create = rig.Add(new CreateTransformGroup());
                rig.Wire(rig.Hold(new List<GameObject> { rig.Host }), create.objects);
                var find = rig.Add(new FindBuffer());
                find.defaultValues["name"] = "no such buffer";
                var write = rig.Add(new WriteBuffersToTransforms());
                rig.Wire(rig.begin.trigger, create.enter);
                rig.Wire(create.exit, write.enter);
                rig.Wire(create.group, write.group);
                rig.Wire(find.buffer, write.positions);
                var done = rig.Add(new Probe());
                rig.Wire(write.done, done.enter);
                rig.Host.transform.position = new Vector3(1f, 2f, 3f);

                LogAssert.Expect(LogType.Warning, Says("Positions is wired but has no buffer."));
                rig.Run();

                Assert.AreEqual(0, done.hits);
                Assert.AreEqual(new Vector3(1f, 2f, 3f), rig.Host.transform.position);
            }
        }

        // ------------------------------------------------------------------ after the re-review of 2026-12-21

        /// <summary>Gives a fixed Vector3Int, a type a job cannot hold, and counts how often it is read.</summary>
        sealed class Fixed : Unit
        {
            [DoNotSerialize] public ValueOutput output;
            public int reads;

            protected override void Definition()
            {
                output = ValueOutput<Vector3Int>("output", flow =>
                {
                    reads++;
                    return new Vector3Int(1, 2, 3);
                });
            }
        }

        [Test]
        public void TransformReadsAndWrites_CountAgainstTheFramesWork()
        {
            var objects = new List<GameObject>();
            try
            {
                for (int i = 0; i < 4096; i++) objects.Add(new GameObject("Jobs work"));
                var big = BSJobWorld.CreateTransformGroup(objects, null, out string error);
                Assert.IsNotNull(big, error);
                var small = BSJobWorld.CreateTransformGroup(objects.GetRange(0, 16), null, out error);
                Assert.IsNotNull(small, error);
                var positions = Make(BSBufferKind.Vector3, 4096);
                for (int i = 0; i < 4096; i++) positions.SetStored(i, new Vector4(i, 0f, 0f, 0f));

                // A long program takes the frame's work to within 100 to 1,100 of the budget.
                var program = Long(1000);
                int count = (int)((JobLimits.MaxWorkPerFrame - 100) / program.InstructionCount);
                long left = JobLimits.MaxWorkPerFrame - (long)count * program.InstructionCount;
                Assert.Less(left, 4096L * 2);
                Assert.GreaterOrEqual(left, 16L * 2);
                var a = Make(BSBufferKind.Float, count);
                Assert.IsTrue(BSJobWorld.Schedule(new BSProgramRun { program = program, inputs = new[] { a }, outputs = new[] { a }, count = -1 }, out error), error);

                // Objects times (buffers + 1): 16 objects and one buffer fit in what is left; 4,096 do not, to write or to read.
                Assert.IsTrue(BSJobWorld.ScheduleWriteTransforms(small, positions, null, null, false, BSJobWhen.ThisFrame, null, null, out error), error);
                Assert.IsFalse(BSJobWorld.ScheduleWriteTransforms(big, positions, null, null, false, BSJobWhen.ThisFrame, null, null, out error));
                Assert.AreEqual(JobLimits.TooMuchWork, error);
                Assert.IsFalse(BSJobWorld.ScheduleReadTransforms(big, positions, null, null, false, BSJobWhen.ThisFrame, null, null, out error));
                Assert.AreEqual(JobLimits.TooMuchWork, error);
                Assert.AreEqual(2, BSJobWorld.PendingRuns, "a refused one leaves nothing to finish");
                BSJobWorld.CompleteAllNow();
                Assert.AreEqual(5f, objects[5].transform.position.x, "the small write happened");
                Assert.AreEqual(0f, objects[100].transform.position.x, "the refused one did not");

                // The next frame has room again.
                BSJobWorld.ResetFrameBudgets();
                Assert.IsTrue(BSJobWorld.ScheduleWriteTransforms(big, positions, null, null, false, BSJobWhen.ThisFrame, null, null, out error), error);
                BSJobWorld.CompleteAllNow();
                Assert.AreEqual(100f, objects[100].transform.position.x);
            }
            finally
            {
                BSJobWorld.DisposeAll();
                foreach (var go in objects)
                    if (go != null) UnityEngine.Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void AChainThatLoopedForAValuesKind_BecomesAJobAgain_WhenThatKindIsGone_ReadingTheValueOncePerRun()
        {
            using (var rig = new Rig())
            {
                var a = Filled(BSBufferKind.Float, 95);
                var before = Read(a);
                var result = Make(BSBufferKind.Float, N);
                var each = rig.Each(F, F, new[] { a }, new[] { result });
                var held = rig.Add(new Holder { value = 2f });
                // Select(element > 0, element, held) * 3. A decimal against a decimal is a job; against a whole number it is not.
                var picked = rig.Node<SelectUnit>("selection", "condition", rig.Node<Greater>("comparison", "a", each.elements[0], "b", 0f),
                    "ifTrue", each.elements[0], "ifFalse", held.output);
                rig.Wire(rig.Node<ScalarMultiply>("product", "a", picked, "b", 3f), each.results[0]);

                void Check(float other, string when)
                {
                    for (int i = 0; i < N; i++)
                    {
                        float x = before[i].x;
                        Assert.IsTrue(Close((x > 0f ? x : other) * 3f, result.GetStored(i).x), when + ", element " + i);
                    }
                }

                rig.Run();
                Assert.IsNotNull(rig.Translation(each).program, rig.Translation(each).reason);
                Check(2f, "a decimal");
                Assert.AreEqual(1, held.reads);

                held.value = 2;
                LogAssert.Expect(LogType.Warning, Says("running on the main thread, because 'SelectUnit'"));
                rig.Run();
                Assert.IsNull(rig.Translation(each).program);
                Check(2f, "a whole number, on the main thread");
                Assert.AreEqual(2, held.reads, "the read that found the new kind is handed to the new translation and the loop");

                // A decimal again: this run loops (it is how the change is seen), the next is a job.
                held.value = 5f;
                rig.Run();
                Check(5f, "a decimal again, the run that sees it");
                Assert.AreEqual(3, held.reads);
                rig.Run();
                Assert.IsNotNull(rig.Translation(each).program, "a job again once the kind it failed on is gone");
                Check(5f, "a job again");
                Assert.AreEqual(4, held.reads);
                Assert.AreEqual(1, BSJobWorld.ProgramCount);
            }
        }

        [Test]
        public void AValueReadToTranslate_IsUsedByThatRunOnly_OnEitherPath()
        {
            using (var rig = new Rig())
            {
                var sevens = Make(BSBufferKind.Integer, N);
                for (int i = 0; i < N; i++) sevens.SetStored(i, new Vector4(7f, 7f, 7f, 7f));
                var result = Make(BSBufferKind.Float, N);
                var each = rig.Each(new[] { BSBufferKind.Integer }, F, new[] { sevens }, new[] { result });
                var held = rig.Add(new Holder { value = 2 });
                rig.Wire(rig.Node<GenericDivide>("quotient", "dividend", each.elements[0], "divisor", held.output), each.results[0]);

                // Translated with the switch on: the loop uses the value read to translate, not a second read.
                BSJobSwitches.RunOnMainThread = true;
                rig.Run();
                Assert.AreEqual(1, held.reads);
                Assert.AreEqual(3f, result.GetStored(5).x);

                // Switched off: the job reads the value as it is now, not the one read when it was translated.
                BSJobSwitches.RunOnMainThread = false;
                held.value = 4;
                rig.Run();
                Assert.IsNotNull(rig.Translation(each).program, rig.Translation(each).reason);
                Assert.AreEqual(2, held.reads);
                Assert.AreEqual(1f, result.GetStored(5).x, "7 / 4, whole");
            }
        }

        [Test]
        public void ASourceOfAFixedTypeAJobCannotHold_LoopsWithoutBeingTranslatedEveryRun()
        {
            using (var rig = new Rig())
            {
                var a = Filled(BSBufferKind.Vector3, 96);
                var before = Read(a);
                var result = Make(BSBufferKind.Vector3, N);
                var each = rig.Each(V3, V3, new[] { a }, new[] { result });
                var fixedValue = rig.Add(new Fixed());
                // Visual Scripting makes the Vector3Int a Vector3 for the sum; a job cannot.
                rig.Wire(rig.Many<Vector3Sum>("sum", each.elements[0], fixedValue.output), each.results[0]);

                LogAssert.Expect(LogType.Warning, Says("is given a Vector3Int, which a job cannot hold"));
                rig.Run();
                var first = rig.Translation(each);
                Assert.IsNull(first.program);
                Assert.IsFalse(first.valueDependent, "its type cannot change, so neither can the answer");
                rig.Run();
                Assert.AreSame(first, rig.Translation(each), "not translated again");
                Assert.AreEqual(2, fixedValue.reads, "read once per run");
                for (int i = 0; i < N; i++)
                    AssertClose(before[i] + new Vector4(1f, 2f, 3f, 0f), result.GetStored(i), 3, "element " + i);
            }
        }

        [Test]
        public void ABooleanIsNotANumber_InAJobEither()
        {
            using (var rig = new Rig())
            {
                var a = Filled(BSBufferKind.Float, 97);
                var result = Make(BSBufferKind.Float, N);
                var each = rig.Each(F, F, new[] { a }, new[] { result });
                var held = rig.Add(new Holder { value = true });
                rig.Wire(rig.Node<ScalarMultiply>("product", "a", each.elements[0], "b", held.output), each.results[0]);

                // Visual Scripting has no conversion from a Boolean to a number: the node throws on the main thread, so
                // the job does not quietly multiply by 1.
                LogAssert.Expect(LogType.Warning, Says("running on the main thread, because 'ScalarMultiply'"));
                bool threw = false;
                try { rig.Run(); }
                catch (Exception e) when (!(e is AssertionException)) { threw = true; }
                Assert.IsNull(rig.Translation(each).program);
                Assert.IsTrue(threw, "Visual Scripting's own node refuses it");
                Assert.AreEqual(0f, result.GetStored(0).x, "nothing was written");
            }
        }

        // ------------------------------------------------------------------ parity: job against loop

        // Inputs of every parity graph: A Vector3, B Float, C Vector2, D Vector4, E Integer, F Vector3, G Float, H Vector2.
        static readonly BSBufferKind[] ParityInputs =
        {
            BSBufferKind.Vector3, BSBufferKind.Float, BSBufferKind.Vector2, BSBufferKind.Vector4,
            BSBufferKind.Integer, BSBufferKind.Vector3, BSBufferKind.Float, BSBufferKind.Vector2,
        };

        delegate ValueOutput Chain(Rig r, ParallelForEach e);

        static readonly Type[] F1 = { typeof(float) };
        static readonly Type[] F2 = { typeof(float), typeof(float) };
        static readonly Type[] F3 = { typeof(float), typeof(float), typeof(float) };
        static readonly Type[] V3x2 = { typeof(Vector3), typeof(Vector3) };

        static ValueOutput A(ParallelForEach e) => e.elements[0];
        static ValueOutput B(ParallelForEach e) => e.elements[1];
        static ValueOutput C(ParallelForEach e) => e.elements[2];
        static ValueOutput D(ParallelForEach e) => e.elements[3];
        static ValueOutput E(ParallelForEach e) => e.elements[4];
        static ValueOutput Fv(ParallelForEach e) => e.elements[5];
        static ValueOutput G(ParallelForEach e) => e.elements[6];
        static ValueOutput H(ParallelForEach e) => e.elements[7];

        static ValueOutput Positive(Rig r, ValueOutput x) =>
            r.Many<ScalarSum>("sum", r.Node<ScalarAbsolute>("output", "input", x), r.Hold(0.1f));

        static ValueOutput Rounded<T>(Rig r, ValueOutput x, int mode) where T : Unit, new()
        {
            var unit = r.Add(new T());
            unit.GetType().GetProperty("rounding").SetValue(unit, Enum.ToObject(unit.GetType().GetProperty("rounding").PropertyType, mode));
            r.Wire(x, unit.valueInputs["input"]);
            return unit.valueOutputs["output"];
        }

        static TestCaseData Case(string name, BSBufferKind result, Chain chain) => new TestCaseData(result, chain).SetName("Parity_" + name);

        static IEnumerable<TestCaseData> ParityCases()
        {
            const BSBufferKind Fl = BSBufferKind.Float, I = BSBufferKind.Integer, Bo = BSBufferKind.Boolean;
            const BSBufferKind K2 = BSBufferKind.Vector2, K3 = BSBufferKind.Vector3, K4 = BSBufferKind.Vector4, Co = BSBufferKind.Color;
            var four = new Vector4(1.5f, -2f, 0.25f, 3f);

            // Numbers.
            yield return Case("ScalarSum", Fl, (r, e) => r.Many<ScalarSum>("sum", B(e), G(e)));
            yield return Case("ScalarSum3", Fl, (r, e) => r.Many<ScalarSum>("sum", B(e), G(e), r.Hold(1.5f)));
            yield return Case("ScalarSubtract", Fl, (r, e) => r.Node<ScalarSubtract>("difference", "minuend", B(e), "subtrahend", G(e)));
            yield return Case("ScalarMultiply", Fl, (r, e) => r.Node<ScalarMultiply>("product", "a", B(e), "b", G(e)));
            yield return Case("ScalarDivide", Fl, (r, e) => r.Node<ScalarDivide>("quotient", "dividend", B(e), "divisor", Positive(r, G(e))));
            yield return Case("ScalarModulo", Fl, (r, e) => r.Node<ScalarModulo>("remainder", "dividend", B(e), "divisor", Positive(r, G(e))));
            yield return Case("ScalarAbsolute", Fl, (r, e) => r.Node<ScalarAbsolute>("output", "input", B(e)));
            yield return Case("ScalarMinimum", Fl, (r, e) => r.Many<ScalarMinimum>("minimum", B(e), G(e)));
            yield return Case("ScalarMaximum", Fl, (r, e) => r.Many<ScalarMaximum>("maximum", B(e), G(e), r.Hold(0.5f)));
            yield return Case("ScalarAverage", Fl, (r, e) => r.Many<ScalarAverage>("average", B(e), G(e)));
            yield return Case("ScalarAverage3", Fl, (r, e) => r.Many<ScalarAverage>("average", B(e), G(e), r.Hold(2f)));
            yield return Case("ScalarLerp", Fl, (r, e) => r.Node<ScalarLerp>("interpolation", "a", B(e), "b", G(e), "t", r.Node<ScalarMultiply>("product", "a", B(e), "b", 0.3f)));
            yield return Case("ScalarMoveTowards", Fl, (r, e) => r.Node<ScalarMoveTowards>("result", "current", B(e), "target", G(e), "maxDelta", 1.5f));
            yield return Case("ScalarMoveTowardsPerSecond", Fl, (r, e) =>
            {
                var unit = r.Add(new ScalarMoveTowards { perSecond = true });
                r.Wire(B(e), unit.current);
                r.Wire(G(e), unit.target);
                unit.defaultValues["maxDelta"] = 40f;
                return unit.result;
            });
            yield return Case("ScalarNormalize", Fl, (r, e) => r.Node<ScalarNormalize>("output", "input", B(e)));
            yield return Case("ScalarPerSecond", Fl, (r, e) => r.Node<ScalarPerSecond>("output", "input", B(e)));
            yield return Case("ScalarRoundFloor", I, (r, e) => Rounded<ScalarRound>(r, B(e), 0));
            yield return Case("ScalarRoundCeiling", I, (r, e) => Rounded<ScalarRound>(r, B(e), 1));
            yield return Case("ScalarRoundNearest", I, (r, e) => Rounded<ScalarRound>(r, B(e), 2));
            yield return Case("ScalarExponentiate", Fl, (r, e) => r.Node<ScalarExponentiate>("power", "base", Positive(r, B(e)), "exponent", r.Node<ScalarMultiply>("product", "a", G(e), "b", 0.3f)));
            yield return Case("ScalarRootSquare", Fl, (r, e) => r.Node<ScalarRoot>("root", "radicand", Positive(r, B(e)), "degree", 2f));
            yield return Case("ScalarRootCube", Fl, (r, e) => r.Node<ScalarRoot>("root", "radicand", Positive(r, B(e)), "degree", 3f));

            // Vector3.
            yield return Case("Vector3Sum", K3, (r, e) => r.Many<Vector3Sum>("sum", A(e), Fv(e)));
            yield return Case("Vector3Subtract", K3, (r, e) => r.Node<Vector3Subtract>("difference", "minuend", A(e), "subtrahend", Fv(e)));
            yield return Case("Vector3Multiply", K3, (r, e) => r.Node<Vector3Multiply>("product", "a", A(e), "b", Fv(e)));
            yield return Case("Vector3Divide", K3, (r, e) => r.Node<Vector3Divide>("quotient", "dividend", A(e), "divisor", new Vector3(2f, -3f, 0.5f)));
            yield return Case("Vector3Modulo", K3, (r, e) => r.Node<Vector3Modulo>("remainder", "dividend", A(e), "divisor", new Vector3(2f, 3f, 0.5f)));
            yield return Case("Vector3Absolute", K3, (r, e) => r.Node<Vector3Absolute>("output", "input", A(e)));
            yield return Case("Vector3Minimum", K3, (r, e) => r.Many<Vector3Minimum>("minimum", A(e), Fv(e)));
            yield return Case("Vector3Maximum", K3, (r, e) => r.Many<Vector3Maximum>("maximum", A(e), Fv(e)));
            yield return Case("Vector3Average", K3, (r, e) => r.Many<Vector3Average>("average", A(e), Fv(e), r.Hold(new Vector3(1f, 2f, 3f))));
            yield return Case("Vector3Lerp", K3, (r, e) => r.Node<Vector3Lerp>("interpolation", "a", A(e), "b", Fv(e), "t", r.Node<ScalarMultiply>("product", "a", B(e), "b", 0.3f)));
            yield return Case("Vector3MoveTowards", K3, (r, e) => r.Node<Vector3MoveTowards>("result", "current", A(e), "target", Fv(e), "maxDelta", 2f));
            yield return Case("Vector3Normalize", K3, (r, e) => r.Node<Vector3Normalize>("output", "input", A(e)));
            yield return Case("Vector3PerSecond", K3, (r, e) => r.Node<Vector3PerSecond>("output", "input", A(e)));
            yield return Case("Vector3RoundFloor", K3, (r, e) => Rounded<Vector3Round>(r, A(e), 0));
            yield return Case("Vector3RoundNearest", K3, (r, e) => Rounded<Vector3Round>(r, A(e), 2));
            yield return Case("Vector3Distance", Fl, (r, e) => r.Node<Vector3Distance>("distance", "a", A(e), "b", Fv(e)));
            yield return Case("Vector3DotProduct", Fl, (r, e) => r.Node<Vector3DotProduct>("dotProduct", "a", A(e), "b", Fv(e)));
            yield return Case("Vector3Angle", Fl, (r, e) => r.Node<Vector3Angle>("angle", "a", A(e), "b", Fv(e)));
            yield return Case("Vector3CrossProduct", K3, (r, e) => r.Node<Vector3CrossProduct>("crossProduct", "a", A(e), "b", Fv(e)));
            yield return Case("Vector3Project", K3, (r, e) => r.Node<Vector3Project>("projection", "a", A(e), "b", Fv(e)));

            // Vector2.
            yield return Case("Vector2Sum", K2, (r, e) => r.Many<Vector2Sum>("sum", C(e), H(e)));
            yield return Case("Vector2Subtract", K2, (r, e) => r.Node<Vector2Subtract>("difference", "minuend", C(e), "subtrahend", H(e)));
            yield return Case("Vector2Multiply", K2, (r, e) => r.Node<Vector2Multiply>("product", "a", C(e), "b", H(e)));
            yield return Case("Vector2Divide", K2, (r, e) => r.Node<Vector2Divide>("quotient", "dividend", C(e), "divisor", new Vector2(2f, -0.5f)));
            yield return Case("Vector2Modulo", K2, (r, e) => r.Node<Vector2Modulo>("remainder", "dividend", C(e), "divisor", new Vector2(2f, 0.5f)));
            yield return Case("Vector2Absolute", K2, (r, e) => r.Node<Vector2Absolute>("output", "input", C(e)));
            yield return Case("Vector2Minimum", K2, (r, e) => r.Many<Vector2Minimum>("minimum", C(e), H(e)));
            yield return Case("Vector2Maximum", K2, (r, e) => r.Many<Vector2Maximum>("maximum", C(e), H(e)));
            yield return Case("Vector2Average", K2, (r, e) => r.Many<Vector2Average>("average", C(e), H(e)));
            yield return Case("Vector2Lerp", K2, (r, e) => r.Node<Vector2Lerp>("interpolation", "a", C(e), "b", H(e), "t", 0.3f));
            yield return Case("Vector2MoveTowards", K2, (r, e) => r.Node<Vector2MoveTowards>("result", "current", C(e), "target", H(e), "maxDelta", 2f));
            yield return Case("Vector2Normalize", K2, (r, e) => r.Node<Vector2Normalize>("output", "input", C(e)));
            yield return Case("Vector2PerSecond", K2, (r, e) => r.Node<Vector2PerSecond>("output", "input", C(e)));
            yield return Case("Vector2RoundCeiling", K2, (r, e) => Rounded<Vector2Round>(r, C(e), 1));
            yield return Case("Vector2Distance", Fl, (r, e) => r.Node<Vector2Distance>("distance", "a", C(e), "b", H(e)));
            yield return Case("Vector2DotProduct", Fl, (r, e) => r.Node<Vector2DotProduct>("dotProduct", "a", C(e), "b", H(e)));
            yield return Case("Vector2Angle", Fl, (r, e) => r.Node<Vector2Angle>("angle", "a", C(e), "b", H(e)));
            yield return Case("Vector2Project", K2, (r, e) => r.Node<Vector2Project>("projection", "a", C(e), "b", H(e)));

            // Vector4.
            yield return Case("Vector4Sum", K4, (r, e) => r.Many<Vector4Sum>("sum", D(e), r.Hold(four)));
            yield return Case("Vector4Subtract", K4, (r, e) => r.Node<Vector4Subtract>("difference", "minuend", D(e), "subtrahend", four));
            yield return Case("Vector4Multiply", K4, (r, e) => r.Node<Vector4Multiply>("product", "a", D(e), "b", four));
            yield return Case("Vector4Divide", K4, (r, e) => r.Node<Vector4Divide>("quotient", "dividend", D(e), "divisor", four));
            yield return Case("Vector4Modulo", K4, (r, e) => r.Node<Vector4Modulo>("remainder", "dividend", D(e), "divisor", four));
            yield return Case("Vector4Absolute", K4, (r, e) => r.Node<Vector4Absolute>("output", "input", D(e)));
            yield return Case("Vector4Minimum", K4, (r, e) => r.Many<Vector4Minimum>("minimum", D(e), r.Hold(four)));
            yield return Case("Vector4Maximum", K4, (r, e) => r.Many<Vector4Maximum>("maximum", D(e), r.Hold(four)));
            yield return Case("Vector4Average", K4, (r, e) => r.Many<Vector4Average>("average", D(e), r.Hold(four)));
            yield return Case("Vector4Lerp", K4, (r, e) => r.Node<Vector4Lerp>("interpolation", "a", D(e), "b", four, "t", 0.7f));
            yield return Case("Vector4MoveTowards", K4, (r, e) => r.Node<Vector4MoveTowards>("result", "current", D(e), "target", four, "maxDelta", 2f));
            yield return Case("Vector4Normalize", K4, (r, e) => r.Node<Vector4Normalize>("output", "input", D(e)));
            yield return Case("Vector4PerSecond", K4, (r, e) => r.Node<Vector4PerSecond>("output", "input", D(e)));
            yield return Case("Vector4RoundNearest", K4, (r, e) => Rounded<Vector4Round>(r, D(e), 2));
            yield return Case("Vector4Distance", Fl, (r, e) => r.Node<Vector4Distance>("distance", "a", D(e), "b", four));
            yield return Case("Vector4DotProduct", Fl, (r, e) => r.Node<Vector4DotProduct>("dotProduct", "a", D(e), "b", four));

            // The untyped nodes.
            yield return Case("GenericSumNumbers", Fl, (r, e) => r.Many<GenericSum>("sum", B(e), G(e)));
            yield return Case("GenericSumWhole", I, (r, e) => r.Many<GenericSum>("sum", E(e), E(e), r.Hold(3)));
            yield return Case("GenericSumVectors", K3, (r, e) => r.Many<GenericSum>("sum", A(e), Fv(e)));
            yield return Case("GenericSubtractVectors", K3, (r, e) => r.Node<GenericSubtract>("difference", "minuend", A(e), "subtrahend", Fv(e)));
            yield return Case("GenericMultiplyVectorByNumber", K3, (r, e) => r.Node<GenericMultiply>("product", "a", A(e), "b", B(e)));
            yield return Case("GenericMultiplyNumberByVector", K3, (r, e) => r.Node<GenericMultiply>("product", "a", B(e), "b", A(e)));
            yield return Case("GenericMultiplyWhole", I, (r, e) => r.Node<GenericMultiply>("product", "a", E(e), "b", E(e)));
            yield return Case("GenericMultiplyVector2s", K2, (r, e) => r.Node<GenericMultiply>("product", "a", C(e), "b", H(e)));
            yield return Case("GenericMultiplyWholeByNumber", Fl, (r, e) => r.Node<GenericMultiply>("product", "a", E(e), "b", B(e)));
            yield return Case("GenericDivideVectorByNumber", K3, (r, e) => r.Node<GenericDivide>("quotient", "dividend", A(e), "divisor", Positive(r, B(e))));
            yield return Case("GenericDivideWhole", I, (r, e) => r.Node<GenericDivide>("quotient", "dividend", r.Node<GenericMultiply>("product", "a", E(e), "b", r.Hold(7)), "divisor", E(e)));
            yield return Case("GenericDivideWholeTruncates", I, (r, e) => r.Node<GenericDivide>("quotient", "dividend", E(e), "divisor", r.Hold(2)));
            yield return Case("GenericModuloWhole", I, (r, e) => r.Node<GenericModulo>("remainder", "dividend", E(e), "divisor", r.Hold(4)));
            yield return Case("GenericModuloNumbers", Fl, (r, e) => r.Node<GenericModulo>("remainder", "dividend", B(e), "divisor", Positive(r, G(e))));

            // Comparisons, logic, select.
            yield return Case("Less", Bo, (r, e) => r.Node<Less>("comparison", "a", B(e), "b", G(e)));
            yield return Case("LessOrEqual", Bo, (r, e) => r.Node<LessOrEqual>("comparison", "a", B(e), "b", G(e)));
            yield return Case("Greater", Bo, (r, e) => r.Node<Greater>("comparison", "a", B(e), "b", G(e)));
            yield return Case("GreaterOrEqual", Bo, (r, e) => r.Node<GreaterOrEqual>("comparison", "a", B(e), "b", B(e)));
            // Equal and Not Equal start with Numeric off: the two are compared as what they are.
            yield return Case("EqualDecimals", Bo, (r, e) => r.Node<Equal>("equal", "a", B(e), "b", r.Node<SelectUnit>("selection", "condition", r.Node<Less>("comparison", "a", B(e), "b", G(e)), "ifTrue", B(e), "ifFalse", G(e))));
            yield return Case("NotEqualDecimals", Bo, (r, e) => r.Node<NotEqual>("notEqual", "a", B(e), "b", G(e)));
            yield return Case("EqualWhole", Bo, (r, e) => r.Node<Equal>("equal", "a", E(e), "b", r.Hold(3)));
            yield return Case("NotEqualWhole", Bo, (r, e) => r.Node<NotEqual>("notEqual", "a", E(e), "b", r.Hold(3)));
            yield return Case("EqualIndexToDecimal", Bo, (r, e) => r.Node<Equal>("equal", "a", e.index, "b", r.Hold(7f)));
            yield return Case("EqualVectors", Bo, (r, e) => r.Node<Equal>("equal", "a", A(e), "b", r.Node<SelectUnit>("selection", "condition", r.Node<Less>("comparison", "a", B(e), "b", G(e)), "ifTrue", A(e), "ifFalse", Fv(e))));
            yield return Case("NotEqualVectors", Bo, (r, e) => r.Node<NotEqual>("notEqual", "a", A(e), "b", r.Node<SelectUnit>("selection", "condition", r.Node<Less>("comparison", "a", B(e), "b", G(e)), "ifTrue", A(e), "ifFalse", Fv(e))));
            yield return Case("EqualTruths", Bo, (r, e) => r.Node<Equal>("equal", "a", r.Node<Less>("comparison", "a", B(e), "b", G(e)), "b", r.Node<Greater>("comparison", "a", B(e), "b", 0f)));
            yield return Case("EqualNumeric", Bo, (r, e) => r.NodeOf(new Equal { numeric = true }, "equal", "a", E(e), "b", 3f));
            yield return Case("NotEqualNumeric", Bo, (r, e) => r.NodeOf(new NotEqual { numeric = true }, "notEqual", "a", B(e), "b", G(e)));
            yield return Case("LessNotNumeric", Bo, (r, e) => r.NodeOf(new Less { numeric = false }, "comparison", "a", B(e), "b", G(e)));
            yield return Case("LessOrEqualWholeNotNumeric", Bo, (r, e) => r.NodeOf(new LessOrEqual { numeric = false }, "comparison", "a", E(e), "b", r.Hold(3)));
            yield return Case("GreaterOrEqualWholeToDecimalNotNumeric", Bo, (r, e) => r.NodeOf(new GreaterOrEqual { numeric = false }, "comparison", "a", E(e), "b", B(e)));
            yield return Case("And", Bo, (r, e) => r.Node<And>("result", "a", r.Node<Less>("comparison", "a", B(e), "b", G(e)), "b", r.Node<Greater>("comparison", "a", B(e), "b", 0f)));
            yield return Case("Or", Bo, (r, e) => r.Node<Or>("result", "a", r.Node<Less>("comparison", "a", B(e), "b", G(e)), "b", r.Node<Greater>("comparison", "a", B(e), "b", 0f)));
            yield return Case("ExclusiveOr", Bo, (r, e) => r.Node<ExclusiveOr>("result", "a", r.Node<Less>("comparison", "a", B(e), "b", G(e)), "b", r.Node<Greater>("comparison", "a", B(e), "b", 0f)));
            yield return Case("Negate", Bo, (r, e) => r.Node<Negate>("output", "input", r.Node<Less>("comparison", "a", B(e), "b", G(e))));
            yield return Case("SelectVectors", K3, (r, e) => r.Node<SelectUnit>("selection", "condition", r.Node<Less>("comparison", "a", B(e), "b", G(e)), "ifTrue", A(e), "ifFalse", Fv(e)));
            yield return Case("SelectNumbers", Fl, (r, e) => r.Node<SelectUnit>("selection", "condition", r.Node<Greater>("comparison", "a", B(e), "b", 0f), "ifTrue", B(e), "ifFalse", G(e)));

            // Members.
            yield return Case("Vector3X", Fl, (r, e) => r.Get(typeof(Vector3), "x", A(e)));
            yield return Case("Vector3Z", Fl, (r, e) => r.Get(typeof(Vector3), "z", A(e)));
            yield return Case("Vector4W", Fl, (r, e) => r.Get(typeof(Vector4), "w", D(e)));
            yield return Case("Vector3Magnitude", Fl, (r, e) => r.Get(typeof(Vector3), "magnitude", A(e)));
            yield return Case("Vector3SqrMagnitude", Fl, (r, e) => r.Get(typeof(Vector3), "sqrMagnitude", A(e)));
            yield return Case("Vector3Normalized", K3, (r, e) => r.Get(typeof(Vector3), "normalized", A(e)));
            yield return Case("Vector2Magnitude", Fl, (r, e) => r.Get(typeof(Vector2), "magnitude", C(e)));
            yield return Case("NewVector3", K3, (r, e) => r.New(typeof(Vector3), F3, B(e), G(e), r.Hold(2f)));
            yield return Case("NewVector2", K2, (r, e) => r.New(typeof(Vector2), F2, B(e), G(e)));
            yield return Case("NewVector4", K4, (r, e) => r.New(typeof(Vector4), new[] { typeof(float), typeof(float), typeof(float), typeof(float) }, B(e), G(e), B(e), r.Hold(1f)));
            yield return Case("NewColorThree", Co, (r, e) => r.New(typeof(Color), F3, B(e), G(e), B(e)));
            foreach (string name in new[] { "Sin", "Cos", "Atan", "Abs", "Floor", "Ceil", "Round", "Sign", "Clamp01", "Exp" })
            {
                string member = name;
                yield return Case("Mathf" + member, Fl, (r, e) => r.Call(typeof(Mathf), member, F1, B(e)));
            }
            yield return Case("MathfTan", Fl, (r, e) => r.Call(typeof(Mathf), "Tan", F1, r.Node<ScalarMultiply>("product", "a", B(e), "b", 0.2f)));
            yield return Case("MathfAsin", Fl, (r, e) => r.Call(typeof(Mathf), "Asin", F1, r.Node<ScalarMultiply>("product", "a", B(e), "b", 0.2f)));
            yield return Case("MathfAcos", Fl, (r, e) => r.Call(typeof(Mathf), "Acos", F1, r.Node<ScalarMultiply>("product", "a", B(e), "b", 0.2f)));
            yield return Case("MathfSqrt", Fl, (r, e) => r.Call(typeof(Mathf), "Sqrt", F1, Positive(r, B(e))));
            yield return Case("MathfLog", Fl, (r, e) => r.Call(typeof(Mathf), "Log", F1, Positive(r, B(e))));
            yield return Case("MathfFloorToInt", I, (r, e) => r.Call(typeof(Mathf), "FloorToInt", F1, B(e)));
            yield return Case("MathfRoundToInt", I, (r, e) => r.Call(typeof(Mathf), "RoundToInt", F1, B(e)));
            yield return Case("MathfMin", Fl, (r, e) => r.Call(typeof(Mathf), "Min", F2, B(e), G(e)));
            yield return Case("MathfMax", Fl, (r, e) => r.Call(typeof(Mathf), "Max", F2, B(e), G(e)));
            yield return Case("MathfMaxWhole", I, (r, e) => r.Call(typeof(Mathf), "Max", new[] { typeof(int), typeof(int) }, E(e), r.Hold(2)));
            // A decimal wired to a whole-number parameter: Visual Scripting rounds it (halves to the even number), and so must the job.
            yield return Case("MathfAbsWholeOfDecimal", I, (r, e) => r.Call(typeof(Mathf), "Abs", new[] { typeof(int) }, r.Node<ScalarMultiply>("product", "a", E(e), "b", 0.5f)));
            yield return Case("MathfMinWholeOfDecimals", I, (r, e) => r.Call(typeof(Mathf), "Min", new[] { typeof(int), typeof(int) }, B(e), G(e)));
            yield return Case("MathfClampWholeOfDecimal", I, (r, e) => r.Call(typeof(Mathf), "Clamp", new[] { typeof(int), typeof(int), typeof(int) }, r.Node<ScalarMultiply>("product", "a", B(e), "b", 3f), r.Hold(-5), r.Hold(6)));
            yield return Case("MathfPow", Fl, (r, e) => r.Call(typeof(Mathf), "Pow", F2, Positive(r, B(e)), r.Node<ScalarMultiply>("product", "a", G(e), "b", 0.3f)));
            yield return Case("MathfAtan2", Fl, (r, e) => r.Call(typeof(Mathf), "Atan2", F2, B(e), G(e)));
            yield return Case("MathfClamp", Fl, (r, e) => r.Call(typeof(Mathf), "Clamp", F3, B(e), r.Hold(-1f), r.Hold(1.5f)));
            yield return Case("MathfLerp", Fl, (r, e) => r.Call(typeof(Mathf), "Lerp", F3, B(e), G(e), r.Hold(0.25f)));
            yield return Case("MathfLerpUnclamped", Fl, (r, e) => r.Call(typeof(Mathf), "LerpUnclamped", F3, B(e), G(e), r.Hold(1.5f)));
            yield return Case("MathfMoveTowards", Fl, (r, e) => r.Call(typeof(Mathf), "MoveTowards", F3, B(e), G(e), r.Hold(1f)));
            foreach (string name in new[] { "Dot", "Distance", "Angle" })
            {
                string member = name;
                yield return Case("Vector3Static" + member, Fl, (r, e) => r.Call(typeof(Vector3), member, V3x2, A(e), Fv(e)));
            }
            foreach (string name in new[] { "Cross", "Scale", "Min", "Max", "Project", "op_Addition", "op_Subtraction" })
            {
                string member = name;
                yield return Case("Vector3Static" + member, K3, (r, e) => r.Call(typeof(Vector3), member, V3x2, A(e), Fv(e)));
            }
            yield return Case("Vector3StaticNormalize", K3, (r, e) => r.Call(typeof(Vector3), "Normalize", new[] { typeof(Vector3) }, A(e)));
            yield return Case("Vector3StaticMagnitude", Fl, (r, e) => r.Call(typeof(Vector3), "Magnitude", new[] { typeof(Vector3) }, A(e)));
            yield return Case("Vector3Negated", K3, (r, e) => r.Call(typeof(Vector3), "op_UnaryNegation", new[] { typeof(Vector3) }, A(e)));
            yield return Case("Vector3TimesNumber", K3, (r, e) => r.Call(typeof(Vector3), "op_Multiply", new[] { typeof(Vector3), typeof(float) }, A(e), B(e)));
            yield return Case("NumberTimesVector3", K3, (r, e) => r.Call(typeof(Vector3), "op_Multiply", new[] { typeof(float), typeof(Vector3) }, B(e), A(e)));
            yield return Case("Vector3OverNumber", K3, (r, e) => r.Call(typeof(Vector3), "op_Division", new[] { typeof(Vector3), typeof(float) }, A(e), Positive(r, B(e))));
            yield return Case("Vector3StaticLerp", K3, (r, e) => r.Call(typeof(Vector3), "Lerp", new[] { typeof(Vector3), typeof(Vector3), typeof(float) }, A(e), Fv(e), r.Hold(0.4f)));
            yield return Case("Vector3StaticMoveTowards", K3, (r, e) => r.Call(typeof(Vector3), "MoveTowards", new[] { typeof(Vector3), typeof(Vector3), typeof(float) }, A(e), Fv(e), r.Hold(1f)));
            yield return Case("Vector2TimesVector2", K2, (r, e) => r.Call(typeof(Vector2), "op_Multiply", new[] { typeof(Vector2), typeof(Vector2) }, C(e), H(e)));
            yield return Case("ColorLerp", Co, (r, e) => r.Call(typeof(Color), "Lerp", new[] { typeof(Color), typeof(Color), typeof(float) }, r.Hold(Color.red), r.New(typeof(Color), F3, B(e), G(e), B(e)), r.Hold(0.4f)));

            // Conversions Visual Scripting makes by itself.
            yield return Case("Vector2IntoVector3", K3, (r, e) => r.Many<Vector3Sum>("sum", C(e), r.Hold(new Vector3(0f, 0f, 1f))));
            yield return Case("Vector3IntoVector2", K2, (r, e) => r.Many<Vector2Sum>("sum", A(e), r.Hold(new Vector2(1f, 1f))));
            yield return Case("Vector2SumIntoVector3Sum", K3, (r, e) => r.Many<Vector3Sum>("sum", A(e), r.Many<Vector2Sum>("sum", C(e), H(e))));
            yield return Case("IndexIntoNumbers", Fl, (r, e) => r.Node<ScalarMultiply>("product", "a", e.index, "b", B(e)));
            yield return Case("WholeIntoNumbers", Fl, (r, e) => r.Many<ScalarSum>("sum", E(e), B(e)));
        }

        [TestCaseSource(nameof(ParityCases))]
        public void TheJobAndTheLoop_GiveTheSame(BSBufferKind kind, object chainObject)
        {
            var chain = (Chain)chainObject;
            using (var rig = new Rig())
            {
                var ins = new BSBuffer[ParityInputs.Length];
                for (int i = 0; i < ins.Length; i++) ins[i] = Filled(ParityInputs[i], 100 + i);
                var result = Make(kind, N);
                var each = rig.Each(ParityInputs, new[] { kind }, ins, new[] { result });
                rig.Wire(chain(rig, each), each.results[0]);

                rig.Run();
                var translation = rig.Translation(each);
                Assert.IsNotNull(translation.program, "it did not run as a job: " + translation.reason);
                var job = Read(result);

                for (int i = 0; i < N; i++) result.SetStored(i, Vector4.zero);
                BSJobSwitches.RunOnMainThread = true;
                rig.Run();
                var loop = Read(result);

                int lanes = BSJobValues.IsOneLane(kind) ? 4 : BSJobValues.Lanes(kind);
                bool anything = false;
                for (int i = 0; i < N; i++)
                {
                    AssertClose(loop[i], job[i], 4, "element " + i);
                    for (int l = 0; l < lanes; l++) anything |= loop[i][l] != 0f;
                    for (int l = BSJobValues.Lanes(kind); l < 4 && !BSJobValues.IsOneLane(kind); l++)
                        Assert.AreEqual(0f, job[i][l], "an unused lane must be zero");
                }
                Assert.IsTrue(anything, "the loop wrote nothing: the graph is not doing what the test thinks");
            }
        }
    }
}
