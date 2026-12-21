using System.Runtime.InteropServices;

namespace BS.Jobs
{
    /// <summary>
    /// The interpreter's instructions. A program is a straight line of these: there is no jump and no loop, so every
    /// program ends after its last instruction. Numbers are never stored anywhere (a program is built on the device,
    /// each time), so the order here may change.
    /// </summary>
    public enum JobOp : ushort
    {
        None = 0,

        // Sources.
        /// <summary>dst = constants[a]</summary>
        LoadConst,
        /// <summary>dst = element of the buffer in read slot a</summary>
        LoadBuffer,
        /// <summary>dst = the element's index</summary>
        LoadIndex,

        // Sink.
        /// <summary>The element of the buffer in write slot a = register b, keeping the first c lanes and zeroing the rest.</summary>
        Store,

        // Lane by lane, two operands.
        Add, Sub, Mul, Div, Mod,
        /// <summary>Whole-number division: truncated, and 0 when dividing by 0.</summary>
        IntDiv,
        /// <summary>Whole-number remainder: 0 when dividing by 0.</summary>
        IntMod,
        Min, Max, Pow,
        /// <summary>atan2(a, b): a is y, b is x.</summary>
        Atan2,

        // Lane by lane, one operand.
        Neg, Abs, Floor, Ceil, Round, Trunc,
        /// <summary>1 for zero and above, -1 below (Mathf.Sign).</summary>
        Sign,
        Sqrt, Sin, Cos, Tan, Asin, Acos, Atan, Exp, Log, Saturate,

        // Lane by lane, three operands.
        /// <summary>Clamp(a, low b, high c), as Mathf.Clamp.</summary>
        Clamp,
        /// <summary>a + (b - a) * saturate(c)</summary>
        Lerp,
        /// <summary>a + (b - a) * c</summary>
        LerpUnclamped,
        /// <summary>c is true ? a : b</summary>
        Select,

        // Lanes.
        /// <summary>dst = lane b of a, repeated in all lanes.</summary>
        Lane,
        /// <summary>dst = a with the lanes from b on zeroed.</summary>
        Mask,
        /// <summary>dst = (a.x, b.x, c.x, d.x)</summary>
        Make,

        // Vectors. The lane count picks Vector2, Vector3 or Vector4 maths; results that are one number repeat it.
        /// <summary>dot(a, b) over c lanes.</summary>
        Dot,
        /// <summary>length of a over b lanes.</summary>
        Length,
        LengthSq,
        /// <summary>distance between a and b over c lanes.</summary>
        Distance,
        /// <summary>a normalised over b lanes, zero when shorter than 0.00001 (Unity's rule). One lane: the sign, 0 for 0.</summary>
        Normalize,
        Cross,
        /// <summary>The angle in degrees between a and b over c lanes.</summary>
        Angle,
        /// <summary>a projected on b over c lanes.</summary>
        Project,
        /// <summary>a moved towards b by at most c, over d lanes (Unity's MoveTowards of that size).</summary>
        MoveTowards,

        // Comparisons and logic, on one-lane values. True is 1, false is 0.
        Less,
        /// <summary>a &lt; b, or about equal (Mathf.Approximately).</summary>
        LessOrApprox,
        Greater,
        GreaterOrApprox,
        Approx,
        NotApprox,
        /// <summary>Exactly equal, as == on two numbers. What Visual Scripting uses when a whole number is compared.</summary>
        Equal,
        NotEqual,
        LessOrEqual,
        GreaterOrEqual,
        And, Or, Xor, Not,

        Count
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct JobInstruction
    {
        public ushort op;
        public ushort dst;
        public ushort a;
        public ushort b;
        public ushort c;
        public ushort d;
    }

    /// <summary>What an instruction's field holds.</summary>
    internal enum JobField : byte
    {
        None = 0,
        /// <summary>A register that is read.</summary>
        Reg,
        /// <summary>An index into the run's constants.</summary>
        Const,
        ReadSlot,
        WriteSlot,
        /// <summary>A lane count, 1 to 4.</summary>
        Lanes,
        /// <summary>A lane number, 0 to 3.</summary>
        Lane,
    }

    internal struct JobSignature
    {
        public bool known;
        public bool writes;
        public JobField a, b, c, d;

        public JobField Field(int i)
        {
            switch (i)
            {
                case 0: return a;
                case 1: return b;
                case 2: return c;
                default: return d;
            }
        }
    }

    /// <summary>One table of what each instruction reads and writes, used by the builder and by the verifier.</summary>
    internal static class JobOps
    {
        public const int ReadSlots = 8;
        public const int WriteSlots = 4;

        public static readonly JobSignature[] Signatures = Build();

        public static bool TryGet(ushort op, out JobSignature signature)
        {
            if (op >= Signatures.Length) { signature = default; return false; }
            signature = Signatures[op];
            return signature.known;
        }

        public static ushort Field(in JobInstruction i, int field)
        {
            switch (field)
            {
                case 0: return i.a;
                case 1: return i.b;
                case 2: return i.c;
                default: return i.d;
            }
        }

        static JobSignature[] Build()
        {
            var t = new JobSignature[(int)JobOp.Count];
            const JobField R = JobField.Reg;

            Set(t, JobOp.LoadConst, true, JobField.Const);
            Set(t, JobOp.LoadBuffer, true, JobField.ReadSlot);
            Set(t, JobOp.LoadIndex, true);
            Set(t, JobOp.Store, false, JobField.WriteSlot, R, JobField.Lanes);

            foreach (var op in new[] { JobOp.Add, JobOp.Sub, JobOp.Mul, JobOp.Div, JobOp.Mod, JobOp.IntDiv, JobOp.IntMod,
                         JobOp.Min, JobOp.Max, JobOp.Pow, JobOp.Atan2, JobOp.Cross,
                         JobOp.Less, JobOp.LessOrApprox, JobOp.Greater, JobOp.GreaterOrApprox, JobOp.Approx, JobOp.NotApprox,
                         JobOp.Equal, JobOp.NotEqual, JobOp.LessOrEqual, JobOp.GreaterOrEqual,
                         JobOp.And, JobOp.Or, JobOp.Xor })
                Set(t, op, true, R, R);

            foreach (var op in new[] { JobOp.Neg, JobOp.Abs, JobOp.Floor, JobOp.Ceil, JobOp.Round, JobOp.Trunc, JobOp.Sign,
                         JobOp.Sqrt, JobOp.Sin, JobOp.Cos, JobOp.Tan, JobOp.Asin, JobOp.Acos, JobOp.Atan, JobOp.Exp, JobOp.Log,
                         JobOp.Saturate, JobOp.Not })
                Set(t, op, true, R);

            foreach (var op in new[] { JobOp.Clamp, JobOp.Lerp, JobOp.LerpUnclamped, JobOp.Select })
                Set(t, op, true, R, R, R);

            Set(t, JobOp.Lane, true, R, JobField.Lane);
            Set(t, JobOp.Mask, true, R, JobField.Lanes);
            Set(t, JobOp.Make, true, R, R, R, R);

            Set(t, JobOp.Dot, true, R, R, JobField.Lanes);
            Set(t, JobOp.Length, true, R, JobField.Lanes);
            Set(t, JobOp.LengthSq, true, R, JobField.Lanes);
            Set(t, JobOp.Distance, true, R, R, JobField.Lanes);
            Set(t, JobOp.Normalize, true, R, JobField.Lanes);
            Set(t, JobOp.Angle, true, R, R, JobField.Lanes);
            Set(t, JobOp.Project, true, R, R, JobField.Lanes);
            Set(t, JobOp.MoveTowards, true, R, R, R, JobField.Lanes);
            return t;
        }

        static void Set(JobSignature[] t, JobOp op, bool writes, JobField a = JobField.None, JobField b = JobField.None,
            JobField c = JobField.None, JobField d = JobField.None)
        {
            t[(int)op] = new JobSignature { known = true, writes = writes, a = a, b = b, c = c, d = d };
        }
    }
}
