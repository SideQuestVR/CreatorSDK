using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BS.Security;
using NUnit.Framework;
using Unity.VisualScripting;
using UnityEngine;

namespace BS.SDKEditor.Tests
{
    /// <summary>The script graphs of inventory objects in the pre-load check: listed nodes and members, by name, before anything is built.</summary>
    public partial class BundlePreloadCheckTests
    {
        static byte[] GraphObject(string json) => ObjectBundle(
            Script(2, "Unity.VisualScripting.Flow.dll", "Unity.VisualScripting", "ScriptGraphAsset"),
            Behaviour(3, 2, MonoBehaviourBase(new N("SerializationData", "_data", -1, false, Str("_json"), Vector("_objectReferences", PPtr("data")))), w => { w.Str(json); w.I32(0); }));

        static string Graph(params string[] elements) =>
            "{\"graph\":{\"variables\":{\"Kind\":\"Flow\",\"collection\":{\"$content\":[],\"$version\":\"A\"},\"$version\":\"A\"},\"elements\":[" + string.Join(",", elements) + "],\"$version\":\"A\"}}";

        static string Unit(string type, string more = "") => "{" + more + "\"defaultValues\":{},\"guid\":\"2adb1c78-fd08-40f9-b165-8de576bd41ca\",\"$version\":\"A\",\"$type\":\"" + type + "\"}";

        static string MemberUnit(string unit, string target, string name, string parameters = "null") =>
            Unit("Unity.VisualScripting." + unit, "\"member\":{\"name\":\"" + name + "\",\"parameterTypes\":" + parameters + ",\"targetType\":\"" + target + "\",\"targetTypeName\":\"" + target + "\",\"$version\":\"A\"},");

        [Test]
        public void AGraphOfListedNodesPasses() => AssertPassed(CheckObject(GraphObject(Graph(
            Unit("Unity.VisualScripting.Update"), Unit("Unity.VisualScripting.If"), Unit("Unity.VisualScripting.GetVariable", "\"kind\":\"Object\","),
            MemberUnit("SetMember", "UnityEngine.Transform", "localEulerAngles"), MemberUnit("GetMember", "UnityEngine.Time", "deltaTime"),
            MemberUnit("InvokeMember", "UnityEngine.ParticleSystem", "Emit", "[\"System.Int32\"]"),
            "{\"sourceUnit\":{\"$ref\":\"1\"},\"sourceKey\":\"trigger\",\"destinationUnit\":{\"$ref\":\"2\"},\"destinationKey\":\"enter\",\"$type\":\"Unity.VisualScripting.ControlConnection\"}"))));

#if GREENFIELD_PROJECT
        // The client has the list; elsewhere the Inventory Builder's panel does (ObjectNodeListTests).

        [TestCase("Unity.VisualScripting.TryCatch")]
        [TestCase("Unity.VisualScripting.Expose")]
        [TestCase("Unity.VisualScripting.SetScriptGraph")]
        [TestCase("Unity.VisualScripting.GetSavedVariable")]
        [TestCase("Unity.VisualScripting.OnKeyboardInput")]
        public void ANodeNotListedForObjectsIsRefused(string type)
        {
            var bundle = GraphObject(Graph(Unit(type)));
            AssertRefused(CheckObject(bundle), BundleRule.ObjectNode);
            AssertPassed(Check(bundle, BundleCheckOptions.Kit()));
        }

        [TestCase("GetMember", "UnityEngine.Transform", "parent")]
        [TestCase("GetMember", "UnityEngine.Transform", "root")]
        [TestCase("SetMember", "UnityEngine.Time", "timeScale")]
        [TestCase("SetMember", "UnityEngine.AudioSource", "spatialBlend")]
        [TestCase("GetMember", "UnityEngine.Renderer", "sharedMaterial")]
        [TestCase("InvokeMember", "UnityEngine.GameObject", "Find")]
        [TestCase("InvokeMember", "UnityEngine.GameObject", "AddComponent")]
        [TestCase("InvokeMember", "UnityEngine.Component", "SendMessage")]
        [TestCase("InvokeMember", "UnityEngine.Application", "OpenURL")]
        [TestCase("InvokeMember", "UnityEngine.Physics", "Simulate")]
        [TestCase("SetMember", "UnityEngine.Physics", "gravity")]
        [TestCase("InvokeMember", "UnityEngine.Shader", "SetGlobalFloat")]
        [TestCase("SetMember", "UnityEngine.Rigidbody", "maxLinearVelocity")]
        public void AMemberNotListedForObjectsIsRefused(string unit, string target, string name)
        {
            var bundle = GraphObject(Graph(MemberUnit(unit, target, name)));
            AssertRefused(CheckObject(bundle), BundleRule.ObjectMember);
            AssertPassed(Check(bundle, BundleCheckOptions.Kit()));
        }

        /// <summary>
        /// A node marked "full" is in the file: the owner's copy runs it, and Full Trust copies; a Balanced copy skips it while it
        /// runs (GraphScope). So the check before loading lets it by.
        /// </summary>
        [TestCase("InvokeMember", "UnityEngine.Physics", "Raycast")]
        [TestCase("GetMember", "UnityEngine.RaycastHit", "point")]
        [TestCase("SetMember", "BS.BSVideoPlayer", "Url")]
        public void AMemberOnlyFullTrustRunsMayBeInTheFile(string unit, string target, string name) =>
            AssertPassed(CheckObject(GraphObject(Graph(MemberUnit(unit, target, name)))));

        [Test]
        public void AMemberIsReadWhereverItIsWritten()
        {
            const string member = "\"name\":\"parent\",\"$version\":\"A\"";
            string GetOf(string inner) => Graph(Unit("Unity.VisualScripting.GetMember", "\"member\":" + inner + ","));
            foreach (var json in new[]
                     {
                         GetOf("{" + member + ",\"targetTypeName\":\"UnityEngine.Transform\",\"targetType\":null}"),
                         GetOf("{\"TARGETTYPE\":\"UnityEngine.Transform\"," + member + "}"),
                         GetOf("{\"$id\":\"4\",\"$content\":{\"targetType\":\"UnityEngine.Transform\"," + member + "}}"),
                         GetOf("{\"targetType\":{\"$content\":\"UnityEngine.Transform\"}," + member + "}"),
                         GetOf("{\"targetType\":\"UnityEngine.Transform\",\"name\":{\"$content\":\"parent\"}}"),
                         GetOf("{\"targetType\":\"UnityEngine.Transform\",\"n\\u0061me\":\"parent\"}"),
                         GetOf("{\"targetType\":\"No.Such.Type\",\"name\":\"position\"}"),
                     })
                AssertRefused(CheckObject(GraphObject(json)), BundleRule.ObjectMember);
        }

#endif

        [Test]
        public void ANameNothingHasIsRefused()
        {
            AssertRefused(CheckObject(GraphObject(Graph(Unit("No.Such.Node")))), BundleRule.ObjectNode);
            AssertRefused(CheckObject(GraphObject(Graph(Unit("Unity.VisualScripting.MissingType", "\"formerType\":\"No.Such.Node\",\"formerValue\":\"{}\",")))), BundleRule.ObjectNode);
#if GREENFIELD_PROJECT
            AssertRefused(CheckObject(GraphObject(Graph(Unit("Unity.VisualScripting.MissingType", "\"formerType\":\"Unity.VisualScripting.If\",\"formerValue\":\"{}\",")))), BundleRule.ObjectNode);
#endif
        }

#if GREENFIELD_PROJECT
        [Test]
        public void ATypeAGraphNamesMustBeListed()
        {
            string Literal(string type) => Graph(Unit("Unity.VisualScripting.Literal", "\"type\":\"System.Type\",\"value\":{\"$content\":\"" + type + "\",\"$type\":\"System.RuntimeType\"},"));
            AssertPassed(CheckObject(GraphObject(Literal("UnityEngine.Rigidbody"))));
            AssertRefused(CheckObject(GraphObject(Literal("UnityEngine.Camera"))), BundleRule.ObjectNode);
            AssertRefused(CheckObject(GraphObject(Literal("No.Such.Type"))), BundleRule.ObjectNode);
            AssertPassed(Check(GraphObject(Literal("UnityEngine.Camera")), BundleCheckOptions.Kit()));
        }

#endif

        [Test]
        public void OnlyObjectsAreReadForMembers()
        {
            var json = Graph(MemberUnit("GetMember", "UnityEngine.Transform", "parent"));
            Assert.AreEqual(0, BundleGraphJson.Scan(json).Members.Count);
            CollectionAssert.AreEquivalent(new[] { new KeyValuePair<string, string>("UnityEngine.Transform", "parent") }, BundleGraphJson.Scan(json, true).Members);
        }

        [Test]
        public void TheObjectListIsPartOfAnObjectsVerdict()
        {
            StringAssert.Contains(BundleObjectRules.ListHash, BundleCheckPolicy.Versions(BundleCheckOptions.Object(), "e"));
            StringAssert.DoesNotContain(BundleObjectRules.ListHash, BundleCheckPolicy.Versions(BundleCheckOptions.World(), "e"));
        }

#if GREENFIELD_PROJECT
        [Test]
        public void ContentCarriesNoMarker()
        {
            var bundle = ScriptedObject("Unity.VisualScripting.Core.dll", "Unity.VisualScripting", "GraphScopeMarker");
            AssertRefused(CheckObject(bundle), BundleRule.ObjectScript);
            AssertRefused(Check(bundle, BundleCheckOptions.Kit()), BundleRule.DeniedScript);
        }
#endif
    }

    /// <summary>The panel's list of what object graphs may use is the client's, and the two read it the same way.</summary>
    public class ObjectNodeListTests
    {
        static string FrozenFile => Path.GetFullPath("Packages/com.sidequest.creator-sdk/Bridge~/vs-object-allowlist.frozen.txt");

        /// <summary>The file's ids, without the " full" mark a line may end in; <paramref name="fullOnly"/>: only the marked ones.</summary>
        static List<string> Frozen(bool fullOnly = false)
        {
            var lines = File.ReadAllLines(FrozenFile).Select(line => line.Trim()).Where(line => line.Length > 0 && line[0] != '#').ToList();
            return lines.Where(line => line[0] != '!' && (!fullOnly || line.EndsWith(" full", StringComparison.Ordinal)))
                .Select(line => line.Split(' ')[0])
                .Where(id => !lines.Contains("!" + id)).ToList();
        }

        [Test]
        public void ThePanelsListIsTheFile() => CollectionAssert.AreEquivalent(Frozen(), VsObjectAllowed.members);

        [Test]
        public void ThePanelsFullTrustNodesAreTheFilesMarks()
        {
            CollectionAssert.AreEquivalent(Frozen(fullOnly: true), VsObjectAllowed.full);
            CollectionAssert.AreEqual(VsObjectAllowed.full, VsObjectAllowed.owner, "the old name");
            CollectionAssert.IsNotEmpty(VsObjectAllowed.full);
        }

#if GREENFIELD_PROJECT
        [Test]
        public void TheClientsListIsThePanels()
        {
            Assert.AreEqual(BanterStubsAllowed.ObjectListHash, VsObjectAllowed.Hash);
            foreach (var id in VsObjectAllowed.members) Assert.IsTrue(BanterStubsAllowed.IsListedInObjects(id), id);
        }
#endif

        [Test]
        public void EveryMemberIsOnTheWorldListToo()
        {
            var world = new HashSet<string>(VsStubsAllowed.members, StringComparer.Ordinal);
            foreach (var id in VsObjectAllowed.members.Where(id => id.EndsWith(")"))) Assert.IsTrue(world.Contains(id.Substring(0, id.IndexOf('('))), id);
        }

        [Test]
        public void EveryListedNodeIsOne()
        {
            foreach (var id in VsObjectAllowed.members.Where(id => !id.EndsWith(")")))
            {
                var type = AppDomain.CurrentDomain.GetAssemblies().Select(assembly => assembly.GetType(id)).FirstOrDefault(found => found != null);
                Assert.IsNotNull(type, id);
                Assert.IsTrue(typeof(IGraphElement).IsAssignableFrom(type) && !type.IsAbstract, id);
            }
        }

#if GREENFIELD_PROJECT
        static IEnumerable<IUnit> Samples()
        {
            yield return new If();
            yield return new TryCatch();
            yield return new GetMember(new Member(typeof(Transform), "position"));
            yield return new GetMember(new Member(typeof(Transform), "parent"));
            yield return new SetMember(new Member(typeof(Rigidbody), "mass"));
            yield return new InvokeMember(new Member(typeof(GameObject), "GetComponent", new[] { typeof(Type) }));
            yield return new InvokeMember(new Member(typeof(GameObject), "GetComponent", new[] { typeof(string) }));
            yield return new InvokeMember(new Member(typeof(Vector3), ".ctor", new[] { typeof(float), typeof(float), typeof(float) }));
            yield return new GetVariable { kind = VariableKind.Object };
            yield return new GetVariable { kind = VariableKind.Scene };
            yield return new SetVariable { kind = VariableKind.Saved };
            yield return new Formula { formula = "a + b" };
            yield return new Formula { formula = "a + secret" };
            yield return new Formula { formula = "[a.b]" };
            yield return new Literal(typeof(float), 1f);
            yield return new Literal(typeof(Type), typeof(Rigidbody));
            yield return new Literal(typeof(Type), typeof(Camera));
            yield return new Literal(typeof(Vector3), Vector3.one);
            yield return new Literal(typeof(string), new string('x', 4096));
            yield return new Literal(typeof(string), new string('x', 4097));
            yield return new CreateStruct(typeof(Vector3));
            yield return new CreateStruct(typeof(RaycastHit));
        }

        [Test]
        public void ThePanelAndTheClientSayTheSame()
        {
            foreach (var unit in Samples())
            {
                new FlowGraph().units.Add(unit);
                var problem = ObjectNodeRules.Problem(unit);
                Assert.AreEqual(BanterStubsAllowed.IsAllowedInObject(unit), problem == null, unit + ": " + problem);
            }
        }
#endif

        // ------------------------------------------------------------------ a prefab

        [Test]
        public void AnObjectsGraphsAreCollectedWithWhereTheyAre()
        {
            var root = new GameObject("Lamp");
            root.SetActive(false);
            var macro = ScriptableObject.CreateInstance<ScriptGraphAsset>();
            try
            {
                var child = new GameObject("Switch");
                child.transform.SetParent(root.transform, false);
                var machine = child.AddComponent<ScriptMachine>();
                machine.nest.SwitchToEmbed(new FlowGraph());
                machine.graph.units.Add(new If());
                Assert.IsEmpty(ValidateVisualScripting.CollectDisallowedInObject(root));

                machine.graph.units.Add(new GetMember(new Member(typeof(Transform), "parent")));
                CollectionAssert.AreEqual(new[] { "UnityEngine.Transform.parent(Get) (Lamp/Switch)" }, ValidateVisualScripting.CollectDisallowedInObject(root));

                // A graph asset it uses, and what that nests.
                macro.graph = new FlowGraph();
                var subgraph = new SubgraphUnit();
                subgraph.nest.SwitchToEmbed(new FlowGraph());
                subgraph.nest.graph.units.Add(new TryCatch());
                macro.graph.units.Add(subgraph);
                machine.nest.SwitchToMacro(macro);
                CollectionAssert.AreEqual(new[] { "Unity.VisualScripting.TryCatch (Lamp/Switch)" }, ValidateVisualScripting.CollectDisallowedInObject(root));

                // And the variables on it.
                machine.nest.SwitchToEmbed(new FlowGraph());
                machine.graph.variables.Set("camera", typeof(Camera));
                child.GetComponent<Variables>().declarations.Set("graph", macro);
                CollectionAssert.AreEquivalent(new[]
                {
                    "Graph variable \"camera\" holding UnityEngine.Camera (Lamp/Switch)", "Variable \"graph\" holding Unity.VisualScripting.ScriptGraphAsset (Lamp/Switch)",
                }, ValidateVisualScripting.CollectDisallowedInObject(root));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
                UnityEngine.Object.DestroyImmediate(macro);
            }
        }

        [Test]
        public void VariablesThatHoldTooMuchAreSaid()
        {
            var root = new GameObject("Full");
            root.SetActive(false);
            try
            {
                var variables = root.AddComponent<Variables>();
                for (var i = 0; i < 100; i++) variables.declarations.Set("l" + i, new AotList());
                Assert.IsEmpty(ValidateVisualScripting.CollectDisallowedInObject(root));
                for (var i = 0; i < 40; i++) variables.declarations.Set("m" + i, new AotList());
                Assert.AreEqual(1, ValidateVisualScripting.CollectDisallowedInObject(root).Count);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

#if GREENFIELD_PROJECT
        [Test]
        public void ALightIsNoBrighterThanItsFileMayMakeIt()
        {
            Assert.AreEqual(BS.Security.BundleObjectRules.MaxLightIntensity, ScopedCalls.MaxLightIntensity);
            Assert.AreEqual(BS.Security.BundleAvatarRules.MaxLightIntensity, ScopedCalls.MaxAvatarLightIntensity);
            Assert.AreEqual(BS.Security.BundleObjectRules.MaxLightRange, ScopedCalls.MaxLightRange);
            Assert.AreEqual(BS.Security.BundleAvatarRules.MaxLightRange, ScopedCalls.MaxAvatarLightRange);
        }

        [Test]
        public void ThePanelsLimitsAreTheClients()
        {
            Assert.AreEqual(BanterStubsAllowed.MaxObjectNodes, ObjectNodeRules.MaxNodes);
            Assert.AreEqual(BanterStubsAllowed.MaxObjectFormula, ObjectNodeRules.MaxFormula);
            Assert.AreEqual(ScopedValues.MaxVariables, ObjectNodeRules.MaxVariables);
            Assert.AreEqual(ScopedValues.MaxItems, ObjectNodeRules.MaxItems);
            Assert.AreEqual(ScopedValues.MaxText, ObjectNodeRules.MaxText);
            Assert.AreEqual(GraphScope.MaxKept, ObjectNodeRules.MaxKept);
            Assert.AreEqual(GraphScope.CollectionWeight, ObjectNodeRules.CollectionWeight);
            Assert.AreEqual(GraphScope.VariableWeight, ObjectNodeRules.VariableWeight);
        }
#endif

        [Test]
        public void TooManyNodesIsSaid()
        {
            var root = new GameObject("Big");
            root.SetActive(false);
            try
            {
                var machine = root.AddComponent<ScriptMachine>();
                machine.nest.SwitchToEmbed(new FlowGraph());
                for (var i = 0; i <= ObjectNodeRules.MaxNodes; i++) machine.graph.units.Add(new If());
                Assert.AreEqual(1, ValidateVisualScripting.CollectDisallowedInObject(root).Count);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }
    }
}
