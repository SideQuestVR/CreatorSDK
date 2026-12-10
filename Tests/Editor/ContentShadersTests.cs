using BS.Security;
using NUnit.Framework;
using UnityEngine;

namespace BS.SDKEditor.Tests
{
    /// <summary>
    /// The same on PC and Quest: another player's copy at Safe draws with the 15 built-in shaders (the creator's choices, else
    /// the porting map); at Balanced and Full Trust, and on the owner's own copy, every shader stays as built.
    /// </summary>
    public class ContentShadersTests
    {
        GameObject content;
        Material foreign;
        Texture2D texture;

        [SetUp]
        public void SetUp()
        {
            content = new GameObject("copy");
            content.SetActive(false);
            texture = new Texture2D(2, 2) { name = "albedo" };
            foreign = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "foreign" };
            foreign.SetTexture("_BaseMap", texture);
            content.AddComponent<MeshRenderer>().sharedMaterial = foreign;
        }

        [TearDown]
        public void TearDown()
        {
            if (content != null) Object.DestroyImmediate(content);
            Object.DestroyImmediate(foreign);
            Object.DestroyImmediate(texture);
        }

        [Test]
        public void ACopyDestroyedBeforeItWokeLosesItsMaterialsAtTheSweep()
        {
            ContentMaterials.Apply(content, ownersCopy: false);
            var made = content.GetComponent<MeshRenderer>().sharedMaterial;
            Assert.AreNotSame(foreign, made, "a copy was made");
            var tracked = ContentMaterials.Tracked;
            // It never woke, so Unity never calls its OnDestroy.
            Object.DestroyImmediate(content);
            content = null;
            Assert.IsTrue(made != null, "kept until the sweep");
            ContentMaterials.Sweep();
            Assert.IsTrue(made == null, "destroyed by the sweep");
            Assert.AreEqual(tracked - 1, ContentMaterials.Tracked);
        }

        [Test]
        public void ASafeCopyDrawsUrpLitWithTheAppsPbrAndKeepsItsTexture()
        {
            var made = ContentShaders.Apply(content, ownersCopy: false, SafetyLevel.Safe);
            try
            {
                var drawn = content.GetComponent<MeshRenderer>().sharedMaterial;
                Assert.AreNotSame(foreign, drawn, "a copy, never the bundle's material changed");
                Assert.AreSame(MobileShaders.AppShader(MobileShaders.PBR), drawn.shader, "the porting map's match, by the app's own reference");
                Assert.AreSame(texture, drawn.GetTexture("_BaseMap"), "its texture carried over");
                Assert.AreEqual("Universal Render Pipeline/Lit", foreign.shader.name, "the original is left alone");
            }
            finally
            {
                foreach (var material in made) Object.DestroyImmediate(material);
            }
        }

        [Test]
        public void TheCreatorsChoiceWinsOverThePortingMap()
        {
            var choices = content.AddComponent<BSContentVariants>();
            choices.safeShaders = new[] { new BSContentVariants.ShaderChoice { shader = "Universal Render Pipeline/Lit", mobileShader = MobileShaders.Toon } };
            var made = ContentShaders.Apply(content, ownersCopy: false, SafetyLevel.Safe, choices);
            try
            {
                Assert.AreSame(MobileShaders.AppShader(MobileShaders.Toon), content.GetComponent<MeshRenderer>().sharedMaterial.shader);
            }
            finally
            {
                foreach (var material in made) Object.DestroyImmediate(material);
            }
        }

        [Test]
        public void BalancedAndFullTrustCopiesKeepTheirShaders()
        {
            Assert.IsEmpty(ContentShaders.Apply(content, ownersCopy: false, SafetyLevel.Balanced));
            Assert.IsEmpty(ContentShaders.Apply(content, ownersCopy: false, SafetyLevel.FullTrust));
            Assert.AreSame(foreign, content.GetComponent<MeshRenderer>().sharedMaterial);
        }

        [Test]
        public void TheOwnersCopyKeepsEveryShader()
        {
            Assert.IsEmpty(ContentShaders.Apply(content, ownersCopy: true, SafetyLevel.Safe));
            Assert.AreSame(foreign, content.GetComponent<MeshRenderer>().sharedMaterial);
        }

        [Test]
        public void AShaderNamedLikeOursIsTheOwnersOwnOnTheirCopy_AndOursOnASafeOne()
        {
            // A material on one of our shaders stands in for a bundle's own shader of that name.
            var named = new Material(MobileShaders.AppShader(MobileShaders.Toon)) { name = "toon" };
            content.GetComponent<MeshRenderer>().sharedMaterial = named;
            try
            {
                Assert.IsEmpty(ContentShaders.Apply(content, ownersCopy: true), "the owner keeps it");
                Assert.AreSame(named, content.GetComponent<MeshRenderer>().sharedMaterial);
                var made = ContentShaders.Apply(content, ownersCopy: false, SafetyLevel.Safe);
                try
                {
                    var drawn = content.GetComponent<MeshRenderer>().sharedMaterial;
                    Assert.AreNotSame(named, drawn);
                    Assert.AreSame(MobileShaders.AppShader(MobileShaders.Toon), drawn.shader, "the app's own of that name");
                }
                finally
                {
                    foreach (var material in made) Object.DestroyImmediate(material);
                }
            }
            finally
            {
                Object.DestroyImmediate(named);
            }
        }

        [Test]
        public void AnUnknownShaderGoesToStandardLitWithItsFirstColourTexture()
        {
            Assert.IsTrue(MobileShaders.IsUnknownShader("My Graphs/Glow"));
            Assert.IsFalse(MobileShaders.IsUnknownShader("Universal Render Pipeline/Lit"));
            // Unity's 6-sided skybox stands in for a hand-written shader: the porting map doesn't know it, and its textures
            // aren't named _BaseMap or _MainTex.
            var odd = new Material(Shader.Find("Skybox/6 Sided")) { name = "odd" };
            odd.SetTexture("_FrontTex", texture);
            content.GetComponent<MeshRenderer>().sharedMaterial = odd;
            var made = ContentShaders.Apply(content, ownersCopy: false, SafetyLevel.Safe);
            try
            {
                var drawn = content.GetComponent<MeshRenderer>().sharedMaterial;
                Assert.AreSame(MobileShaders.AppShader(MobileShaders.StandardLit), drawn.shader);
                Assert.AreSame(texture, drawn.GetTexture("_BaseMap"), "the first colour texture, not white");
            }
            finally
            {
                foreach (var material in made) Object.DestroyImmediate(material);
                Object.DestroyImmediate(odd);
            }
        }

        [Test]
        public void EveryMobileShaderIsTheAppsOwn()
        {
            Assert.AreEqual(15, MobileShaders.Names.Count, "the 15 built-in shaders");
            foreach (var name in MobileShaders.Names) Assert.IsNotNull(MobileShaders.AppShader(name), name);
            Assert.IsNull(MobileShaders.AppShader("Universal Render Pipeline/Lit"), "the set holds only ours");
        }
    }
}
