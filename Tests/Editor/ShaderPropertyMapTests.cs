using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BS.SDKEditor.Tests
{
    /// <summary>
    /// BSMaterial's shaderProperties: only what the BS/Mobile shader declares, Range clamped, toggles 0/1, Enum values
    /// only, the blend/depth properties refused, the hidden render mode, cull and queue offset taken, nonsense ignored.
    /// </summary>
    public class ShaderPropertyMapTests
    {
        readonly List<Object> made = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            foreach (var item in made) Object.DestroyImmediate(item);
            made.Clear();
        }

        static Shader Toon => MobileShaders.AppShader(MobileShaders.Toon);

        static Dictionary<string, ShaderPropertyMap.Entry> Read(string json, Shader shader) =>
            ShaderPropertyMap.Read(json, shader).ToDictionary(e => e.Name);

        BSMaterial Bare(string name)
        {
            var go = new GameObject(name);
            go.SetActive(false);
            made.Add(go);
            go.AddComponent<MeshRenderer>();
            return go.AddComponent<BSMaterial>();
        }

        static Material Drawn(BSMaterial material) => material.GetComponent<MeshRenderer>().sharedMaterial;

        [Test]
        public void ARange_IsClamped_AndAToggle_IsZeroOrOne()
        {
            var entries = Read("{\"_ShadowBorder\":3,\"_RimPower\":-2,\"_EnableRimLighting\":0.7,\"_MatcapEnable\":false}", Toon);

            Assert.AreEqual(1f, entries["_ShadowBorder"].Float);
            Assert.AreEqual(0f, entries["_RimPower"].Float);
            Assert.AreEqual(1f, entries["_EnableRimLighting"].Float);
            Assert.AreEqual(0f, entries["_MatcapEnable"].Float);
        }

        [Test]
        public void AnEnum_TakesOnlyItsValues()
        {
            Assert.AreEqual(5f, Read("{\"_LightingMode\":5}", Toon)["_LightingMode"].Float);
            Assert.IsFalse(Read("{\"_LightingMode\":3}", Toon).ContainsKey("_LightingMode"));
        }

        [Test]
        public void BlendAndDepth_AreRefused_RenderModeCullAndQueueOffset_AreTaken()
        {
            var entries = Read("{\"_SrcBlend\":0,\"_DstBlend\":1,\"_ZWrite\":0,\"_AlphaToMask\":1,\"_RenderMode\":9,\"_Cull\":0,\"_QueueOffset\":400}", Toon);

            Assert.IsFalse(entries.ContainsKey("_SrcBlend"));
            Assert.IsFalse(entries.ContainsKey("_DstBlend"));
            Assert.IsFalse(entries.ContainsKey("_ZWrite"));
            Assert.IsFalse(entries.ContainsKey("_AlphaToMask"));
            Assert.AreEqual(4f, entries["_RenderMode"].Float);
            Assert.AreEqual(0f, entries["_Cull"].Float);
            Assert.AreEqual(50f, entries["_QueueOffset"].Float);
        }

        [Test]
        public void TheFieldsOwnProperties_AndUndeclaredNames_AreSkipped()
        {
            var entries = Read("{\"_BaseColor\":[1,0,0,1],\"_BaseMap\":\"x\",\"_BumpScale\":2,\"_Nope\":1,\"_Smoothness\":0.5}", Toon);

            Assert.AreEqual(0, entries.Count);
        }

        [Test]
        public void Colours_AreClamped_AndHdrMayGoAboveOne()
        {
            var entries = Read("{\"_ShadowColor\":[2,-1,0.5],\"_EmissionColor\":[4,0,0,1]}", Toon);

            Assert.AreEqual(new Vector4(1f, 0f, 0.5f, 1f), entries["_ShadowColor"].Vector);
            Assert.AreEqual(4f, entries["_EmissionColor"].Vector.x);
        }

        [Test]
        public void WrongTypes_AndBrokenText_AreIgnored()
        {
            Assert.AreEqual(0, Read("{\"_ShadowBorder\":\"high\",\"_ShadowColor\":1,\"_Matcap\":3}", Toon).Count);
            Assert.AreEqual(0, Read("{not json", Toon).Count);
            Assert.AreEqual(0, Read("[1,2,3]", Toon).Count);
            Assert.AreEqual(0, Read("{\"_ShadowBorder\":{\"a\":{\"b\":[1]}}}", Toon).Count);
            Assert.AreEqual(0, Read(null, Toon).Count);
            Assert.AreEqual(0, Read("{\"_ShadowBorder\":1}", null).Count);
            Assert.AreEqual(0, Read("{\"_ShadowBorder\":1e400}", Toon).Count);
            Assert.AreEqual(0, Read("{\"_ShadowBorder\":1000000000000000000000000}", Toon).Count);
            Assert.AreEqual(0, Read("{\"_ShadowColor\":[1000000000000000000000000,0,0]}", Toon).Count);
            Assert.AreEqual(1, Read("{\"_ShadowBorder\":100000000000000000000000000,\"_RimPower\":2}", Toon).Count);
        }

        [Test]
        public void ATexture_IsTaken_MasksAsLinear()
        {
            var entries = Read("{\"_Matcap\":\"cc0:a\",\"_MatcapMask\":\"cc0:b\"}", Toon);

            Assert.AreEqual("cc0:a", entries["_Matcap"].Texture);
            Assert.IsFalse(entries["_Matcap"].Linear);
            Assert.IsTrue(entries["_MatcapMask"].Linear);
        }

        [Test]
        public void ABSMaterial_WritesItsSettings_AndARenderModeThere_Wins()
        {
            var material = Bare("toon");
            material.ShaderName = MobileShaders.Toon;
            material.ShaderProperties = "{\"_ShadowBorder\":0.25,\"_RenderMode\":1,\"_ShadowColor\":[0,0,1,1]}";

            var drawn = Drawn(material);
            Assert.AreEqual(0.25f, drawn.GetFloat("_ShadowBorder"), 1e-5f);
            Assert.AreEqual(1f, drawn.GetFloat("_RenderMode"));
            Assert.IsTrue(drawn.IsKeywordEnabled("_ALPHATEST_ON"));
            Assert.AreEqual(1f, drawn.GetColor("_ShadowColor").b, 1e-5f);
        }

        [Test]
        public void TheSettings_AreKept_ThroughAShaderWithoutThem()
        {
            var material = Bare("switch");
            material.ShaderProperties = "{\"_ShadowBorder\":0.25}";
            material.ShaderName = MobileShaders.Unlit;
            Assert.IsFalse(Drawn(material).HasProperty("_ShadowBorder"));

            material.ShaderName = MobileShaders.Toon;
            Assert.AreEqual(0.25f, Drawn(material).GetFloat("_ShadowBorder"), 1e-5f);
        }

        [Test]
        public void DifferentSettings_DrawWithDifferentMaterials()
        {
            var first = Bare("first");
            first.ShaderName = MobileShaders.Toon;
            first.ShaderProperties = "{\"_ShadowBorder\":0.2}";
            var second = Bare("second");
            second.ShaderName = MobileShaders.Toon;
            second.ShaderProperties = "{\"_ShadowBorder\":0.8}";

            Assert.AreNotSame(Drawn(first), Drawn(second));
        }
    }
}
