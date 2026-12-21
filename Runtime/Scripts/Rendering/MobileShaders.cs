using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace BS
{
    /// <summary>
    /// The BS/Mobile shader set: its names, the app's own copies, material conversion, the keyword and render-state
    /// setup the shaders need, and a porting map from other shaders.
    ///
    /// On Quest the app only runs its own shaders for other players' inventory objects and avatars: a creator's own
    /// compiled shader can hang a Quest GPU. A material on a BS/Mobile shader is drawn with the app's copy of it
    /// (<see cref="AppShader"/>, never <c>Shader.Find</c>), except on the owner's own copy; a material on any other
    /// shader is converted onto <see cref="Unlit"/> with <see cref="ConvertInPlace(Material, string)"/>, which keeps its
    /// main texture, colour and transparency. The shaders' inspector calls the same conversion and
    /// <see cref="SetupKeywordsAndRenderState"/>, so the editor and the app agree. <see cref="MobileNameFor"/> is the
    /// porting map for converting by hand or in tools; the app doesn't use it.
    ///
    /// This runs on players' devices on materials made by other people: every method takes null, missing properties
    /// and nonsense values without throwing or logging, reads properties only after checking the shader declares them
    /// with the expected type, and uses no reflection.
    /// </summary>
    public static class MobileShaders
    {
        public const string StandardLit = "BS/Mobile/Standard Lit";
        public const string PBR = "BS/Mobile/PBR";
        public const string Diffuse = "BS/Mobile/Diffuse";
        public const string BumpedDiffuse = "BS/Mobile/Bumped Diffuse";
        public const string BumpedSpecular = "BS/Mobile/Bumped Specular";
        public const string Parallax = "BS/Mobile/Parallax";
        public const string ToonLit = "BS/Mobile/Toon Lit";
        public const string Toon = "BS/Mobile/Toon";
        public const string ToonOutline = "BS/Mobile/Toon Outline";
        public const string MatCapLit = "BS/Mobile/MatCap Lit";
        public const string Unlit = "BS/Mobile/Unlit";
        /// <summary>Unlit for stereo pictures and video: each eye draws its own half of the base map.</summary>
        public const string Stereo = "BS/Mobile/Stereo";
        public const string ParticlesAdditive = "BS/Mobile/Particles/Additive";
        public const string ParticlesMultiply = "BS/Mobile/Particles/Multiply";
        public const string ParticlesAlphaBlended = "BS/Mobile/Particles/Alpha Blended";

        /// <summary>The shader for materials whose shader has no closer match.</summary>
        public const string Fallback = StandardLit;

        /// <summary>Every BS/Mobile shader name.</summary>
        public static readonly IReadOnlyList<string> Names = new[]
        {
            StandardLit, PBR, Diffuse, BumpedDiffuse, BumpedSpecular, Parallax, ToonLit, Toon, ToonOutline, MatCapLit,
            Unlit, Stereo, ParticlesAdditive, ParticlesMultiply, ParticlesAlphaBlended,
        };

        /// <summary>The surface shaders' <c>_RenderMode</c> values. Particle shaders have a fixed blend instead.</summary>
        public enum RenderMode
        {
            Opaque = 0,
            Cutout = 1,
            Transparent = 2,
            Additive = 3,
            Multiply = 4,
        }

        // Shader names longer than this are only matched on their first MaxNameLength characters.
        const int MaxNameLength = 256;
        // Properties looked at when searching a foreign shader for its [MainTexture] / [MainColor].
        const int MaxPropertiesScanned = 512;
        const int QueueOffsetLimit = 50;
        const string ParticlesPrefix = "BS/Mobile/Particles/";

        static readonly HashSet<string> NameSet = new HashSet<string>(Names, StringComparer.Ordinal);

        static readonly int RenderModeId = Shader.PropertyToID("_RenderMode");
        static readonly int CullId = Shader.PropertyToID("_Cull");
        static readonly int QueueOffsetId = Shader.PropertyToID("_QueueOffset");
        static readonly int SrcBlendId = Shader.PropertyToID("_SrcBlend");
        static readonly int DstBlendId = Shader.PropertyToID("_DstBlend");
        static readonly int SrcBlendAlphaId = Shader.PropertyToID("_SrcBlendAlpha");
        static readonly int DstBlendAlphaId = Shader.PropertyToID("_DstBlendAlpha");
        static readonly int ZWriteId = Shader.PropertyToID("_ZWrite");
        static readonly int AlphaToMaskId = Shader.PropertyToID("_AlphaToMask");
        static readonly int BumpMapId = Shader.PropertyToID("_BumpMap");
        static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
        static readonly int ShadowColorTexId = Shader.PropertyToID("_ShadowColorTex");
        static readonly int ShadowColorMapOnId = Shader.PropertyToID("_ShadowColorMapOn");
        static readonly int LineWidthId = Shader.PropertyToID("_LineWidth");
        static readonly int WindStrengthId = Shader.PropertyToID("_WindStrength");
        static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        static readonly int VertexColorId = Shader.PropertyToID("_VertexColor");
        static readonly int AlphaOnlyId = Shader.PropertyToID("_AlphaOnly");
        static readonly int CutoffId = Shader.PropertyToID("_Cutoff");
        static readonly int EmissionMapId = Shader.PropertyToID("_EmissionMap");
        static readonly int ScrollSpeedId = Shader.PropertyToID("_ScrollSpeed");

        /// <summary>Whether <paramref name="shaderName"/> is one of the BS/Mobile shaders (exact, case-sensitive).</summary>
        public static bool IsMobile(string shaderName)
        {
            return shaderName != null && NameSet.Contains(shaderName);
        }

        // -------------------------------------------------------------------------------------------------------------
        // The app's copies

        /// <summary>Resources path of the <see cref="MobileShaderSet"/> asset.</summary>
        public const string ShaderSetResource = "BSMobileShaderSet";

        static MobileShaderSet appSet;
        static Dictionary<string, Shader> appShaders;

        /// <summary>
        /// Loads the app's shader set. The app calls this at start, before any bundle loads, so the set is resolved
        /// from the app's own assets. Later calls do nothing while the set stays loaded.
        /// </summary>
        public static void Warm()
        {
            if (appShaders == null || appSet == null)
                LoadAppShaders();
        }

        /// <summary>
        /// The app's own copy of the BS/Mobile shader <paramref name="name"/>, from the <see cref="MobileShaderSet"/>
        /// in Resources; null when the name isn't in the set. Use this rather than <c>Shader.Find</c>, which can return
        /// a shader of the same name from a player's bundle.
        /// </summary>
        public static Shader AppShader(string name)
        {
            if (name == null)
                return null;
            Warm();
            if (!appShaders.TryGetValue(name, out Shader shader))
                return null;
            if (shader == null)
            {
                // Destroyed since it was cached: load the set again once.
                LoadAppShaders();
                appShaders.TryGetValue(name, out shader);
            }
            return shader != null ? shader : null;
        }

        static void LoadAppShaders()
        {
            var map = new Dictionary<string, Shader>(StringComparer.Ordinal);
            appSet = Resources.Load<MobileShaderSet>(ShaderSetResource);
            Shader[] shaders = appSet != null ? appSet.shaders : null;
            if (shaders != null)
            {
                for (int i = 0; i < shaders.Length; i++)
                {
                    Shader shader = shaders[i];
                    if (shader != null && IsMobile(shader.name) && !map.ContainsKey(shader.name))
                        map.Add(shader.name, shader);
                }
            }
            appShaders = map;
        }

        // -------------------------------------------------------------------------------------------------------------
        // Porting map

        /// <summary>
        /// The closest BS/Mobile shader for a material, given its current shader's name: the porting map in the docs
        /// (Docs/shaders/overview.md), for converting by hand or in tools. <paramref name="m"/> is optional; when given,
        /// its settings refine the choice (a particle material's blend mode, a Poiyomi material's outline). Never
        /// returns null.
        /// </summary>
        public static string MobileNameFor(string foreignShaderName, Material m)
        {
            if (string.IsNullOrEmpty(foreignShaderName))
                return Fallback;
            if (IsMobile(foreignShaderName))
                return foreignShaderName;

            string lower = Lower(foreignShaderName);
            Shader shader = SafeShader(m);

            // URP.
            const string urp = "universal render pipeline/";
            if (lower.StartsWith(urp, StringComparison.Ordinal))
            {
                string rest = lower.Substring(urp.Length);
                switch (rest)
                {
                    case "lit":
                    case "complex lit":
                        return PBR;
                    case "simple lit":
                    case "baked lit":
                        return StandardLit;
                    case "unlit":
                        return Unlit;
                    case "particles/unlit":
                    case "particles/lit":
                    case "particles/simple lit":
                        return ParticleShaderFor(DetectRenderMode(m, shader, lower));
                }
                if (rest.StartsWith("2d/", StringComparison.Ordinal))
                    return Unlit;
            }

            // VRChat's Quest shaders.
            const string vrchat = "vrchat/mobile/";
            if (lower.StartsWith(vrchat, StringComparison.Ordinal))
            {
                string rest = lower.Substring(vrchat.Length);
                if (rest.StartsWith("toon standard", StringComparison.Ordinal))
                    return rest.Contains("outline") ? ToonOutline : Toon;
                switch (rest)
                {
                    case "standard lite": return PBR;
                    case "bumped mapped specular": return BumpedSpecular;
                    case "bumped diffuse": return BumpedDiffuse;
                    case "diffuse": return Diffuse;
                    case "matcap lit": return MatCapLit;
                    case "toon lit": return ToonLit;
                    case "lightmapped": return Diffuse;
                    case "particles/additive": return ParticlesAdditive;
                    case "particles/multiply": return ParticlesMultiply;
                }
                // Anything else with a BS/Mobile name of its own.
                for (int i = 0; i < Names.Count; i++)
                    if (string.Equals(Names[i], "BS/Mobile/" + rest, StringComparison.OrdinalIgnoreCase))
                        return Names[i];
                return Fallback;
            }

            // Toon shaders: Poiyomi (".poiyomi/...", "Hidden/Locked/.poiyomi/..."), lilToon, Unity Toon Shader and others.
            if (lower.Contains("poiyomi"))
                return lower.Contains("outline") || GetFloat(m, shader, "_EnableOutlines", 0f) > 0.5f ? ToonOutline : Toon;
            if (lower.Contains("toon"))
                return lower.Contains("outline") ? ToonOutline : Toon;

            // Built-in Standard.
            if (lower == "standard" || lower == "standard (specular setup)" || lower == "autodesk interactive")
                return PBR;

            // Text, sprites and UI.
            if (lower.StartsWith("textmeshpro/", StringComparison.Ordinal) || lower.StartsWith("sprites/", StringComparison.Ordinal)
                || lower.StartsWith("ui/", StringComparison.Ordinal))
                return Unlit;

            // Particles: built-in, legacy, mobile and anything else named as one.
            if (lower.Contains("particle"))
                return ParticleShaderFor(DetectRenderMode(m, shader, lower));

            // Built-in legacy and mobile shaders.
            if (lower.StartsWith("unlit/", StringComparison.Ordinal) || lower.StartsWith("mobile/unlit", StringComparison.Ordinal))
                return Unlit;
            string legacy = StripLegacyPrefix(lower);
            if (legacy != null)
            {
                if (legacy.StartsWith("parallax", StringComparison.Ordinal))
                    return Parallax;
                if (legacy.StartsWith("bumped specular", StringComparison.Ordinal) || legacy == "specular")
                    return BumpedSpecular;
                if (legacy.StartsWith("bumped diffuse", StringComparison.Ordinal))
                    return BumpedDiffuse;
                if (legacy == "diffuse" || legacy == "vertexlit" || legacy.StartsWith("diffuse ", StringComparison.Ordinal))
                    return Diffuse;
            }

            return Fallback;
        }

        static string ParticleShaderFor(RenderMode mode)
        {
            switch (mode)
            {
                case RenderMode.Additive: return ParticlesAdditive;
                case RenderMode.Multiply: return ParticlesMultiply;
                case RenderMode.Transparent: return ParticlesAlphaBlended;
                default: return Unlit; // opaque or cutout particles keep their depth with Unlit
            }
        }

        // "Legacy Shaders/Transparent/Cutout/Bumped Diffuse" -> "bumped diffuse"; null when not a legacy/mobile name.
        static string StripLegacyPrefix(string lower)
        {
            string rest;
            if (lower.StartsWith("legacy shaders/", StringComparison.Ordinal))
                rest = lower.Substring("legacy shaders/".Length);
            else if (lower.StartsWith("mobile/", StringComparison.Ordinal))
                rest = lower.Substring("mobile/".Length);
            else
                return null;
            if (rest.StartsWith("transparent/cutout/", StringComparison.Ordinal))
                rest = rest.Substring("transparent/cutout/".Length);
            else if (rest.StartsWith("transparent/", StringComparison.Ordinal))
                rest = rest.Substring("transparent/".Length);
            return rest;
        }

        // -------------------------------------------------------------------------------------------------------------
        // Conversion

        /// <summary>
        /// Switches <paramref name="m"/> to the app's copy of <paramref name="mobileShaderName"/> (from
        /// <see cref="AppShader"/>, never <c>Shader.Find</c>) and carries its look over: main texture (with tiling),
        /// main colour, normal map, emission, alpha cutoff, metallic / smoothness / specular, parallax, cull, sorting
        /// and the render mode (opaque, cutout, transparent, additive, multiply), then calls
        /// <see cref="SetupKeywordsAndRenderState"/>. Properties with the same name as the target's (a Poiyomi
        /// material's toon settings, for example) carry over as Unity keeps them when the shader changes. A material
        /// already on a BS/Mobile shader (the app's or a bundle's copy) keeps its properties and gets the app's copy.
        /// Returns false, changing nothing, when the material is null or the name isn't in the app's set.
        /// </summary>
        public static bool ConvertInPlace(Material m, string mobileShaderName)
        {
            if (m == null)
                return false;
            Shader target = AppShader(mobileShaderName);
            if (target == null)
                return false;

            Shader old = SafeShader(m);
            string oldName = old != null ? old.name : string.Empty;

            if (IsMobile(oldName))
            {
                // One of ours to another: the properties already share names.
                bool fromParticles = oldName.StartsWith(ParticlesPrefix, StringComparison.Ordinal)
                    && !target.name.StartsWith(ParticlesPrefix, StringComparison.Ordinal);
                m.shader = target;
                if (fromParticles && Has(m, target, "_RenderMode", false))
                {
                    m.SetFloat(RenderModeId, (float)ParticleMode(oldName));
                    SetFloatIfDeclared(m, target, "_VertexColor", 1f);
                }
                SetupKeywordsAndRenderState(m);
                return true;
            }

            Snapshot s = Read(m, old, Lower(oldName));
            m.shader = target;
            Apply(m, target, s);
            SetupKeywordsAndRenderState(m);
            return true;
        }

        /// <summary>
        /// <see cref="ConvertInPlace(Material, string)"/> with the target named by a shader. Only the name is used:
        /// the material gets the app's copy of that shader, whichever copy is passed in.
        /// </summary>
        public static bool ConvertInPlace(Material m, Shader mobileShader)
        {
            return mobileShader != null && ConvertInPlace(m, mobileShader.name);
        }

        /// <summary>
        /// Puts <paramref name="m"/> on the app's BS/Mobile shader that <see cref="MobileNameFor"/> picks for its
        /// current shader: the closest match, for tools that port materials. (On Quest the app instead draws foreign
        /// shaders with <see cref="Unlit"/>.) A material already on the app's copy only has its keywords and render
        /// state set up again. Returns false when the material is null or the app's shader set can't be loaded.
        /// </summary>
        public static bool ConvertToAppShader(Material m)
        {
            Shader current = SafeShader(m);
            if (m == null)
                return false;
            string target = MobileNameFor(current != null ? current.name : null, m);
            Shader app = AppShader(target);
            if (app == null)
                return false;
            if (current == app)
            {
                SetupKeywordsAndRenderState(m);
                return true;
            }
            return ConvertInPlace(m, target);
        }

        // What carries over from the foreign material, read before the shader changes.
        struct Snapshot
        {
            public bool HasMainTex;
            public Texture MainTex;
            public Vector2 MainScale, MainOffset;
            public bool HasColor;
            public Color Color;
            public Texture Normal;
            public float NormalScale;
            public Texture EmissionMap;
            public Color Emission;
            public float Cutoff;
            public float Metallic, Smoothness;
            public bool HasSmoothness;
            public Texture MetallicMap;
            public bool HasSpecular;
            public Color Specular;
            public Texture ParallaxMap;
            public float ParallaxScale;
            public bool HasParallax;
            public RenderMode Mode;
            public float Cull;
            public bool VertexColor;
            public bool AlphaOnly;
            public int QueueOffset;
            public bool Poiyomi;
            public float PoiLightingMode;
            public bool HasPoiShadowTint;
            public Color PoiShadowTint;
            public float PoiLightingCap;
        }

        static Snapshot Read(Material m, Shader shader, string lower)
        {
            var s = new Snapshot
            {
                Color = Color.white,
                MainScale = Vector2.one,
                MainOffset = Vector2.zero,
                NormalScale = 1f,
                Emission = Color.black,
                Cutoff = 0.5f,
                Smoothness = 0.5f,
                Cull = (float)CullMode.Back,
                PoiLightingMode = 1f,
                PoiLightingCap = 1f,
            };
            if (shader == null)
                return s;

            bool textOrSprite = lower.StartsWith("textmeshpro/", StringComparison.Ordinal) || lower.StartsWith("sprites/", StringComparison.Ordinal)
                || lower.StartsWith("ui/", StringComparison.Ordinal) || lower.StartsWith("universal render pipeline/2d/", StringComparison.Ordinal);
            bool particles = lower.Contains("particle");
            bool vrchatSimple = lower.StartsWith("vrchat/mobile/", StringComparison.Ordinal) && !lower.Contains("standard");
            s.Poiyomi = lower.Contains("poiyomi");

            // Main texture.
            string mainTex = FirstDeclared(shader, ShaderPropertyType.Texture, "_BaseMap", "_MainTex", "_BaseColorMap", "_Albedo")
                ?? FlaggedProperty(shader, ShaderPropertyFlags.MainTexture, ShaderPropertyType.Texture)
                ?? FirstColourTexture(m, shader);
            if (mainTex != null)
            {
                s.HasMainTex = true;
                s.MainTex = m.GetTexture(mainTex);
                s.MainScale = SafeVector2(m.GetTextureScale(mainTex), Vector2.one);
                s.MainOffset = SafeVector2(m.GetTextureOffset(mainTex), Vector2.zero);
            }
            // Font atlases (TextMeshPro's are Alpha8) hold only alpha: their colour reads black.
            s.AlphaOnly = lower.StartsWith("textmeshpro/", StringComparison.Ordinal)
                || (s.MainTex is Texture2D tex2D && tex2D.format == TextureFormat.Alpha8);

            // Main colour. Legacy particles' _TintColor is doubled by those shaders.
            string color = FirstDeclared(shader, ShaderPropertyType.Color, "_BaseColor", "_Color", "_MainColor", "_FaceColor")
                ?? FlaggedProperty(shader, ShaderPropertyFlags.MainColor, ShaderPropertyType.Color);
            if (color != null)
            {
                s.HasColor = true;
                s.Color = SafeColor(m.GetColor(color));
            }
            else if (FirstDeclared(shader, ShaderPropertyType.Color, "_TintColor") != null)
            {
                s.HasColor = true;
                s.Color = SafeColor(m.GetColor("_TintColor") * 2f);
            }

            // Normal map.
            string normal = FirstDeclared(shader, ShaderPropertyType.Texture, "_BumpMap", "_NormalMap");
            if (normal != null)
            {
                s.Normal = m.GetTexture(normal);
                s.NormalScale = GetFloat(m, shader, normal == "_BumpMap" ? "_BumpScale" : "_NormalScale", 1f);
            }

            // Emission: only when the foreign material has it switched on.
            string emissionColor = FirstDeclared(shader, ShaderPropertyType.Color, "_EmissionColor");
            if (emissionColor != null)
            {
                bool on = true;
                string toggle = FirstDeclared(shader, ShaderPropertyType.Float, "_EnableEmission", "_UseEmission", "_EmissionEnabled");
                if (toggle != null)
                    on = GetFloat(m, shader, toggle, 0f) > 0.5f;
                else if (DeclaresKeyword(shader, "_EMISSION"))
                    on = KeywordOn(m, shader, "_EMISSION");
                if (on)
                {
                    Color e = SafeColor(m.GetColor(emissionColor));
                    if (s.Poiyomi)
                        e *= Mathf.Clamp(GetFloat(m, shader, "_EmissionStrength", 0f), 0f, 100f);
                    s.Emission = e;
                    string emissionMap = FirstDeclared(shader, ShaderPropertyType.Texture, "_EmissionMap");
                    s.EmissionMap = emissionMap != null ? m.GetTexture(emissionMap) : null;
                }
            }

            s.Cutoff = Mathf.Clamp01(GetFloat(m, shader, FirstDeclared(shader, ShaderPropertyType.Float, "_Cutoff", "_AlphaCutoff") ?? "_Cutoff", 0.5f));

            // Metallic / smoothness (URP Lit, built-in Standard, VRChat Standard Lite).
            s.Metallic = Mathf.Clamp01(GetFloat(m, shader, "_Metallic", 0f));
            string metallicMap = FirstDeclared(shader, ShaderPropertyType.Texture, "_MetallicGlossMap");
            if (metallicMap != null)
                s.MetallicMap = m.GetTexture(metallicMap);
            bool standardFamily = lower == "standard" || lower == "autodesk interactive" || lower.StartsWith("vrchat/mobile/standard", StringComparison.Ordinal);
            if (standardFamily && s.MetallicMap != null && Declared(shader, "_GlossMapScale", ShaderPropertyType.Float))
            {
                s.Smoothness = GetFloat(m, shader, "_GlossMapScale", 1f);
                s.HasSmoothness = true;
            }
            else if (FirstDeclared(shader, ShaderPropertyType.Float, "_Smoothness", "_Glossiness") is string smooth)
            {
                s.Smoothness = GetFloat(m, shader, smooth, 0.5f);
                s.HasSmoothness = true;
            }
            else if (Declared(shader, "_Shininess", ShaderPropertyType.Float))
            {
                // Legacy specular power is _Shininess * 128; the BS/Mobile exponent is exp2(10 * smoothness + 1).
                float power = Mathf.Max(GetFloat(m, shader, "_Shininess", 0.078125f) * 128f, 2f);
                s.Smoothness = (Mathf.Log(power, 2f) - 1f) / 10f;
                s.HasSmoothness = true;
            }
            s.Smoothness = Mathf.Clamp01(s.Smoothness);

            // Specular colour (URP Simple Lit when its specular is on; legacy specular shaders).
            if (Declared(shader, "_SpecColor", ShaderPropertyType.Color))
            {
                bool on = !DeclaresKeyword(shader, "_SPECULAR_COLOR") || KeywordOn(m, shader, "_SPECULAR_COLOR") || KeywordOn(m, shader, "_SPECGLOSSMAP");
                s.HasSpecular = true;
                s.Specular = on ? SafeColor(m.GetColor("_SpecColor")) : Color.black;
            }

            // Parallax.
            if (Declared(shader, "_ParallaxMap", ShaderPropertyType.Texture))
            {
                s.HasParallax = true;
                s.ParallaxMap = m.GetTexture("_ParallaxMap");
                s.ParallaxScale = GetFloat(m, shader, "_Parallax", 0.02f);
            }

            s.Mode = DetectRenderMode(m, shader, lower);

            string cull = FirstDeclared(shader, ShaderPropertyType.Float, "_Cull", "_CullMode");
            if (cull != null)
                s.Cull = Mathf.Clamp(Mathf.Round(GetFloat(m, shader, cull, 2f)), 0f, 2f);
            else if (textOrSprite || particles)
                s.Cull = (float)CullMode.Off;

            s.VertexColor = textOrSprite || particles || vrchatSimple;

            // Sorting: URP's _QueueOffset, or a custom render queue relative to its mode's queue.
            if (Declared(shader, "_QueueOffset", ShaderPropertyType.Float))
                s.QueueOffset = ClampOffset(GetFloat(m, shader, "_QueueOffset", 0f));
            else
            {
                int queue = m.renderQueue;
                if (queue != shader.renderQueue)
                    s.QueueOffset = ClampOffset(queue - BaseQueue(s.Mode));
            }

            if (s.Poiyomi)
            {
                s.PoiLightingMode = GetFloat(m, shader, "_LightingMode", 5f);
                if (Declared(shader, "_LightingShadowColor", ShaderPropertyType.Color))
                {
                    s.HasPoiShadowTint = true;
                    s.PoiShadowTint = SafeColor(m.GetColor("_LightingShadowColor"));
                }
                bool capOn = !Declared(shader, "_LightingCapEnabled", ShaderPropertyType.Float) || GetFloat(m, shader, "_LightingCapEnabled", 1f) > 0.5f;
                s.PoiLightingCap = capOn ? GetFloat(m, shader, "_LightingCap", 1f) : 10f;
            }
            return s;
        }

        static void Apply(Material m, Shader target, Snapshot s)
        {
            if (s.HasMainTex && Declared(target, "_BaseMap", ShaderPropertyType.Texture))
            {
                m.SetTexture("_BaseMap", s.MainTex);
                m.SetTextureScale("_BaseMap", s.MainScale);
                m.SetTextureOffset("_BaseMap", s.MainOffset);
            }
            if (s.HasColor)
                SetColorIfDeclared(m, target, "_BaseColor", s.Color);

            if (Declared(target, "_BumpMap", ShaderPropertyType.Texture))
            {
                m.SetTexture("_BumpMap", s.Normal);
                SetFloatIfDeclared(m, target, "_BumpScale", s.NormalScale);
            }

            if (Declared(target, "_EmissionColor", ShaderPropertyType.Color))
            {
                m.SetColor("_EmissionColor", s.Emission);
                if (Declared(target, "_EmissionMap", ShaderPropertyType.Texture))
                    m.SetTexture("_EmissionMap", s.EmissionMap);
            }

            SetFloatIfDeclared(m, target, "_Cutoff", s.Cutoff);

            // PBR: a metallic map (R metallic, A smoothness) becomes the mask map with its G ignored as occlusion.
            if (Declared(target, "_MaskMap", ShaderPropertyType.Texture))
            {
                m.SetTexture("_MaskMap", s.MetallicMap);
                SetFloatIfDeclared(m, target, "_Metallic", s.MetallicMap != null ? 1f : s.Metallic);
                SetFloatIfDeclared(m, target, "_OcclusionStrength", s.MetallicMap != null ? 0f : 1f);
            }
            if (s.HasSmoothness)
                SetFloatIfDeclared(m, target, "_Smoothness", s.Smoothness);

            if (Declared(target, "_SpecColor", ShaderPropertyType.Color))
                m.SetColor("_SpecColor", s.HasSpecular ? s.Specular : Color.black);

            if (s.HasParallax && Declared(target, "_ParallaxMap", ShaderPropertyType.Texture))
            {
                m.SetTexture("_ParallaxMap", s.ParallaxMap);
                SetFloatIfDeclared(m, target, "_Parallax", Mathf.Clamp(s.ParallaxScale, 0.005f, 0.08f));
            }

            SetFloatIfDeclared(m, target, "_VertexColor", s.VertexColor ? 1f : 0f);
            SetFloatIfDeclared(m, target, "_Cull", s.Cull);
            SetFloatIfDeclared(m, target, "_QueueOffset", s.QueueOffset);

            SetFloatIfDeclared(m, target, "_RenderMode", (float)s.Mode);
            SetFloatIfDeclared(m, target, "_AlphaOnly", s.AlphaOnly ? 1f : 0f);

            if (s.Poiyomi && Declared(target, "_LightingMode", ShaderPropertyType.Float))
            {
                // Poiyomi's 0 (ramp) and 5 (flat) mean the same here; its other lighting types become the step.
                float lightingMode = Mathf.Round(s.PoiLightingMode);
                lightingMode = lightingMode == 0f || lightingMode == 5f ? lightingMode : 1f;
                m.SetFloat("_LightingMode", lightingMode);
                if (lightingMode == 0f && s.HasPoiShadowTint)
                    SetColorIfDeclared(m, target, "_ShadowColor", s.PoiShadowTint);
                SetFloatIfDeclared(m, target, "_LightingCap", Mathf.Clamp(s.PoiLightingCap, 0f, 10f));
            }
        }

        // -------------------------------------------------------------------------------------------------------------
        // Render mode detection

        /// <summary>
        /// The render mode a foreign material draws with, from its shader family's own settings (URP's _Surface,
        /// _Blend and _AlphaClip; the built-in Standard's and Poiyomi's _Mode), then its keywords, blend factors,
        /// render queue and RenderType tag. Opaque when nothing says otherwise.
        /// </summary>
        public static RenderMode DetectRenderMode(Material m)
        {
            Shader shader = SafeShader(m);
            return DetectRenderMode(m, shader, Lower(shader != null ? shader.name : string.Empty));
        }

        static RenderMode DetectRenderMode(Material m, Shader shader, string lower)
        {
            // Names that fix the blend.
            if (lower.Contains("particle") || lower.StartsWith("vrchat/", StringComparison.Ordinal) || lower.StartsWith("mobile/", StringComparison.Ordinal)
                || lower.StartsWith("legacy shaders/", StringComparison.Ordinal))
            {
                if (lower.Contains("additive")) return RenderMode.Additive;
                if (lower.Contains("multiply")) return RenderMode.Multiply;
                if (lower.Contains("alpha blended")) return RenderMode.Transparent;
            }
            if (lower.StartsWith("textmeshpro/", StringComparison.Ordinal))
                return lower.Contains("bitmap") ? RenderMode.Transparent : RenderMode.Cutout; // distance fields cut at 0.5
            if (lower.StartsWith("sprites/", StringComparison.Ordinal) || lower.StartsWith("ui/", StringComparison.Ordinal)
                || lower.StartsWith("universal render pipeline/2d/", StringComparison.Ordinal))
                return RenderMode.Transparent;
            if (lower.StartsWith("unlit/transparent cutout", StringComparison.Ordinal) || lower.Contains("transparent/cutout/"))
                return RenderMode.Cutout;
            if (lower.StartsWith("unlit/transparent", StringComparison.Ordinal) || lower.StartsWith("legacy shaders/transparent/", StringComparison.Ordinal))
                return RenderMode.Transparent;

            if (m == null || shader == null)
                return RenderMode.Opaque;

            // URP: _Surface (0 opaque, 1 transparent), _Blend (0 alpha, 1 premultiply, 2 additive, 3 multiply), _AlphaClip.
            if (Declared(shader, "_Surface", ShaderPropertyType.Float))
            {
                if (GetFloat(m, shader, "_Surface", 0f) >= 0.5f)
                {
                    switch (RoundMode(GetFloat(m, shader, "_Blend", 0f)))
                    {
                        case 2: return RenderMode.Additive;
                        case 3: return RenderMode.Multiply;
                        default: return RenderMode.Transparent;
                    }
                }
                return GetFloat(m, shader, "_AlphaClip", 0f) >= 0.5f ? RenderMode.Cutout : RenderMode.Opaque;
            }

            if (Declared(shader, "_Mode", ShaderPropertyType.Float) || Declared(shader, "_Mode", ShaderPropertyType.Int))
            {
                int mode = RoundMode(GetFloat(m, shader, "_Mode", 0f));
                if (lower.Contains("poiyomi"))
                {
                    // Opaque 0, Cutout 1, Fade 2, Transparent 3, Additive 4, Soft Additive 5, Multiplicative 6,
                    // 2x Multiplicative 7, TransClipping 9.
                    switch (mode)
                    {
                        case 0: return RenderMode.Opaque;
                        case 1: return RenderMode.Cutout;
                        case 2: case 3: case 9: return RenderMode.Transparent;
                        case 4: case 5: return RenderMode.Additive;
                        case 6: case 7: return RenderMode.Multiply;
                    }
                }
                else if (lower == "standard" || lower == "standard (specular setup)" || lower == "autodesk interactive")
                {
                    // Opaque 0, Cutout 1, Fade 2, Transparent 3.
                    switch (mode)
                    {
                        case 0: return RenderMode.Opaque;
                        case 1: return RenderMode.Cutout;
                        case 2: case 3: return RenderMode.Transparent;
                    }
                }
                else if (lower.StartsWith("particles/standard", StringComparison.Ordinal))
                {
                    // Opaque 0, Cutout 1, Fade 2, Transparent 3, Additive 4, Subtractive 5, Modulate 6.
                    switch (mode)
                    {
                        case 0: return RenderMode.Opaque;
                        case 1: return RenderMode.Cutout;
                        case 2: case 3: case 5: return RenderMode.Transparent;
                        case 4: return RenderMode.Additive;
                        case 6: return RenderMode.Multiply;
                    }
                }
            }

            // Keywords most shader families use.
            if (KeywordOn(m, shader, "_ALPHAMODULATE_ON")) return RenderMode.Multiply;
            if (KeywordOn(m, shader, "_SURFACE_TYPE_TRANSPARENT") || KeywordOn(m, shader, "_ALPHABLEND_ON") || KeywordOn(m, shader, "_ALPHAPREMULTIPLY_ON"))
                return RenderMode.Transparent;

            // Blend factors.
            if (Declared(shader, "_SrcBlend", ShaderPropertyType.Float) && Declared(shader, "_DstBlend", ShaderPropertyType.Float))
            {
                int src = RoundMode(GetFloat(m, shader, "_SrcBlend", 1f));
                int dst = RoundMode(GetFloat(m, shader, "_DstBlend", 0f));
                if (dst == (int)BlendMode.One) return RenderMode.Additive;
                if (src == (int)BlendMode.DstColor || dst == (int)BlendMode.SrcColor) return RenderMode.Multiply;
                if (dst == (int)BlendMode.OneMinusSrcAlpha) return RenderMode.Transparent;
            }

            if (KeywordOn(m, shader, "_ALPHATEST_ON")) return RenderMode.Cutout;

            int queue = m.renderQueue;
            string renderType = m.GetTag("RenderType", true, string.Empty);
            if (queue > 2500 || renderType == "Transparent") return RenderMode.Transparent;
            if (queue >= 2450 || renderType == "TransparentCutout") return RenderMode.Cutout;
            return RenderMode.Opaque;
        }

        static RenderMode ParticleMode(string particleShaderName)
        {
            if (particleShaderName == ParticlesAdditive) return RenderMode.Additive;
            if (particleShaderName == ParticlesMultiply) return RenderMode.Multiply;
            return RenderMode.Transparent;
        }

        // -------------------------------------------------------------------------------------------------------------
        // Light baking

        /// <summary>
        /// What a light baker needs to know about a BS/Mobile material: the colour it bounces, how it blocks light,
        /// the light it gives off, and whether it can show a baked lightmap. From <see cref="TryGetBakeSurface"/>.
        /// </summary>
        public struct BakeSurface
        {
            /// <summary>The base map (colour in RGB, opacity in A), or null when the material has none.</summary>
            public Texture BaseMap;
            /// <summary>The base map's tiling in xy and offset in zw: uv * xy + zw.</summary>
            public Vector4 BaseMapST;
            /// <summary>The base colour, linear. Multiplies the base map.</summary>
            public Color BaseColor;
            /// <summary>The mesh's vertex colours multiply the surface colour too.</summary>
            public bool VertexColor;
            /// <summary>The base map gives only the shape: the surface colour is <see cref="BaseColor"/> alone, its opacity the map's alpha.</summary>
            public bool AlphaOnly;
            /// <summary>How it draws. Opaque blocks light; Cutout blocks it where the opacity reaches <see cref="Cutoff"/>;
            /// Transparent lets through what its opacity doesn't cover; Additive and Multiply block none.</summary>
            public RenderMode Mode;
            /// <summary>Opacity below this is a hole, in Cutout.</summary>
            public float Cutoff;
            /// <summary>Off: both sides are drawn. Back: front faces only. Front: back faces only.</summary>
            public CullMode Cull;
            /// <summary>Both sides are drawn.</summary>
            public bool DoubleSided => Cull == CullMode.Off;
            /// <summary>The light the surface gives off, linear and HDR; black for none. Multiplies <see cref="EmissionMap"/> when there is one.</summary>
            public Color Emission;
            /// <summary>Read with the base map's UVs, so <see cref="BaseMapST"/> applies to it too. Null for none.</summary>
            public Texture EmissionMap;
            /// <summary>False for Unlit, Stereo and the particle shaders: they show their colour whatever the light.</summary>
            public bool Lit;
            /// <summary>The mesh sways in the wind, so light baked onto it would not follow.</summary>
            public bool Wind;
            /// <summary>The base map scrolls, so its colour at a point changes over time.</summary>
            public bool Scrolls;
            /// <summary>
            /// The surface can show a baked lightmap: its shader reads one (LIGHTMAP_ON), it draws solid (Opaque or
            /// Cutout) and it stands still. The mesh still needs lightmap UVs in its second UV channel.
            /// </summary>
            public bool ReceivesLightmap;
        }

        /// <summary>
        /// Describes <paramref name="m"/> for a light baker. False, and nothing filled in, when it isn't on a BS/Mobile
        /// shader. Reads the material only: nothing is changed.
        /// </summary>
        public static bool TryGetBakeSurface(Material m, out BakeSurface surface)
        {
            surface = default;
            Shader shader = SafeShader(m);
            if (shader == null || !IsMobile(shader.name))
                return false;

            bool particles = shader.name.StartsWith(ParticlesPrefix, StringComparison.Ordinal);
            surface.Lit = !particles && shader.name != Unlit && shader.name != Stereo;

            surface.BaseMapST = new Vector4(1f, 1f, 0f, 0f);
            if (Has(m, shader, "_BaseMap", true))
            {
                surface.BaseMap = m.GetTexture(BaseMapId);
                Vector2 scale = SafeVector2(m.GetTextureScale(BaseMapId), Vector2.one);
                Vector2 offset = SafeVector2(m.GetTextureOffset(BaseMapId), Vector2.zero);
                surface.BaseMapST = new Vector4(scale.x, scale.y, offset.x, offset.y);
            }
            // The material holds the colour as it was picked (sRGB); light is worked out in linear.
            // Each value is read as the kind the BS/Mobile shaders declare it: a shader that only carries one of their
            // names can declare it as anything.
            surface.BaseColor = Declared(shader, "_BaseColor", ShaderPropertyType.Color) ? SafeColor(m.GetColor(BaseColorId)).linear : Color.white;
            surface.VertexColor = particles || FloatOn(m, shader, VertexColorId, "_VertexColor");
            surface.AlphaOnly = FloatOn(m, shader, AlphaOnlyId, "_AlphaOnly");

            if (particles)
                surface.Mode = ParticleMode(shader.name);
            else if (Declared(shader, "_RenderMode", ShaderPropertyType.Float))
                surface.Mode = (RenderMode)RoundMode(m.GetFloat(RenderModeId), 0, (int)RenderMode.Multiply);
            surface.Cutoff = Declared(shader, "_Cutoff", ShaderPropertyType.Float) ? Mathf.Clamp01(SafeFloat(m.GetFloat(CutoffId), 0.5f)) : 0.5f;
            surface.Cull = Declared(shader, "_Cull", ShaderPropertyType.Float)
                ? (CullMode)Mathf.Clamp(Mathf.RoundToInt(SafeFloat(m.GetFloat(CullId), 2f)), 0, 2)
                : CullMode.Back;

            if (Declared(shader, "_EmissionColor", ShaderPropertyType.Color))
            {
                surface.Emission = SafeColor(m.GetColor(EmissionColorId));
                if (surface.Emission.maxColorComponent > 0f && Has(m, shader, "_EmissionMap", true))
                    surface.EmissionMap = m.GetTexture(EmissionMapId);
            }

            surface.Wind = Declared(shader, "_WindStrength", ShaderPropertyType.Float) && SafeFloat(m.GetFloat(WindStrengthId), 0f) > 0f;
            if (Declared(shader, "_ScrollSpeed", ShaderPropertyType.Vector))
            {
                Vector4 speed = m.GetVector(ScrollSpeedId);
                surface.Scrolls = SafeFloat(speed.x, 0f) != 0f || SafeFloat(speed.y, 0f) != 0f;
            }

            surface.ReceivesLightmap = surface.Lit && !surface.Wind && surface.Mode <= RenderMode.Cutout
                && shader.keywordSpace.FindKeyword("LIGHTMAP_ON").isValid;
            return true;
        }

        static bool FloatOn(Material m, Shader shader, int id, string name)
        {
            return Declared(shader, name, ShaderPropertyType.Float) && SafeFloat(m.GetFloat(id), 0f) > 0.5f;
        }

        // -------------------------------------------------------------------------------------------------------------
        // Keywords and render state

        /// <summary>
        /// Sets a BS/Mobile material's keywords and render state from its properties: _ALPHATEST_ON for cutout,
        /// _NORMALMAP when a normal map is assigned, _EMISSION when the emission colour isn't black, _WIND_ON (the shadow
        /// sways with the mesh) when Wind Strength is above zero (each only where the shader declares it);
        /// _ShadowColorMapOn when a shadow colour map is assigned; blend factors, depth write,
        /// alpha-to-coverage, render queue (with _QueueOffset) and RenderType for the render mode; the depth and shadow passes
        /// off for blended modes; the outline pass off when blended or zero width; double-sided global illumination (for a
        /// bake in Unity) when the back faces are drawn. Does nothing for other shaders.
        /// </summary>
        public static void SetupKeywordsAndRenderState(Material m)
        {
            Shader shader = SafeShader(m);
            if (shader == null || !IsMobile(shader.name))
                return;

            int offset = Has(m, shader, "_QueueOffset", false) ? ClampOffset(m.GetFloat(QueueOffsetId)) : 0;

            if (shader.name.StartsWith(ParticlesPrefix, StringComparison.Ordinal))
            {
                // Blend is fixed in the shader.
                m.renderQueue = (int)RenderQueue.Transparent + offset;
                m.SetOverrideTag("RenderType", "Transparent");
                return;
            }

            RenderMode mode = RenderMode.Opaque;
            if (Has(m, shader, "_RenderMode", false))
            {
                mode = (RenderMode)RoundMode(m.GetFloat(RenderModeId), 0, (int)RenderMode.Multiply);
                m.SetFloat(RenderModeId, (float)mode);
            }
            bool blended = mode >= RenderMode.Transparent;

            BlendMode src = BlendMode.One, dst = BlendMode.Zero, srcA = BlendMode.One, dstA = BlendMode.Zero;
            switch (mode)
            {
                case RenderMode.Transparent:
                    dst = BlendMode.OneMinusSrcAlpha; dstA = BlendMode.OneMinusSrcAlpha;
                    break;
                case RenderMode.Additive:
                    dst = BlendMode.One; srcA = BlendMode.Zero; dstA = BlendMode.One;
                    break;
                case RenderMode.Multiply:
                    src = BlendMode.DstColor; dst = BlendMode.OneMinusSrcAlpha; srcA = BlendMode.Zero; dstA = BlendMode.One;
                    break;
            }
            SetFloatIfDeclared(m, shader, SrcBlendId, "_SrcBlend", (float)src);
            SetFloatIfDeclared(m, shader, DstBlendId, "_DstBlend", (float)dst);
            SetFloatIfDeclared(m, shader, SrcBlendAlphaId, "_SrcBlendAlpha", (float)srcA);
            SetFloatIfDeclared(m, shader, DstBlendAlphaId, "_DstBlendAlpha", (float)dstA);
            SetFloatIfDeclared(m, shader, ZWriteId, "_ZWrite", blended ? 0f : 1f);
            SetFloatIfDeclared(m, shader, AlphaToMaskId, "_AlphaToMask", mode == RenderMode.Cutout ? 1f : 0f);
            if (Has(m, shader, "_Cull", false))
            {
                float cull = Mathf.Clamp(Mathf.Round(SafeFloat(m.GetFloat(CullId), 2f)), 0f, 2f);
                m.SetFloat(CullId, cull);
                // A bake in Unity lights and shadows a surface from both sides when its back is drawn (as URP's own
                // shaders do); otherwise the back of a leaf or a tent wall counts as the inside of a solid.
                bool bothSides = cull != (float)CullMode.Back;
                if (m.doubleSidedGI != bothSides)
                    m.doubleSidedGI = bothSides;
            }

            m.renderQueue = BaseQueue(mode) + offset;
            m.SetOverrideTag("RenderType", blended ? "Transparent" : mode == RenderMode.Cutout ? "TransparentCutout" : "Opaque");

            m.SetShaderPassEnabled("ShadowCaster", !blended);
            m.SetShaderPassEnabled("DepthOnly", !blended);
            m.SetShaderPassEnabled("DepthNormals", !blended);
            if (Has(m, shader, "_LineWidth", false))
                m.SetShaderPassEnabled("SRPDefaultUnlit", !blended && SafeFloat(m.GetFloat(LineWidthId), 0f) > 0f);

            SetKeyword(m, shader, "_ALPHATEST_ON", mode == RenderMode.Cutout);
            SetKeyword(m, shader, "_NORMALMAP", Has(m, shader, "_BumpMap", true) && m.GetTexture(BumpMapId) != null);
            SetKeyword(m, shader, "_EMISSION", Has(m, shader, "_EmissionColor", false) && SafeColor(m.GetColor(EmissionColorId)).maxColorComponent > 0f);
            SetKeyword(m, shader, "_WIND_ON", Has(m, shader, "_WindStrength", false) && SafeFloat(m.GetFloat(WindStrengthId), 0f) > 0f);
            SetFloatIfDeclared(m, shader, ShadowColorMapOnId, "_ShadowColorMapOn",
                Has(m, shader, "_ShadowColorTex", true) && m.GetTexture(ShadowColorTexId) != null ? 1f : 0f);
        }

        static int BaseQueue(RenderMode mode)
        {
            switch (mode)
            {
                case RenderMode.Opaque: return (int)RenderQueue.Geometry;
                case RenderMode.Cutout: return (int)RenderQueue.AlphaTest;
                default: return (int)RenderQueue.Transparent;
            }
        }

        static void SetKeyword(Material m, Shader shader, string name, bool on)
        {
            LocalKeyword keyword = FindKeyword(shader, name);
            if (keyword.isValid)
                m.SetKeyword(keyword, on);
        }

        // FindKeyword, unlike the LocalKeyword constructor, doesn't log when the shader lacks the keyword.
        static LocalKeyword FindKeyword(Shader shader, string name)
        {
            return shader != null ? shader.keywordSpace.FindKeyword(name) : default;
        }

        // Whether the material has a keyword on that its shader declares. Undeclared keywords count as off.
        static bool KeywordOn(Material m, Shader shader, string name)
        {
            LocalKeyword keyword = FindKeyword(shader, name);
            return keyword.isValid && m.IsKeywordEnabled(keyword);
        }

        // -------------------------------------------------------------------------------------------------------------
        // Safe property access

        static Shader SafeShader(Material m)
        {
            return m != null ? m.shader : null;
        }

        static string Lower(string name)
        {
            if (name == null)
                return string.Empty;
            if (name.Length > MaxNameLength)
                name = name.Substring(0, MaxNameLength);
            return name.Trim().ToLowerInvariant();
        }

        static bool Declared(Shader shader, string name, ShaderPropertyType type)
        {
            if (shader == null)
                return false;
            int index = shader.FindPropertyIndex(name);
            if (index < 0)
                return false;
            ShaderPropertyType actual = shader.GetPropertyType(index);
            if (type == ShaderPropertyType.Float)
                return actual == ShaderPropertyType.Float || actual == ShaderPropertyType.Range;
            if (type == ShaderPropertyType.Color)
                return actual == ShaderPropertyType.Color || actual == ShaderPropertyType.Vector;
            return actual == type;
        }

        // Whether the material's shader declares a texture (texture true) or a number / colour (texture false) by this name.
        static bool Has(Material m, Shader shader, string name, bool texture)
        {
            if (m == null || shader == null)
                return false;
            int index = shader.FindPropertyIndex(name);
            if (index < 0)
                return false;
            ShaderPropertyType type = shader.GetPropertyType(index);
            return texture ? type == ShaderPropertyType.Texture : type != ShaderPropertyType.Texture && type != ShaderPropertyType.Int;
        }

        // Words in a texture's name that say it isn't the colour (Shader Graph and hand-written shaders name theirs freely).
        static readonly string[] NotColourWords = { "normal", "bump", "mask", "emiss", "occlu", "metal", "rough", "smooth", "spec", "height", "parallax", "detail", "noise", "matcap", "ramp", "flow", "dissolve", "cube" };

        /// <summary>
        /// The first 2D texture the material has set, on a shader that names none as its main one: Shader Graph and hand-written
        /// shaders call theirs anything. Ones named as normal, mask, emission and the like are passed over.
        /// </summary>
        static string FirstColourTexture(Material m, Shader shader)
        {
            if (m == null || shader == null)
                return null;
            int count = Mathf.Min(shader.GetPropertyCount(), MaxPropertiesScanned);
            for (int i = 0; i < count; i++)
            {
                if (shader.GetPropertyType(i) != ShaderPropertyType.Texture || shader.GetPropertyTextureDimension(i) != TextureDimension.Tex2D)
                    continue;
                string name = shader.GetPropertyName(i);
                string lower = Lower(name);
                bool notColour = false;
                for (int w = 0; w < NotColourWords.Length && !notColour; w++)
                    notColour = lower.Contains(NotColourWords[w]);
                if (notColour)
                    continue;
                if (m.GetTexture(name) != null)
                    return name;
            }
            return null;
        }

        /// <summary>
        /// Whether the porting map (<see cref="MobileNameFor"/>) knows nothing of this shader and would only fall back: Shader
        /// Graph and hand-written shaders, which may draw with vertex colours.
        /// </summary>
        public static bool IsUnknownShader(string shaderName)
        {
            if (string.IsNullOrEmpty(shaderName) || IsMobile(shaderName))
                return false;
            string lower = Lower(shaderName);
            string[] known = { "universal render pipeline/", "vrchat/mobile/", "textmeshpro/", "sprites/", "ui/", "unlit/", "mobile/", "legacy shaders/" };
            for (int i = 0; i < known.Length; i++)
                if (lower.StartsWith(known[i], StringComparison.Ordinal))
                    return false;
            return !(lower.Contains("poiyomi") || lower.Contains("toon") || lower.Contains("particle")
                || lower == "standard" || lower == "standard (specular setup)" || lower == "autodesk interactive");
        }

        static string FirstDeclared(Shader shader, ShaderPropertyType type, params string[] names)
        {
            for (int i = 0; i < names.Length; i++)
                if (Declared(shader, names[i], type))
                    return names[i];
            return null;
        }

        static string FlaggedProperty(Shader shader, ShaderPropertyFlags flag, ShaderPropertyType type)
        {
            if (shader == null)
                return null;
            int count = Mathf.Min(shader.GetPropertyCount(), MaxPropertiesScanned);
            for (int i = 0; i < count; i++)
            {
                if ((shader.GetPropertyFlags(i) & flag) == 0)
                    continue;
                string name = shader.GetPropertyName(i);
                if (Declared(shader, name, type))
                    return name;
            }
            return null;
        }

        static bool DeclaresKeyword(Shader shader, string name)
        {
            return FindKeyword(shader, name).isValid;
        }

        static float GetFloat(Material m, Shader shader, string name, float fallback)
        {
            if (m == null || name == null)
                return fallback;
            if (Declared(shader, name, ShaderPropertyType.Float))
                return SafeFloat(m.GetFloat(name), fallback);
            if (Declared(shader, name, ShaderPropertyType.Int))
                return m.GetInteger(name);
            return fallback;
        }

        static void SetFloatIfDeclared(Material m, Shader shader, string name, float value)
        {
            if (Declared(shader, name, ShaderPropertyType.Float))
                m.SetFloat(name, value);
        }

        static void SetFloatIfDeclared(Material m, Shader shader, int id, string name, float value)
        {
            if (Declared(shader, name, ShaderPropertyType.Float))
                m.SetFloat(id, value);
        }

        static void SetColorIfDeclared(Material m, Shader shader, string name, Color value)
        {
            if (Declared(shader, name, ShaderPropertyType.Color))
                m.SetColor(name, value);
        }

        static float SafeFloat(float value, float fallback)
        {
            return float.IsNaN(value) || float.IsInfinity(value) ? fallback : value;
        }

        static Color SafeColor(Color c)
        {
            return new Color(SafeChannel(c.r), SafeChannel(c.g), SafeChannel(c.b), Mathf.Clamp01(SafeFloat(c.a, 1f)));
        }

        // HDR colours stay, within half precision; negatives and NaN don't.
        static float SafeChannel(float v)
        {
            return Mathf.Clamp(SafeFloat(v, 0f), 0f, 60000f);
        }

        static Vector2 SafeVector2(Vector2 v, Vector2 fallback)
        {
            return float.IsNaN(v.x) || float.IsNaN(v.y) || float.IsInfinity(v.x) || float.IsInfinity(v.y) ? fallback : v;
        }

        static int RoundMode(float value)
        {
            return float.IsNaN(value) || value < -1000f || value > 1000f ? -1 : Mathf.RoundToInt(value);
        }

        static int RoundMode(float value, int min, int max)
        {
            int v = RoundMode(value);
            return v < min ? min : v > max ? max : v;
        }

        static int ClampOffset(float value)
        {
            return Mathf.RoundToInt(Mathf.Clamp(SafeFloat(value, 0f), -QueueOffsetLimit, QueueOffsetLimit));
        }
    }
}
