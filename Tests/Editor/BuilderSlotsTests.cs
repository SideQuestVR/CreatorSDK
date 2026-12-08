using System.Collections.Generic;
using System.Linq;
using BS.Security;
using BS.SDKEditor.Objects;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BS.SDKEditor.Tests
{
    /// <summary>
    /// The Builder's three slots (Safe, Balanced, Full Trust): which slots a new prefab goes in, what each slot's checklist adds
    /// for its level, who an empty slot leaves out, the Safe version's shader picks (only shaders that aren't built in, and the
    /// build waits for a pick for each), the setup asset beside the first slot's prefab, and the one root a build makes of them.
    /// </summary>
    public class BuilderSlotsTests
    {
        const string Folder = "Assets/BuilderSlotsTestsTemp";
        const string UrpLit = "Universal Render Pipeline/Lit";

        Scene _scene;
        readonly List<Object> _made = new List<Object>();

        [SetUp]
        public void SetUp()
        {
            // What a run that stopped halfway left.
            if (AssetDatabase.IsValidFolder(Folder)) AssetDatabase.DeleteAsset(Folder);
            _scene = EditorSceneManager.NewPreviewScene();
        }

        [TearDown]
        public void TearDown()
        {
            EditorSceneManager.ClosePreviewScene(_scene);
            foreach (var made in _made)
            {
                if (made != null) Object.DestroyImmediate(made);
            }
            _made.Clear();
            if (AssetDatabase.IsValidFolder(Folder)) AssetDatabase.DeleteAsset(Folder);
        }

        GameObject Create(string name, Transform parent = null)
        {
            var go = new GameObject(name);
            if (parent != null) go.transform.SetParent(parent, false);
            else SceneManager.MoveGameObjectToScene(go, _scene);
            return go;
        }

        Mesh Triangles(int count)
        {
            var mesh = new Mesh { vertices = new[] { Vector3.zero, Vector3.right, Vector3.up } };
            var indices = new int[count * 3];
            for (var i = 0; i < indices.Length; i++) indices[i] = i % 3;
            mesh.triangles = indices;
            _made.Add(mesh);
            return mesh;
        }

        Material MaterialOn(Shader shader)
        {
            var material = new Material(shader);
            _made.Add(material);
            return material;
        }

        GameObject SavePrefab(string name)
        {
            if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets", "BuilderSlotsTestsTemp");
            return PrefabUtility.SaveAsPrefabAsset(Create(name), Folder + "/" + name + ".prefab");
        }

        static BSContentVariants.ShaderChoice Pick(string shader, string mobileShader) =>
            new BSContentVariants.ShaderChoice { shader = shader, mobileShader = mobileShader };

        // ---- slots ----

        [Test]
        public void APrefabWithNoSetup_GoesInEverySlotItFits_ElseFullTrust()
        {
            var small = Create("Small");
            small.AddComponent<MeshFilter>().sharedMesh = Triangles(10);
            CollectionAssert.AreEqual(new[] { SafetyLevel.Safe, SafetyLevel.Balanced, SafetyLevel.FullTrust }, ObjectUploadLogic.SlotsFor(small, PlayerContentKind.Object));

            var middling = Create("Middling");
            middling.AddComponent<MeshFilter>().sharedMesh = Triangles(40000);
            CollectionAssert.AreEqual(new[] { SafetyLevel.Balanced, SafetyLevel.FullTrust }, ObjectUploadLogic.SlotsFor(middling, PlayerContentKind.Avatar));

            var heavy = Create("Heavy");
            heavy.AddComponent<MeshFilter>().sharedMesh = Triangles(90000);
            CollectionAssert.AreEqual(new[] { SafetyLevel.FullTrust }, ObjectUploadLogic.SlotsFor(heavy, PlayerContentKind.Object), "fits none: Full Trust, whose checklist says why");

            Assert.IsNull(ObjectUploadLogic.FitText(SafetyLevel.Safe, ContentSafety.FitProblem(small, PlayerContentKind.Object, SafetyLevel.Safe)));
            var tooMuch = ObjectUploadLogic.FitText(SafetyLevel.Safe, ContentSafety.FitProblem(middling, PlayerContentKind.Object, SafetyLevel.Safe));
            StringAssert.StartsWith("It has 40", tooMuch);
            StringAssert.EndsWith("so other players at Safe get a safer version instead (or none). Make it lighter, or move it to a slot that allows more.", tooMuch);

            // Over Full Trust: a row for an object. Over an avatar's own limit, the avatar rules' row says it already.
            StringAssert.EndsWith("so other players at Full Trust get a safer version instead (or none). Make it lighter.", ObjectUploadLogic.FitText(heavy, PlayerContentKind.Object, SafetyLevel.FullTrust));
            Assert.IsNull(ObjectUploadLogic.FitText(heavy, PlayerContentKind.Avatar, SafetyLevel.FullTrust));
            Assert.IsNull(ObjectUploadLogic.FitText(heavy, PlayerContentKind.Avatar, SafetyLevel.Balanced));
            var sixty = Create("Sixty");
            sixty.AddComponent<MeshFilter>().sharedMesh = Triangles(60000);
            Assert.IsNull(ObjectUploadLogic.FitText(sixty, PlayerContentKind.Avatar, SafetyLevel.FullTrust));
            StringAssert.Contains("other players at Balanced get a safer version instead", ObjectUploadLogic.FitText(sixty, PlayerContentKind.Avatar, SafetyLevel.Balanced));
        }

        [Test]
        public void EmptySlots_SayWhoFallsBack()
        {
            var balancedOnly = new[] { SafetyLevel.Balanced };
            Assert.IsNull(ObjectUploadLogic.FallbackText(SafetyLevel.Safe, new SafetyLevel[0], true), "nothing to say until a slot is filled");
            Assert.AreEqual("Players at Safe (the default on Quest) see your usual look.", ObjectUploadLogic.FallbackText(SafetyLevel.Safe, balancedOnly, true));
            StringAssert.StartsWith("Players at Safe (the default on Quest) see a placeholder", ObjectUploadLogic.FallbackText(SafetyLevel.Safe, balancedOnly, false));
            Assert.AreEqual("Players at Full Trust get your Balanced version.", ObjectUploadLogic.FallbackText(SafetyLevel.FullTrust, balancedOnly, false));
            Assert.AreEqual("Players at Balanced (the default on PC) get your Safe version.",
                ObjectUploadLogic.FallbackText(SafetyLevel.Balanced, new[] { SafetyLevel.Safe, SafetyLevel.FullTrust }, true));
        }

        [Test]
        public void EachLevel_SaysWhatOtherPlayersCopiesLose()
        {
            var radio = Create("Radio");
            radio.AddComponent<MeshFilter>().sharedMesh = Triangles(1);
            radio.AddComponent<MeshRenderer>();
            for (var i = 0; i < 3; i++) Create("Speaker " + i, radio.transform).AddComponent<AudioSource>();

            var safe = ObjectUploadLogic.TakenOff(radio, PlayerContentKind.Object, SafetyLevel.Safe);
            Assert.AreEqual(1, safe.Count, string.Join("\n", safe));
            Assert.AreEqual("Other players' copies at Safe have these taken off: AudioSource. Your own copy keeps them.", safe[0]);
            CollectionAssert.AreEqual(new[] { "It has 3 audio sources; other players' copies at Balanced keep the first 2." },
                ObjectUploadLogic.TakenOff(radio, PlayerContentKind.Object, SafetyLevel.Balanced));
            Assert.IsEmpty(ObjectUploadLogic.TakenOff(radio, PlayerContentKind.Object, SafetyLevel.FullTrust));

            // Kept by kind at Safe, but objects there have no particle systems.
            var sparkler = Create("Sparkler");
            sparkler.AddComponent<ParticleSystem>();
            CollectionAssert.AreEqual(new[] { "It has 1 particle system; other players' copies at Safe keep none." },
                ObjectUploadLogic.TakenOff(sparkler, PlayerContentKind.Object, SafetyLevel.Safe));
            var balanced = ObjectUploadLogic.TakenOff(sparkler, PlayerContentKind.Object, SafetyLevel.Balanced);
            Assert.AreEqual(1, balanced.Count, string.Join("\n", balanced));
            StringAssert.StartsWith("Its particle systems hold up to", balanced[0]);
        }

        [Test]
        public void Scripts_AreSaidToRunOnTheOwnersCopy_AndAtBalancedAndFullTrust()
        {
            var checks = ObjectUploadLogic.Checks(new string[0], new string[0], new BundleObjectRules.Summary { HasGraphs = true, Colliders = 1 }, true, false);
            Assert.AreEqual("Its scripts run on your own copy, and on other players' copies at Balanced and Full Trust.", checks.Single().Text);
            Assert.AreEqual(ObjectCheckSeverity.Info, checks.Single().Severity);
        }

        // ---- the Safe version's shaders ----

        [Test]
        public void ShadersToPick_ListsOnlyShadersThatArentBuiltIn_WithTheirMaterials()
        {
            var lit = MaterialOn(Shader.Find(UrpLit));
            var lit2 = MaterialOn(Shader.Find(UrpLit));
            var unlit = MaterialOn(Shader.Find("Universal Render Pipeline/Unlit"));
            var toon = MaterialOn(MobileShaders.AppShader(MobileShaders.Toon));
            var lamp = Create("Lamp");
            lamp.AddComponent<MeshRenderer>().sharedMaterials = new[] { lit, toon, null, lit };
            Create("Shade", lamp.transform).AddComponent<MeshRenderer>().sharedMaterials = new[] { lit2, unlit };

            var shaders = ObjectUploadLogic.ShadersToPick(lamp);

            CollectionAssert.AreEqual(new[] { UrpLit, "Universal Render Pipeline/Unlit" }, shaders.Select(shader => shader.Name).ToArray(), "BS/Mobile/Toon isn't listed");
            CollectionAssert.AreEqual(new[] { 2, 1 }, shaders.Select(shader => shader.Materials).ToArray(), "each material once");
            CollectionAssert.AreEqual(new[] { MobileShaders.PBR, MobileShaders.Unlit }, shaders.Select(shader => shader.Suggested).ToArray(), "the porting map's suggestions");
            Assert.IsEmpty(ObjectUploadLogic.ShadersToPick(null));
        }

        [Test]
        public void TheBuildWaits_ForAPickForEveryShader_AndCarriesOnlyThoseInUse()
        {
            var shaders = new List<ObjectUploadLogic.SafeShader>
            {
                new ObjectUploadLogic.SafeShader { Name = UrpLit, Materials = 2, Suggested = MobileShaders.PBR },
                new ObjectUploadLogic.SafeShader { Name = "Custom/Glow", Materials = 1, Suggested = MobileShaders.StandardLit },
            };
            var picks = new List<BSContentVariants.ShaderChoice>();
            Assert.AreEqual(2, ObjectUploadLogic.Unpicked(shaders, picks), "a suggestion isn't a pick");

            picks = ObjectUploadLogic.WithPick(picks, UrpLit, MobileShaders.Toon);
            picks = ObjectUploadLogic.WithPick(picks, "Custom/Gone", MobileShaders.Unlit);
            Assert.AreEqual(1, ObjectUploadLogic.Unpicked(shaders, picks));
            picks.Add(Pick("Custom/Glow", "Custom/Glow"));
            Assert.AreEqual(1, ObjectUploadLogic.Unpicked(shaders, picks), "only a built-in shader is a pick");
            picks = ObjectUploadLogic.WithPick(picks, "Custom/Glow", MobileShaders.MatCapLit);
            Assert.AreEqual(0, ObjectUploadLogic.Unpicked(shaders, picks));
            Assert.AreEqual(1, picks.Count(pick => pick.shader == "Custom/Glow"), "a new pick replaces the old one");
            Assert.AreEqual(MobileShaders.MatCapLit, ObjectUploadLogic.PickFor(picks, "Custom/Glow"));

            var built = ObjectUploadLogic.PicksToBuild(shaders, picks);
            CollectionAssert.AreEqual(new[] { UrpLit, "Custom/Glow" }, built.Select(pick => pick.shader).ToArray(), "not the shader the version no longer uses");
            CollectionAssert.AreEqual(new[] { MobileShaders.Toon, MobileShaders.MatCapLit }, built.Select(pick => pick.mobileShader).ToArray());

            // A shader the Safe version has taken up since: the build waits again.
            shaders.Add(new ObjectUploadLogic.SafeShader { Name = "Custom/New", Materials = 1, Suggested = MobileShaders.StandardLit });
            Assert.AreEqual(1, ObjectUploadLogic.Unpicked(shaders, picks));
            StringAssert.Contains("1 is left.", ObjectUploadLogic.ShadersSummary(3, 1));
        }

        // ---- the setup asset ----

        [Test]
        public void TheSetup_IsKeptBesideTheFirstSlotsPrefab_AndFoundFromAnyOfItsPrefabs()
        {
            var light = SavePrefab("Lamp Light");
            var full = SavePrefab("Lamp Full");
            var stranger = SavePrefab("Stranger");
            var picks = new[] { Pick(UrpLit, MobileShaders.PBR) };

            var setup = BSContentSetup.Create(null, light, full, picks);

            Assert.IsNotNull(setup);
            Assert.AreEqual(Folder + "/Lamp Light Setup.asset", AssetDatabase.GetAssetPath(setup));
            Assert.IsNull(setup.For(SafetyLevel.Safe));
            Assert.AreSame(light, setup.For(SafetyLevel.Balanced));
            Assert.AreSame(full, setup.For(SafetyLevel.FullTrust));
            Assert.AreEqual(MobileShaders.PBR, ObjectUploadLogic.PickFor(setup.SafeShaders, UrpLit));
            Assert.AreSame(setup, BSContentSetup.Find(light));
            Assert.AreSame(setup, BSContentSetup.Find(full));
            Assert.IsNull(BSContentSetup.Find(stranger));

            // One whose first slot it is wins over one that only has it.
            var other = BSContentSetup.Create(full, null, null, null);
            Assert.AreEqual(Folder + "/Lamp Full Setup.asset", AssetDatabase.GetAssetPath(other));
            Assert.AreSame(other, BSContentSetup.Find(full));
            Assert.AreSame(setup, BSContentSetup.Find(light));
            Assert.IsNull(BSContentSetup.Create(null, null, null, null), "nothing to keep");
        }

        // ---- the build's root ----

        [Test]
        public void TheBuild_HasOneRoot_WithEachDifferentPrefabOnce_AndWhichIsWhich()
        {
            var light = Create("Lamp Light");
            light.AddComponent<MeshFilter>().sharedMesh = Triangles(1);
            var full = Create("Lamp Full");
            var picks = new[] { Pick(UrpLit, MobileShaders.PBR) };

            var root = ObjectBundleBuilder.CopyVersions(light, light, full, picks, _scene);

            Assert.AreEqual("Lamp Light", root.name, "named after the first slot's prefab");
            Assert.AreEqual(_scene, root.scene);
            Assert.IsNull(root.transform.parent);
            Assert.IsTrue(root.activeSelf);
            Assert.AreEqual(2, root.transform.childCount, "the same prefab in two slots is one child");
            var variants = root.GetComponent<BSContentVariants>();
            Assert.IsNotNull(variants);
            Assert.AreSame(variants.For(SafetyLevel.Safe), variants.For(SafetyLevel.Balanced));
            Assert.AreEqual("Lamp Light", variants.For(SafetyLevel.Safe).name);
            Assert.AreEqual("Lamp Full", variants.For(SafetyLevel.FullTrust).name);
            Assert.AreNotSame(light, variants.safe, "a copy, not the prefab");
            Assert.IsNotNull(variants.safe.GetComponent<MeshFilter>());
            Assert.AreEqual(MobileShaders.PBR, variants.SafeShaderFor(UrpLit));
            Assert.IsFalse(_scene.GetRootGameObjects().Any(go => go.name == "Holder"));

            var noSafe = ObjectBundleBuilder.CopyVersions(null, null, full, picks, _scene);
            Assert.AreEqual("Lamp Full", noSafe.name);
            Assert.AreEqual(1, noSafe.transform.childCount);
            Assert.IsNull(noSafe.GetComponent<BSContentVariants>().For(SafetyLevel.Safe));
            Assert.IsEmpty(noSafe.GetComponent<BSContentVariants>().safeShaders, "no Safe version, no shader picks");
        }
    }
}
