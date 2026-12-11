using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace BS
{
    public enum ShaderType
    {
        Mobile,
        Custom
    }
    public enum MaterialSide
    {
        Front,
        Back,
        Double
    }
    [DefaultExecutionOrder(-1)]
    [RequireComponent(typeof(BSObjectId))]
    [WatchComponent]
    public partial class BSMaterial : BSComponentBase
    {
        public ShaderType shaderType = ShaderType.Custom;
        MeshRenderer _renderer;
        [Tooltip("The name of the shader to use for this material.")]
        [See(initial = "\"Unlit/Diffuse\"")][SerializeField] internal string shaderName = "Unlit/Diffuse";

        [Tooltip("The texture to apply to the material. Provide a valid URL, asset reference or a registered scheme reference such as cc0:{slug}/basecolor/{size}.")]
        [See(initial = "", isAssetReference = true)][SerializeField] internal string texture = "";// "https://cdn.glitch.global/7bdd46d4-73c4-47a1-b156-10440ceb99fb/GridBox_Default.png?v=1708022523716";

        [Tooltip("The color of the material in RGBA format.")]
        [See(initial = "1,1,1,1")][SerializeField] internal Vector4 color = new Vector4(1, 1, 1, 1);

        [Tooltip("Determines which side(s) of the material are rendered.")]
        [See(initial = "0")][SerializeField] internal MaterialSide side = MaterialSide.Front;

        [Tooltip("Enable to generate mipmaps for the texture (improves texture scaling).")]
        [See(initial = "false")][SerializeField] internal bool generateMipMaps = false;
        [See(initial = "")][SerializeField] internal string cacheBust = "";

        [Tooltip("Optional tangent-space normal map (URL, asset reference or scheme reference). Empty = off. Sampled linear; enables the _BS_NORMALMAP keyword on shaders that have it.")]
        [See(initial = "", isAssetReference = true)][SerializeField] internal string normalMap = "";

        [Tooltip("Optional roughness map, read from the GREEN channel (white = rough). Empty = off. May be the same texture as the AO map.")]
        [See(initial = "", isAssetReference = true)][SerializeField] internal string roughnessMap = "";

        [Tooltip("Optional ambient-occlusion map, read from the RED channel. Empty = off. May be the same texture as the roughness map.")]
        [See(initial = "", isAssetReference = true)][SerializeField] internal string aoMap = "";

        [Tooltip("UV tiling for UV-mapped shaders, tiles per metre for the triplanar shaders.")]
        [See(initial = "1")][SerializeField] internal float textureScale = 1f;

        [Tooltip("Normal map strength multiplier.")]
        [See(initial = "1")][SerializeField] internal float normalStrength = 1f;

        [Tooltip("Values for the shader's own properties, as JSON: {\"_Smoothness\": 0.8, \"_EmissionColor\": [1, 0.5, 0, 1], \"_EmissionMap\": \"https://...\"}. A number, true or false, [x, y] up to [x, y, z, w], or a texture reference. Only properties the shader declares are written.")]
        [See(initial = "")][SerializeField] internal string shaderProperties = "";

        [Tooltip("The part of this object's kit asset the material goes on, in place of the object's own mesh: \"/\" for the mesh on the asset's root, \"/Door/Handle\" for one below it, \"@1\" after it for a mesh's second material slot, \"*\" for every part. Empty = this object's own mesh. With no texture set the part keeps its own; the texture \"none\" takes it off.")]
        [See(initial = "")][SerializeField] internal string part = "";

        /// <summary>The <see cref="texture"/> of a part material that takes the part's own texture off. An empty one keeps it.</summary>
        public const string NoTexture = "none";
        internal const int MaxPartLength = 512;

        /// <summary>True when the material goes on a part of the object's kit asset (<see cref="part"/>), not on the object's own mesh.</summary>
        internal bool IsPartMaterial => !string.IsNullOrEmpty(part);

        // Said once: every change of a property comes back through the setup.
        bool warnedNoKitAsset;

        /// <summary>The widest a picture on the SideQuest CDN is fetched for a material (Get.Sized).</summary>
#if UNITY_ANDROID
        internal const int PictureMaxSize = 1024;
#else
        internal const int PictureMaxSize = 2048;
#endif
        /// <summary>
        /// The width of the small copy shown while the full picture downloads. A picker that shows its tiles at this
        /// same size (through <see cref="Get.Sized"/> and <see cref="Get.Texture"/>) leaves the copy in Get's cache,
        /// so a picture picked there shows at once.
        /// </summary>
        public const int PicturePreviewSize = 256;

        static readonly int MainTexId = Shader.PropertyToID("_MainTex");
        static readonly int NormalMapId = Shader.PropertyToID("_NormalMap");
        static readonly int RoughnessMapId = Shader.PropertyToID("_RoughnessMap");
        static readonly int AOMapId = Shader.PropertyToID("_AOMap");
        static readonly int CullId = Shader.PropertyToID("_Cull");
        static readonly int NormalStrengthId = Shader.PropertyToID("_NormalStrength");
        static readonly int TriplanarScaleId = Shader.PropertyToID("_TriplanarScale");
        // The BS/Mobile shaders' names for the main texture, the normal map and its strength (URP's).
        static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
        static readonly int BumpMapId = Shader.PropertyToID("_BumpMap");
        static readonly int BumpScaleId = Shader.PropertyToID("_BumpScale");
        static readonly int RenderModeId = Shader.PropertyToID("_RenderMode");
        const string KeywordNormalMap = "_BS_NORMALMAP";
        const string KeywordMaskMaps = "_BS_MASKMAPS";
        /// <summary>At or above this a colour's alpha is opaque (the value has been through float round trips).</summary>
        const float OpaqueAlpha = 0.999f;

        Texture2D defaultTexture;
        Texture2D mainTex;
        // Holds a colour from SetColor on this renderer alone; null until the first one.
        MaterialPropertyBlock tint;
        // Counts requests for a main texture, so that of several still loading only the latest takes effect.
        int textureRequest;
        // asset_ ids this component follows, per texture slot, so a replaced asset is re-assigned;
        // released when the slot resolves again and on destroy.
        readonly Dictionary<int, Action> assetFollowers = new Dictionary<int, Action>();

        private static Dictionary<string, Material> materialCache = new Dictionary<string, Material>();
        // Every material the cache has made, which tells a shared material from a creator's own whatever this component's
        // properties say. It keeps one dropped from materialCache: objects can still be drawing it.
        static readonly HashSet<Material> cachedMaterials = new HashSet<Material>();
        // The main textures SetTexture is loading, so an object that asks for the same material waits for the same load.
        static readonly Dictionary<Material, Task<bool>> textureLoads = new Dictionary<Material, Task<bool>>();
        // The latest request for the main texture of a creator's own material, which is written directly.
        static readonly ConditionalWeakTable<Material, object> ownTextureRequests = new ConditionalWeakTable<Material, object>();

        public static void ClearCache()
        {
            foreach (var material in cachedMaterials)
            {
                Destroy(material);
            }
            cachedMaterials.Clear();
            textureLoads.Clear();
            materialCache.Clear();
            BSShaderResolver.ClearCache();
        }

        // ------------------------------------------------------------------ texture sources

        static readonly Dictionary<string, IBSTextureSource> textureSources =
            new Dictionary<string, IBSTextureSource>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// Register a resolver for <c>&lt;scheme&gt;:&lt;path&gt;</c> texture references (see <see cref="IBSTextureSource"/>).
        /// Re-registering a scheme replaces the previous source.
        /// </summary>
        public static void RegisterTextureSource(IBSTextureSource source)
        {
            if (source == null || string.IsNullOrEmpty(source.Scheme)) return;
            textureSources[source.Scheme] = source;
        }

        public static bool UnregisterTextureSource(string scheme)
        {
            return !string.IsNullOrEmpty(scheme) && textureSources.Remove(scheme);
        }

        /// <summary>
        /// Splits <paramref name="reference"/> at its first colon and looks the scheme up. Checked
        /// BEFORE the URL path on purpose: "cc0:bark/basecolor/1024" is a well-formed absolute URI as
        /// far as <see cref="Uri.IsWellFormedUriString"/> is concerned, and would otherwise be handed
        /// to UnityWebRequest.
        /// </summary>
        internal static bool TryGetTextureSource(string reference, out IBSTextureSource source, out string path)
        {
            source = null;
            path = null;
            if (string.IsNullOrEmpty(reference)) return false;
            var colon = reference.IndexOf(':');
            if (colon <= 0 || colon == reference.Length - 1) return false;
            if (!textureSources.TryGetValue(reference.Substring(0, colon), out source)) return false;
            path = reference.Substring(colon + 1);
            return true;
        }

        // ------------------------------------------------------------------ material cache

        /// <summary>
        /// The material for this component's current property set. Materials are shared scene-wide:
        /// every BSMaterial with the same signature (every [See] property) draws with the same
        /// instance, which is why nothing per-object is ever written to one after creation.
        /// </summary>
        private Material GetCachedMaterial(out bool created) => GetCachedMaterial(GetSignature(), out created);

        private Material GetCachedMaterial(string signature, out bool created)
        {
            if (materialCache.TryGetValue(signature, out var cached) && cached != null)
            {
                created = false;
                return cached;
            }
            var material = new Material(BSShaderResolver.Find(shaderType == ShaderType.Custom ? shaderName : BSShaderResolver.DefaultShader));
            materialCache[signature] = material;
            cachedMaterials.Add(material);
            created = true;
            return material;
        }
        internal override void StartStuff()
        {
            if (!valuesApplied)
            {
                // Placed in the Inspector, so nothing has applied the fields yet (see valuesApplied).
                // The exception is every value still at its default on a renderer that already has a
                // material: that is a JS handle on the creator's own material, from when Inspector
                // values never applied, and building one would swap it for a plain white
                // Unlit/Diffuse. It's left alone until a property is set, as before.
                var meshRenderer = GetComponent<MeshRenderer>();
                if (meshRenderer != null && meshRenderer.sharedMaterial != null && HasDefaultValues())
                {
                    _ = SetupMaterial();
                }
                else
                {
                    ReSetup();
                }
            }
        }

        bool HasDefaultValues() =>
            shaderType == ShaderType.Custom && shaderName == "Unlit/Diffuse" && string.IsNullOrEmpty(texture) &&
            color == new Vector4(1, 1, 1, 1) && side == MaterialSide.Front && !generateMipMaps &&
            string.IsNullOrEmpty(cacheBust) && string.IsNullOrEmpty(normalMap) && string.IsNullOrEmpty(roughnessMap) &&
            string.IsNullOrEmpty(aoMap) && textureScale == 1f && normalStrength == 1f &&
            string.IsNullOrEmpty(shaderProperties) && string.IsNullOrEmpty(part);

        internal override void UpdateStuff()
        {

        }
        internal void UpdateCallback(List<PropertyName> changedProperties)
        {
            valuesApplied = true;
            // Text past the limit is never read (ParseShaderProperties), so it isn't kept either: it would ride in
            // every cache key this object makes.
            if (shaderProperties != null && shaderProperties.Length > MaxShaderPropertiesLength)
            {
                shaderProperties = "";
            }
            // The same for a part: no kit asset has a name this long, and it rides in the cache key too.
            if (part != null && part.Length > MaxPartLength)
            {
                part = "";
            }
            _ = SetupMaterial(changedProperties);
        }
        async Task SetupMaterial(List<PropertyName> changedProperties = null)
        {
            try
            {

                if (defaultTexture == null)
                {
                    defaultTexture = Resources.Load<Texture2D>("Images/GridBox_Default");
                }
                if (IsPartMaterial || (changedProperties != null && changedProperties.Contains(PropertyName.part)))
                {
                    // The kit asset shares its parts out again: this material's part, and any it has just left.
                    var kit = GetComponent<BSKitAsset>();
                    if (kit != null)
                    {
                        kit.ApplyPartMaterials();
                    }
                    else if (IsPartMaterial && !warnedNoKitAsset)
                    {
                        warnedNoKitAsset = true;
                        Debug.LogWarning($"[BSMaterial] '{name}' names the part '{part}', but the object has no kit asset: the material goes on nothing until it has one.");
                    }
                }
                if (IsPartMaterial)
                {
                    // Never the object's own renderer, which a kit asset's object does not have (and one must not be made).
                    if (changedProperties != null && changedProperties.Contains(PropertyName.texture) && !string.IsNullOrEmpty(texture) && texture != NoTexture)
                    {
                        scene.link.Send(APICommands.EVENT + APICommands.LOADED + MessageDelimiters.PRIMARY + cid);
                    }
                    SetLoadedIfNot();
                    return;
                }
                _renderer = GetComponent<MeshRenderer>();
                if (_renderer == null)
                {
                    _renderer = gameObject.AddComponent<MeshRenderer>();
                }
                if (changedProperties != null && changedProperties.Count > 0)
                {
                    if (changedProperties.Contains(PropertyName.texture))
                    {
                        textureRequest++;
                    }
                    // The cached material is a pure function of the signature, so ANY property change
                    // re-resolves it and the renderer always points at the instance for its current
                    // properties. Previously only a shaderName change swapped materials and every
                    // other edit mutated the shared instance in place, which changed every object
                    // that still had the old signature.
                    var material = GetCachedMaterial(out var created);
                    _renderer.sharedMaterial = material;
                    if (tint != null && changedProperties.Contains(PropertyName.color))
                    {
                        ApplyTint(new Color(color.x, color.y, color.z, color.w));
                    }
                    if (created)
                    {
                        await ApplyProperties(material);
                    }
                    else
                    {
                        // A cached material can hold a live asset_ texture (a browser's) that nothing
                        // follows any more: the component that created it was destroyed, e.g. on a page
                        // reload. Follow those references from this component too, or the material keeps
                        // a texture that the next resize destroys (a black screen).
                        await FollowAssetSlots(material);
                    }
                    if (changedProperties.Contains(PropertyName.texture) && !string.IsNullOrEmpty(texture))
                    {
                        scene.link.Send(APICommands.EVENT + APICommands.LOADED + MessageDelimiters.PRIMARY + cid);
                    }
                }
            }
            catch { }
            SetLoadedIfNot();
        }

        /// <summary>Resolve and follow only the slots that reference a registry asset (asset_...).</summary>
        async Task<bool> FollowAssetSlots(Material material)
        {
            var tasks = new List<Task>();
            void Follow(int propertyId, string reference, bool linear, bool isMain)
            {
                if (!string.IsNullOrEmpty(reference) && reference.StartsWith("asset_"))
                    tasks.Add(SetTextureSlot(material, propertyId, reference, linear, isMain));
                else
                    UnfollowAsset(propertyId); // it named an asset before, on a material this object has left
            }
            var slots = new Slots(material);
            var values = ShaderValues(material);
            UnfollowOtherSlots(slots, values);
            Follow(slots.NormalMap, normalMap, true, false);
            Follow(RoughnessMapId, roughnessMap, true, false);
            Follow(AOMapId, aoMap, true, false);
            foreach (var value in values)
            {
                if (value.Texture != null) Follow(value.Id, value.Texture, value.Linear, false);
            }
            Follow(slots.MainTex, texture, false, true);
            await Task.WhenAll(tasks);
            return true;
        }

        /// <summary>
        /// Writes every property onto a freshly created material. Only the main texture is awaited
        /// (it gates the LOADED event, as before); the optional maps land whenever they arrive.
        /// A material whose main texture never came leaves the cache, or the next request for it
        /// would find it and load nothing. False in that case.
        /// </summary>
        async Task<bool> ApplyProperties(Material material, bool waitForTexture = false, string cacheKey = null, Material partOriginal = null)
        {
            var signature = cacheKey ?? GetSignature();
            var slots = new Slots(material);
            BSShaderResolver.SetColor(material, new Color(color.x, color.y, color.z, color.w));
            if (material.HasProperty(CullId))
            {
                material.SetFloat(CullId, 2 - (int)side);
            }
            if (material.HasProperty(slots.MainTex))
            {
                material.SetTextureScale(slots.MainTex, new Vector2(textureScale, textureScale));
            }
            if (material.HasProperty(TriplanarScaleId))
            {
                material.SetFloat(TriplanarScaleId, textureScale);
            }
            // A part material with no texture of its own keeps the part's: a kit piece's colours are in it.
            if (partOriginal != null && string.IsNullOrEmpty(texture) && material.HasProperty(slots.MainTex) &&
                TryGetMainTexture(partOriginal, out var kept, out var tiling, out var offset))
            {
                material.SetTexture(slots.MainTex, kept);
                material.SetTextureScale(slots.MainTex, tiling * textureScale);
                material.SetTextureOffset(slots.MainTex, offset);
            }
            if (material.HasProperty(slots.NormalStrength))
            {
                material.SetFloat(slots.NormalStrength, normalStrength);
            }
            SetKeyword(material, KeywordNormalMap, !string.IsNullOrEmpty(normalMap));
            SetKeyword(material, KeywordMaskMaps, !string.IsNullOrEmpty(roughnessMap) || !string.IsNullOrEmpty(aoMap));

            var values = ShaderValues(material);
            var blendGiven = false;
            foreach (var value in values)
            {
                if (value.Texture != null) continue;
                Write(material, value);
                blendGiven |= value.Id == RenderModeId;
            }
            if (slots.Mobile)
            {
                // No blend mode given: see-through when the colour is, as the Unlit/Diffuse pair is picked by its alpha.
                if (!blendGiven && material.HasProperty(RenderModeId))
                {
                    var mode = color.w < OpaqueAlpha ? MobileShaders.RenderMode.Transparent : MobileShaders.RenderMode.Opaque;
                    material.SetFloat(RenderModeId, (float)mode);
                }
                MobileShaders.SetupKeywordsAndRenderState(material);
            }

            UnfollowOtherSlots(slots, values);
            _ = SetTextureSlot(material, slots.NormalMap, normalMap, linear: true, isMain: false);
            _ = SetTextureSlot(material, RoughnessMapId, roughnessMap, linear: true, isMain: false);
            _ = SetTextureSlot(material, AOMapId, aoMap, linear: true, isMain: false);
            foreach (var value in values)
            {
                if (value.Texture != null) _ = SetTextureSlot(material, value.Id, value.Texture, value.Linear, isMain: false);
            }
            // "none" on a part material is no texture at all, not an address that failed.
            var main = IsPartMaterial && texture == NoTexture ? "" : texture;
            var loaded = await SetTextureSlot(material, slots.MainTex, main, linear: false, isMain: true, waitForTexture);
            if (!loaded)
            {
                materialCache.Remove(signature);
            }
            return loaded;
        }

        // ------------------------------------------------------------------ a kit asset's parts

        /// <summary>
        /// The material this component puts on a part of the object's kit asset that drew <paramref name="original"/>
        /// when the asset spawned. Shared like every other: the same values on parts that drew the same material are
        /// one instance. Called by <see cref="BSKitAsset.ApplyPartMaterials"/>, which owns what each part draws.
        /// </summary>
        internal Material PartMaterial(Material original)
        {
            // The part's own texture is written on the material, so each texture kept is its own material.
            var keeps = original != null && string.IsNullOrEmpty(texture);
            var key = keeps ? GetSignature() + "|part" + original.GetInstanceID() : GetSignature();
            var material = GetCachedMaterial(key, out var created);
            _ = SetupPartMaterial(material, created, key, keeps ? original : null);
            return material;
        }

        async Task SetupPartMaterial(Material material, bool created, string key, Material original)
        {
            try
            {
                if (created)
                {
                    await ApplyProperties(material, false, key, original);
                }
                else
                {
                    // As on the object's own renderer: a cached material can hold an asset_ texture nothing follows.
                    // One component follows one material per slot, so of several parts the last one's is followed.
                    await FollowAssetSlots(material);
                }
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }
        }

        /// <summary>
        /// A material's main texture with its tiling and offset: the property its shader marks [MainTexture], else
        /// _BaseMap, else _MainTex. False when it has none or the slot is empty. (Material.mainTexture logs an error
        /// on a shader with neither name, which some of the kit's graph shaders are.)
        /// </summary>
        internal static bool TryGetMainTexture(Material material, out Texture texture, out Vector2 tiling, out Vector2 offset)
        {
            texture = null;
            tiling = Vector2.one;
            offset = Vector2.zero;
            if (material == null || material.shader == null) return false;
            var shader = material.shader;
            int id = -1;
            for (int i = 0, count = shader.GetPropertyCount(); i < count; i++)
            {
                if (shader.GetPropertyType(i) != ShaderPropertyType.Texture) continue;
                if ((shader.GetPropertyFlags(i) & ShaderPropertyFlags.MainTexture) == 0) continue;
                id = shader.GetPropertyNameId(i);
                break;
            }
            if (id < 0) id = material.HasProperty(BaseMapId) ? BaseMapId : material.HasProperty(MainTexId) ? MainTexId : -1;
            if (id < 0) return false;
            texture = material.GetTexture(id);
            tiling = material.GetTextureScale(id);
            offset = material.GetTextureOffset(id);
            return texture != null;
        }

        // ------------------------------------------------------------------ the shader's own properties

        /// <summary>
        /// Where the fixed fields land on a material. The BS/Mobile shaders use URP's names (_BaseMap, _BumpMap,
        /// _BumpScale); every other shader gets the names it always got.
        /// </summary>
        readonly struct Slots
        {
            public readonly bool Mobile;
            public readonly int MainTex, NormalMap, NormalStrength;

            public Slots(Material material)
            {
                Mobile = material != null && material.shader != null && MobileShaders.IsMobile(material.shader.name);
                MainTex = Mobile ? BaseMapId : MainTexId;
                NormalMap = Mobile ? BumpMapId : NormalMapId;
                NormalStrength = Mobile ? BumpScaleId : NormalStrengthId;
            }
        }

        /// <summary>One entry of <see cref="shaderProperties"/> that the material's shader declares.</summary>
        internal struct ShaderValue
        {
            public int Id;
            public ShaderPropertyType Type;
            /// <summary>A number in x, or a colour or vector.</summary>
            public Vector4 Value;
            /// <summary>The reference of a texture property; null for the other types.</summary>
            public string Texture;
            public bool Linear;
        }

        internal const int MaxShaderPropertiesLength = 16384;
        internal const int MaxShaderProperties = 64;
        const float MaxNumber = 1000000f;
        // Above 1 for emission that blooms; bounded so a page can't whiten the view.
        const float MaxColourChannel = 64f;

        // What the fixed fields write on each family: an entry for one of these would fight its field, so the field has it.
        static readonly HashSet<string> FixedProperties = new HashSet<string>(StringComparer.Ordinal)
        {
            "_MainTex", "_Color", "_BaseColor", "_Cull", "_NormalMap", "_NormalStrength", "_RoughnessMap", "_AOMap", "_TriplanarScale",
        };
        // And on the BS/Mobile shaders.
        static readonly HashSet<string> FixedMobileProperties = new HashSet<string>(StringComparer.Ordinal)
        {
            "_BaseMap", "_Color", "_BaseColor", "_Cull", "_BumpMap", "_BumpScale",
        };
        // Render state is never taken from a page, on any shader: blending, depth, culling and stencil decide what draws
        // over what. The BS/Mobile shaders work theirs out from _RenderMode (MobileShaders.SetupKeywordsAndRenderState).
        static readonly HashSet<string> RenderStateProperties = new HashSet<string>(StringComparer.Ordinal)
        {
            "_SrcBlend", "_DstBlend", "_SrcBlendAlpha", "_DstBlendAlpha", "_BlendOp", "_ZWrite", "_ZTest", "_ZClip",
            "_AlphaToMask", "_ColorMask", "_Cull", "_CullMode",
        };

        static bool IsRenderState(string name) =>
            RenderStateProperties.Contains(name) || name.StartsWith("_Stencil", StringComparison.Ordinal);
        // Words in a texture property's name that say it holds data, read without the sRGB curve.
        static readonly string[] DataMapWords = { "bump", "normal", "mask", "parallax", "height", "rough", "metal", "occlusion", "smooth" };

        static readonly List<ShaderValue> NoShaderValues = new List<ShaderValue>();
        string parsedProperties;
        Shader parsedShader;
        List<ShaderValue> parsedValues;

        /// <summary><see cref="shaderProperties"/> as the entries <paramref name="material"/>'s shader takes, read once per text and shader.</summary>
        List<ShaderValue> ShaderValues(Material material)
        {
            if (string.IsNullOrEmpty(shaderProperties) || material == null || material.shader == null) return NoShaderValues;
            if (parsedValues == null || parsedProperties != shaderProperties || parsedShader != material.shader)
            {
                parsedProperties = shaderProperties;
                parsedShader = material.shader;
                parsedValues = ParseShaderProperties(shaderProperties, material.shader);
            }
            return parsedValues;
        }

        /// <summary>
        /// Reads a JSON map of shader property name to value, keeping what <paramref name="shader"/> declares with a
        /// value of the declared kind: a number or true / false for a Float, Range (held to its limits) or Int; three or
        /// four numbers for a Color; two to four for a Vector; a texture reference for a 2D Texture. Everything else is
        /// left out without a word: the text comes from a page. The fixed fields' own properties are left to them.
        /// </summary>
        internal static List<ShaderValue> ParseShaderProperties(string json, Shader shader)
        {
            var values = new List<ShaderValue>();
            if (string.IsNullOrEmpty(json) || json.Length > MaxShaderPropertiesLength || shader == null) return values;
            JObject map;
            try
            {
                map = JObject.Parse(json);
            }
            catch (Exception)
            {
                return values;
            }
            var taken = MobileShaders.IsMobile(shader.name) ? FixedMobileProperties : FixedProperties;
            foreach (var entry in map)
            {
                if (values.Count >= MaxShaderProperties) break;
                if (string.IsNullOrEmpty(entry.Key) || taken.Contains(entry.Key) || IsRenderState(entry.Key) || entry.Value == null) continue;
                var index = shader.FindPropertyIndex(entry.Key);
                if (index < 0) continue;
                var value = new ShaderValue { Id = Shader.PropertyToID(entry.Key), Type = shader.GetPropertyType(index) };
                switch (value.Type)
                {
                    case ShaderPropertyType.Float:
                    case ShaderPropertyType.Int:
                        if (!TryNumber(entry.Value, out var number)) continue;
                        value.Value = new Vector4(Mathf.Clamp(number, -MaxNumber, MaxNumber), 0f, 0f, 0f);
                        break;
                    case ShaderPropertyType.Range:
                        if (!TryNumber(entry.Value, out var inRange)) continue;
                        var limits = shader.GetPropertyRangeLimits(index);
                        value.Value = new Vector4(Mathf.Clamp(inRange, limits.x, limits.y), 0f, 0f, 0f);
                        break;
                    case ShaderPropertyType.Color:
                        if (!TryNumbers(entry.Value, 3, 0f, MaxColourChannel, 1f, out var colour)) continue;
                        value.Value = colour;
                        break;
                    case ShaderPropertyType.Vector:
                        if (!TryNumbers(entry.Value, 2, -MaxNumber, MaxNumber, 0f, out var vector)) continue;
                        value.Value = vector;
                        break;
                    case ShaderPropertyType.Texture:
                        if (entry.Value.Type != JTokenType.String || shader.GetPropertyTextureDimension(index) != TextureDimension.Tex2D) continue;
                        value.Texture = (string)entry.Value ?? "";
                        value.Linear = IsDataMap(entry.Key);
                        break;
                    default:
                        continue;
                }
                values.Add(value);
            }
            return values;
        }

        static bool TryNumber(JToken token, out float number)
        {
            number = 0f;
            switch (token.Type)
            {
                case JTokenType.Boolean:
                    number = (bool)token ? 1f : 0f;
                    return true;
                case JTokenType.Integer:
                case JTokenType.Float:
                    number = (float)(double)token;
                    return !float.IsNaN(number) && !float.IsInfinity(number);
                default:
                    return false;
            }
        }

        // An array of at least `least` and at most four numbers, each held between min and max; w is `missingW` when not given.
        static bool TryNumbers(JToken token, int least, float min, float max, float missingW, out Vector4 numbers)
        {
            numbers = new Vector4(0f, 0f, 0f, missingW);
            if (!(token is JArray array) || array.Count < least || array.Count > 4) return false;
            for (var i = 0; i < array.Count; i++)
            {
                if (!TryNumber(array[i], out var number)) return false;
                numbers[i] = Mathf.Clamp(number, min, max);
            }
            return true;
        }

        static bool IsDataMap(string propertyName)
        {
            foreach (var word in DataMapWords)
            {
                if (propertyName.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            }
            return false;
        }

        static void Write(Material material, ShaderValue value)
        {
            switch (value.Type)
            {
                case ShaderPropertyType.Color:
                    material.SetColor(value.Id, new Color(value.Value.x, value.Value.y, value.Value.z, value.Value.w));
                    break;
                case ShaderPropertyType.Vector:
                    material.SetVector(value.Id, value.Value);
                    break;
                case ShaderPropertyType.Int:
                    material.SetInteger(value.Id, Mathf.RoundToInt(value.Value.x));
                    break;
                default:
                    material.SetFloat(value.Id, value.Value.x);
                    break;
            }
        }

        static void SetKeyword(Material material, string keyword, bool enabled)
        {
            // A local keyword the shader does not declare (any custom shader) is simply not there
            // to set. Looked up through the keyword space, not the LocalKeyword constructor: the
            // constructor logs an error for an unknown name, and every material on a shader other
            // than the four diffuse ones would trip it twice.
            var local = material.shader.keywordSpace.FindKeyword(keyword);
            if (!local.isValid) return;
            material.SetKeyword(local, enabled);
        }

        /// <summary>
        /// Colours this object. The cached material is shared with every BSMaterial of the same signature, so the
        /// colour goes in a block on this renderer. A creator's own material is written directly.
        /// </summary>
        public void SetColor(Color color)
        {
            if (_renderer == null) return;
            if (DrawsCachedMaterial())
            {
                ApplyTint(color);
            }
            else
            {
                BSShaderResolver.SetColor(_renderer.sharedMaterial, color);
            }
        }

        void ApplyTint(Color color)
        {
            tint ??= new MaterialPropertyBlock();
            _renderer.GetPropertyBlock(tint);
            BSShaderResolver.SetColor(tint, color);
            _renderer.SetPropertyBlock(tint);
        }

        /// <summary>
        /// Changes this object's main texture. On a cached material that means a different signature, so this object
        /// moves to that material once the new texture has arrived, and stays as it is if it never does. Of several
        /// requests the latest counts. A creator's own material is written directly.
        /// </summary>
        public async Task SetTexture(string texture)
        {
            if (_renderer == null || _renderer.sharedMaterial == null) return;
            if (string.IsNullOrEmpty(texture) || !DrawsCachedMaterial())
            {
                await SetTextureSlot(_renderer.sharedMaterial, new Slots(_renderer.sharedMaterial).MainTex, texture, linear: false, isMain: true);
                return;
            }
            var request = ++textureRequest;
            // ApplyProperties and FollowAssetSlots read the properties before their first await, so the field only needs
            // the new reference for this long. It goes back at once: it says what this object draws, and the load can fail.
            var drawn = this.texture;
            this.texture = texture;
            var signature = GetSignature();
            var material = GetCachedMaterial(out var created);
            if (created)
            {
                textureLoads[material] = ApplyProperties(material, waitForTexture: true);
            }
            if (!textureLoads.TryGetValue(material, out var load))
            {
                load = FollowAssetSlots(material);
            }
            this.texture = drawn;

            var loaded = await load;
            textureLoads.Remove(material);
            if (request != textureRequest || _renderer == null) return;
            if (!loaded)
            {
                // The load took this component's asset slots with it, and this object still draws the old material.
                await FollowAssetSlots(_renderer.sharedMaterial);
                return;
            }
            this.texture = texture;
            if (GetSignature() == signature)
            {
                _renderer.sharedMaterial = material;
            }
            else
            {
                // Another property changed while the texture loaded, so this object needs the material for all of them.
                await SetupMaterial(new List<PropertyName> { PropertyName.texture });
            }
        }

        bool DrawsCachedMaterial() => cachedMaterials.Contains(_renderer.sharedMaterial);

        /// <summary>
        /// Resolves a texture reference and assigns it to one slot of <paramref name="material"/>.
        /// Accepted forms, checked in this order: empty (leave the shader default), an
        /// <c>asset_</c> registry id, a registered <see cref="IBSTextureSource"/> scheme, a web address (see <see cref="PageUrl"/>).
        /// False when the reference gave nothing to show. A source's full-size file is only waited for, and only then
        /// counts, with <paramref name="waitForTexture"/> and no preview showing.
        /// </summary>
        async Task<bool> SetTextureSlot(Material material, int propertyId, string reference, bool linear, bool isMain, bool waitForTexture = false)
        {
            try
            {
                UnfollowAsset(propertyId);
                if (material == null || !material.HasProperty(propertyId) || string.IsNullOrEmpty(reference))
                {
                    return true;
                }
                // A cached material has the one texture its signature names, so what arrives for it always belongs.
                // Of several requests for a creator's own material the latest counts: a slower one must not undo it.
                object request = null;
                if (isMain && !cachedMaterials.Contains(material))
                {
                    request = new object();
                    ownTextureRequests.Remove(material);
                    ownTextureRequests.Add(material, request);
                }

                if (reference.StartsWith("asset_"))
                {
                    // It's an asset reference - look it up in the asset registry, and keep following the
                    // id so an asset registered later or replaced (a browser's texture) is assigned too.
                    FollowAsset(material, propertyId, reference, isMain);
                    var asset = BSAssetRegistry.Instance.GetAsset<Texture2D>(reference);
                    if (asset != null)
                    {
                        Debug.Log($"Using texture asset from registry: {reference}");
                        Assign(material, propertyId, asset, isMain);
                    }
                    else
                    {
                        Debug.LogWarning($"Texture asset not found in registry: {reference}");
                    }
                    return true;
                }

                if (TryGetTextureSource(reference, out var source, out var path))
                {
                    var previewed = false;
                    var task = source.Resolve(path, linear, true, preview =>
                    {
                        previewed |= preview != null;
                        if (StillWanted(material, request)) Assign(material, propertyId, preview, isMain);
                    });
                    // The preview (when the source has one) is already showing; the full-size file
                    // must not gate the LOADED event or the world load behind a 4K download.
                    var swap = SwapWhenDone(material, propertyId, task, isMain, reference, request);
                    return !waitForTexture || previewed || await swap;
                }

                // Original URL-based texture loading
                if (!Uri.IsWellFormedUriString(reference, UriKind.Absolute) || PageUrl.Refuse(reference, nameof(BSMaterial)))
                {
                    return false;
                }
                // A picture on the SideQuest CDN: fetched at most PictureMaxSize wide, and a small copy shown first
                // (the size the world editor's picture tiles use, so a picture picked there is usually already held).
                var sized = Get.Sized(reference, PictureMaxSize);
                if (sized != reference)
                {
                    var fullTask = Get.Texture(sized, linear, generateMipMaps);
                    var previewed = false;
                    try
                    {
                        var preview = await Get.Texture(Get.Sized(reference, PicturePreviewSize), linear, false);
                        if (!fullTask.IsCompleted && preview != null)
                        {
                            if (StillWanted(material, request)) Assign(material, propertyId, preview, isMain);
                            previewed = true;
                        }
                    }
                    catch (Exception e)
                    {
                        Debug.Log("Could not get the preview of " + reference + ": " + e.Message);
                    }
                    var swap = SwapWhenDone(material, propertyId, fullTask, isMain, reference, request);
                    return !waitForTexture || previewed || await swap;
                }
                var downloaded = await Get.Texture(reference, linear, generateMipMaps);
                if (StillWanted(material, request)) Assign(material, propertyId, downloaded, isMain);
                return downloaded != null;
            }
            catch (Exception e)
            {
                Debug.Log("Could not get texture: " + reference);
                Debug.LogError(e);
                return false;
            }
        }

        async Task<bool> SwapWhenDone(Material material, int propertyId, Task<Texture2D> task, bool isMain, string reference, object request)
        {
            try
            {
                var final = await task;
                if (StillWanted(material, request)) Assign(material, propertyId, final, isMain);
                return final != null;
            }
            catch (Exception e)
            {
                Debug.Log("Could not get texture: " + reference);
                Debug.LogError(e);
                return false;
            }
        }

        /// <summary>
        /// Whether what <paramref name="request"/> (null for a cached material) fetched may still be assigned. Not by this
        /// component's fields: SetTexture puts the old value back while it loads, and other objects can draw the material.
        /// </summary>
        static bool StillWanted(Material material, object request) =>
            request == null || (ownTextureRequests.TryGetValue(material, out var latest) && ReferenceEquals(latest, request));

        void Assign(Material material, int propertyId, Texture2D tex, bool isMain)
        {
            // The material is a shared, statically cached instance that can outlive this component,
            // so the null check is on IT, not on this - every object sharing it swaps together.
            if (material == null || tex == null) return;
            material.SetTexture(propertyId, tex);
            if (isMain)
            {
                mainTex = tex;
            }
            // A BS/Mobile material turns its normal map keyword on by whether the map is there, so it is set up again
            // now that a texture has arrived. Only a material made here: a creator's own keeps the state it was given.
            if (cachedMaterials.Contains(material))
            {
                MobileShaders.SetupKeywordsAndRenderState(material);
            }
        }

        void FollowAsset(Material material, int propertyId, string assetId, bool isMain)
        {
            var registry = BSAssetRegistry.Instance;
            Action<string> onChanged = id =>
            {
                if (id != assetId) return;
                var tex = registry.GetAsset<Texture2D>(id);
                if (tex != null) Assign(material, propertyId, tex, isMain);
            };
            Action<string, AssetType> onRegistered = (id, type) => onChanged(id);
            registry.OnAssetUpdated += onChanged;
            registry.OnAssetRegistered += onRegistered;
            // Holds the asset while this slot shows it, so it isn't evicted out from under the material.
            var owner = cid + ":" + propertyId;
            registry.AddReference(assetId, owner);
            assetFollowers[propertyId] = () =>
            {
                registry.OnAssetUpdated -= onChanged;
                registry.OnAssetRegistered -= onRegistered;
                registry.RemoveReference(assetId, owner);
            };
        }

        void UnfollowAsset(int propertyId)
        {
            if (assetFollowers.TryGetValue(propertyId, out var unfollow))
            {
                unfollow();
                assetFollowers.Remove(propertyId);
            }
        }

        /// <summary>
        /// Stops following the assets of slots this object's values no longer fill. Which slots there are changes with
        /// the shader (_MainTex or _BaseMap) and with <see cref="shaderProperties"/>, and a slot left followed keeps its
        /// asset held and writes to a material this object no longer draws. The slots still filled are set by the
        /// caller, each letting go of its own asset first.
        /// </summary>
        void UnfollowOtherSlots(Slots slots, List<ShaderValue> values)
        {
            if (assetFollowers.Count == 0) return;
            List<int> gone = null;
            foreach (var propertyId in assetFollowers.Keys)
            {
                if (propertyId == slots.MainTex || propertyId == slots.NormalMap || propertyId == RoughnessMapId || propertyId == AOMapId) continue;
                var filled = false;
                foreach (var value in values) filled |= value.Texture != null && value.Id == propertyId;
                if (!filled) (gone ??= new List<int>()).Add(propertyId);
            }
            if (gone == null) return;
            foreach (var propertyId in gone) UnfollowAsset(propertyId);
        }

        internal override void DestroyStuff()
        {
            foreach (var unfollow in assetFollowers.Values) unfollow();
            assetFollowers.Clear();
            if (_renderer != null)
            {
                Destroy(_renderer);
            }
            if (IsPartMaterial)
            {
                // The part goes back to what it drew, or to another material that names it. Never destroyed: it is the asset's.
                var kit = GetComponent<BSKitAsset>();
                if (kit != null)
                {
                    kit.ApplyPartMaterials(this);
                }
            }
        }
    }
}