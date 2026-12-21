using System;
using System.Collections;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Jobs;
using Unity.Jobs.LowLevel.Unsafe;
using Unity.Mathematics;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Jobs;
using UnityEngine.LowLevel;
using UnityEngine.PlayerLoop;

namespace BS.Jobs
{
    /// <summary>One run of a program over buffers. Slots that the program does not use may stay null.</summary>
    public struct BSProgramRun
    {
        public JobProgram program;
        /// <summary>By read slot (up to 8).</summary>
        public BSBuffer[] inputs;
        /// <summary>By write slot (up to 4). A buffer may be both an input and an output: each element is then read before it is written.</summary>
        public BSBuffer[] outputs;
        /// <summary>The program's uniforms as stored values (see <see cref="BSJobValues"/>), <see cref="JobProgram.UniformCount"/> of them.</summary>
        public Vector4[] uniforms;
        /// <summary>The first element to work on.</summary>
        public int start;
        /// <summary>How many elements; negative for all that follow start. The shortest bound buffer bounds it.</summary>
        public int count;
        public BSJobWhen when;
        /// <summary>Called on the main thread once the run has finished, with state. May be null.</summary>
        public Action<object> done;
        public object state;
        /// <summary>The object the program's native copy lives and dies with. Null: the world.</summary>
        public UnityEngine.Object owner;
    }

    /// <summary>
    /// The owner of a world's buffers, transform groups and job runs.
    /// <list type="bullet">
    /// <item>Order: a player build has no job safety system, so this class orders jobs itself, through the buffers
    /// they share: a job waits for the last writer of everything it touches, and a writer also waits for the readers
    /// since. In the editor Unity's safety system checks the same thing and throws if this is ever wrong.</item>
    /// <item>Completion: three points in the frame finish what is due and call back (start of Update for Next Frame
    /// runs, before LateUpdate and before rendering for This Frame runs). No job outlives the frame after it was
    /// scheduled.</item>
    /// <item>Lifetime: a buffer, group or program dies with the object that owns it; one without an owner dies with
    /// the world's page. A named buffer that several objects asked for lives while any of them does. Everything goes
    /// on play-mode exit and before a domain reload.</item>
    /// <item>Limits: how much a world may hold and how much work a frame may be given is bounded here
    /// (<see cref="JobLimits"/>); a refusal starts with "LIMIT:".</item>
    /// </list>
    /// Main thread only.
    /// </summary>
    public static class BSJobWorld
    {
        struct JobsFrameStart { }
        struct JobsBeforeLateUpdate { }
        struct JobsBeforeRender { }

        enum Phase { FrameStart, BeforeLateUpdate, BeforeRender }

        sealed class Run
        {
            public JobHandle handle;
            public NativeArray<float4> constants;
            public bool hasConstants;
            public BSJobWhen when;
            public int frame;
            public Action<object> done;
            public object state;
            public bool taken;
            /// <summary>The program the job is running, so its native copy is not freed under it.</summary>
            public JobProgram program;
        }

        /// <summary>How many times one completion point goes round when a Done schedules another This Frame run. Past it the rest waits for the next point.</summary>
        const int MaxRounds = 8;
        const int SweepEvery = 10;

        static readonly List<BSBuffer> buffers = new List<BSBuffer>();
        static readonly Dictionary<string, BSBuffer> named = new Dictionary<string, BSBuffer>(StringComparer.Ordinal);
        static readonly List<BSTransformGroup> groups = new List<BSTransformGroup>();
        static readonly List<JobProgram> programs = new List<JobProgram>();
        static readonly List<Run> runs = new List<Run>();
        static readonly List<Run> due = new List<Run>();
        static readonly Stack<Run> runPool = new Stack<Run>();
        static readonly List<NativeArray<float4>> spareConstants = new List<NativeArray<float4>>();
        static readonly List<Transform> collect = new List<Transform>();
        static readonly HashSet<Transform> collected = new HashSet<Transform>();
        static readonly BSBuffer[] boundOut = new BSBuffer[JobOps.WriteSlots];
        static readonly NativeArray<float4>[] boundWrite = new NativeArray<float4>[JobOps.WriteSlots];
        static readonly int[] writeField = new int[JobOps.WriteSlots];

        /// <summary>One element, read only: stands in for the read fields a run does not use.</summary>
        static NativeArray<float4> blank;
        static long totalBytes;
        static int totalTransforms;
        /// <summary>
        /// Every transform job, whatever its group: two groups may hold the same object, or two objects of one
        /// hierarchy, so reads wait for the last write anywhere and a write waits for every read and write before it.
        /// </summary>
        static JobHandle transformWriter, transformReaders;
        /// <summary>The frame the two budgets below are for.</summary>
        static int budgetFrame = -1;
        static long workThisFrame;
        static long loopElementsThisFrame;
        /// <summary>The Done targets called back so far at this completion point. One of them starting its node again waits for the next frame.</summary>
        static readonly HashSet<object> firedAtThisPoint = new HashSet<object>();
        static bool pumping;
        static bool installed;
        static bool quitHooked;
        static int sweepCountdown;
        static BSScene hooked;
        static readonly UnityAction worldChanged = DisposeUnowned;

        static readonly ProfilerMarker pumpMarker = new ProfilerMarker("BS.Jobs.Complete");
        static readonly ProfilerMarker scheduleMarker = new ProfilerMarker("BS.Jobs.Schedule");

        public static int BufferCount => buffers.Count;
        public static long BufferBytes => totalBytes;
        public static int GroupCount => groups.Count;
        public static int PendingRuns => runs.Count;
        internal static int ProgramCount => programs.Count;
        internal static int SpareConstantCount => spareConstants.Count;

        // ---------------------------------------------------------------- buffers

        /// <summary>
        /// Makes a buffer of zeros. With a name, the buffer can be found by it, and asking again for the same name,
        /// kind and length gives the buffer that exists: it then lives while any object that asked for it does (and
        /// asking after they are all gone makes a new one). owner: the object it dies with; null means the world.
        /// Null with an error when a limit refuses it.
        /// </summary>
        public static BSBuffer CreateBuffer(BSBufferKind kind, int length, string name, UnityEngine.Object owner, out string error)
        {
            error = null;
            if (string.IsNullOrEmpty(name)) name = null;
            if (length < 0) length = 0;

            if (name != null && named.TryGetValue(name, out var existing) && existing.IsCreated)
            {
                // The objects that owned it are gone and the sweep has not come round yet: it is not handed out again.
                if (existing.OwnersGone) Dispose(existing);
                else
                {
                    if (existing.Kind == kind && existing.Length == length)
                    {
                        existing.AlsoOwnedBy(owner);
                        return existing;
                    }
                    error = "A buffer named '" + name + "' already exists as " + existing.Kind + " x " + existing.Length + ".";
                    return null;
                }
            }
            if (length > JobLimits.MaxBufferLength) { error = JobLimits.BufferTooLong; return null; }
            long bytes = (long)length * 16;
            // What destroyed objects left behind does not count against a limit.
            if (buffers.Count >= JobLimits.MaxBuffers || totalBytes + bytes > JobLimits.MaxBufferBytes) Sweep();
            if (buffers.Count >= JobLimits.MaxBuffers) { error = JobLimits.TooManyBuffers; return null; }
            if (totalBytes + bytes > JobLimits.MaxBufferBytes) { error = JobLimits.TooManyBytes; return null; }

            EnsureInstalled();
            var buffer = new BSBuffer(kind, length, name, owner);
            buffers.Add(buffer);
            totalBytes += bytes;
            if (name != null) named[name] = buffer;
            return buffer;
        }

        public static BSBuffer FindBuffer(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            if (!named.TryGetValue(name, out var buffer) || !buffer.IsCreated) return null;
            if (buffer.OwnersGone)
            {
                Dispose(buffer);
                return null;
            }
            return buffer;
        }

        /// <summary>Frees a buffer now, after the jobs using it.</summary>
        public static void Dispose(BSBuffer buffer)
        {
            if (buffer == null || !buffer.data.IsCreated) return;
            buffer.CompleteAll();
            buffer.data.Dispose();
            buffer.data = default;
            totalBytes -= (long)buffer.Length * 16;
            buffers.Remove(buffer);
            if (buffer.Name != null && named.TryGetValue(buffer.Name, out var held) && ReferenceEquals(held, buffer)) named.Remove(buffer.Name);
        }

        // ---------------------------------------------------------------- transform groups

        /// <summary>
        /// Makes a group from a list of objects (GameObjects, Transforms or components), in the list's order. Every one
        /// must belong to the world, and be in the list once: the group is refused, with the object's name, if one is
        /// not. (Unity frees a transform array in time that grows with the square of how often one object is in it,
        /// counted over every array: 16,384 times took 0.4 s on a fast PC. Once per group, and at most 64 groups,
        /// keeps that small.)
        /// </summary>
        public static BSTransformGroup CreateTransformGroup(IEnumerable objects, UnityEngine.Object owner, out string error)
        {
            error = null;
            if (objects == null) { error = "There is no list of objects."; return null; }
            if (groups.Count >= JobLimits.MaxTransformGroups) Sweep();
            if (groups.Count >= JobLimits.MaxTransformGroups) { error = JobLimits.TooManyGroups; return null; }

            collect.Clear();
            collected.Clear();
            int position = 0;
            foreach (var item in objects)
            {
                Transform t = null;
                if (item is GameObject go) { if (go != null) t = go.transform; }
                else if (item is Transform tr) { if (tr != null) t = tr; }
                else if (item is Component co) { if (co != null) t = co.transform; }
                if (t == null) { error = "Item " + position + " of the list is not an object."; collect.Clear(); return null; }
                if (!BSWorldScope.Contains(t.gameObject)) { error = "'" + t.name + "' is not part of this world."; collect.Clear(); collected.Clear(); return null; }
                if (collect.Count >= JobLimits.MaxTransformsPerGroup) { error = JobLimits.GroupTooLarge; collect.Clear(); collected.Clear(); return null; }
                if (!collected.Add(t)) { error = "'" + t.name + "' is in the list more than once (item " + position + ")."; collect.Clear(); collected.Clear(); return null; }
                collect.Add(t);
                position++;
            }
            collected.Clear();

            if (totalTransforms + collect.Count > JobLimits.MaxGroupedTransforms) Sweep();
            if (totalTransforms + collect.Count > JobLimits.MaxGroupedTransforms) { error = JobLimits.TooManyGrouped; collect.Clear(); return null; }

            EnsureInstalled();
            var group = new BSTransformGroup(collect.ToArray(), owner);
            collect.Clear();
            groups.Add(group);
            totalTransforms += group.Length;
            return group;
        }

        public static void Dispose(BSTransformGroup group)
        {
            if (group == null || !group.transforms.isCreated) return;
            group.CompleteAll();
            group.transforms.Dispose();
            group.transforms = default;
            totalTransforms -= group.Length;
            groups.Remove(group);
        }

        // ---------------------------------------------------------------- program runs

        /// <summary>
        /// Schedules one run of a program. True when it was taken (a run over no elements is taken and simply finishes).
        /// False with an error when a slot the program uses has no buffer, or two outputs are one buffer.
        /// </summary>
        /// <summary>How many program runs went straight through on the main thread, and how many became jobs. For tests and measurements.</summary>
        internal static int RunsInline, RunsScheduled;

        public static bool Schedule(in BSProgramRun run, out string error)
        {
            using (scheduleMarker.Auto())
            {
                return ScheduleCore(run, out error);
            }
        }

        static bool ScheduleCore(in BSProgramRun run, out string error)
        {
            error = null;
            var program = run.program;
            if (program == null || program.instructions == null) { error = "There is no program."; return false; }
            if (!program.verified) { error = "The program was never checked."; return false; }
            var ins = run.inputs;
            var outs = run.outputs;
            int uniformsGiven = run.uniforms != null ? run.uniforms.Length : 0;
            if (uniformsGiven < program.uniformCount) { error = "The run has fewer values than the program reads."; return false; }
            if (runs.Count >= JobLimits.MaxPendingRuns) { error = JobLimits.TooManyRuns; return false; }
            // Before anything is bound: the sweep frees what destroyed objects left, buffers included.
            if (!program.native.IsCreated && programs.Count >= JobLimits.MaxPrograms)
            {
                Sweep();
                if (programs.Count >= JobLimits.MaxPrograms) { error = JobLimits.TooManyPrograms; return false; }
            }
            EnsureInstalled();

            int length = int.MaxValue;
            for (int i = 0; i < JobOps.ReadSlots; i++)
            {
                if (!program.ReadsSlot(i)) continue;
                var b = ins != null && i < ins.Length ? ins[i] : null;
                if (b == null || !b.data.IsCreated) { error = "In " + (char)('A' + i) + " has no buffer."; return false; }
                length = Math.Min(length, b.Length);
            }
            int writes = 0;
            for (int j = 0; j < JobOps.WriteSlots; j++)
            {
                boundOut[j] = null;
                if (!program.WritesSlot(j)) continue;
                var b = outs != null && j < outs.Length ? outs[j] : null;
                if (b == null || !b.data.IsCreated) { error = "Out " + (j + 1) + " has no buffer."; ClearScratch(); return false; }
                for (int k = 0; k < j; k++)
                    if (ReferenceEquals(boundOut[k], b)) { error = "Out " + (k + 1) + " and Out " + (j + 1) + " are the same buffer."; ClearScratch(); return false; }
                boundOut[j] = b;
                length = Math.Min(length, b.Length);
                writes++;
            }

            int start = Math.Max(run.start, 0);
            int count = writes == 0 ? 0 : length - start;
            if (run.count >= 0) count = Math.Min(count, run.count);
            if (count <= 0)
            {
                ClearScratch();
                if (run.done != null) AddRun(default, default, false, run.when, run.done, run.state, null);
                return true;
            }
            if (!TakeWork((long)count * program.instructions.Length))
            {
                ClearScratch();
                error = JobLimits.TooMuchWork;
                return false;
            }

            var constants = RentConstants(program, run.uniforms);
            bool taken = false;
            try
            {
                Start(run, program, ins, start, count, constants);
                taken = true;
            }
            finally
            {
                // Scheduling threw (the editor's safety system can): nothing is left half set.
                if (!taken) ReturnConstants(constants);
                ClearScratch();
            }
            return true;
        }

        static void Start(in BSProgramRun run, JobProgram program, BSBuffer[] ins, int start, int count, NativeArray<float4> constants)
        {
            JobHandle after = default;
            for (int i = 0; i < JobOps.ReadSlots; i++)
                if (program.ReadsSlot(i)) after = JobHandle.CombineDependencies(after, ins[i].writer);

            int chunk = Math.Min(Math.Max(BSJobSwitches.Chunk, 1), 256);
            var shared = new JobInterpreter.Shared
            {
                program = Native(program, run.owner),
                constants = constants,
                prologue = program.prologue,
                registers = program.registers,
                chunk = chunk,
                indexBase = start,
                r0 = blank, r1 = blank, r2 = blank, r3 = blank, r4 = blank, r5 = blank, r6 = blank, r7 = blank,
            };

            // Written buffers take the write fields in slot order.
            int fields = 0;
            for (int j = 0; j < JobOps.WriteSlots; j++)
            {
                var b = boundOut[j];
                if (b == null) continue;
                after = JobHandle.CombineDependencies(after, b.writer, b.readers);
                writeField[j] = fields;
                boundWrite[fields] = b.data.GetSubArray(start, count);
                shared.writeMap |= (uint)fields << (j * 8);
                fields++;
            }

            // A read buffer that is also written is read through its write field; the others get a read field each.
            for (int i = 0; i < JobOps.ReadSlots; i++)
            {
                if (!program.ReadsSlot(i)) continue;
                var b = ins[i];
                int alias = -1;
                for (int j = 0; j < JobOps.WriteSlots; j++)
                    if (ReferenceEquals(boundOut[j], b)) { alias = j; break; }
                if (alias >= 0)
                {
                    shared.readMap |= (ulong)(8 + writeField[alias]) << (i * 8);
                }
                else
                {
                    SetRead(ref shared, i, b.data.GetSubArray(start, count));
                    shared.readMap |= (ulong)i << (i * 8);
                }
            }

            // A small run costs less than scheduling it, so it runs here; but never by waiting for a job in flight,
            // which is what chaining runs through their buffers is there to avoid.
            bool inline = BSJobSwitches.InterpretInline
                || ((long)count * program.instructions.Length < BSJobSwitches.InlineBelowWork && after.IsCompleted);
            int batch = BatchFor(count, chunk);
            if (inline)
            {
                after.Complete();
                RunsInline++;
            }
            else RunsScheduled++;

            JobHandle handle = default;
            switch (fields)
            {
                case 1:
                {
                    var job = new InterpreterJob1 { shared = shared, w0 = boundWrite[0] };
                    if (inline) job.Run(count, count); else handle = job.ScheduleParallel(count, batch, after);
                    break;
                }
                case 2:
                {
                    var job = new InterpreterJob2 { shared = shared, w0 = boundWrite[0], w1 = boundWrite[1] };
                    if (inline) job.Run(count, count); else handle = job.ScheduleParallel(count, batch, after);
                    break;
                }
                case 3:
                {
                    var job = new InterpreterJob3 { shared = shared, w0 = boundWrite[0], w1 = boundWrite[1], w2 = boundWrite[2] };
                    if (inline) job.Run(count, count); else handle = job.ScheduleParallel(count, batch, after);
                    break;
                }
                default:
                {
                    var job = new InterpreterJob4 { shared = shared, w0 = boundWrite[0], w1 = boundWrite[1], w2 = boundWrite[2], w3 = boundWrite[3] };
                    if (inline) job.Run(count, count); else handle = job.ScheduleParallel(count, batch, after);
                    break;
                }
            }

            if (!inline)
            {
                for (int i = 0; i < JobOps.ReadSlots; i++)
                {
                    if (!program.ReadsSlot(i)) continue;
                    var b = ins[i];
                    bool written = false;
                    for (int j = 0; j < JobOps.WriteSlots; j++) written |= ReferenceEquals(boundOut[j], b);
                    if (!written) b.readers = JobHandle.CombineDependencies(b.readers, handle);
                }
                for (int j = 0; j < JobOps.WriteSlots; j++)
                {
                    var b = boundOut[j];
                    if (b == null) continue;
                    b.writer = handle;
                    b.readers = default;
                }
                JobHandle.ScheduleBatchedJobs();
                program.pending++;
                AddRun(handle, constants, true, run.when, run.done, run.state, program);
                return;
            }

            // It ran here and is over: its constants go back at once, and only a Done is left to deliver.
            ReturnConstants(constants);
            if (run.done != null) AddRun(default, default, false, run.when, run.done, run.state, null);
        }

        static void ReturnConstants(NativeArray<float4> constants)
        {
            if (!constants.IsCreated) return;
            if (spareConstants.Count < JobLimits.MaxSpareConstants) spareConstants.Add(constants);
            else constants.Dispose();
        }

        static void NewFrameBudgets()
        {
            int frame = Time.frameCount;
            if (frame == budgetFrame) return;
            budgetFrame = frame;
            workThisFrame = 0;
            loopElementsThisFrame = 0;
        }

        static bool TakeWork(long work)
        {
            if (!BSJobSwitches.FrameBudgets) return true;
            NewFrameBudgets();
            if (workThisFrame + work > JobLimits.MaxWorkPerFrame) return false;
            workThisFrame += work;
            return true;
        }

        /// <summary>
        /// Asks for room in this frame's budget for elements worked through on the main thread (Parallel For Each's
        /// loop). False when the frame has none left: the loop is then not run.
        /// </summary>
        public static bool TakeLoopBudget(int elements)
        {
            if (!BSJobSwitches.FrameBudgets) return true;
            NewFrameBudgets();
            if (loopElementsThisFrame + elements > JobLimits.MaxLoopElementsPerFrame) return false;
            loopElementsThisFrame += elements;
            return true;
        }

        /// <summary>Starts the frame's budgets again. For tests, which have no frames.</summary>
        internal static void ResetFrameBudgets()
        {
            budgetFrame = Time.frameCount;
            workThisFrame = 0;
            loopElementsThisFrame = 0;
        }

        /// <summary>
        /// Frees a program that will not be run again (its node translated its chain anew), once no job is running it.
        /// </summary>
        public static void Release(JobProgram program)
        {
            if (program == null || !program.native.IsCreated) return;
            if (program.pending > 0)
            {
                program.released = true;
                return;
            }
            int index = programs.IndexOf(program);
            if (index >= 0) DisposeProgramAt(index);
        }

        static void ClearScratch()
        {
            for (int j = 0; j < JobOps.WriteSlots; j++)
            {
                boundOut[j] = null;
                boundWrite[j] = default;
            }
        }

        static void SetRead(ref JobInterpreter.Shared shared, int slot, NativeArray<float4> array)
        {
            switch (slot)
            {
                case 0: shared.r0 = array; break;
                case 1: shared.r1 = array; break;
                case 2: shared.r2 = array; break;
                case 3: shared.r3 = array; break;
                case 4: shared.r4 = array; break;
                case 5: shared.r5 = array; break;
                case 6: shared.r6 = array; break;
                default: shared.r7 = array; break;
            }
        }

        /// <summary>Whole chunks, about four batches for each thread that can take one.</summary>
        static int BatchFor(int count, int chunk)
        {
            int threads = JobsUtility.JobWorkerCount + 1;
            int batch = (count + threads * 4 - 1) / (threads * 4);
            if (batch < 64) batch = 64;
            return (batch + chunk - 1) / chunk * chunk;
        }

        static NativeArray<JobInstruction> Native(JobProgram program, UnityEngine.Object owner)
        {
            program.released = false;
            if (!program.native.IsCreated)
            {
                program.native = new NativeArray<JobInstruction>(program.instructions, Allocator.Persistent);
                program.owner = owner;
                program.owned = owner != null;
                programs.Add(program);
            }
            return program.native;
        }

        static NativeArray<float4> RentConstants(JobProgram program, Vector4[] uniforms)
        {
            int need = program.uniformCount + program.constants.Length;
            if (need < 1) need = 1;
            NativeArray<float4> array = default;
            for (int i = spareConstants.Count - 1; i >= 0; i--)
            {
                if (spareConstants[i].Length < need) continue;
                array = spareConstants[i];
                spareConstants.RemoveAt(i);
                break;
            }
            if (!array.IsCreated) array = new NativeArray<float4>((need + 15) / 16 * 16, Allocator.Persistent, NativeArrayOptions.ClearMemory);
            for (int u = 0; u < program.uniformCount; u++) array[u] = uniforms[u];
            for (int f = 0; f < program.constants.Length; f++) array[program.uniformCount + f] = program.constants[f];
            return array;
        }

        // ---------------------------------------------------------------- transforms

        /// <summary>
        /// Schedules reading a group's transforms into buffers (any of them may be null). Positions and scales are
        /// Vector3 buffers, rotations a Quaternion buffer; scale is always the local scale. Element i is object i.
        /// </summary>
        public static bool ScheduleReadTransforms(BSTransformGroup group, BSBuffer positions, BSBuffer rotations, BSBuffer scales,
            bool local, BSJobWhen when, Action<object> done, object state, out string error)
        {
            if (!CheckTransformArguments(group, positions, rotations, scales, out error)) return false;
            if (runs.Count >= JobLimits.MaxPendingRuns) { error = JobLimits.TooManyRuns; return false; }
            if (!TakeTransformWork(group, positions, rotations, scales, out error)) return false;
            EnsureInstalled();

            var order = JobHandle.CombineDependencies(group.writer, transformWriter);
            JobHandle all = default;
            if (positions != null)
            {
                var after = JobHandle.CombineDependencies(positions.writer, positions.readers, order);
                var h = new ReadPositionsJob { output = positions.data, local = local }.ScheduleReadOnly(group.transforms, 64, after);
                positions.writer = h;
                positions.readers = default;
                all = JobHandle.CombineDependencies(all, h);
            }
            if (rotations != null)
            {
                var after = JobHandle.CombineDependencies(rotations.writer, rotations.readers, order);
                var h = new ReadRotationsJob { output = rotations.data, local = local }.ScheduleReadOnly(group.transforms, 64, after);
                rotations.writer = h;
                rotations.readers = default;
                all = JobHandle.CombineDependencies(all, h);
            }
            if (scales != null)
            {
                var after = JobHandle.CombineDependencies(scales.writer, scales.readers, order);
                var h = new ReadScalesJob { output = scales.data }.ScheduleReadOnly(group.transforms, 64, after);
                scales.writer = h;
                scales.readers = default;
                all = JobHandle.CombineDependencies(all, h);
            }
            group.readers = JobHandle.CombineDependencies(group.readers, all);
            transformReaders = JobHandle.CombineDependencies(transformReaders, all);
            JobHandle.ScheduleBatchedJobs();
            AddRun(all, default, false, when, done, state, null);
            return true;
        }

        /// <summary>
        /// Schedules writing buffers to a group's transforms (any buffer may be null, and is then left alone on the
        /// transform). Elements that are not finite numbers and destroyed objects are skipped.
        /// </summary>
        public static bool ScheduleWriteTransforms(BSTransformGroup group, BSBuffer positions, BSBuffer rotations, BSBuffer scales,
            bool local, BSJobWhen when, Action<object> done, object state, out string error)
        {
            if (!CheckTransformArguments(group, positions, rotations, scales, out error)) return false;
            if (runs.Count >= JobLimits.MaxPendingRuns) { error = JobLimits.TooManyRuns; return false; }
            if (!TakeTransformWork(group, positions, rotations, scales, out error)) return false;
            EnsureInstalled();

            var after = JobHandle.CombineDependencies(group.writer, group.readers);
            after = JobHandle.CombineDependencies(after, transformWriter, transformReaders);
            if (positions != null) after = JobHandle.CombineDependencies(after, positions.writer);
            if (rotations != null) after = JobHandle.CombineDependencies(after, rotations.writer);
            if (scales != null) after = JobHandle.CombineDependencies(after, scales.writer);

            var job = new WriteTransformsJob
            {
                positions = positions != null ? positions.data : blank,
                rotations = rotations != null ? rotations.data : blank,
                scales = scales != null ? scales.data : blank,
                hasPositions = positions != null,
                hasRotations = rotations != null,
                hasScales = scales != null,
                local = local,
            };
            var handle = job.Schedule(group.transforms, after);

            if (positions != null) positions.readers = JobHandle.CombineDependencies(positions.readers, handle);
            if (rotations != null) rotations.readers = JobHandle.CombineDependencies(rotations.readers, handle);
            if (scales != null) scales.readers = JobHandle.CombineDependencies(scales.readers, handle);
            group.writer = handle;
            group.readers = default;
            transformWriter = handle;
            transformReaders = default;
            JobHandle.ScheduleBatchedJobs();
            AddRun(handle, default, false, when, done, state, null);
            return true;
        }

        /// <summary>
        /// Transform reads and writes count against the frame's work like program runs do: objects times (buffers moved
        /// + 1). They run one after another (one world-wide order for transforms), so without this a loop of them could
        /// hold the main thread at the frame's completion point for seconds.
        /// </summary>
        static bool TakeTransformWork(BSTransformGroup group, BSBuffer positions, BSBuffer rotations, BSBuffer scales, out string error)
        {
            error = null;
            int moved = (positions != null ? 1 : 0) + (rotations != null ? 1 : 0) + (scales != null ? 1 : 0);
            if (TakeWork((long)group.Length * (moved + 1))) return true;
            error = JobLimits.TooMuchWork;
            return false;
        }

        static bool CheckTransformArguments(BSTransformGroup group, BSBuffer positions, BSBuffer rotations, BSBuffer scales, out string error)
        {
            error = null;
            if (group == null || !group.transforms.isCreated) { error = "There is no transform group."; return false; }
            if (positions != null && (!positions.data.IsCreated || BSJobValues.Lanes(positions.Kind) != 3)) { error = "Positions must be a Vector3 buffer."; return false; }
            if (rotations != null && (!rotations.data.IsCreated || BSJobValues.Lanes(rotations.Kind) != 4)) { error = "Rotations must be a Quaternion buffer."; return false; }
            if (scales != null && (!scales.data.IsCreated || BSJobValues.Lanes(scales.Kind) != 3)) { error = "Scales must be a Vector3 buffer."; return false; }
            return true;
        }

        // ---------------------------------------------------------------- completion

        /// <summary>
        /// Registers something that finishes like a run, so its Done arrives at the same point in the frame as a job's
        /// would (the main-thread loop of Parallel For Each uses it).
        /// </summary>
        public static bool AddFinishedRun(BSJobWhen when, Action<object> done, object state)
        {
            if (done == null) return true;
            if (runs.Count >= JobLimits.MaxPendingRuns) return false;
            EnsureInstalled();
            AddRun(default, default, false, when, done, state, null);
            return true;
        }

        static void AddRun(JobHandle handle, NativeArray<float4> constants, bool hasConstants, BSJobWhen when, Action<object> done, object state, JobProgram program)
        {
            var run = runPool.Count > 0 ? runPool.Pop() : new Run();
            run.handle = handle;
            run.constants = constants;
            run.hasConstants = hasConstants;
            // A node started again from its own Done would otherwise go round several times at this one completion
            // point, every frame: it waits for the start of the next frame instead, so such a loop steps once a frame.
            // The rule is by target, not by which Done started it: a node whose Done already fired at this point waits
            // also when another node's Done starts it (documented on Parallel For Each).
            run.when = pumping && done != null && state != null && firedAtThisPoint.Contains(state) ? BSJobWhen.NextFrame : when;
            run.frame = Time.frameCount;
            run.done = done;
            run.state = state;
            run.program = program;
            runs.Add(run);
        }

        static void Pump(Phase phase)
        {
            if (runs.Count == 0 && phase != Phase.FrameStart) return;
            bool outer = pumping;
            if (!outer)
            {
                pumping = true;
                firedAtThisPoint.Clear();
            }
            try
            {
                PumpCore(phase);
            }
            finally
            {
                if (!outer)
                {
                    pumping = false;
                    firedAtThisPoint.Clear();
                }
            }
        }

        static void PumpCore(Phase phase)
        {
            using (pumpMarker.Auto())
            {
                if (phase == Phase.FrameStart)
                {
                    TrackWorld();
                    if (--sweepCountdown <= 0)
                    {
                        sweepCountdown = SweepEvery;
                        Sweep();
                    }
                }

                int now = Time.frameCount;
                int rounds = phase == Phase.FrameStart ? 1 : MaxRounds;
                for (int round = 0; round < rounds && runs.Count > 0; round++)
                {
                    due.Clear();
                    for (int i = 0; i < runs.Count; i++)
                    {
                        var run = runs[i];
                        bool isDue = run.frame < now || (run.when == BSJobWhen.ThisFrame && phase != Phase.FrameStart);
                        if (!isDue) continue;
                        run.taken = true;
                        due.Add(run);
                    }
                    if (due.Count == 0) break;
                    runs.RemoveAll(IsTaken);
                    Finish(due, true);
                }
            }
        }

        static readonly Predicate<Run> IsTaken = run => run.taken;
        static Run[] finishing = new Run[16];
        static int finishDepth;

        static void Finish(List<Run> list, bool callBack)
        {
            // Complete everything first, so one Done cannot find another due run's buffers still being written.
            for (int i = 0; i < list.Count; i++)
            {
                var run = list[i];
                run.handle.Complete();
                if (run.hasConstants) ReturnConstants(run.constants);
                run.constants = default;
                run.hasConstants = false;
                var program = run.program;
                run.program = null;
                if (program == null) continue;
                if (program.pending > 0) program.pending--;
                if (program.released && program.pending == 0)
                {
                    program.released = false;
                    int at = programs.IndexOf(program);
                    if (at >= 0) DisposeProgramAt(at);
                }
            }
            // The list is copied out because a Done may finish runs itself (reading a buffer does not, CompleteAllNow
            // does), and that would reuse the list. The copy is a kept array unless this is such a call inside a call.
            int count = list.Count;
            if (count == 0) return;
            Run[] finished;
            if (finishDepth == 0)
            {
                if (finishing.Length < count) finishing = new Run[Mathf.NextPowerOfTwo(count)];
                finished = finishing;
            }
            else finished = new Run[count];
            list.CopyTo(finished);
            list.Clear();
            finishDepth++;
            try
            {
                for (int i = 0; i < count; i++)
                {
                    var run = finished[i];
                    finished[i] = null;
                    var done = run.done;
                    var state = run.state;
                    run.done = null;
                    run.state = null;
                    run.taken = false;
                    runPool.Push(run);
                    if (!callBack || done == null) continue;
                    if (pumping && state != null) firedAtThisPoint.Add(state);
                    try { done(state); }
                    catch (Exception e) { Debug.LogException(e); }
                }
            }
            finally { finishDepth--; }
        }

        /// <summary>Finishes every pending run now and calls back. For tests, and for code that must not leave a run behind.</summary>
        public static void CompleteAllNow()
        {
            for (int round = 0; round < MaxRounds && runs.Count > 0; round++)
            {
                due.Clear();
                due.AddRange(runs);
                runs.Clear();
                Finish(due, true);
            }
        }

        /// <summary>One completion point, as the frame has three of. For tests, which have no frames.</summary>
        internal static void PumpForTests(bool frameStart)
        {
            Pump(frameStart ? Phase.FrameStart : Phase.BeforeLateUpdate);
        }

        // ---------------------------------------------------------------- lifetime

        /// <summary>Frees what belonged to objects that are gone.</summary>
        static void Sweep()
        {
            for (int i = buffers.Count - 1; i >= 0; i--)
            {
                var b = buffers[i];
                if (b.OwnersGone) Dispose(b);
            }
            for (int i = groups.Count - 1; i >= 0; i--)
            {
                var g = groups[i];
                if (g.owned && g.owner == null) Dispose(g);
            }
            for (int i = programs.Count - 1; i >= 0; i--)
            {
                var p = programs[i];
                if (p.owned && p.owner == null) DisposeProgramAt(i);
            }
        }

        static void DisposeProgramAt(int index)
        {
            var p = programs[index];
            // A run of it may still be going: finish them all rather than find which.
            if (p.pending > 0) CompleteHandles();
            if (p.native.IsCreated) p.native.Dispose();
            p.native = default;
            programs.RemoveAt(index);
        }

        static void CompleteHandles()
        {
            for (int i = 0; i < runs.Count; i++) runs[i].handle.Complete();
        }

        /// <summary>Frees what belonged to the world's page and to no object: called when the page goes or a new one starts.</summary>
        public static void DisposeUnowned()
        {
            for (int i = buffers.Count - 1; i >= 0; i--)
                if (!buffers[i].owned) Dispose(buffers[i]);
            for (int i = groups.Count - 1; i >= 0; i--)
                if (!groups[i].owned) Dispose(groups[i]);
            for (int i = programs.Count - 1; i >= 0; i--)
                if (!programs[i].owned) DisposeProgramAt(i);
            Sweep();
            // The last world's busiest frame is no reason to keep its spare arrays.
            for (int i = 0; i < spareConstants.Count; i++)
                if (spareConstants[i].IsCreated) spareConstants[i].Dispose();
            spareConstants.Clear();
        }

        /// <summary>Finishes every job without calling back and frees everything.</summary>
        public static void DisposeAll()
        {
            due.Clear();
            due.AddRange(runs);
            runs.Clear();
            Finish(due, false);

            for (int i = buffers.Count - 1; i >= 0; i--) Dispose(buffers[i]);
            for (int i = groups.Count - 1; i >= 0; i--) Dispose(groups[i]);
            for (int i = programs.Count - 1; i >= 0; i--) DisposeProgramAt(i);
            buffers.Clear();
            named.Clear();
            groups.Clear();
            programs.Clear();
            totalBytes = 0;
            totalTransforms = 0;
            transformWriter = default;
            transformReaders = default;
            for (int i = 0; i < spareConstants.Count; i++)
                if (spareConstants[i].IsCreated) spareConstants[i].Dispose();
            spareConstants.Clear();
            if (blank.IsCreated) blank.Dispose();
            blank = default;
        }

        static void TrackWorld()
        {
            var scene = BSScene.Current;
            if (ReferenceEquals(scene, hooked)) return;
            bool had = hooked != null;
            Unhook();
            hooked = scene;
            if (had) DisposeUnowned();
            Hook();
        }

        static void Hook()
        {
            if (hooked == null) return;
            try
            {
                hooked.events.OnSceneReset.AddListener(worldChanged);
                hooked.events.OnLoad.AddListener(worldChanged);
            }
            catch (Exception e) { Debug.LogException(e); }
        }

        static void Unhook()
        {
            if (hooked == null) return;
            try
            {
                hooked.events.OnSceneReset.RemoveListener(worldChanged);
                hooked.events.OnLoad.RemoveListener(worldChanged);
            }
            catch (Exception) { }
            hooked = null;
        }

        static void EnsureInstalled()
        {
            if (!blank.IsCreated) blank = new NativeArray<float4>(1, Allocator.Persistent, NativeArrayOptions.ClearMemory);
            if (installed || !Application.isPlaying) return;

            var loop = PlayerLoop.GetCurrentPlayerLoop();
            bool a = Insert(ref loop, typeof(Update), new PlayerLoopSystem { type = typeof(JobsFrameStart), updateDelegate = FrameStart });
            bool b = Insert(ref loop, typeof(PreLateUpdate), new PlayerLoopSystem { type = typeof(JobsBeforeLateUpdate), updateDelegate = BeforeLateUpdate });
            bool c = Insert(ref loop, typeof(PostLateUpdate), new PlayerLoopSystem { type = typeof(JobsBeforeRender), updateDelegate = BeforeRender });
            if (!a || !b || !c)
            {
                Debug.LogError("[BS.Jobs] Could not find Update/PreLateUpdate/PostLateUpdate in the PlayerLoop; job results will not arrive.");
                return;
            }
            PlayerLoop.SetPlayerLoop(loop);
            installed = true;
            sweepCountdown = SweepEvery;
            hooked = BSScene.Current;
            Hook();
            if (!quitHooked)
            {
                quitHooked = true;
                Application.quitting += DisposeAll;
            }
        }

        static void FrameStart() => Pump(Phase.FrameStart);
        static void BeforeLateUpdate() => Pump(Phase.BeforeLateUpdate);
        static void BeforeRender() => Pump(Phase.BeforeRender);

        static void Uninstall()
        {
            var loop = PlayerLoop.GetCurrentPlayerLoop();
            bool changed = Remove(ref loop, typeof(JobsFrameStart)) | Remove(ref loop, typeof(JobsBeforeLateUpdate))
                | Remove(ref loop, typeof(JobsBeforeRender));
            if (changed) PlayerLoop.SetPlayerLoop(loop);
            installed = false;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetForPlaySession()
        {
            DisposeAll();
            Unhook();
            Uninstall();
        }

#if UNITY_EDITOR
        [UnityEditor.InitializeOnLoadMethod]
        static void EditorHooks()
        {
            UnityEditor.EditorApplication.playModeStateChanged += change =>
            {
                if (change != UnityEditor.PlayModeStateChange.ExitingPlayMode) return;
                DisposeAll();
                Unhook();
                Uninstall();
            };
            UnityEditor.AssemblyReloadEvents.beforeAssemblyReload += DisposeAll;
        }
#endif

        /// <summary>Adds system first in the phase, unless a system of its type is already there (BridgePump's pattern).</summary>
        static bool Insert(ref PlayerLoopSystem root, Type phase, PlayerLoopSystem system)
        {
            var subs = root.subSystemList;
            if (subs == null) return false;
            for (int i = 0; i < subs.Length; i++)
            {
                if (subs[i].type != phase) continue;
                var list = new List<PlayerLoopSystem>(subs[i].subSystemList ?? Array.Empty<PlayerLoopSystem>());
                if (list.Exists(s => s.type == system.type)) return true;
                list.Insert(0, system);
                subs[i].subSystemList = list.ToArray();
                return true;
            }
            return false;
        }

        static bool Remove(ref PlayerLoopSystem root, Type type)
        {
            var subs = root.subSystemList;
            if (subs == null) return false;
            bool changed = false;
            for (int i = 0; i < subs.Length; i++)
            {
                var inner = subs[i].subSystemList;
                if (inner == null) continue;
                var list = new List<PlayerLoopSystem>(inner);
                if (list.RemoveAll(s => s.type == type) > 0)
                {
                    subs[i].subSystemList = list.ToArray();
                    changed = true;
                }
            }
            return changed;
        }
    }

    /// <summary>Warnings a graph can cause every frame, kept to one per key every few seconds.</summary>
    public static class BSJobLog
    {
        const float Every = 5f;
        const int Most = 256;
        static readonly Dictionary<string, float> last = new Dictionary<string, float>();
        static readonly List<string> stale = new List<string>();
        static float lastOverflow = float.NegativeInfinity;

        public static void Warn(string key, string message)
        {
            float now = Time.realtimeSinceStartup;
            bool known = last.TryGetValue(key, out float at);
            if (known && now - at < Every && now >= at) return;
            if (!known && last.Count >= Most)
            {
                // Forget the ones whose time is up. If none is, this warning is dropped: forgetting them all instead
                // would let a graph with many different warnings print every one of them every frame.
                stale.Clear();
                foreach (var pair in last)
                    if (now - pair.Value >= Every || now < pair.Value) stale.Add(pair.Key);
                for (int i = 0; i < stale.Count; i++) last.Remove(stale[i]);
                stale.Clear();
                if (last.Count >= Most)
                {
                    if (now - lastOverflow >= Every || now < lastOverflow)
                    {
                        lastOverflow = now;
                        Debug.LogWarning("[BS.Jobs] There are more different warnings than are kept track of; some are not shown.");
                    }
                    return;
                }
            }
            last[key] = now;
            Debug.LogWarning("[BS.Jobs] " + message);
        }

        /// <summary>For tests: every warning is new again.</summary>
        internal static void Forget()
        {
            last.Clear();
            lastOverflow = float.NegativeInfinity;
        }
    }
}
