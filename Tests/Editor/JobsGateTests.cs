#if GREENFIELD_PROJECT
using System;
using BS.Jobs;
using BS.VisualScripting;
using NUnit.Framework;
using Unity.VisualScripting;
using UnityEngine;

namespace BS.SDKEditor.Tests
{
    /// <summary>
    /// Who may use the BS\Jobs nodes. A world's graphs may: the nodes pass the allow-list as every BS node does.
    /// Object and avatar graphs may not: their lists name what they allow, and these are not on them.
    /// </summary>
    public class JobsGateTests
    {
        static readonly Type[] Nodes =
        {
            typeof(ParallelForEach), typeof(CreateBuffer), typeof(FindBuffer), typeof(GetBufferElement), typeof(SetBufferElement),
            typeof(CreateTransformGroup), typeof(ReadTransforms), typeof(WriteBuffersToTransforms),
        };

        static FlowGraph GraphOf(params IUnit[] units)
        {
            var graph = new FlowGraph();
            foreach (var unit in units)
            {
                graph.units.Add(unit);
                unit.EnsureDefined();
            }
            return graph;
        }

        [TearDown]
        public void TearDown() => BSJobWorld.DisposeAll();

        [Test]
        public void AWorldGraph_MayUseEveryJobNode()
        {
            foreach (var node in Nodes)
            {
                var graph = GraphOf((IUnit)Activator.CreateInstance(node));
                Assert.IsFalse(BanterStubsAllowed.IsBlockedStrictDeep(graph, 0, log: false), node.Name + ", by the strict rule");
                Assert.IsFalse(BanterStubsAllowed.IsBlocked(graph), node.Name);
                Assert.IsFalse(BanterStubsAllowed.IsBlockedAtStart(graph), node.Name + ", when a machine starts");
            }
        }

        [Test]
        public void AWorldGraph_MayUseTheMathsAJobChainIsMadeOf()
        {
            // The sine wave from the docs: Mathf.Sin, a Vector3 taken apart and put together again.
            var each = new ParallelForEach();
            var sine = new InvokeMember(new Member(typeof(Mathf), nameof(Mathf.Sin), new[] { typeof(float) }));
            var x = new GetMember(new Member(typeof(Vector3), nameof(Vector3.x)));
            var made = new InvokeMember(new Member(typeof(Vector3), typeof(Vector3).GetConstructor(new[] { typeof(float), typeof(float), typeof(float) })));
            var graph = GraphOf(each, sine, x, made, new ScalarMultiply(), new ScalarSum());
            graph.valueConnections.Add(new ValueConnection(each.elements[0], x.target));
            graph.valueConnections.Add(new ValueConnection(made.result, each.results[0]));

            Assert.IsFalse(BanterStubsAllowed.IsBlockedStrictDeep(graph, 0, log: false));
        }

        [Test]
        public void AGraphVariableHoldingABufferOrAGroup_DoesNotGetTheGraphRefused()
        {
            // Creators keep a buffer in a graph variable between Start and Update, and the gate looks at variables
            // every time a machine starts listening. Gone buffers stay in variables too.
            var live = BSJobWorld.CreateBuffer(BSBufferKind.Vector3, 8, "kept", null, out string error);
            Assert.IsNotNull(live, error);
            var gone = BSJobWorld.CreateBuffer(BSBufferKind.Float, 8, null, null, out error);
            Assert.IsNotNull(gone, error);
            BSJobWorld.Dispose(gone);
            var host = new GameObject("Jobs gate");
            try
            {
                var group = BSJobWorld.CreateTransformGroup(new[] { host }, null, out error);
                Assert.IsNotNull(group, error);
                var graph = GraphOf(new ParallelForEach());
                graph.variables.Set("positions", live);
                graph.variables.Set("old", gone);
                graph.variables.Set("group", group);

                Assert.IsFalse(BanterStubsAllowed.IsBlockedStrictDeep(graph, 0, log: false));
                Assert.IsFalse(BanterStubsAllowed.IsBlockedAtStart(graph));
            }
            finally
            {
                BSJobWorld.DisposeAll();
                UnityEngine.Object.DestroyImmediate(host);
            }
        }

        [Test]
        public void ObjectAndAvatarGraphs_MayNotUseThem()
        {
            foreach (var kind in new[] { ContentKind.Object, ContentKind.Avatar })
            {
                foreach (var node in Nodes)
                {
                    Assert.IsFalse(BanterStubsAllowed.IsNodeTypeIn(kind, node), node.Name + " is a node type for " + kind);
                    Assert.IsFalse(BanterStubsAllowed.IsListedIn(kind, node.FullName), node.Name + " is listed for " + kind);
                    int nodes = 0;
                    string problem = BanterStubsAllowed.FirstProblem(kind, GraphOf((IUnit)Activator.CreateInstance(node)), ref nodes);
                    Assert.IsNotNull(problem, node.Name + " was accepted in a graph for " + kind);
                }
            }
        }
    }
}
#endif
