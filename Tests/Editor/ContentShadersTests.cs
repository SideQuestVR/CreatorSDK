using BS.Security;
using NUnit.Framework;
using UnityEngine;

namespace BS.SDKEditor.Tests
{
    /// <summary>
    /// On Quest: a shader named like ours draws with the app's own on someone else's copy (the owner's copy keeps theirs);
    /// any other shader is the app's Unlit on every copy. On PC nothing changes.
    /// </summary>
    public class ContentShadersTests
    {
        GameObject content;
        Material foreign;

        [SetUp]
        public void SetUp()
        {
            content = new GameObject("copy");
            content.SetActive(false);
            foreign = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "foreign" };
            content.AddComponent<MeshRenderer>().sharedMaterial = foreign;
            ContentShaders.ForceForTests = true;
        }

        [TearDown]
        public void TearDown()
        {
            ContentShaders.ForceForTests = false;
            if (content != null) Object.DestroyImmediate(content);
            Object.DestroyImmediate(foreign);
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
        public void AnotherPlayersCopyDrawsWithTheAppsOwnShader()
        {
            var made = ContentShaders.Apply(content, ownersCopy: false);
            try
            {
                var drawn = content.GetComponent<MeshRenderer>().sharedMaterial;
                Assert.AreNotSame(foreign, drawn, "a copy, never the bundle's material changed");
                Assert.AreSame(MobileShaders.AppShader(MobileShaders.Unlit), drawn.shader, "a shader not named like ours draws unlit, by the app's own reference");
                Assert.AreEqual("Universal Render Pipeline/Lit", foreign.shader.name, "the original is left alone");
            }
            finally
            {
                foreach (var material in made) Object.DestroyImmediate(material);
            }
        }

        [Test]
        public void TheOwnersCopyDrawsUnknownShadersUnlitToo()
        {
            var made = ContentShaders.Apply(content, ownersCopy: true);
            try
            {
                Assert.AreSame(MobileShaders.AppShader(MobileShaders.Unlit), content.GetComponent<MeshRenderer>().sharedMaterial.shader);
            }
            finally
            {
                foreach (var material in made) Object.DestroyImmediate(material);
            }
        }

        [Test]
        public void AShaderNamedLikeOursIsTheOwnersOwnOnTheirCopy_AndOursOnAnyOther()
        {
            // A material on one of our shaders stands in for a bundle's own shader of that name.
            var named = new Material(MobileShaders.AppShader(MobileShaders.Toon)) { name = "toon" };
            content.GetComponent<MeshRenderer>().sharedMaterial = named;
            try
            {
                Assert.IsEmpty(ContentShaders.Apply(content, ownersCopy: true), "the owner keeps it");
                Assert.AreSame(named, content.GetComponent<MeshRenderer>().sharedMaterial);
                var made = ContentShaders.Apply(content, ownersCopy: false);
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
        public void OnPcNothingChanges()
        {
            ContentShaders.ForceForTests = false;
            Assert.IsEmpty(ContentShaders.Apply(content, ownersCopy: false));
            Assert.AreSame(foreign, content.GetComponent<MeshRenderer>().sharedMaterial);
        }

        [Test]
        public void EveryMobileShaderIsTheAppsOwn()
        {
            foreach (var name in MobileShaders.Names) Assert.IsNotNull(MobileShaders.AppShader(name), name);
            Assert.IsNull(MobileShaders.AppShader("Universal Render Pipeline/Lit"), "the set holds only ours");
        }
    }
}
