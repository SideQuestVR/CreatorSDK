using System;
using BS.Jobs;
using Unity.VisualScripting;

namespace BS.VisualScripting
{
    /// <summary>Where a job node's Done output fires: in the graph instance that scheduled the run.</summary>
    internal sealed class JobDoneTarget
    {
        public GraphReference reference;
        public ControlOutput port;
    }

    /// <summary>What every job node with a Done output keeps per graph instance.</summary>
    public class JobNodeData : IGraphElementData
    {
        internal JobDoneTarget done;
    }

    /// <summary>Shared by the BS\Jobs nodes. A static helper, not a base unit, so nothing abstract shows in the node list.</summary>
    internal static class JobNodeSupport
    {
        static readonly Action<object> fire = Fire;

        static void Fire(object state)
        {
            var target = (JobDoneTarget)state;
            var reference = target.reference;
            // The object may be gone by the time the job is.
            if (reference == null || !reference.isValid) return;
            // Nor does a switched-off object's graph run: its events do not either. (A pooled object that drives
            // itself from Done would otherwise carry on while switched off, and start a second loop when switched on.)
            var go = reference.gameObject;
            if (go != null && !go.activeInHierarchy) return;
            var machine = reference.component;
            if (machine != null && !machine.enabled) return;
            Flow.New(reference).Run(target.port);
        }

        /// <summary>The graph instance's Done target, made on first use.</summary>
        public static JobDoneTarget Target(Flow flow, JobNodeData data, ControlOutput done)
        {
            if (data.done == null) data.done = new JobDoneTarget { reference = flow.stack.ToReference() };
            // The node may have been defined again since (a setting changed while playing): its ports are new objects.
            data.done.port = done;
            return data.done;
        }

        /// <summary>The callback for a run, or none when nothing is wired to Done.</summary>
        public static Action<object> DoneCallback(ControlOutput done) => done.hasValidConnection ? fire : null;

        public static BSBuffer Buffer(Flow flow, ValueInput port)
        {
            return port.hasValidConnection ? flow.GetValue<BSBuffer>(port) : null;
        }

        /// <summary>
        /// The buffer on a port that may be left unwired. False, with a warning, when something is wired to it and
        /// gives no buffer (a Find Buffer with a misspelt name): that is not the same as leaving it unwired.
        /// </summary>
        public static bool OptionalBuffer(Flow flow, ValueInput port, IUnit unit, string title, string name, out BSBuffer buffer)
        {
            buffer = null;
            if (!port.hasValidConnection) return true;
            buffer = flow.GetValue<BSBuffer>(port);
            if (buffer != null && buffer.IsCreated) return true;
            Warn(unit, title, name + " is wired but has no buffer.");
            return false;
        }

        public static void Warn(IUnit unit, string title, string message)
        {
            BSJobLog.Warn(title + "|" + message, title + ": " + message);
        }
    }
}
