using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace BS.SDKEditor.Tests
{
    /// <summary>
    /// BSMaterial on the BS/Mobile shaders: the app's own copy of the shader, the fixed fields (texture, tiling, colour,
    /// side, normal map and its strength) on the names those shaders use, see-through from the colour's alpha, and the
    /// shader's other properties from the shaderProperties map. A material on any other shader gets the names it always
    /// got. Inactive objects, so Awake doesn't run.
    /// </summary>
    public class BSMaterialMobileShaderTests
    {
        const string Scheme = "heldmobiletexture";

        /// <summary>A texture source whose loads finish when the test says so.</summary>
        sealed class HeldSource : IBSTextureSource
        {
            public readonly List<(string path, bool linear, TaskCompletionSource<Texture2D> load)> Requests =
                new List<(string, bool, TaskCompletionSource<Texture2D>)>();

            public string Scheme => BSMaterialMobileShaderTests.Scheme;

            public Task<Texture2D> Resolve(string path, bool linear, bool mipmaps, Action<Texture2D> preview)
            {
                var request = new TaskCompletionSource<Texture2D>();
                Requests.Add((path, linear, request));
                return request.Task;
            }
        }

        readonly List<Object> made = new List<Object>();
        HeldSource source;
        SynchronizationContext context;

        [SetUp]
        public void SetUp()
        {
            // With no context a finished load carries on where it finishes, so the next line of a test sees the result.
            context = SynchronizationContext.Current;
            SynchronizationContext.SetSynchronizationContext(null);
            source = new HeldSource();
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

        /// <summary>A BSMaterial with every field set before it builds its material once, as a world's load does.</summary>
        Material Build(string shader, Action<BSMaterial> set = null)
        {
            var go = new GameObject("material");
            go.SetActive(false);
            made.Add(go);
            go.AddComponent<MeshRenderer>();
            var material = go.AddComponent<BSMaterial>();
            if (shader != null) material.shaderName = shader;
            // The material cache lasts as long as the domain: a look of its own for every test.
            material.cacheBust = Guid.NewGuid().ToString("N");
            set?.Invoke(material);
            material.ReSetup();
            var drawn = go.GetComponent<MeshRenderer>().sharedMaterial;
            Assert.IsNotNull(drawn);
            return drawn;
        }

        Texture2D Texture()
        {
            var texture = new Texture2D(1, 1);
            made.Add(texture);
            return texture;
        }

        static string Reference(string name) => Scheme + ":" + name;

        // A colour comes back through the material's colour space, so not to the last bit.
        static void AssertColour(Color expected, Color actual, string message = null)
        {
            for (var i = 0; i < 4; i++) Assert.AreEqual(expected[i], actual[i], 0.002f, message);
        }

        void Arrive(string name, Texture2D texture)
        {
            var request = source.Requests.Find(r => r.path == name);
            Assert.IsNotNull(request.load, "nothing asked for " + name);
            request.load.SetResult(texture);
        }

        // ------------------------------------------------------------------ which shader

        [Test]
        public void AMobileNameGetsTheAppsCopy([ValueSource(typeof(MobileShaders), nameof(MobileShaders.Names))] string name)
        {
            Assert.AreSame(MobileShaders.AppShader(name), Build(name).shader);
        }

        [Test]
        public void WithNoShaderNamedItIsStillUnlitDiffuse()
        {
            Assert.AreEqual("Unlit/Diffuse", Build(null).shader.name);
        }

        // ------------------------------------------------------------------ the fixed fields

        [Test]
        public void OnAnotherShaderTheFixedFieldsKeepTheirOldNames()
        {
            var picture = Texture();
            var material = Build("Unlit/Diffuse", m =>
            {
                m.texture = Reference("old-main");
                m.color = new Vector4(0.2f, 0.4f, 0.6f, 1f);
                m.side = MaterialSide.Back;
                m.textureScale = 3f;
                m.normalStrength = 0.5f;
                m.normalMap = Reference("old-normal");
            });
            Arrive("old-main", picture);

            Assert.AreSame(picture, material.GetTexture("_MainTex"));
            Assert.AreEqual(new Vector2(3f, 3f), material.GetTextureScale("_MainTex"));
            AssertColour(new Color(0.2f, 0.4f, 0.6f, 1f), material.GetColor("_Color"));
            Assert.AreEqual(1f, material.GetFloat("_Cull"));
            Assert.AreEqual(0.5f, material.GetFloat("_NormalStrength"));
            Assert.IsTrue(material.IsKeywordEnabled("_BS_NORMALMAP"));
            Assert.AreEqual((int)RenderQueue.Geometry, material.renderQueue);
        }

        [Test]
        public void OnAMobileShaderTheFixedFieldsLandOnItsNames()
        {
            var picture = Texture();
            var bumps = Texture();
            var material = Build(MobileShaders.StandardLit, m =>
            {
                m.texture = Reference("main");
                m.color = new Vector4(0.2f, 0.4f, 0.6f, 1f);
                m.side = MaterialSide.Double;
                m.textureScale = 3f;
                m.normalStrength = 0.5f;
                m.normalMap = Reference("normal");
            });

            Assert.IsFalse(material.IsKeywordEnabled("_NORMALMAP"), "no normal map has arrived yet");
            Arrive("normal", bumps);
            Arrive("main", picture);

            Assert.AreSame(picture, material.GetTexture("_BaseMap"));
            Assert.AreEqual(new Vector2(3f, 3f), material.GetTextureScale("_BaseMap"));
            AssertColour(new Color(0.2f, 0.4f, 0.6f, 1f), material.GetColor("_BaseColor"));
            Assert.AreEqual(0f, material.GetFloat("_Cull"));
            Assert.AreSame(bumps, material.GetTexture("_BumpMap"));
            Assert.AreEqual(0.5f, material.GetFloat("_BumpScale"));
            Assert.IsTrue(material.IsKeywordEnabled("_NORMALMAP"));
            Assert.IsTrue(source.Requests.Find(r => r.path == "normal").linear, "a normal map is read as data");
            Assert.IsFalse(source.Requests.Find(r => r.path == "main").linear);
        }

        [TestCase(MaterialSide.Front, 2f)]
        [TestCase(MaterialSide.Back, 1f)]
        [TestCase(MaterialSide.Double, 0f)]
        public void SideSetsTheCull(MaterialSide side, float cull)
        {
            Assert.AreEqual(cull, Build(MobileShaders.Diffuse, m => m.side = side).GetFloat("_Cull"));
        }

        // ------------------------------------------------------------------ see-through

        [Test]
        public void AnOpaqueColourDrawsOpaque()
        {
            var material = Build(MobileShaders.Diffuse, m => m.color = new Vector4(1f, 0f, 0f, 1f));

            Assert.AreEqual((float)MobileShaders.RenderMode.Opaque, material.GetFloat("_RenderMode"));
            Assert.AreEqual((int)RenderQueue.Geometry, material.renderQueue);
            Assert.AreEqual(1f, material.GetFloat("_ZWrite"));
        }

        [Test]
        public void ASeeThroughColourDrawsSeeThrough([ValueSource(nameof(SurfaceShaders))] string name)
        {
            var material = Build(name, m => m.color = new Vector4(1f, 0f, 0f, 0.4f));

            Assert.AreEqual((float)MobileShaders.RenderMode.Transparent, material.GetFloat("_RenderMode"));
            Assert.AreEqual((int)RenderQueue.Transparent, material.renderQueue);
            Assert.AreEqual(0f, material.GetFloat("_ZWrite"));
            Assert.AreEqual((float)BlendMode.OneMinusSrcAlpha, material.GetFloat("_DstBlend"));
            Assert.AreEqual(0.4f, material.GetColor("_BaseColor").a, 0.0001f);
        }

        static IEnumerable<string> SurfaceShaders()
        {
            foreach (var name in MobileShaders.Names)
            {
                if (!name.StartsWith("BS/Mobile/Particles/", StringComparison.Ordinal)) yield return name;
            }
        }

        [Test]
        public void AGivenBlendModeWinsOverTheColour()
        {
            var cutout = Build(MobileShaders.Diffuse, m => m.shaderProperties = "{\"_RenderMode\": 1}");
            Assert.AreEqual((int)RenderQueue.AlphaTest, cutout.renderQueue);
            Assert.IsTrue(cutout.IsKeywordEnabled("_ALPHATEST_ON"));

            var solid = Build(MobileShaders.Diffuse, m =>
            {
                m.color = new Vector4(1f, 1f, 1f, 0.4f);
                m.shaderProperties = "{\"_RenderMode\": 0}";
            });
            Assert.AreEqual((int)RenderQueue.Geometry, solid.renderQueue);
        }

        // ------------------------------------------------------------------ the shader's own properties

        [Test]
        public void ShaderPropertiesAreWrittenByTheirDeclaredKind()
        {
            var glow = Texture();
            var material = Build(MobileShaders.PBR, m => m.shaderProperties =
                "{\"_Smoothness\": 0.25, \"_Metallic\": 5, \"_SpecularHighlights\": false, \"_BumpMap\": \"" + Reference("stolen") + "\"," +
                " \"_EmissionColor\": [1, 0.5, 0, 1], \"_EmissionMap\": \"" + Reference("glow") + "\"," +
                " \"_NotThere\": 1, \"_ZWrite\": 0, \"_BaseColor\": [0, 0, 0, 1], \"_Cutoff\": \"half\"}");
            Arrive("glow", glow);

            Assert.AreEqual(0.25f, material.GetFloat("_Smoothness"));
            Assert.AreEqual(1f, material.GetFloat("_Metallic"), "a Range is held to its limits");
            Assert.AreEqual(0f, material.GetFloat("_SpecularHighlights"));
            AssertColour(new Color(1f, 0.5f, 0f, 1f), material.GetColor("_EmissionColor"));
            Assert.IsTrue(material.IsKeywordEnabled("_EMISSION"));
            Assert.AreSame(glow, material.GetTexture("_EmissionMap"));
            Assert.AreEqual(1f, material.GetFloat("_ZWrite"), "render state is never taken from the map");
            AssertColour(Color.white, material.GetColor("_BaseColor"), "the colour field has the base colour");
            Assert.AreEqual(0.5f, material.GetFloat("_Cutoff"), "a value of the wrong kind is left out");
            Assert.IsNull(material.GetTexture("_BumpMap"), "the normal map field has the normal map");
            Assert.IsNull(source.Requests.Find(r => r.path == "stolen").load);
        }

        [Test]
        public void AnotherShaderTakesItsOwnPropertiesToo()
        {
            var material = Build("Unlit/Diffuse", m => m.shaderProperties = "{\"_SpecStrength\": 1.5, \"_AOStrength\": 7, \"_Color\": [0, 0, 0, 1]}");

            Assert.AreEqual(1.5f, material.GetFloat("_SpecStrength"));
            Assert.AreEqual(1f, material.GetFloat("_AOStrength"));
            Assert.AreEqual(Color.white, material.GetColor("_Color"));
        }

        [Test]
        public void ScrollAndWindAreTakenAndTheShadowSwaysWithTheWind()
        {
            var still = Build(MobileShaders.Diffuse, m => m.shaderProperties = "{\"_ScrollSpeed\": [0.5, -0.25]}");
            Assert.AreEqual(new Vector4(0.5f, -0.25f, 0f, 0f), still.GetVector("_ScrollSpeed"));
            Assert.IsFalse(still.IsKeywordEnabled("_WIND_ON"));

            var swaying = Build(MobileShaders.Diffuse, m => m.shaderProperties = "{\"_WindStrength\": 4, \"_WindSpeed\": 2, \"_WindMask\": 1}");
            Assert.AreEqual(1f, swaying.GetFloat("_WindStrength"), "a Range is held to its limits");
            Assert.AreEqual(2f, swaying.GetFloat("_WindSpeed"));
            Assert.AreEqual(1f, swaying.GetFloat("_WindMask"));
            Assert.IsTrue(swaying.IsKeywordEnabled("_WIND_ON"), "the shadow pass sways only under this keyword");
        }

        [TestCase("not json")]
        [TestCase("[1, 2, 3]")]
        [TestCase("{\"_Smoothness\": {\"x\": 1}, \"_Metallic\": [1], \"_EmissionColor\": [1, 2], \"_BaseMap\": 4, \"_EmissionMap\": 7}")]
        [TestCase("{\"_Smoothness\": NaN, \"_Metallic\": null, \"_EmissionColor\": [1, \"a\", 0]}")]
        public void TextThatIsNotAMapOfValuesChangesNothing(string text)
        {
            var plain = Build(MobileShaders.PBR);
            Material material = null;
            Assert.DoesNotThrow(() => material = Build(MobileShaders.PBR, m => m.shaderProperties = text));

            Assert.AreEqual(plain.GetFloat("_Smoothness"), material.GetFloat("_Smoothness"));
            Assert.AreEqual(plain.GetFloat("_Metallic"), material.GetFloat("_Metallic"));
            AssertColour(plain.GetColor("_EmissionColor"), material.GetColor("_EmissionColor"));
            Assert.IsFalse(material.IsKeywordEnabled("_EMISSION"));
            Assert.AreEqual(0, source.Requests.Count);
        }

        [Test]
        public void AVeryLongMapIsLeftOut()
        {
            var text = "{\"_Smoothness\": 0.1, \"pad\": \"" + new string('x', BSMaterial.MaxShaderPropertiesLength) + "\"}";
            BSMaterial held = null;
            var material = Build(MobileShaders.PBR, m =>
            {
                held = m;
                m.shaderProperties = text;
            });
            Assert.AreEqual(Build(MobileShaders.PBR).GetFloat("_Smoothness"), material.GetFloat("_Smoothness"));
            Assert.AreEqual("", held.shaderProperties, "nor kept: it would ride in every cache key");
        }

        [Test]
        public void RenderStateIsNeverTakenOnAnyShader()
        {
            const string unlit = "Universal Render Pipeline/Unlit";
            var material = Build(unlit, m => m.shaderProperties =
                "{\"_ZWrite\": 0, \"_SrcBlend\": 5, \"_DstBlend\": 10, \"_Cutoff\": 0.25}");

            Assert.AreEqual(unlit, material.shader.name);
            var untouched = new Material(material.shader);
            made.Add(untouched);
            Assert.AreEqual(untouched.GetFloat("_ZWrite"), material.GetFloat("_ZWrite"));
            Assert.AreEqual(untouched.GetFloat("_SrcBlend"), material.GetFloat("_SrcBlend"));
            Assert.AreEqual(untouched.GetFloat("_DstBlend"), material.GetFloat("_DstBlend"));
            Assert.AreEqual(0.25f, material.GetFloat("_Cutoff"), "its other values are taken");
        }

        // ------------------------------------------------------------------ light baking

        [Test]
        public void TheBakeSurfaceSaysWhatABakerNeeds()
        {
            var picture = Texture();
            var material = Build(MobileShaders.StandardLit, m =>
            {
                m.texture = Reference("bake-main");
                m.color = new Vector4(0.5f, 0.25f, 1f, 1f);
                m.side = MaterialSide.Double;
                m.textureScale = 2f;
                m.shaderProperties = "{\"_RenderMode\": 1, \"_Cutoff\": 0.3, \"_EmissionColor\": [2, 1, 0, 1]}";
            });
            Arrive("bake-main", picture);

            Assert.IsTrue(MobileShaders.TryGetBakeSurface(material, out var surface));
            Assert.AreSame(picture, surface.BaseMap);
            Assert.AreEqual(new Vector4(2f, 2f, 0f, 0f), surface.BaseMapST);
            AssertColour(new Color(0.5f, 0.25f, 1f, 1f).linear, surface.BaseColor, "linear, for light");
            Assert.IsTrue(surface.DoubleSided);
            Assert.IsTrue(material.doubleSidedGI, "and a bake in Unity is told the same");
            Assert.IsFalse(surface.VertexColor);
            Assert.AreEqual(MobileShaders.RenderMode.Cutout, surface.Mode);
            Assert.AreEqual(0.3f, surface.Cutoff, 0.0001f);
            Assert.AreEqual(CullMode.Off, surface.Cull);
            AssertColour(new Color(2f, 1f, 0f, 1f), surface.Emission);
            Assert.IsTrue(surface.Lit);
            Assert.IsFalse(surface.Wind);
            Assert.IsFalse(surface.Scrolls);
            Assert.IsTrue(surface.ReceivesLightmap, "solid, still and on a shader that reads a lightmap");
        }

        [Test]
        public void TheBakeSurfaceSaysWhatCannotShowALightmap()
        {
            Assert.IsTrue(MobileShaders.TryGetBakeSurface(Build(MobileShaders.Unlit), out var unlit));
            Assert.IsFalse(unlit.Lit);
            Assert.IsFalse(unlit.ReceivesLightmap);

            Assert.IsTrue(MobileShaders.TryGetBakeSurface(
                Build(MobileShaders.Diffuse, m => m.shaderProperties = "{\"_WindStrength\": 0.2, \"_ScrollSpeed\": [0, 1]}"), out var swaying));
            Assert.IsTrue(swaying.Wind);
            Assert.IsTrue(swaying.Scrolls);
            Assert.IsTrue(swaying.VertexColor, "Diffuse tints by vertex colour unless told not to");
            Assert.IsFalse(swaying.ReceivesLightmap);

            Assert.IsTrue(MobileShaders.TryGetBakeSurface(
                Build(MobileShaders.Diffuse, m => m.color = new Vector4(1f, 1f, 1f, 0.5f)), out var glass));
            Assert.AreEqual(MobileShaders.RenderMode.Transparent, glass.Mode);
            Assert.IsFalse(glass.ReceivesLightmap);

            Assert.IsTrue(MobileShaders.TryGetBakeSurface(Build(MobileShaders.Diffuse), out var wall));
            Assert.AreEqual(MobileShaders.RenderMode.Opaque, wall.Mode);
            Assert.AreEqual(CullMode.Back, wall.Cull);
            Assert.IsTrue(wall.ReceivesLightmap);

            Assert.IsTrue(MobileShaders.TryGetBakeSurface(Build(MobileShaders.ParticlesAdditive), out var sparks));
            Assert.AreEqual(MobileShaders.RenderMode.Additive, sparks.Mode);
            Assert.IsFalse(sparks.Lit);
            Assert.IsFalse(sparks.ReceivesLightmap);

            Assert.IsFalse(MobileShaders.TryGetBakeSurface(Build("Unlit/Diffuse"), out _), "not a BS/Mobile material");
            Assert.IsFalse(MobileShaders.TryGetBakeSurface(null, out _));
        }

        // ------------------------------------------------------------------ assets

        static readonly FieldInfo RegistryInstance = typeof(BSAssetRegistry).GetField("_instance", BindingFlags.Static | BindingFlags.NonPublic);

        [Test]
        public void ASlotThatGoesAwayLetsItsAssetGo()
        {
            // Instance would make its own, which DontDestroyOnLoad refuses in Edit Mode.
            var registryObject = new GameObject("BSAssetRegistry");
            registryObject.SetActive(false);
            made.Add(registryObject);
            var registry = registryObject.AddComponent<BSAssetRegistry>();
            var before = RegistryInstance.GetValue(null);
            RegistryInstance.SetValue(null, registry);
            try
            {
                var picture = Texture();
                var pictureId = registry.RegisterAsset(picture, AssetType.Texture2D);
                var glowId = registry.RegisterAsset(Texture(), AssetType.Texture2D);

                var go = new GameObject("following");
                go.SetActive(false);
                made.Add(go);
                var renderer = go.AddComponent<MeshRenderer>();
                var material = go.AddComponent<BSMaterial>();
                material.cacheBust = Guid.NewGuid().ToString("N");
                material.shaderProperties = "{\"_EmissionMap\": \"" + glowId + "\"}";
                material.Texture = pictureId;
                Assert.AreSame(picture, renderer.sharedMaterial.GetTexture("_MainTex"));
                Assert.AreEqual(1, registry.GetReferenceCount(pictureId));

                material.ShaderName = MobileShaders.StandardLit;
                Assert.AreSame(picture, renderer.sharedMaterial.GetTexture("_BaseMap"));
                Assert.AreEqual(1, registry.GetReferenceCount(pictureId), "the old shader's slot no longer holds it");
                Assert.AreEqual(1, registry.GetReferenceCount(glowId));

                material.ShaderProperties = "";
                Assert.AreEqual(0, registry.GetReferenceCount(glowId), "a slot taken out of the map lets go");
                Assert.AreEqual(1, registry.GetReferenceCount(pictureId));
            }
            finally
            {
                RegistryInstance.SetValue(null, before);
            }
        }

        [Test]
        public void ColoursAndVectorsAreHeldInBounds()
        {
            var shader = MobileShaders.AppShader(MobileShaders.Toon);
            var values = BSMaterial.ParseShaderProperties("{\"_EmissionColor\": [1000, -1, 0.5], \"_ShadowBorder\": -3, \"_LightingMode\": 5}", shader);

            Assert.AreEqual(3, values.Count);
            Assert.AreEqual(ShaderPropertyType.Color, values[0].Type);
            Assert.AreEqual(new Vector4(64f, 0f, 0.5f, 1f), values[0].Value);
            Assert.AreEqual(0f, values[1].Value.x);
            Assert.AreEqual(5f, values[2].Value.x);
        }

        [Test]
        public void TheSameValuesShareOneMaterial()
        {
            var bust = Guid.NewGuid().ToString("N");
            Action<BSMaterial> smooth = m => { m.cacheBust = bust; m.shaderProperties = "{\"_Smoothness\": 0.3}"; };
            Action<BSMaterial> rough = m => { m.cacheBust = bust; m.shaderProperties = "{\"_Smoothness\": 0.1}"; };

            var first = Build(MobileShaders.StandardLit, smooth);
            Assert.AreSame(first, Build(MobileShaders.StandardLit, smooth));
            Assert.AreNotSame(first, Build(MobileShaders.StandardLit, rough));
        }

        [Test]
        public void ChangingTheShaderKeepsTheValuesItShares()
        {
            var go = new GameObject("switching");
            go.SetActive(false);
            made.Add(go);
            var renderer = go.AddComponent<MeshRenderer>();
            var material = go.AddComponent<BSMaterial>();
            material.cacheBust = Guid.NewGuid().ToString("N");
            material.color = new Vector4(0.1f, 0.2f, 0.3f, 1f);
            material.side = MaterialSide.Double;
            material.shaderProperties = "{\"_Smoothness\": 0.2, \"_ShadowBorder\": 0.9}";
            material.ShaderName = MobileShaders.StandardLit;
            Assert.AreEqual(0.2f, renderer.sharedMaterial.GetFloat("_Smoothness"));

            material.ShaderName = MobileShaders.ToonLit;
            Assert.AreSame(MobileShaders.AppShader(MobileShaders.ToonLit), renderer.sharedMaterial.shader);
            Assert.AreEqual(0.9f, renderer.sharedMaterial.GetFloat("_ShadowBorder"));
            AssertColour(new Color(0.1f, 0.2f, 0.3f, 1f), renderer.sharedMaterial.GetColor("_BaseColor"));
            Assert.AreEqual(0f, renderer.sharedMaterial.GetFloat("_Cull"));

            material.ShaderName = MobileShaders.StandardLit;
            Assert.AreEqual(0.2f, renderer.sharedMaterial.GetFloat("_Smoothness"));
        }
    }
}
