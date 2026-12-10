using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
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
        [Tooltip("The name of the shader to use for this material. The BS/Mobile shaders (BS/Mobile/Standard Lit, PBR, Toon...) take the texture, tiling, colour, side and normal map, and draw transparent when the colour's alpha is below 1; the roughness and AO maps are for the Unlit/Diffuse shaders only.")]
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

        [Tooltip("The BS/Mobile shaders' other settings, as a JSON object of shader property name to value: a number, true/false, an [r,g,b,a] colour or a texture reference, e.g. {\"_Smoothness\":0.8,\"_EmissionColor\":[1,0.5,0,1]}. Names the shader doesn't have are skipped, so the settings stay when the shader changes. See ShaderPropertyMap.")]
        [See(initial = "")][SerializeField] internal string shaderProperties = "";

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
        // The BS/Mobile shaders' names for the same roles (URP's): see MainSlot and NormalSlot.
        static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
        static readonly int BumpMapId = Shader.PropertyToID("_BumpMap");
        static readonly int BumpScaleId = Shader.PropertyToID("_BumpScale");
        static readonly int RenderModeId = Shader.PropertyToID("_RenderMode");
        // At or above this the colour is opaque; the float has been through the wire.
        const float OpaqueAlpha = 0.999f;
        const string KeywordNormalMap = "_BS_NORMALMAP";
        const string KeywordMaskMaps = "_BS_MASKMAPS";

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
        private Material GetCachedMaterial(out bool created)
        {
            var signature = GetSignature();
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
            string.IsNullOrEmpty(aoMap) && textureScale == 1f && normalStrength == 1f && string.IsNullOrEmpty(shaderProperties);

        internal override void UpdateStuff()
        {

        }
        internal void UpdateCallback(List<PropertyName> changedProperties)
        {
            valuesApplied = true;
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
            }
            Follow(NormalSlot(material), normalMap, true, false);
            Follow(RoughnessMapId, roughnessMap, true, false);
            Follow(AOMapId, aoMap, true, false);
            Follow(MainSlot(material), texture, false, true);
            foreach (var entry in ExtraProperties(material))
            {
                if (entry.Kind == ShaderPropertyMap.Kind.Texture)
                    Follow(entry.Id, entry.Texture, entry.Linear, false);
            }
            await Task.WhenAll(tasks);
            return true;
        }

        /// <summary>
        /// Writes every property onto a freshly created material. Only the main texture is awaited
        /// (it gates the LOADED event, as before); the optional maps land whenever they arrive.
        /// A material whose main texture never came leaves the cache, or the next request for it
        /// would find it and load nothing. False in that case.
        /// </summary>
        async Task<bool> ApplyProperties(Material material, bool waitForTexture = false)
        {
            var signature = GetSignature();
            BSShaderResolver.SetColor(material, new Color(color.x, color.y, color.z, color.w));
            if (material.HasProperty(CullId))
            {
                material.SetFloat(CullId, 2 - (int)side);
            }
            var mainSlot = MainSlot(material);
            if (material.HasProperty(mainSlot))
            {
                material.SetTextureScale(mainSlot, new Vector2(textureScale, textureScale));
            }
            if (material.HasProperty(TriplanarScaleId))
            {
                material.SetFloat(TriplanarScaleId, textureScale);
            }
            if (material.HasProperty(NormalStrengthId))
            {
                material.SetFloat(NormalStrengthId, normalStrength);
            }
            SetKeyword(material, KeywordNormalMap, !string.IsNullOrEmpty(normalMap));
            SetKeyword(material, KeywordMaskMaps, !string.IsNullOrEmpty(roughnessMap) || !string.IsNullOrEmpty(aoMap));
            var extra = ExtraProperties(material);
            if (IsMobile(material))
            {
                ApplyMobileState(material, extra);
            }

            // Roughness and AO stay on the old shaders' names: no BS/Mobile shader reads separate maps, so on those the
            // slots are absent and SetTextureSlot leaves them.
            _ = SetTextureSlot(material, NormalSlot(material), normalMap, linear: true, isMain: false);
            _ = SetTextureSlot(material, RoughnessMapId, roughnessMap, linear: true, isMain: false);
            _ = SetTextureSlot(material, AOMapId, aoMap, linear: true, isMain: false);
            // A texture the settings no longer name, or a shader that takes none, lets go of the asset it followed.
            var kept = new HashSet<int> { MainTexId, BaseMapId, NormalMapId, BumpMapId, RoughnessMapId, AOMapId };
            foreach (var entry in extra)
            {
                if (entry.Kind == ShaderPropertyMap.Kind.Texture)
                    kept.Add(entry.Id);
            }
            foreach (var id in new List<int>(assetFollowers.Keys))
            {
                if (!kept.Contains(id))
                    UnfollowAsset(id);
            }
            foreach (var entry in extra)
            {
                if (entry.Kind == ShaderPropertyMap.Kind.Texture)
                    _ = SetTextureSlot(material, entry.Id, entry.Texture, entry.Linear, isMain: false);
            }
            var loaded = await SetTextureSlot(material, mainSlot, texture, linear: false, isMain: true, waitForTexture);
            if (!loaded)
            {
                materialCache.Remove(signature);
            }
            return loaded;
        }

        /// <summary>Whether <paramref name="material"/> draws with one of the BS/Mobile shaders.</summary>
        static bool IsMobile(Material material) =>
            material != null && material.shader != null && MobileShaders.IsMobile(material.shader.name);

        /// <summary>
        /// The slot <see cref="texture"/> goes in: <c>_BaseMap</c> on the BS/Mobile shaders, <c>_MainTex</c> on the rest.
        /// Mapped here by role rather than renaming the shaders' properties, which uploaded avatars and inventory objects
        /// already use.
        /// </summary>
        static int MainSlot(Material material) => IsMobile(material) ? BaseMapId : MainTexId;

        /// <summary>The slot <see cref="normalMap"/> goes in: <c>_BumpMap</c> on the BS/Mobile shaders, <c>_NormalMap</c> on the rest.</summary>
        static int NormalSlot(Material material) => IsMobile(material) ? BumpMapId : NormalMapId;

        /// <summary>The <see cref="shaderProperties"/> a BS/Mobile material can take; none on other shaders.</summary>
        List<ShaderPropertyMap.Entry> ExtraProperties(Material material) =>
            IsMobile(material) ? ShaderPropertyMap.Read(shaderProperties, material.shader) : new List<ShaderPropertyMap.Entry>(0);

        /// <summary>
        /// What a BS/Mobile material needs beyond the shared properties: the normal strength under its own name, the
        /// render mode (transparent when the colour isn't fully opaque, as the editor's transparent twins are), then the
        /// keywords and render state that follow from them. Those shaders do nothing for themselves: without this every
        /// one is opaque, and a normal map shows only once <see cref="Assign"/> runs the setup again.
        /// </summary>
        void ApplyMobileState(Material material, List<ShaderPropertyMap.Entry> extra)
        {
            if (material.HasProperty(BumpScaleId))
            {
                material.SetFloat(BumpScaleId, normalStrength);
            }
            if (material.HasProperty(RenderModeId))
            {
                var mode = color.w < OpaqueAlpha ? MobileShaders.RenderMode.Transparent : MobileShaders.RenderMode.Opaque;
                material.SetFloat(RenderModeId, (float)mode);
            }
            // The creator's own settings after the fields, so a render mode or side chosen there wins.
            foreach (var entry in extra)
            {
                switch (entry.Kind)
                {
                    case ShaderPropertyMap.Kind.Float:
                        material.SetFloat(entry.Id, entry.Float);
                        break;
                    case ShaderPropertyMap.Kind.Color:
                        material.SetColor(entry.Id, entry.Vector);
                        break;
                    case ShaderPropertyMap.Kind.Vector:
                        material.SetVector(entry.Id, entry.Vector);
                        break;
                }
            }
            MobileShaders.SetupKeywordsAndRenderState(material);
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
                await SetTextureSlot(_renderer.sharedMaterial, MainSlot(_renderer.sharedMaterial), texture, linear: false, isMain: true);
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
            // A BS/Mobile shader's normal-map keyword follows the texture being there (SetupKeywordsAndRenderState).
            if (propertyId == BumpMapId && IsMobile(material))
            {
                MobileShaders.SetupKeywordsAndRenderState(material);
            }
            if (isMain)
            {
                mainTex = tex;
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

        internal override void DestroyStuff()
        {
            foreach (var unfollow in assetFollowers.Values) unfollow();
            assetFollowers.Clear();
            if (_renderer != null)
            {
                Destroy(_renderer);
            }
        }
    }
}