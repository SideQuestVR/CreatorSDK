using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Rendering;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace BS.SDKEditor.Tests
{
    /// <summary>
    /// The BS/Mobile shaders (<see cref="MobileShaders"/>): every shader loads from the app's set, every pass compiles
    /// for D3D, Vulkan and GLES3 in every feature combination, the set is SRP Batcher compatible, and the porting map
    /// and material conversion behave, including on materials with nothing set.
    /// </summary>
    public class MobileShaderTests
    {
        static IEnumerable<string> ShaderNames => MobileShaders.Names;

        readonly List<Object> created = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            foreach (Object o in created)
                if (o != null)
                    Object.DestroyImmediate(o);
            created.Clear();
        }

        T Track<T>(T o) where T : Object
        {
            created.Add(o);
            return o;
        }

        Material NewMaterial(string shaderName)
        {
            Shader shader = Shader.Find(shaderName);
            Assert.IsNotNull(shader, shaderName + " is missing");
            return Track(new Material(shader));
        }

        Texture2D NewTexture(TextureFormat format = TextureFormat.RGBA32)
        {
            return Track(new Texture2D(4, 4, format, false));
        }

        static void AssertColor(Color expected, Color actual, string message = null)
        {
            Assert.That(Mathf.Abs(expected.r - actual.r) < 1e-4f && Mathf.Abs(expected.g - actual.g) < 1e-4f
                && Mathf.Abs(expected.b - actual.b) < 1e-4f && Mathf.Abs(expected.a - actual.a) < 1e-4f,
                $"{message} expected {expected} but was {actual}");
        }

        // -------------------------------------------------------------------------------------------------------------
        // The set

        [Test]
        public void EveryNameResolvesThroughTheAppSet([ValueSource(nameof(ShaderNames))] string name)
        {
            Shader shader = MobileShaders.AppShader(name);
            Assert.IsNotNull(shader, name + " isn't in " + MobileShaders.ShaderSetResource);
            Assert.AreEqual(name, shader.name);
            Assert.IsTrue(shader.isSupported, name + " isn't supported here");
            Assert.AreSame(shader, Shader.Find(name), "the set's " + name + " isn't the package's shader");
        }

        [Test]
        public void TheSetHoldsTheNamesAndNothingElse()
        {
            var set = Resources.Load<MobileShaderSet>(MobileShaders.ShaderSetResource);
            Assert.IsNotNull(set);
            Assert.IsNotNull(set.shaders);
            Assert.IsFalse(set.shaders.Any(s => s == null), "the set has an empty entry");
            CollectionAssert.AreEquivalent(MobileShaders.Names, set.shaders.Select(s => s.name).ToList());
            Assert.AreEqual(MobileShaders.Names.Count, MobileShaders.Names.Distinct().Count(), "a name is listed twice");
        }

        [Test]
        public void AppShaderRefusesOtherNames()
        {
            Assert.IsNull(MobileShaders.AppShader(null));
            Assert.IsNull(MobileShaders.AppShader(""));
            Assert.IsNull(MobileShaders.AppShader("Universal Render Pipeline/Lit"));
            Assert.IsNull(MobileShaders.AppShader("bs/mobile/pbr"));
            Assert.IsTrue(MobileShaders.IsMobile(MobileShaders.PBR));
            Assert.IsFalse(MobileShaders.IsMobile("bs/mobile/pbr"));
            Assert.IsFalse(MobileShaders.IsMobile(null));
        }

        // -------------------------------------------------------------------------------------------------------------
        // Compiling

        static readonly (ShaderCompilerPlatform platform, BuildTarget target, string stereo)[] Platforms =
        {
            (ShaderCompilerPlatform.D3D, BuildTarget.StandaloneWindows64, "STEREO_INSTANCING_ON"),
            (ShaderCompilerPlatform.Vulkan, BuildTarget.Android, "STEREO_MULTIVIEW_ON"),
            (ShaderCompilerPlatform.GLES3x, BuildTarget.Android, "STEREO_MULTIVIEW_ON"),
        };

        // Global keywords switched on together for the second compile of every combination, where the pass declares them.
        static readonly string[] GlobalsOn =
        {
            "FOG_EXP2", "INSTANCING_ON", "_CLUSTER_LIGHT_LOOP", "PROBE_VOLUMES_L1", "_CASTING_PUNCTUAL_LIGHT_SHADOW",
            "LIGHTMAP_ON",
            // The Meta pass's own: the editor's lighting views (Baked Lightmap, Albedo, Emissive...) draw with it on.
            "EDITOR_VISUALIZATION",
        };

        // The shaders that read a baked lightmap, and so have a Meta pass for the bake: the ten lit ones.
        static readonly string[] Lightmapped =
        {
            MobileShaders.StandardLit, MobileShaders.Diffuse, MobileShaders.BumpedDiffuse, MobileShaders.BumpedSpecular,
            MobileShaders.Parallax, MobileShaders.MatCapLit, MobileShaders.PBR, MobileShaders.ToonLit, MobileShaders.Toon,
            MobileShaders.ToonOutline,
        };
        // The shaders whose base map scrolls, and those whose mesh sways in the wind.
        static readonly string[] Scrolling = { MobileShaders.Unlit, MobileShaders.Diffuse };
        static readonly string[] Swaying = { MobileShaders.Unlit, MobileShaders.Diffuse, MobileShaders.StandardLit, MobileShaders.ToonLit };

        [Test]
        public void EveryPassCompilesOnEveryPlatform([ValueSource(nameof(ShaderNames))] string name)
        {
            Shader shader = MobileShaders.AppShader(name);
            Assert.IsNotNull(shader);
            bool android = BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Android, BuildTarget.Android);

            var errors = new StringBuilder();
            int compiled = 0;
            ShaderData data = ShaderUtil.GetShaderData(shader);
            // Every BS/Mobile shader has one SubShader. ShaderData also lists the FallBack shader's after it, which
            // GetPassKeywords refuses ("Invalid pass identifier").
            for (int s = 0; s < 1; s++)
            {
                ShaderData.Subshader subshader = data.GetSubshader(s);
                for (int p = 0; p < subshader.PassCount; p++)
                {
                    ShaderData.Pass pass = subshader.GetPass(p);
                    LocalKeyword[] declared = ShaderUtil.GetPassKeywords(shader, new PassIdentifier((uint)s, (uint)p));
                    string[] local = declared.Where(k => !k.isOverridable).Select(k => k.name).Distinct().ToArray();
                    var declaredNames = new HashSet<string>(declared.Select(k => k.name));
                    string[] globals = GlobalsOn.Where(declaredNames.Contains).ToArray();
                    Assert.LessOrEqual(local.Length, 3, name + " pass " + pass.Name + " has more than three feature toggles");

                    foreach (var platform in Platforms)
                    {
                        if (platform.target == BuildTarget.Android && !android)
                            continue;
                        for (int mask = 0; mask < 1 << local.Length; mask++)
                        {
                            var on = new List<string>();
                            for (int k = 0; k < local.Length; k++)
                                if ((mask & (1 << k)) != 0)
                                    on.Add(local[k]);
                            var withGlobals = new List<string>(on);
                            withGlobals.AddRange(globals);
                            withGlobals.Add(platform.stereo);
                            var lists = new List<List<string>> { on, withGlobals };
                            // The lightmap without the other globals too, in stereo: on Quest (Forward, multiview) that
                            // is the variant a lightmapped mesh draws with.
                            if (declaredNames.Contains("LIGHTMAP_ON"))
                                lists.Add(new List<string>(on) { "LIGHTMAP_ON", platform.stereo });
                            foreach (List<string> keywords in lists)
                            {
                                foreach (var stage in new[] { UnityEditor.Rendering.ShaderType.Vertex, UnityEditor.Rendering.ShaderType.Fragment }) // not BS.ShaderType
                                {
                                    if (!pass.HasShaderStage(stage))
                                        continue;
                                    ShaderData.VariantCompileInfo info = pass.CompileVariant(stage, keywords.ToArray(), platform.platform, platform.target);
                                    compiled++;
                                    if (info.Success)
                                        continue;
                                    errors.AppendLine($"{pass.Name} {stage} {platform.platform} [{string.Join(" ", keywords)}]:");
                                    foreach (ShaderMessage message in info.Messages)
                                        if (message.severity == ShaderCompilerMessageSeverity.Error)
                                            errors.AppendLine($"    {message.message} ({message.file}:{message.line})");
                                }
                            }
                        }
                    }
                }
            }
            Assert.Greater(compiled, 0);
            Assert.IsTrue(errors.Length == 0, name + " failed to compile:\n" + errors);
            if (!android)
                Assert.Inconclusive("Android Build Support isn't installed, so only D3D was compiled.");
        }

        // The SRP Batcher's rules, read from the compiled shaders: one UnityPerMaterial layout in every pass, and no material
        // property left in $Globals. Then Unity's own verdict, when it has one.
        [Test]
        public void EveryShaderIsSrpBatcherCompatible([ValueSource(nameof(ShaderNames))] string name)
        {
            Shader shader = MobileShaders.AppShader(name);
            Assert.IsNotNull(shader);

            var properties = new HashSet<string>();
            for (int i = 0; i < shader.GetPropertyCount(); i++)
                properties.Add(shader.GetPropertyName(i));

            Dictionary<string, int> layout = null;
            int layoutSize = 0;
            string layoutWhere = null;
            var problems = new StringBuilder();
            ShaderData data = ShaderUtil.GetShaderData(shader);
            ShaderData.Subshader subshader = data.GetSubshader(0);
            for (int p = 0; p < subshader.PassCount; p++)
            {
                ShaderData.Pass pass = subshader.GetPass(p);
                LocalKeyword[] declared = ShaderUtil.GetPassKeywords(shader, new PassIdentifier(0, (uint)p));
                string[] local = declared.Where(k => !k.isOverridable).Select(k => k.name).Distinct().ToArray();
                // With a lightmap too, where the pass reads one: that variant also holds the light baker's globals.
                var keywordSets = new List<string[]> { local };
                if (declared.Any(k => k.name == "LIGHTMAP_ON"))
                    keywordSets.Add(local.Concat(new[] { "LIGHTMAP_ON" }).ToArray());
                foreach (string[] keywords in keywordSets)
                foreach (var stage in new[] { UnityEditor.Rendering.ShaderType.Vertex, UnityEditor.Rendering.ShaderType.Fragment }) // not BS.ShaderType
                {
                    if (!pass.HasShaderStage(stage))
                        continue;
                    var info = pass.CompileVariant(stage, keywords, ShaderCompilerPlatform.D3D, BuildTarget.StandaloneWindows64);
                    Assert.IsTrue(info.Success, $"{name} {pass.Name} {stage} [{string.Join(" ", keywords)}] didn't compile");
                    // A lightmap is read in the fragment stage only. Unity's verdict below turns to "Builtin texture
                    // is used in more than 1 shader stage" otherwise, but only once a lightmapped mesh has drawn.
                    if (stage == UnityEditor.Rendering.ShaderType.Vertex)
                        foreach (ShaderData.TextureBindingInfo texture in info.TextureBindings)
                            if (texture.Name.StartsWith("unity_Lightmap", StringComparison.Ordinal) || texture.Name.StartsWith("unity_ShadowMask", StringComparison.Ordinal))
                                problems.AppendLine($"{pass.Name} {stage} [{string.Join(" ", keywords)}]: reads {texture.Name}, which only the fragment stage may");
                    foreach (ShaderData.ConstantBufferInfo buffer in info.ConstantBuffers)
                    {
                        if (buffer.Name == "UnityPerMaterial")
                        {
                            // Every pass must agree on the size and on the offset of each field it uses.
                            if (layout == null)
                            {
                                layout = new Dictionary<string, int>();
                                layoutSize = buffer.Size;
                                layoutWhere = pass.Name + " " + stage;
                            }
                            else if (buffer.Size != layoutSize)
                            {
                                problems.AppendLine($"{pass.Name} {stage}: UnityPerMaterial is {buffer.Size} bytes, {layoutSize} in {layoutWhere}");
                            }
                            foreach (ShaderData.ConstantInfo field in buffer.Fields)
                            {
                                if (layout.TryGetValue(field.Name, out int offset) && offset != field.Index)
                                    problems.AppendLine($"{pass.Name} {stage}: {field.Name} at {field.Index}, elsewhere at {offset}");
                                layout[field.Name] = field.Index;
                            }
                            // A texture's _ST (tiling and offset) and _TexelSize are set by Unity from the texture property.
                            foreach (ShaderData.ConstantInfo field in buffer.Fields)
                                if (!properties.Contains(field.Name) && !OfTextureProperty(field.Name, "_ST", properties) && !OfTextureProperty(field.Name, "_TexelSize", properties))
                                    problems.AppendLine($"{pass.Name} {stage}: {field.Name} is in UnityPerMaterial but not a property");
                        }
                        else
                        {
                            foreach (ShaderData.ConstantInfo field in buffer.Fields)
                                if (properties.Contains(field.Name))
                                    problems.AppendLine($"{pass.Name} {stage}: property {field.Name} is in {buffer.Name}, not UnityPerMaterial");
                        }
                    }
                }
            }
            Assert.IsTrue(problems.Length == 0, name + ":" + Environment.NewLine + problems);

            // Unity's verdict (internal). It reads "not initialized" until the shader has drawn in this session.
            const BindingFlags Static = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
            MethodInfo code = typeof(ShaderUtil).GetMethods(Static).FirstOrDefault(m => m.Name == "GetSRPBatcherCompatibilityCode");
            MethodInfo reason = typeof(ShaderUtil).GetMethods(Static).FirstOrDefault(m => m.Name == "GetSRPBatcherCompatibilityIssueReason");
            if (code == null || reason == null)
                return;
            int result = (int)code.Invoke(null, new object[] { shader, 0 });
            string why = (string)reason.Invoke(null, new object[] { shader, 0, result });
            if (result != 0 && why != null && why.IndexOf("not initialized", StringComparison.OrdinalIgnoreCase) >= 0)
                return;
            Assert.AreEqual(0, result, name + ": " + why);
        }

        static bool OfTextureProperty(string field, string suffix, HashSet<string> properties)
        {
            return field.EndsWith(suffix, StringComparison.Ordinal) && properties.Contains(field.Substring(0, field.Length - suffix.Length));
        }

        // -------------------------------------------------------------------------------------------------------------
        // The porting map

        [TestCase("Universal Render Pipeline/Lit", MobileShaders.PBR)]
        [TestCase("Universal Render Pipeline/Complex Lit", MobileShaders.PBR)]
        [TestCase("Universal Render Pipeline/Simple Lit", MobileShaders.StandardLit)]
        [TestCase("Universal Render Pipeline/Baked Lit", MobileShaders.StandardLit)]
        [TestCase("Universal Render Pipeline/Unlit", MobileShaders.Unlit)]
        [TestCase("Universal Render Pipeline/2D/Sprite-Lit-Default", MobileShaders.Unlit)]
        [TestCase("Standard", MobileShaders.PBR)]
        [TestCase("Standard (Specular setup)", MobileShaders.PBR)]
        [TestCase("VRChat/Mobile/Standard Lite", MobileShaders.PBR)]
        [TestCase("VRChat/Mobile/Toon Standard", MobileShaders.Toon)]
        [TestCase("VRChat/Mobile/Toon Standard (Outline)", MobileShaders.ToonOutline)]
        [TestCase("VRChat/Mobile/Bumped Mapped Specular", MobileShaders.BumpedSpecular)]
        [TestCase("VRChat/Mobile/Bumped Diffuse", MobileShaders.BumpedDiffuse)]
        [TestCase("VRChat/Mobile/Diffuse", MobileShaders.Diffuse)]
        [TestCase("VRChat/Mobile/Matcap Lit", MobileShaders.MatCapLit)]
        [TestCase("VRChat/Mobile/Toon Lit", MobileShaders.ToonLit)]
        [TestCase("VRChat/Mobile/Lightmapped", MobileShaders.Diffuse)]
        [TestCase("VRChat/Mobile/Skybox", MobileShaders.Fallback)]
        [TestCase("VRChat/Mobile/Particles/Additive", MobileShaders.ParticlesAdditive)]
        [TestCase("VRChat/Mobile/Particles/Multiply", MobileShaders.ParticlesMultiply)]
        [TestCase(".poiyomi/Poiyomi Toon", MobileShaders.Toon)]
        [TestCase(".poiyomi/Poiyomi Toon URP", MobileShaders.Toon)]
        [TestCase("Hidden/Locked/.poiyomi/Poiyomi Toon/a1b2c3d4", MobileShaders.Toon)]
        [TestCase(".poiyomi/Poiyomi Toon Early Outline", MobileShaders.ToonOutline)]
        [TestCase("lilToon", MobileShaders.Toon)]
        [TestCase("Hidden/lilToonOutline", MobileShaders.ToonOutline)]
        [TestCase("Universal Render Pipeline/Toon", MobileShaders.Toon)]
        [TestCase("TextMeshPro/Distance Field", MobileShaders.Unlit)]
        [TestCase("TextMeshPro/Mobile/Distance Field", MobileShaders.Unlit)]
        [TestCase("Sprites/Default", MobileShaders.Unlit)]
        [TestCase("UI/Default", MobileShaders.Unlit)]
        [TestCase("Legacy Shaders/Particles/Additive", MobileShaders.ParticlesAdditive)]
        [TestCase("Mobile/Particles/Multiply", MobileShaders.ParticlesMultiply)]
        [TestCase("Legacy Shaders/Particles/Alpha Blended", MobileShaders.ParticlesAlphaBlended)]
        [TestCase("Mobile/Diffuse", MobileShaders.Diffuse)]
        [TestCase("Mobile/Bumped Specular", MobileShaders.BumpedSpecular)]
        [TestCase("Legacy Shaders/Transparent/Cutout/Bumped Diffuse", MobileShaders.BumpedDiffuse)]
        [TestCase("Legacy Shaders/Parallax Specular", MobileShaders.Parallax)]
        [TestCase("Unlit/Texture", MobileShaders.Unlit)]
        [TestCase("Shader Graphs/My Fancy Graph", MobileShaders.Fallback)]
        [TestCase("Custom/Anything", MobileShaders.Fallback)]
        [TestCase("", MobileShaders.Fallback)]
        [TestCase(null, MobileShaders.Fallback)]
        [TestCase(MobileShaders.ToonOutline, MobileShaders.ToonOutline)]
        public void MobileNameFor(string foreign, string expected)
        {
            Assert.AreEqual(expected, MobileShaders.MobileNameFor(foreign, null));
        }

        [Test]
        public void EveryNameMapsToItself()
        {
            foreach (string name in MobileShaders.Names)
                Assert.AreEqual(name, MobileShaders.MobileNameFor(name, null));
        }

        [Test]
        public void AVeryLongNameIsHandled()
        {
            Assert.AreEqual(MobileShaders.Fallback, MobileShaders.MobileNameFor(new string('x', 100000), null));
            Assert.AreEqual(MobileShaders.Toon, MobileShaders.MobileNameFor("poiyomi" + new string('x', 100000), null));
        }

        // -------------------------------------------------------------------------------------------------------------
        // Conversion

        [Test]
        public void UrpLitCutoutWithNormalMapBecomesPbrCutout()
        {
            Material m = NewMaterial("Universal Render Pipeline/Lit");
            Texture2D albedo = NewTexture(), normal = NewTexture(), metallic = NewTexture();
            m.SetTexture("_BaseMap", albedo);
            m.SetTextureScale("_BaseMap", new Vector2(2, 3));
            m.SetColor("_BaseColor", new Color(0.2f, 0.4f, 0.6f, 1f));
            m.SetFloat("_AlphaClip", 1f);
            m.EnableKeyword("_ALPHATEST_ON");
            m.SetFloat("_Cutoff", 0.3f);
            m.SetTexture("_BumpMap", normal);
            m.EnableKeyword("_NORMALMAP");
            m.SetTexture("_MetallicGlossMap", metallic);
            m.SetFloat("_Smoothness", 0.7f);

            string target = MobileShaders.MobileNameFor(m.shader.name, m);
            Assert.AreEqual(MobileShaders.PBR, target);
            Assert.IsTrue(MobileShaders.ConvertInPlace(m, target));

            Assert.AreSame(MobileShaders.AppShader(MobileShaders.PBR), m.shader);
            Assert.AreEqual((float)MobileShaders.RenderMode.Cutout, m.GetFloat("_RenderMode"));
            Assert.IsTrue(m.IsKeywordEnabled("_ALPHATEST_ON"));
            Assert.IsTrue(m.IsKeywordEnabled("_NORMALMAP"));
            Assert.IsFalse(m.IsKeywordEnabled("_EMISSION"));
            Assert.AreEqual((int)RenderQueue.AlphaTest, m.renderQueue);
            Assert.AreEqual("TransparentCutout", m.GetTag("RenderType", false));
            Assert.AreEqual(0.3f, m.GetFloat("_Cutoff"), 1e-5f);
            Assert.AreSame(albedo, m.GetTexture("_BaseMap"));
            Assert.AreEqual(new Vector2(2, 3), m.GetTextureScale("_BaseMap"));
            AssertColor(new Color(0.2f, 0.4f, 0.6f, 1f), m.GetColor("_BaseColor"));
            Assert.AreSame(normal, m.GetTexture("_BumpMap"));
            Assert.AreSame(metallic, m.GetTexture("_MaskMap"));
            Assert.AreEqual(1f, m.GetFloat("_Metallic"));
            Assert.AreEqual(0f, m.GetFloat("_OcclusionStrength"), "a URP metallic map's G isn't occlusion");
            Assert.AreEqual(0.7f, m.GetFloat("_Smoothness"), 1e-5f);
            Assert.AreEqual(1f, m.GetFloat("_AlphaToMask"));
            Assert.IsTrue(m.GetShaderPassEnabled("ShadowCaster"));
            LogAssert.NoUnexpectedReceived();
        }

        // On Quest every material on a shader outside the set is drawn with Unlit: it has to keep the main texture, its
        // tiling, the colour, and cutout / transparency.
        [Test]
        public void UnlitFallbackFromUrpLit()
        {
            Texture2D albedo = NewTexture();
            Material opaque = NewMaterial("Universal Render Pipeline/Lit");
            opaque.SetTexture("_BaseMap", albedo);
            opaque.SetTextureOffset("_BaseMap", new Vector2(0.25f, 0.5f));
            opaque.SetColor("_BaseColor", new Color(0.9f, 0.5f, 0.1f, 1f));
            Assert.IsTrue(MobileShaders.ConvertInPlace(opaque, MobileShaders.Unlit));
            Assert.AreSame(MobileShaders.AppShader(MobileShaders.Unlit), opaque.shader);
            Assert.AreSame(albedo, opaque.GetTexture("_BaseMap"));
            Assert.AreEqual(new Vector2(0.25f, 0.5f), opaque.GetTextureOffset("_BaseMap"));
            AssertColor(new Color(0.9f, 0.5f, 0.1f, 1f), opaque.GetColor("_BaseColor"));
            Assert.AreEqual((float)MobileShaders.RenderMode.Opaque, opaque.GetFloat("_RenderMode"));
            Assert.AreEqual((int)RenderQueue.Geometry, opaque.renderQueue);
            Assert.AreEqual(0f, opaque.GetFloat("_VertexColor"));

            Material cutout = NewMaterial("Universal Render Pipeline/Lit");
            cutout.SetFloat("_AlphaClip", 1f);
            cutout.SetFloat("_Cutoff", 0.4f);
            cutout.SetFloat("_Cull", 0f);
            Assert.IsTrue(MobileShaders.ConvertInPlace(cutout, MobileShaders.Unlit));
            Assert.AreEqual((float)MobileShaders.RenderMode.Cutout, cutout.GetFloat("_RenderMode"));
            Assert.IsTrue(cutout.IsKeywordEnabled("_ALPHATEST_ON"));
            Assert.AreEqual(0.4f, cutout.GetFloat("_Cutoff"), 1e-5f);
            Assert.AreEqual(0f, cutout.GetFloat("_Cull"));

            Material transparent = NewMaterial("Universal Render Pipeline/Lit");
            transparent.SetFloat("_Surface", 1f);
            transparent.SetFloat("_Blend", 0f);
            transparent.SetColor("_BaseColor", new Color(1f, 1f, 1f, 0.3f));
            Assert.IsTrue(MobileShaders.ConvertInPlace(transparent, MobileShaders.Unlit));
            Assert.AreEqual((float)MobileShaders.RenderMode.Transparent, transparent.GetFloat("_RenderMode"));
            Assert.AreEqual(0.3f, transparent.GetColor("_BaseColor").a, 1e-4f);
            Assert.AreEqual((float)BlendMode.OneMinusSrcAlpha, transparent.GetFloat("_DstBlend"));
            Assert.AreEqual(0f, transparent.GetFloat("_ZWrite"));
            Assert.AreEqual((int)RenderQueue.Transparent, transparent.renderQueue);
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void UnlitFallbackFromUrpUnlitParticlesAndBareMaterials()
        {
            Texture2D albedo = NewTexture();
            Material unlit = NewMaterial("Universal Render Pipeline/Unlit");
            unlit.SetTexture("_BaseMap", albedo);
            unlit.SetColor("_BaseColor", Color.green);
            Assert.IsTrue(MobileShaders.ConvertInPlace(unlit, MobileShaders.Unlit));
            Assert.AreSame(albedo, unlit.GetTexture("_BaseMap"));
            AssertColor(Color.green, unlit.GetColor("_BaseColor"));

            Material particles = NewMaterial("Universal Render Pipeline/Particles/Unlit");
            particles.SetTexture("_BaseMap", albedo);
            particles.SetFloat("_Surface", 1f);
            particles.SetFloat("_Blend", 2f);
            Assert.IsTrue(MobileShaders.ConvertInPlace(particles, MobileShaders.Unlit));
            Assert.AreEqual((float)MobileShaders.RenderMode.Additive, particles.GetFloat("_RenderMode"));
            Assert.AreEqual(1f, particles.GetFloat("_VertexColor"), "particle colour comes from the vertices");
            Assert.AreSame(albedo, particles.GetTexture("_BaseMap"));

            Shader legacy = Shader.Find("Legacy Shaders/Particles/Alpha Blended");
            if (legacy != null)
            {
                Material old = Track(new Material(legacy));
                old.SetTexture("_MainTex", albedo);
                old.SetColor("_TintColor", new Color(0.5f, 0.25f, 0.5f, 0.5f));
                Assert.IsTrue(MobileShaders.ConvertInPlace(old, MobileShaders.Unlit));
                Assert.AreEqual((float)MobileShaders.RenderMode.Transparent, old.GetFloat("_RenderMode"));
                AssertColor(new Color(1f, 0.5f, 1f, 1f), old.GetColor("_BaseColor"), "legacy tint is doubled");
                Assert.AreSame(albedo, old.GetTexture("_BaseMap"));
            }

            // Colour only, no textures.
            Material bare = NewMaterial("Universal Render Pipeline/Lit");
            bare.SetColor("_BaseColor", new Color(0.3f, 0.3f, 0.8f, 1f));
            Assert.IsTrue(MobileShaders.ConvertInPlace(bare, MobileShaders.Unlit));
            Assert.IsNull(bare.GetTexture("_BaseMap"));
            AssertColor(new Color(0.3f, 0.3f, 0.8f, 1f), bare.GetColor("_BaseColor"));
            Assert.AreEqual((float)MobileShaders.RenderMode.Opaque, bare.GetFloat("_RenderMode"));
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void UrpTransparentAdditiveKeepsItsBlend()
        {
            Material m = NewMaterial("Universal Render Pipeline/Lit");
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", 2f);
            m.SetColor("_EmissionColor", Color.red);
            m.EnableKeyword("_EMISSION");

            Assert.IsTrue(MobileShaders.ConvertToAppShader(m));
            Assert.AreEqual(MobileShaders.PBR, m.shader.name);
            Assert.AreEqual((float)MobileShaders.RenderMode.Additive, m.GetFloat("_RenderMode"));
            Assert.AreEqual((float)BlendMode.One, m.GetFloat("_SrcBlend"));
            Assert.AreEqual((float)BlendMode.One, m.GetFloat("_DstBlend"));
            Assert.AreEqual(0f, m.GetFloat("_ZWrite"));
            Assert.AreEqual((int)RenderQueue.Transparent, m.renderQueue);
            Assert.IsTrue(m.IsKeywordEnabled("_EMISSION"));
            Assert.IsFalse(m.GetShaderPassEnabled("DepthOnly"));
            Assert.IsFalse(m.GetShaderPassEnabled("ShadowCaster"));
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void EmissionSwitchedOffStaysOff()
        {
            Material m = NewMaterial("Universal Render Pipeline/Lit");
            m.SetColor("_EmissionColor", Color.white);
            m.DisableKeyword("_EMISSION");

            Assert.IsTrue(MobileShaders.ConvertToAppShader(m));
            AssertColor(Color.black, m.GetColor("_EmissionColor"));
            Assert.IsFalse(m.IsKeywordEnabled("_EMISSION"));
        }

        [Test]
        public void UrpParticlesGoByBlend()
        {
            Material additive = NewMaterial("Universal Render Pipeline/Particles/Unlit");
            additive.SetFloat("_Surface", 1f);
            additive.SetFloat("_Blend", 2f);
            Assert.AreEqual(MobileShaders.ParticlesAdditive, MobileShaders.MobileNameFor(additive.shader.name, additive));

            Material multiply = NewMaterial("Universal Render Pipeline/Particles/Unlit");
            multiply.SetFloat("_Surface", 1f);
            multiply.SetFloat("_Blend", 3f);
            Assert.AreEqual(MobileShaders.ParticlesMultiply, MobileShaders.MobileNameFor(multiply.shader.name, multiply));

            Material opaque = NewMaterial("Universal Render Pipeline/Particles/Unlit");
            opaque.SetFloat("_Surface", 0f);
            Assert.AreEqual(MobileShaders.Unlit, MobileShaders.MobileNameFor(opaque.shader.name, opaque));
            Assert.IsTrue(MobileShaders.ConvertToAppShader(opaque));
            Assert.AreEqual(1f, opaque.GetFloat("_VertexColor"), "particle colour comes from the vertices");
        }

        [Test]
        public void SimpleLitSpecularCarriesOver()
        {
            Material m = NewMaterial("Universal Render Pipeline/Simple Lit");
            m.SetColor("_SpecColor", new Color(0.5f, 0.25f, 0.125f, 1f));
            m.EnableKeyword("_SPECULAR_COLOR");
            m.SetFloat("_Smoothness", 0.8f);
            Assert.IsTrue(MobileShaders.ConvertToAppShader(m));
            Assert.AreEqual(MobileShaders.StandardLit, m.shader.name);
            AssertColor(new Color(0.5f, 0.25f, 0.125f, 1f), m.GetColor("_SpecColor"));
            Assert.AreEqual(0.8f, m.GetFloat("_Smoothness"), 1e-5f);

            Material off = NewMaterial("Universal Render Pipeline/Simple Lit");
            off.DisableKeyword("_SPECULAR_COLOR");
            Assert.IsTrue(MobileShaders.ConvertToAppShader(off));
            AssertColor(Color.black, off.GetColor("_SpecColor"));
        }

        [Test]
        public void AlphaOnlyTexturesReadAsWhite()
        {
            Material m = NewMaterial("Universal Render Pipeline/Unlit");
            m.SetTexture("_BaseMap", NewTexture(TextureFormat.Alpha8));
            Assert.IsTrue(MobileShaders.ConvertToAppShader(m));
            Assert.AreEqual(MobileShaders.Unlit, m.shader.name);
            Assert.AreEqual(1f, m.GetFloat("_AlphaOnly"));
        }

        [Test]
        public void MaterialsWithNothingSetDoNotThrow([ValueSource(nameof(ShaderNames))] string target)
        {
            foreach (string source in new[] { "Hidden/InternalErrorShader", "Universal Render Pipeline/Lit", "Universal Render Pipeline/Unlit", target })
            {
                Shader shader = Shader.Find(source);
                if (shader == null)
                    continue;
                Material m = Track(new Material(shader));
                Assert.DoesNotThrow(() => MobileShaders.MobileNameFor(source, m));
                Assert.IsTrue(MobileShaders.ConvertInPlace(m, target), source + " -> " + target);
                Assert.AreEqual(target, m.shader.name);
            }
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void NonsenseValuesAreSanitised()
        {
            Material m = NewMaterial("Universal Render Pipeline/Lit");
            m.SetFloat("_Surface", float.NaN);
            m.SetFloat("_Cutoff", float.PositiveInfinity);
            m.SetFloat("_Cull", 99f);
            m.SetFloat("_QueueOffset", 1e9f);
            m.SetColor("_BaseColor", new Color(float.NaN, -5f, 1e30f, float.NaN));

            Assert.IsTrue(MobileShaders.ConvertToAppShader(m));
            Assert.AreEqual(0f, m.GetFloat("_RenderMode"));
            Assert.AreEqual(2f, m.GetFloat("_Cull"));
            Assert.AreEqual((int)RenderQueue.Geometry + 50, m.renderQueue);
            Color c = m.GetColor("_BaseColor");
            Assert.IsFalse(float.IsNaN(c.r) || float.IsNaN(c.a) || c.g < 0f || c.b > 60000f);

            m.SetFloat("_RenderMode", float.NaN);
            MobileShaders.SetupKeywordsAndRenderState(m);
            Assert.AreEqual(0f, m.GetFloat("_RenderMode"));
        }

        [Test]
        public void NullAndUnknownArgumentsChangeNothing()
        {
            Material m = NewMaterial("Universal Render Pipeline/Lit");
            Assert.IsFalse(MobileShaders.ConvertInPlace(null, MobileShaders.PBR));
            Assert.IsFalse(MobileShaders.ConvertInPlace(m, (string)null));
            Assert.IsFalse(MobileShaders.ConvertInPlace(m, (Shader)null));
            Assert.IsFalse(MobileShaders.ConvertInPlace(m, "Universal Render Pipeline/Unlit"));
            Assert.IsFalse(MobileShaders.ConvertToAppShader(null));
            Assert.AreEqual("Universal Render Pipeline/Lit", m.shader.name);
            Assert.DoesNotThrow(() => MobileShaders.SetupKeywordsAndRenderState(null));
            Assert.DoesNotThrow(() => MobileShaders.SetupKeywordsAndRenderState(m));
            Assert.DoesNotThrow(() => MobileShaders.DetectRenderMode(null));
        }

        [Test]
        public void ConvertingBetweenMobileShadersKeepsProperties()
        {
            Material m = NewMaterial(MobileShaders.Toon);
            Texture2D albedo = NewTexture();
            m.SetTexture("_BaseMap", albedo);
            m.SetFloat("_RenderMode", (float)MobileShaders.RenderMode.Transparent);
            Assert.IsTrue(MobileShaders.ConvertInPlace(m, MobileShaders.ToonOutline));
            Assert.AreSame(albedo, m.GetTexture("_BaseMap"));
            Assert.AreEqual((float)MobileShaders.RenderMode.Transparent, m.GetFloat("_RenderMode"));
            Assert.IsFalse(m.GetShaderPassEnabled("SRPDefaultUnlit"), "no outline on a transparent material");

            Material particles = NewMaterial(MobileShaders.ParticlesMultiply);
            Assert.IsTrue(MobileShaders.ConvertInPlace(particles, MobileShaders.Unlit));
            Assert.AreEqual((float)MobileShaders.RenderMode.Multiply, particles.GetFloat("_RenderMode"));
        }

        // -------------------------------------------------------------------------------------------------------------
        // Scroll, wind and lightmaps

        [Test]
        public void ScrollWindAndLightmapsAreOnTheirShadersOnly([ValueSource(nameof(ShaderNames))] string name)
        {
            Shader shader = MobileShaders.AppShader(name);
            Assert.IsNotNull(shader);
            Material m = Track(new Material(shader));

            bool scroll = Scrolling.Contains(name);
            Assert.AreEqual(scroll, shader.FindPropertyIndex("_ScrollSpeed") >= 0, name + " _ScrollSpeed");
            if (scroll)
                Assert.AreEqual(Vector4.zero, m.GetVector("_ScrollSpeed"), "the base map stands still until asked");

            bool wind = Swaying.Contains(name);
            foreach (string property in new[] { "_WindStrength", "_WindSpeed", "_WindMask" })
                Assert.AreEqual(wind, shader.FindPropertyIndex(property) >= 0, name + " " + property);
            if (wind)
            {
                Assert.AreEqual(0f, m.GetFloat("_WindStrength"), "no wind until asked");
                Assert.AreEqual(1f, m.GetFloat("_WindSpeed"));
                Assert.AreEqual(0f, m.GetFloat("_WindMask"));
            }

            // Pass names come from the shader's own SubShader: a Material lists the fallback's until URP has drawn once.
            var passes = new List<string>();
            ShaderData.Subshader subshader = ShaderUtil.GetShaderData(shader).GetSubshader(0);
            for (int i = 0; i < subshader.PassCount; i++)
                passes.Add(subshader.GetPass(i).Name);

            bool lightmapped = Lightmapped.Contains(name);
            Assert.AreEqual(lightmapped, passes.Contains("Meta"), name + " Meta pass");
            Assert.AreEqual(lightmapped, shader.keywordSpace.FindKeyword("LIGHTMAP_ON").isValid, name + " LIGHTMAP_ON");
            // Only the passes that light the surface read the lightmap (the forward pass, and Toon Outline's outline):
            // the keyword anywhere else would double that pass for nothing.
            for (int i = 0; i < subshader.PassCount; i++)
            {
                bool declares = ShaderUtil.GetPassKeywords(shader, new PassIdentifier(0, (uint)i)).Any(k => k.name == "LIGHTMAP_ON");
                Assert.AreEqual(lightmapped && ReadsLightmap(passes[i]), declares, name + " " + passes[i] + " LIGHTMAP_ON");
            }

            // The shadow's sway is a keyword, declared where there is both wind and a shadow pass.
            bool shadow = passes.Contains("ShadowCaster");
            Assert.AreEqual(wind && shadow, shader.keywordSpace.FindKeyword("_WIND_ON").isValid, name + " _WIND_ON");
            if (wind && shadow)
            {
                MobileShaders.SetupKeywordsAndRenderState(m);
                Assert.IsFalse(m.IsKeywordEnabled("_WIND_ON"), "off without wind");
                m.SetFloat("_WindStrength", 0.2f);
                MobileShaders.SetupKeywordsAndRenderState(m);
                Assert.IsTrue(m.IsKeywordEnabled("_WIND_ON"), "on with wind");
                m.SetFloat("_WindStrength", 0f);
                MobileShaders.SetupKeywordsAndRenderState(m);
                Assert.IsFalse(m.IsKeywordEnabled("_WIND_ON"), "off again");
            }
        }

        // The app's light baker (SQBakedLightmap.hlsl, and the baked sun) is only ever read on a renderer with a
        // lightmap: a pass compiled without LIGHTMAP_ON holds none of its values, so nothing it does can reach a surface
        // that has no lightmap.
        [Test]
        public void TheLightBakerIsOnlyReadWithALightmap([ValueSource(nameof(ShaderNames))] string name)
        {
            Shader shader = MobileShaders.AppShader(name);
            Assert.IsNotNull(shader);
            ShaderData.Subshader subshader = ShaderUtil.GetShaderData(shader).GetSubshader(0);
            for (int p = 0; p < subshader.PassCount; p++)
            {
                ShaderData.Pass pass = subshader.GetPass(p);
                if (pass.Name == "Meta")
                    continue;
                bool lightmap = ShaderUtil.GetPassKeywords(shader, new PassIdentifier(0, (uint)p)).Any(k => k.name == "LIGHTMAP_ON");
                Assert.AreEqual(Lightmapped.Contains(name) && ReadsLightmap(pass.Name), lightmap, name + " " + pass.Name);
                foreach (var stage in new[] { UnityEditor.Rendering.ShaderType.Vertex, UnityEditor.Rendering.ShaderType.Fragment }) // not BS.ShaderType
                {
                    if (!pass.HasShaderStage(stage))
                        continue;
                    Assert.IsEmpty(BakerValues(pass, stage, new string[0]), $"{name} {pass.Name} {stage} without a lightmap");
                    Assert.IsEmpty(BakerValues(pass, stage, new[] { "_CLUSTER_LIGHT_LOOP" }), $"{name} {pass.Name} {stage} on Forward+ without a lightmap");
                }
                if (!lightmap)
                    continue;
                // With a lightmap every stage that lights the surface asks the renderer which kind of lightmap it has
                // (the renderer's own value, not one of the baker's globals). The fragment stage picks the lightmap's
                // own light, on Forward and on Forward+.
                AssertAsksTheKind(name, pass, UnityEditor.Rendering.ShaderType.Fragment, "LIGHTMAP_ON");
                AssertAsksTheKind(name, pass, UnityEditor.Rendering.ShaderType.Fragment, "LIGHTMAP_ON", "_CLUSTER_LIGHT_LOOP");
                // The forward pass's vertex stage: the lamps of the Forward path are left out of a complete bake there.
                if (pass.Name == "ForwardLit")
                    AssertAsksTheKind(name, pass, UnityEditor.Rendering.ShaderType.Vertex, "LIGHTMAP_ON");
            }
        }

        // The passes that read a baked lightmap, in the shaders that have one.
        static bool ReadsLightmap(string passName)
        {
            return passName == "ForwardLit" || passName == "Outline";
        }

        static void AssertAsksTheKind(string name, ShaderData.Pass pass, UnityEditor.Rendering.ShaderType stage, params string[] keywords)
        {
            CollectionAssert.Contains(BakerValues(pass, stage, keywords), "unity_RenderingLayer",
                $"{name} {pass.Name} {stage} [{string.Join(" ", keywords)}] doesn't ask which kind of lightmap the renderer has");
        }

        // The light baker's values a compiled variant reads: its _SQ_ globals, and the renderer's own value that says
        // its lightmap is a complete bake (in unity_RenderingLayer, which is otherwise only read with probe volumes on).
        static List<string> BakerValues(ShaderData.Pass pass, UnityEditor.Rendering.ShaderType stage, string[] keywords)
        {
            ShaderData.VariantCompileInfo info = pass.CompileVariant(stage, keywords, ShaderCompilerPlatform.D3D, BuildTarget.StandaloneWindows64);
            Assert.IsTrue(info.Success, $"{pass.Name} {stage} [{string.Join(" ", keywords)}] didn't compile");
            var found = new List<string>();
            foreach (ShaderData.ConstantBufferInfo buffer in info.ConstantBuffers)
                foreach (ShaderData.ConstantInfo field in buffer.Fields)
                    if (field.Name.StartsWith("_SQ_", StringComparison.Ordinal) || field.Name == "unity_RenderingLayer")
                        found.Add(field.Name);
            return found;
        }

        [Test]
        public void ScrollAndWindCarryBetweenMobileShaders()
        {
            Material m = NewMaterial(MobileShaders.Unlit);
            m.SetVector("_ScrollSpeed", new Vector4(0.25f, -0.5f, 0f, 0f));
            m.SetFloat("_WindStrength", 0.3f);
            m.SetFloat("_WindSpeed", 2f);
            m.SetFloat("_WindMask", 1f);

            Assert.IsTrue(MobileShaders.ConvertInPlace(m, MobileShaders.Diffuse));
            Assert.IsTrue(m.IsKeywordEnabled("_WIND_ON"), "the shadow's sway follows the conversion");
            Assert.AreEqual(new Vector4(0.25f, -0.5f, 0f, 0f), m.GetVector("_ScrollSpeed"));
            Assert.AreEqual(0.3f, m.GetFloat("_WindStrength"), 1e-6f);
            Assert.AreEqual(2f, m.GetFloat("_WindSpeed"), 1e-6f);
            Assert.AreEqual(1f, m.GetFloat("_WindMask"));

            Assert.IsTrue(MobileShaders.ConvertInPlace(m, MobileShaders.ToonLit));
            Assert.AreEqual(0.3f, m.GetFloat("_WindStrength"), 1e-6f);
            Assert.AreEqual(1f, m.GetFloat("_WindMask"));
        }

        // A bake in Unity treats a surface as two-sided when its back is drawn, as URP's own shaders have it.
        [Test]
        public void ABakeInUnityLightsBothSidesWhenTheBackIsDrawn()
        {
            Material m = NewMaterial(MobileShaders.Diffuse);
            MobileShaders.SetupKeywordsAndRenderState(m);
            Assert.IsFalse(m.doubleSidedGI, "front faces only");
            m.SetFloat("_Cull", (float)CullMode.Off);
            MobileShaders.SetupKeywordsAndRenderState(m);
            Assert.IsTrue(m.doubleSidedGI, "Both Sides");
            m.SetFloat("_Cull", (float)CullMode.Front);
            MobileShaders.SetupKeywordsAndRenderState(m);
            Assert.IsTrue(m.doubleSidedGI, "back faces only");
            m.SetFloat("_Cull", (float)CullMode.Back);
            MobileShaders.SetupKeywordsAndRenderState(m);
            Assert.IsFalse(m.doubleSidedGI, "front faces again");
        }

        [Test]
        public void TheBakeSurfaceLeavesOutValuesThatAreNotNumbers()
        {
            Material m = NewMaterial(MobileShaders.StandardLit);
            m.SetTextureScale("_BaseMap", new Vector2(float.NaN, 2f));
            m.SetTextureOffset("_BaseMap", new Vector2(0f, float.PositiveInfinity));
            m.SetFloat("_Cutoff", float.NaN);
            m.SetColor("_EmissionColor", new Color(float.NaN, -1f, 2f, 1f));

            Assert.IsTrue(MobileShaders.TryGetBakeSurface(m, out MobileShaders.BakeSurface surface));
            Assert.AreEqual(new Vector4(1f, 1f, 0f, 0f), surface.BaseMapST, "tiling and offset");
            Assert.AreEqual(0.5f, surface.Cutoff, "cutoff");
            Assert.AreEqual(new Color(0f, 0f, 2f, 1f), surface.Emission, "emission");
        }

        [Test]
        public void OutlinePassFollowsWidth()
        {
            Material m = NewMaterial(MobileShaders.ToonOutline);
            m.SetFloat("_LineWidth", 0.5f);
            MobileShaders.SetupKeywordsAndRenderState(m);
            Assert.IsTrue(m.GetShaderPassEnabled("SRPDefaultUnlit"));
            m.SetFloat("_LineWidth", 0f);
            MobileShaders.SetupKeywordsAndRenderState(m);
            Assert.IsFalse(m.GetShaderPassEnabled("SRPDefaultUnlit"));
        }

        [Test]
        public void ParticleShadersGoInTheTransparentQueue()
        {
            Material m = NewMaterial(MobileShaders.ParticlesAdditive);
            m.SetFloat("_QueueOffset", -3f);
            MobileShaders.SetupKeywordsAndRenderState(m);
            Assert.AreEqual((int)RenderQueue.Transparent - 3, m.renderQueue);
        }
    }
}
