using System;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Jobs;

namespace BS.Jobs
{
    /// <summary>
    /// A fixed-length array of numbers or vectors that jobs read and write off the main thread. Made by
    /// <see cref="BSJobWorld.CreateBuffer"/>, which also frees it: with the object that owns it, or with the world.
    /// It exists only while the world runs and is never saved.
    /// Reading or writing an element on the main thread first waits for the jobs using the buffer.
    /// </summary>
    public sealed class BSBuffer
    {
        internal NativeArray<float4> data;
        /// <summary>The last job scheduled to write this buffer.</summary>
        internal JobHandle writer;
        /// <summary>The jobs scheduled to read it since then.</summary>
        internal JobHandle readers;
        internal UnityEngine.Object owner;
        internal bool owned;
        /// <summary>Other objects that asked for this buffer by its name. It lives while any of its owners does.</summary>
        internal System.Collections.Generic.List<UnityEngine.Object> moreOwners;

        public BSBufferKind Kind { get; }
        public int Length { get; }
        /// <summary>The name pages and other graphs find it by, or null.</summary>
        public string Name { get; }
        public bool IsCreated => data.IsCreated;

        internal BSBuffer(BSBufferKind kind, int length, string name, UnityEngine.Object owner)
        {
            Kind = kind;
            Length = length;
            Name = name;
            this.owner = owner;
            owned = owner != null;
            data = new NativeArray<float4>(length, Allocator.Persistent, NativeArrayOptions.ClearMemory);
        }

        /// <summary>True when it had owners and every one of them has been destroyed.</summary>
        internal bool OwnersGone
        {
            get
            {
                if (!owned || owner != null) return false;
                if (moreOwners != null)
                    for (int i = 0; i < moreOwners.Count; i++)
                        if (moreOwners[i] != null) return false;
                return true;
            }
        }

        /// <summary>Another object asked for this buffer by name. Asked for without an object (by the page), it becomes the world's.</summary>
        internal void AlsoOwnedBy(UnityEngine.Object other)
        {
            if (!owned) return;
            if (other == null)
            {
                owned = false;
                owner = null;
                moreOwners = null;
                return;
            }
            if (ReferenceEquals(other, owner)) return;
            if (owner == null) { owner = other; return; }
            if (moreOwners == null) moreOwners = new System.Collections.Generic.List<UnityEngine.Object>(2);
            for (int i = moreOwners.Count - 1; i >= 0; i--)
            {
                if (ReferenceEquals(moreOwners[i], other)) return;
                if (moreOwners[i] == null) moreOwners.RemoveAt(i);
            }
            moreOwners.Add(other);
        }

        /// <summary>Waits for the job writing this buffer, so the main thread may read it.</summary>
        internal void CompleteWriter()
        {
            writer.Complete();
            writer = default;
        }

        /// <summary>Waits for every job using this buffer, so the main thread may write it.</summary>
        internal void CompleteAll()
        {
            writer.Complete();
            readers.Complete();
            writer = default;
            readers = default;
        }

        void Check(int index)
        {
            if (!data.IsCreated) throw new InvalidOperationException("This buffer no longer exists" + Named() + ".");
            if ((uint)index >= (uint)Length)
                throw new IndexOutOfRangeException("Index " + index + " is outside the buffer" + Named() + ", which holds " + Length + " elements.");
        }

        string Named() => string.IsNullOrEmpty(Name) ? "" : " '" + Name + "'";

        /// <summary>An element as stored (see <see cref="BSJobValues"/>).</summary>
        public Vector4 GetStored(int index)
        {
            Check(index);
            CompleteWriter();
            return data[index];
        }

        /// <summary>Sets an element from a stored value, made to fit this buffer's kind.</summary>
        public void SetStored(int index, Vector4 stored)
        {
            Check(index);
            CompleteAll();
            data[index] = BSJobValues.Fit(stored, Kind);
        }

        /// <summary>An element as the graph value of a kind with this buffer's shape.</summary>
        public object Get(int index, BSBufferKind asKind) => BSJobValues.Box(GetStored(index), asKind);

        public override string ToString()
        {
            return "Buffer" + Named() + " (" + Kind + " x " + Length + (data.IsCreated ? ")" : ", gone)");
        }
    }

    /// <summary>
    /// A fixed list of the world's objects whose transforms jobs read and write. Made by
    /// <see cref="BSJobWorld.CreateTransformGroup"/>, which takes only objects that belong to the world.
    /// </summary>
    public sealed class BSTransformGroup
    {
        internal TransformAccessArray transforms;
        internal JobHandle writer;
        internal JobHandle readers;
        internal UnityEngine.Object owner;
        internal bool owned;

        public int Length { get; }
        public bool IsCreated => transforms.isCreated;

        internal BSTransformGroup(Transform[] members, UnityEngine.Object owner)
        {
            Length = members.Length;
            this.owner = owner;
            owned = owner != null;
            transforms = new TransformAccessArray(members);
        }

        internal void CompleteAll()
        {
            writer.Complete();
            readers.Complete();
            writer = default;
            readers = default;
        }

        public override string ToString()
        {
            return "Transform Group (" + Length + (transforms.isCreated ? ")" : ", gone)");
        }
    }

    /// <summary>Switches for measuring and for turning the job path off (perf_flags, and later app config).</summary>
    public static class BSJobSwitches
    {
        /// <summary>
        /// Parallel For Each runs as a plain loop on the main thread and never reaches the interpreter. The A/B switch
        /// for measurements, and the way to turn the interpreter off in the field.
        /// </summary>
        public static bool RunOnMainThread;

        /// <summary>The interpreter runs at once on the main thread (still Burst) and nothing is scheduled. For measurements.</summary>
        public static bool InterpretInline;

        /// <summary>Elements the interpreter works through per instruction. For measurements; 1 is one element at a time.</summary>
        public static int Chunk = 64;

        /// <summary>
        /// PROVISIONAL, from the Windows measurement of 2026-12-21: about what scheduling a job costs the main thread
        /// by itself. To be set again from the Quest run.
        /// </summary>
        public const int DefaultInlineBelowWork = 4096;

        /// <summary>
        /// A run of fewer than this many elements times instructions is not worth a job: it runs at once on the main
        /// thread (still Burst), unless it would first have to wait for a job that is still running. 0: always a job.
        /// </summary>
        public static int InlineBelowWork = DefaultInlineBelowWork;

        /// <summary>
        /// The two per-frame budgets (job work, main-thread loop elements) refuse a run that goes past them. Off for
        /// measurements only: a benchmark does many frames' worth in one, and finding where a device stops keeping up
        /// means going past the limit on purpose.
        /// </summary>
        public static bool FrameBudgets = true;
    }
}
