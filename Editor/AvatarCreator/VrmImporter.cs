using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using GLTFast;
using GLTFast.Logging;
using Newtonsoft.Json.Linq;
using Unity.Jobs.LowLevel.Unsafe;
using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using Object = UnityEngine.Object;

namespace BS.AvatarCreator
{
    /// <summary>
    /// Imports a VRM avatar (0.x or 1.0) as a model the Avatar Creator takes like an FBX. glTFast reads the meshes, skin and
    /// textures; the VRM's own bone list makes the humanoid Avatar (nothing guessed); MToon materials become BS/Mobile/Toon (Toon Outline with an outline),
    /// unlit ones BS/Mobile/Unlit, the rest BS/Mobile/PBR; spring bones and the licence go into a <see cref="VrmInfo"/> beside it.
    /// </summary>
    [ScriptedImporter(2, "vrm")]
    internal sealed class VrmImporter : ScriptedImporter
    {
        const string Toon = "BS/Mobile/Toon", ToonOutline = "BS/Mobile/Toon Outline", Pbr = "BS/Mobile/PBR", Unlit = "BS/Mobile/Unlit";

        public override void OnImportAsset(AssetImportContext ctx)
        {
            var bytes = File.ReadAllBytes(ctx.assetPath);
            var json = VrmFile.Json(bytes);
            if (json == null)
            {
                ctx.LogImportError("This isn't a VRM file: it has no glTF binary header.");
                return;
            }
            var vrm = new VrmFile(json);
            if (!vrm.IsVrm)
                ctx.LogImportWarning("This glTF file has no VRM data, so it has no humanoid skeleton: export it as VRM, or as FBX for the Avatar Creator.");

            var name = Path.GetFileNameWithoutExtension(ctx.assetPath);
            var root = new GameObject(name);
            GltfImport gltf = null;
            var made = new List<Object>();
            try
            {
                Import(ctx, bytes, json, vrm, root, made, out gltf);
            }
            catch (Exception e)
            {
                // Nothing half-made stays in the open scene or in memory.
                ctx.LogImportError($"Couldn't import it: {e.Message}");
                DestroyImmediate(root);
                foreach (var o in made) if (o != null) DestroyImmediate(o);
                gltf?.Dispose();
            }
        }

        void Import(AssetImportContext ctx, byte[] bytes, JObject json, VrmFile vrm, GameObject root, List<Object> made, out GltfImport gltf)
        {
            var name = root.name;
            var logger = new CollectingLogger();
            gltf = new GltfImport(null, new UninterruptedDeferAgent(), null, logger);
            var import = gltf;
            var instantiator = new NodeInstantiator(gltf, root.transform, logger);
            var settings = new ImportSettings { NodeNameMethod = NameImportMethod.OriginalUnique, GenerateMipMaps = true, AnimationMethod = AnimationMethod.None };
            // glTFast 6.14 schedules each part of a skinned mesh's bone-weight sort over the whole vertex buffer while the next
            // part still writes its weights: a race (the job debugger throws on it). Run the jobs one at a time on this thread
            // instead; the sort is the same whichever part's runs last.
            var workers = JobsUtility.JobWorkerCount;
            var debugger = JobsUtility.JobDebuggerEnabled;
            bool loaded;
            try
            {
                JobsUtility.JobWorkerCount = 0;
                JobsUtility.JobDebuggerEnabled = false;
                loaded = RunSync(async () =>
                    await import.LoadGltfBinary(bytes, new Uri(Path.GetFullPath(ctx.assetPath)), settings) && await import.InstantiateMainSceneAsync(instantiator));
            }
            finally
            {
                JobsUtility.JobWorkerCount = workers;
                JobsUtility.JobDebuggerEnabled = debugger;
            }
            if (!loaded)
                throw new InvalidDataException("glTFast couldn't read it: " + string.Join("; ", logger.Items?.Select(i => i.ToString()) ?? Array.Empty<string>()));

            // VRM 0.x faces -Z; Unity's humanoid (and VRM 1.0) faces +Z.
            if (vrm.Version0)
                foreach (Transform child in root.transform)
                {
                    child.localPosition = Quaternion.Euler(0f, 180f, 0f) * child.localPosition;
                    child.localRotation = Quaternion.Euler(0f, 180f, 0f) * child.localRotation;
                }

            var meshes = gltf.Meshes?.Where(m => m != null).Distinct().ToList() ?? new List<Mesh>();
            for (var i = 0; i < meshes.Count; i++) ctx.AddObjectToAsset($"mesh {i} {meshes[i].name}", meshes[i]);

            var textures = new HashSet<Texture>();
            var swap = new Dictionary<Material, Material>();
            for (var i = 0; i < gltf.MaterialCount; i++)
            {
                var old = gltf.GetMaterial(i);
                if (old == null) continue;
                var material = MakeMaterial(json, vrm, i, old.name, gltf);
                // glTF multiplies the base colour by COLOR_0 (MToon doesn't): PBR keeps the mesh's vertex colours.
                if (material.shader.name == Pbr && UsesVertexColor(json, i)) material.SetFloat("_VertexColor", 1f);
                made.Add(material);
                swap[old] = material;
                ctx.AddObjectToAsset($"material {i} {material.name}", material);
                foreach (var id in material.GetTexturePropertyNameIDs())
                    if (material.GetTexture(id) is Texture t && t != null) textures.Add(t);
            }
            if (gltf.defaultMaterial != null)
            {
                var plain = new Material(MobileShader(Pbr)) { name = "Default" };
                made.Add(plain);
                BS.MobileShaders.SetupKeywordsAndRenderState(plain);
                swap[gltf.defaultMaterial] = plain;
                ctx.AddObjectToAsset("material default", plain);
            }
            foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
                renderer.sharedMaterials = renderer.sharedMaterials.Select(m => m != null && swap.TryGetValue(m, out var n) ? n : m).ToArray();
            // glTFast's textures are uncompressed RGBA (about 5 MB per 1024² with mips): copy each into the platform's
            // compressed format (ASTC on Quest, BC3 on PC) and point the materials at the copies.
            var mobile = ctx.selectedBuildTarget == BuildTarget.Android || ctx.selectedBuildTarget == BuildTarget.iOS;
            var packed = new Dictionary<Texture, Texture>();
            foreach (var texture in textures)
            {
                var copy = Compressed(texture as Texture2D, mobile);
                if (copy != null) made.Add(copy);
                packed[texture] = copy ?? texture;
                ctx.AddObjectToAsset($"texture {packed.Count} {texture.name}", copy ?? texture);
            }
            foreach (var material in swap.Values)
                foreach (var id in material.GetTexturePropertyNameIDs())
                    if (material.GetTexture(id) is Texture t && t != null && packed.TryGetValue(t, out var copy)) material.SetTexture(id, copy);

            // glTFast's own materials and every texture not kept go now, not at the next asset unload. (Not gltf.Dispose():
            // that would also destroy the meshes and textures the asset keeps.)
            var kept = new HashSet<Texture>(packed.Values);
            for (var i = 0; i < gltf.TextureCount; i++)
                if (gltf.GetTexture(i) is Texture t && t != null && !kept.Contains(t)) DestroyImmediate(t);
            foreach (var old in swap.Keys) if (old != null) DestroyImmediate(old);

            var animator = root.AddComponent<Animator>();
            if (vrm.IsVrm)
            {
                var avatar = BuildAvatar(root, vrm, instantiator.Nodes, out var missing);
                if (avatar != null)
                {
                    made.Add(avatar);
                    ctx.AddObjectToAsset("avatar", avatar);
                    animator.avatar = avatar;
                }
                else ctx.LogImportWarning($"The VRM's bone list doesn't make a humanoid ({missing}). Fix its bones in the VRM tool it came from, or export it as FBX.");
            }

            var info = ScriptableObject.CreateInstance<VrmInfo>();
            made.Add(info);
            info.name = name + " (VRM)";
            info.Version = vrm.Version0 ? "0.x" : vrm.IsVrm ? "1.0" : "";
            info.Title = vrm.Meta("title", "name");
            info.Author = vrm.Meta("author", "authors");
            info.Licence = vrm.Meta("licenseName", "licenseUrl", "otherLicenseUrl");
            if (info.Licence == "Other" && vrm.Meta("otherLicenseUrl") is string other && other.Length > 0) info.Licence = other;
            info.Allowed = vrm.Permissions();
            info.Springs = vrm.Springs.Select(s => (s, go: instantiator.Nodes.TryGetValue((uint)s.node, out var go) ? go : null))
                .Where(p => p.go != null)
                .Select(p => new VrmInfo.Spring { Name = p.s.name, Group = p.s.group, Bone = AnimationUtility.CalculateTransformPath(p.go.transform, root.transform), Stiffness = p.s.stiffness })
                .ToList();
            foreach (var (preset, node, index, weight) in vrm.Expressions)
            {
                if (!instantiator.Nodes.TryGetValue((uint)node, out var go) || go == null) continue;
                var skin = go.GetComponentInChildren<SkinnedMeshRenderer>(true);
                var mesh = skin != null ? skin.sharedMesh : null;
                if (mesh == null || index < 0 || index >= mesh.blendShapeCount) continue;
                info.Faces.Add(new VrmInfo.Face { Preset = preset, Renderer = AnimationUtility.CalculateTransformPath(skin.transform, root.transform), Shape = mesh.GetBlendShapeName(index), Weight = weight });
            }
            ctx.AddObjectToAsset("vrm", info);

            ctx.AddObjectToAsset("root", root);
            ctx.SetMainObject(root);
        }

        static Avatar BuildAvatar(GameObject root, VrmFile vrm, IReadOnlyDictionary<uint, GameObject> nodes, out string missing)
        {
            var unityNames = HumanTrait.BoneName.ToDictionary(n => n.Replace(" ", "").ToLowerInvariant(), n => n);
            var human = new List<HumanBone>();
            foreach (var (bone, node) in vrm.HumanBones)
            {
                if (!nodes.TryGetValue((uint)node, out var go)) continue;
                var key = bone.ToLowerInvariant();
                // VRM 1.0 counts the thumb from the metacarpal; Unity's thumb starts one joint later in name only.
                if (!vrm.Version0 && key.EndsWith("thumbproximal")) key = key.Replace("thumbproximal", "thumbintermediate");
                else if (!vrm.Version0 && key.EndsWith("thumbmetacarpal")) key = key.Replace("thumbmetacarpal", "thumbproximal");
                if (unityNames.TryGetValue(key, out var unity))
                    human.Add(new HumanBone { humanName = unity, boneName = go.name, limit = new HumanLimit { useDefaultValues = true } });
            }
            var required = Enumerable.Range(0, HumanTrait.BoneCount).Where(HumanTrait.RequiredBone).Select(i => HumanTrait.BoneName[i]);
            missing = string.Join(", ", required.Where(r => human.All(h => h.humanName != r)));
            if (missing.Length > 0) return null;
            var description = new HumanDescription
            {
                human = human.ToArray(),
                skeleton = root.GetComponentsInChildren<Transform>(true)
                    .Select(t => new SkeletonBone { name = t.name, position = t.localPosition, rotation = t.localRotation, scale = t.localScale }).ToArray(),
                upperArmTwist = 0.5f, lowerArmTwist = 0.5f, upperLegTwist = 0.5f, lowerLegTwist = 0.5f,
                armStretch = 0.05f, legStretch = 0.05f, feetSpacing = 0f, hasTranslationDoF = false,
            };
            var avatar = AvatarBuilder.BuildHumanAvatar(root, description);
            avatar.name = root.name + "Avatar";
            if (avatar.isValid && avatar.isHuman) return avatar;
            missing = "Unity refused the mapping";
            Object.DestroyImmediate(avatar);
            return null;
        }

        /// <summary>One of our avatar shaders, filled from the glTF material and its MToon extension (VRM 1.0) or property block (0.x).</summary>
        static bool UsesVertexColor(JObject json, int material) =>
            json["meshes"] is JArray meshes && meshes.OfType<JObject>().SelectMany(m => m["primitives"]?.OfType<JObject>() ?? Enumerable.Empty<JObject>())
                .Any(p => (int?)p["material"] == material && p["attributes"]?["COLOR_0"] != null);

        static Material MakeMaterial(JObject json, VrmFile vrm, int index, string name, GltfImport gltf)
        {
            var source = json["materials"]?[index] as JObject ?? new JObject();
            var pbr = source["pbrMetallicRoughness"] as JObject ?? new JObject();
            var mtoon1 = source["extensions"]?["VRMC_materials_mtoon"] as JObject;
            var mtoon0 = vrm.Version0 ? vrm.Material0(index) : null;
            bool toon = mtoon1 != null || (mtoon0 != null && ((string)mtoon0["shader"] ?? "").Contains("MToon"));
            bool unlit = !toon && (source["extensions"]?["KHR_materials_unlit"] != null || ((string)mtoon0?["shader"] ?? "").StartsWith("VRM/Unlit"));
            // 0.x keeps the MToon values as Unity material properties (colors gamma); 1.0 as glTF factors (colors linear).
            float? F0(string key) => (float?)mtoon0?["floatProperties"]?[key];
            Color? C0(string key) => mtoon0?["vectorProperties"]?[key] is JArray c && c.Count >= 3 ? new Color((float)c[0], (float)c[1], (float)c[2], c.Count > 3 ? (float)c[3] : 1f) : (Color?)null;
            Texture T0(string key) => mtoon0?["textureProperties"]?[key] is JValue t ? gltf.GetTexture((int)t) : null;

            // Outline width in cm. World widths are metres in 1.0 and cm in 0.x; a screen width (a share of the screen's
            // height) is taken at about 2 m of screen height, arm's length in VR.
            float outline = 0f;
            if (mtoon1 != null && (string)mtoon1["outlineWidthMode"] is string mode1 && mode1 != "none")
                outline = ((float?)mtoon1["outlineWidthFactor"] ?? 0f) * (mode1 == "screenCoordinates" ? 200f : 100f);
            else if (mtoon0 != null && (F0("_OutlineWidthMode") ?? 0f) >= 1f)
                outline = (F0("_OutlineWidth") ?? 0f) * (F0("_OutlineWidthMode") >= 2f ? 2f : 1f);
            var m = new Material(MobileShader(toon ? outline > 0.01f ? ToonOutline : Toon : unlit ? Unlit : Pbr)) { name = name };

            var baseColor = LinearColor(pbr["baseColorFactor"], Color.white);
            Texture baseMap = Texture(gltf, pbr["baseColorTexture"]);
            if (mtoon0 != null)
            {
                baseColor = C0("_Color") ?? baseColor;
                baseMap = T0("_MainTex") ?? baseMap;
            }
            m.SetColor("_BaseColor", baseColor);
            if (baseMap != null) m.SetTexture("_BaseMap", baseMap);

            if (!unlit)
            {
                var normal = mtoon0 != null ? T0("_BumpMap") : Texture(gltf, source["normalTexture"]);
                if (normal != null)
                {
                    m.SetTexture("_BumpMap", normal);
                    m.SetFloat("_BumpScale", mtoon0 != null ? F0("_BumpScale") ?? 1f : (float?)source["normalTexture"]?["scale"] ?? 1f);
                }
                var emissive = mtoon0 != null ? C0("_EmissionColor") ?? Color.black : LinearColor(source["emissiveFactor"], Color.black);
                if ((mtoon0 != null ? T0("_EmissionMap") : Texture(gltf, source["emissiveTexture"])) is Texture glow)
                {
                    m.SetTexture("_EmissionMap", glow);
                    if (mtoon0 == null && emissive.maxColorComponent <= 0f) emissive = Color.white;
                }
                m.SetColor("_EmissionColor", emissive);
            }

            if (toon)
            {
                var grey = new Color(0.7f, 0.7f, 0.75f);
                m.SetColor("_ShadowColor", mtoon1 != null ? LinearColor(mtoon1["shadeColorFactor"], grey) : C0("_ShadeColor") ?? grey);
                var shift = mtoon1 != null ? (float?)mtoon1["shadingShiftFactor"] ?? 0f : F0("_ShadeShift") ?? 0f;
                var toony = mtoon1 != null ? (float?)mtoon1["shadingToonyFactor"] ?? 0.9f : F0("_ShadeToony") ?? 0.9f;
                m.SetFloat("_ShadowBorder", Mathf.Clamp01(0.5f - 0.5f * shift));
                m.SetFloat("_ShadowBlur", Mathf.Clamp01(1f - toony));
                // Toon's shade texture (SetupKeywordsAndRenderState turns it on below).
                if (m.HasTexture("_ShadowColorTex") && (mtoon1 != null ? Texture(gltf, mtoon1["shadeMultiplyTexture"]) : T0("_ShadeTexture")) is Texture shadeMap)
                    m.SetTexture("_ShadowColorTex", shadeMap);

                // Rim: MToon's is pow(1 - N·V + lift, power) in a colour.
                var rim = mtoon1 != null ? LinearColor(mtoon1["parametricRimColorFactor"], Color.black) : C0("_RimColor") ?? Color.black;
                if (rim.maxColorComponent > 0.01f)
                {
                    m.SetFloat("_EnableRimLighting", 1f);
                    m.SetColor("_RimLightColor", rim);
                    m.SetFloat("_RimPower", mtoon1 != null ? (float?)mtoon1["parametricRimFresnelPowerFactor"] ?? 5f : F0("_RimFresnelPower") ?? 5f);
                    m.SetFloat("_RimWidth", Mathf.Clamp01(0.5f + (mtoon1 != null ? (float?)mtoon1["parametricRimLiftFactor"] ?? 0f : F0("_RimLift") ?? 0f)));
                }

                // Matcap: MToon adds it on top.
                var matcap = mtoon1 != null ? Texture(gltf, mtoon1["matcapTexture"]) : T0("_SphereAdd");
                var matcapColor = mtoon1 != null ? LinearColor(mtoon1["matcapFactor"], Color.black) : Color.white;
                if (matcap != null && matcapColor.maxColorComponent > 0.01f)
                {
                    m.SetFloat("_MatcapEnable", 1f);
                    m.SetTexture("_Matcap", matcap);
                    m.SetColor("_MatcapColor", matcapColor);
                    m.SetFloat("_MatcapReplace", 0f);
                    m.SetFloat("_MatcapAdd", 1f);
                }

                if (outline > 0.01f)
                {
                    m.SetFloat("_LineWidth", Mathf.Min(outline, 10f));
                    m.SetColor("_LineColor", mtoon1 != null ? LinearColor(mtoon1["outlineColorFactor"], Color.black) : C0("_OutlineColor") ?? Color.black);
                    if ((mtoon1 != null ? Texture(gltf, mtoon1["outlineWidthMultiplyTexture"]) : T0("_OutlineWidthTexture")) is Texture mask)
                        m.SetTexture("_OutlineMask", mask);
                }
            }
            else if (!unlit)
            {
                // The factors only scale a metallic-roughness texture when there is one (exporters leave them at 1): that
                // texture isn't carried over, so take a plain non-metal then.
                var hasMap = pbr["metallicRoughnessTexture"] != null;
                m.SetFloat("_Metallic", hasMap ? 0f : (float?)pbr["metallicFactor"] ?? 1f);
                m.SetFloat("_Smoothness", hasMap ? 0.5f : 1f - ((float?)pbr["roughnessFactor"] ?? 1f));
            }

            // Render mode: glTF's alpha mode, or 0.x MToon's _BlendMode (0 opaque, 1 cutout, 2/3 transparent).
            var alpha = (string)source["alphaMode"] ?? "OPAQUE";
            var blend0 = F0("_BlendMode");
            var mode = blend0.HasValue ? (blend0.Value >= 2f ? MobileShaders.RenderMode.Transparent : blend0.Value >= 1f ? MobileShaders.RenderMode.Cutout : MobileShaders.RenderMode.Opaque)
                : alpha == "MASK" ? MobileShaders.RenderMode.Cutout : alpha == "BLEND" ? MobileShaders.RenderMode.Transparent : MobileShaders.RenderMode.Opaque;
            m.SetFloat("_RenderMode", (float)mode);
            m.SetFloat("_Cutoff", F0("_Cutoff") ?? (float?)source["alphaCutoff"] ?? 0.5f);
            MobileShaders.SetupKeywordsAndRenderState(m);
            var doubleSided = (bool?)source["doubleSided"] ?? false;
            var cull0 = F0("_CullMode");
            if (doubleSided || cull0 == 0f) m.SetFloat("_Cull", 0f);
            return m;
        }

        static Texture2D Compressed(Texture2D source, bool mobile)
        {
            // The copy goes through the GPU: a -nographics editor keeps the uncompressed original.
            if (source == null || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return null;
            var linear = !GraphicsFormatUtility.IsSRGBFormat(source.graphicsFormat);
            var rt = RenderTexture.GetTemporary(source.width, source.height, 0, RenderTextureFormat.ARGB32, linear ? RenderTextureReadWrite.Linear : RenderTextureReadWrite.sRGB);
            var active = RenderTexture.active;
            Graphics.Blit(source, rt);
            RenderTexture.active = rt;
            var copy = new Texture2D(source.width, source.height, TextureFormat.RGBA32, true, linear) { name = source.name, wrapModeU = source.wrapModeU, wrapModeV = source.wrapModeV, filterMode = source.filterMode, anisoLevel = source.anisoLevel };
            copy.ReadPixels(new Rect(0, 0, source.width, source.height), 0, 0, true);
            RenderTexture.active = active;
            RenderTexture.ReleaseTemporary(rt);
            copy.Apply(true);
            EditorUtility.CompressTexture(copy, mobile ? TextureFormat.ASTC_6x6 : TextureFormat.DXT5, TextureCompressionQuality.Normal);
            copy.Apply(false, false);
            return copy;
        }

        static Texture Texture(GltfImport gltf, JToken info) => info?["index"] is JValue i ? gltf.GetTexture((int)i) : null;

        /// <summary>A glTF color factor (linear) as a material color.</summary>
        static Color LinearColor(JToken factor, Color fallback)
        {
            if (!(factor is JArray a) || a.Count < 3) return fallback;
            var linear = new Color((float)a[0], (float)a[1], (float)a[2], a.Count > 3 ? (float)a[3] : 1f);
            return linear.gamma;
        }

        static Shader MobileShader(string name) => MobileShaders.AppShader(name) ?? Shader.Find(name);

        static T RunSync<T>(Func<Task<T>> task)
        {
            // glTFast continues on the current SynchronizationContext: pump our own so the import can wait on it.
            var old = SynchronizationContext.Current;
            var pump = new Pump();
            SynchronizationContext.SetSynchronizationContext(pump);
            var result = default(T);
            Exception error = null;
            pump.Post(async _ =>
            {
                try { result = await task(); }
                catch (Exception e) { error = e; }
                finally { pump.Done(); }
            }, null);
            try { pump.Run(); }
            finally { SynchronizationContext.SetSynchronizationContext(old); }
            if (error != null) ExceptionDispatchInfo.Capture(error).Throw();
            return result;
        }

        sealed class Pump : SynchronizationContext
        {
            readonly Queue<(SendOrPostCallback, object)> queue = new Queue<(SendOrPostCallback, object)>();
            readonly AutoResetEvent ready = new AutoResetEvent(false);
            bool done;

            public override void Post(SendOrPostCallback d, object state)
            {
                lock (queue) queue.Enqueue((d, state));
                ready.Set();
            }

            public override void Send(SendOrPostCallback d, object state) => d(state);
            public void Done() => Post(_ => done = true, null);

            public void Run()
            {
                while (!done)
                {
                    (SendOrPostCallback d, object state) next = default;
                    bool have;
                    lock (queue) { have = queue.Count > 0; if (have) next = queue.Dequeue(); }
                    if (have) next.d(next.state);
                    else ready.WaitOne();
                }
            }

            public override SynchronizationContext CreateCopy() => this;
        }

        /// <summary>glTFast's instantiator, keeping which GameObject each glTF node became.</summary>
        sealed class NodeInstantiator : GameObjectInstantiator
        {
            internal NodeInstantiator(IGltfReadable gltf, Transform parent, ICodeLogger logger) : base(gltf, parent, logger) { }
            internal IReadOnlyDictionary<uint, GameObject> Nodes => m_Nodes ?? new Dictionary<uint, GameObject>();
        }
    }

    /// <summary>The VRM extensions the importer reads, for both versions.</summary>
    internal sealed class VrmFile
    {
        readonly JObject vrm0, vrm1, springs1;
        internal bool Version0 => vrm0 != null && vrm1 == null;
        internal bool IsVrm => vrm0 != null || vrm1 != null;
        internal readonly List<(string bone, int node)> HumanBones = new List<(string, int)>();
        internal readonly List<(string name, int node, float stiffness, string group)> Springs = new List<(string, int, float, string)>();
        /// <summary>The mouth and blink expressions' shapes: preset (1.0's names, lower case), node, shape index, weight 0-1.</summary>
        internal readonly List<(string preset, int node, int index, float weight)> Expressions = new List<(string, int, int, float)>();
        static readonly Dictionary<string, string> Presets0 = new Dictionary<string, string>
        {
            ["a"] = "aa", ["i"] = "ih", ["u"] = "ou", ["e"] = "ee", ["o"] = "oh", ["blink"] = "blink", ["blink_l"] = "blinkleft", ["blink_r"] = "blinkright",
        };

        internal VrmFile(JObject json)
        {
            var extensions = json["extensions"] as JObject;
            vrm1 = extensions?["VRMC_vrm"] as JObject;
            // A 1.0 file may still carry the 0.x extension: 1.0 wins, and nothing mixes.
            vrm0 = vrm1 == null ? extensions?["VRM"] as JObject : null;
            springs1 = vrm1 != null ? extensions?["VRMC_springBone"] as JObject : null;
            if (vrm1?["humanoid"]?["humanBones"] is JObject bones1)
                foreach (var p in bones1.Properties())
                    if (p.Value["node"] is JValue n) HumanBones.Add((p.Name, (int)n));
            if (vrm0?["humanoid"]?["humanBones"] is JArray bones0)
                foreach (var b in bones0)
                    if ((string)b["bone"] is string bone && b["node"] is JValue n) HumanBones.Add((bone, (int)n));

            // Springs, as chain roots: 1.0 lists each chain's joints (the first is its root); 0.x lists roots per group.
            if (springs1?["springs"] is JArray chains)
                foreach (var chain in chains)
                    if (chain["joints"] is JArray joints && joints.Count > 0 && joints[0]["node"] is JValue n)
                    {
                        // A left/right pair counts as one group, so it jiggles together or not at all.
                        var springName = (string)chain["name"] ?? "";
                        var pair = Regex.Replace(springName, @"([._ -]?(L|R|Left|Right))$|^(Left|Right)[._ -]?", "", RegexOptions.IgnoreCase);
                        Springs.Add((springName, (int)n, joints.Average(j => (float?)j["stiffness"] ?? 1f), "1:" + (pair.Length > 0 ? pair : springName + Springs.Count)));
                    }
            if (vrm1?["expressions"]?["preset"] is JObject presets1)
                foreach (var p in presets1.Properties())
                {
                    var preset = p.Name.ToLowerInvariant();
                    if (!Presets0.ContainsValue(preset)) continue;
                    foreach (var bind in p.Value["morphTargetBinds"] as JArray ?? new JArray())
                        if (bind["node"] is JValue node && bind["index"] is JValue index)
                            Expressions.Add((preset, (int)node, (int)index, Mathf.Clamp01((float?)bind["weight"] ?? 1f)));
                }
            if (vrm0?["blendShapeMaster"]?["blendShapeGroups"] is JArray groups0 && json["nodes"] is JArray nodes)
                foreach (var group in groups0)
                {
                    if (!Presets0.TryGetValue(((string)group["presetName"] ?? "").ToLowerInvariant(), out var preset)) continue;
                    foreach (var bind in group["binds"] as JArray ?? new JArray())
                    {
                        if (!(bind["mesh"] is JValue mesh) || !(bind["index"] is JValue index)) continue;
                        // 0.x binds a mesh, not a node: every node that draws it.
                        for (int n = 0; n < nodes.Count; n++)
                            if (nodes[n]?["mesh"] is JValue m && (int)m == (int)mesh)
                                Expressions.Add((preset, n, (int)index, Mathf.Clamp01(((float?)bind["weight"] ?? 100f) / 100f)));
                    }
                }
            if (vrm0?["secondaryAnimation"]?["boneGroups"] is JArray groups)
                for (var i = 0; i < groups.Count; i++)
                    foreach (var n in groups[i]["bones"] as JArray ?? new JArray())
                        Springs.Add(((string)groups[i]["comment"] ?? "", (int)n, (float?)groups[i]["stiffiness"] ?? (float?)groups[i]["stiffness"] ?? 1f, "0:" + i));
        }

        /// <summary>A 0.x material's MToon property block.</summary>
        internal JObject Material0(int index) => vrm0?["materialProperties"]?[index] as JObject;

        internal string Meta(params string[] keys)
        {
            var meta = (vrm1 ?? vrm0)?["meta"];
            foreach (var key in keys)
            {
                var value = meta?[key];
                if (value is JArray list && list.Count > 0) return string.Join(", ", list.Select(v => (string)v));
                if (value is JValue v && !string.IsNullOrWhiteSpace((string)v)) return (string)v;
            }
            return "";
        }

        /// <summary>What its licence lets others do with it, in VRM's words.</summary>
        internal string Permissions()
        {
            var meta = (vrm1 ?? vrm0)?["meta"] as JObject;
            if (meta == null) return "";
            string[] keys = vrm1 != null
                ? new[] { "avatarPermission", "commercialUsage", "allowRedistribution", "modification" }
                : new[] { "allowedUserName", "commercialUssageName", "licenseName" };
            return string.Join(", ", keys.Where(k => meta[k] != null).Select(k => $"{k}: {meta[k]}"));
        }

        /// <summary>The JSON chunk of a GLB (VRM is one); null when the bytes aren't one.</summary>
        internal static JObject Json(byte[] bytes)
        {
            if (bytes.Length < 20 || BitConverter.ToUInt32(bytes, 0) != 0x46546C67 || BitConverter.ToUInt32(bytes, 16) != 0x4E4F534A) return null;
            var length = (int)BitConverter.ToUInt32(bytes, 12);
            if (length <= 0 || 20 + length > bytes.Length) return null;
            return JObject.Parse(Encoding.UTF8.GetString(bytes, 20, length));
        }
    }
}
