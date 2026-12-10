using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace BS.SDKEditor.Tests
{
    /// <summary>
    /// A BSMaterial on a BS/Mobile shader: the app's own copy of the shader, the texture, tiling and normal map in the
    /// shaders' own slots (_BaseMap, _BumpMap, _BumpScale), transparency from the colour's alpha, and the keywords and
    /// render state those shaders need. The Unlit/Diffuse shaders keep their slots. Inactive objects, so Awake doesn't run.
    /// </summary>
    public class BSMaterialMobileShaderTests
    {
        const string Scheme = "mobiletexture";

        /// <summary>A texture source that answers at once with the texture the test gave it.</summary>
        sealed class ReadySource : IBSTextureSource
        {
            public Texture2D Next;
            public string Scheme => BSMaterialMobileShaderTests.Scheme;

            public Task<Texture2D> Resolve(string path, bool linear, bool mipmaps, Action<Texture2D> preview)
            {
                return Task.FromResult(Next);
            }
        }

        readonly List<Object> made = new List<Object>();
        ReadySource source;
        SynchronizationContext context;

        [SetUp]
        public void SetUp()
        {
            // With no context a finished load carries on at once, so the next line of a test sees the result.
            context = SynchronizationContext.Current;
            SynchronizationContext.SetSynchronizationContext(null);
            source = new ReadySource();
            BSMaterial.RegisterTextureSource(source);
        }

        [TearDown]
        public void TearDown()
        {
            BSMaterial.UnregisterTextureSource(Scheme);
            SynchronizationContext.SetSynchronizationContext(context);
            foreach (var item in made) Object.DestroyImmediate(item);
            made.Clear();
        }

        BSMaterial Bare(string name)
        {
            var go = new GameObject(name);
            go.SetActive(false);
            made.Add(go);
            go.AddComponent<MeshRenderer>();
            return go.AddComponent<BSMaterial>();
        }

        Texture2D Texture()
        {
            var texture = new Texture2D(1, 1);
            made.Add(texture);
            return texture;
        }

        // A new reference each time: the material cache lasts as long as the domain.
        string Reference(Texture2D texture)
        {
            source.Next = texture;
            return Scheme + ":" + Guid.NewGuid().ToString("N");
        }

        static Material Drawn(BSMaterial material) => material.GetComponent<MeshRenderer>().sharedMaterial;

        [Test]
        public void AMobileShaderName_IsTheAppsOwnCopy()
        {
            var material = Bare("lit");
            material.ShaderName = MobileShaders.StandardLit;

            Assert.IsNotNull(MobileShaders.AppShader(MobileShaders.StandardLit));
            Assert.AreSame(MobileShaders.AppShader(MobileShaders.StandardLit), Drawn(material).shader);
        }

        [Test]
        public void TheTextureAndTiling_GoInTheBaseMap()
        {
            var texture = Texture();
            var material = Bare("textured");
            material.ShaderName = MobileShaders.PBR;
            material.TextureScale = 3f;
            material.Texture = Reference(texture);

            Assert.AreSame(texture, Drawn(material).GetTexture("_BaseMap"));
            Assert.AreEqual(new Vector2(3f, 3f), Drawn(material).GetTextureScale("_BaseMap"));
        }

        [Test]
        public void TheNormalMap_GoesInTheBumpMap_WithItsKeywordAndStrength()
        {
            var normal = Texture();
            var material = Bare("bumped");
            material.ShaderName = MobileShaders.StandardLit;
            material.NormalStrength = 0.5f;
            material.NormalMap = Reference(normal);

            var drawn = Drawn(material);
            Assert.AreSame(normal, drawn.GetTexture("_BumpMap"));
            Assert.AreEqual(0.5f, drawn.GetFloat("_BumpScale"), 1e-5f);
            Assert.IsTrue(drawn.IsKeywordEnabled("_NORMALMAP"));
        }

        [Test]
        public void AColourBelowFullAlpha_DrawsTransparent()
        {
            var material = Bare("glass");
            material.ShaderName = MobileShaders.StandardLit;
            material.Color = new Vector4(1f, 1f, 1f, 0.5f);

            var drawn = Drawn(material);
            Assert.AreEqual((float)MobileShaders.RenderMode.Transparent, drawn.GetFloat("_RenderMode"));
            Assert.GreaterOrEqual(drawn.renderQueue, (int)RenderQueue.Transparent);
            Assert.AreEqual(0f, drawn.GetFloat("_ZWrite"));
        }

        [Test]
        public void AnOpaqueColour_DrawsOpaque()
        {
            var material = Bare("solid");
            material.ShaderName = MobileShaders.Toon;
            material.Color = new Vector4(0.2f, 0.4f, 0.6f, 1f);

            var drawn = Drawn(material);
            Assert.AreEqual((float)MobileShaders.RenderMode.Opaque, drawn.GetFloat("_RenderMode"));
            Assert.Less(drawn.renderQueue, (int)RenderQueue.AlphaTest);
            var tint = drawn.GetColor("_BaseColor");
            Assert.AreEqual(0.2f, tint.r, 1e-4f);
            Assert.AreEqual(0.4f, tint.g, 1e-4f);
            Assert.AreEqual(0.6f, tint.b, 1e-4f);
        }

        [Test]
        public void TheDiffuseShaders_KeepTheirOwnSlots()
        {
            var texture = Texture();
            var material = Bare("diffuse");
            material.ShaderName = "Unlit/Diffuse";
            material.Texture = Reference(texture);

            Assert.AreSame(texture, Drawn(material).GetTexture("_MainTex"));
        }
    }
}
