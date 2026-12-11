using System;
using System.Collections.Generic;
using System.Linq;
using BS.Security;
using GatorDragonGames.JigglePhysics;
using UnityEditor;
using UnityEngine;

namespace BS.AvatarCreator
{
    /// <summary>
    /// What the Avatar Creator does with a VRChat avatar: its eye point and what carries over in Check, its PhysBones as
    /// jiggle on Save, and its Poiyomi and lilToon materials as BS/Mobile/Toon. Reads the prefab files (<see cref="VrcReader"/>),
    /// so it works without the VRChat SDK or the avatar's shaders.
    /// </summary>
    internal static class VrcSetup
    {
        /// <summary>
        /// Path from <paramref name="source"/>'s root to the object the VRChat descriptor is on: the avatar itself. "" when it is
        /// the root; null for anything but a VRChat avatar. A prefab can wrap the avatar with a light or a camera target.
        /// </summary>
        internal static string AvatarRoot(GameObject source)
        {
            var avatar = VrcReader.Read(source);
            return avatar == null ? null : avatar.HasDescriptor ? avatar.DescriptorObject : "";
        }

        /// <summary>The descriptor's eye point, local to the avatar (<see cref="AvatarRoot"/>); null for anything but a VRChat avatar.</summary>
        internal static Vector3? ViewPosition(GameObject source)
        {
            var avatar = VrcReader.Read(source);
            return avatar != null && avatar.HasDescriptor ? avatar.ViewPosition : (Vector3?)null;
        }

        internal static void Rows(List<CheckRow> rows, GameObject target)
        {
            var avatar = VrcReader.Read(target);
            if (avatar == null) return;
            rows.Add(new CheckRow(Severity.Tip, "VRChat avatar. Its licence is on its shop page or in its readme, not in the files: upload it only if the licence lets you use it outside VRChat.")
                { Ping = target });

            var carried = new List<string>();
            if (avatar.HasDescriptor) carried.Add("its eye point");
            if (avatar.PhysBones.Count > 0) carried.Add($"{avatar.PhysBones.Count} PhysBone{(avatar.PhysBones.Count == 1 ? "" : "s")} as jiggle on Save (as many as fit)");
            var families = Materials(target).Select(ToonFamily).Where(f => f != null).GroupBy(f => f).Select(g => $"{g.Count()} {g.Key}").ToList();
            if (families.Count > 0) carried.Add($"materials ({string.Join(", ", families)}) as BS/Mobile");
            if (carried.Count > 0) rows.Add(new CheckRow(Severity.Ok, $"Carries over: {string.Join(", ", carried)}."));

            var dropped = new List<string>();
            if (avatar.LipSync != 0 || avatar.EyeLook) dropped.Add("mouth shapes and blinking");
            if (avatar.Expressions || avatar.Layers > 0) dropped.Add("its expression menu and gesture animations");
            if (avatar.Colliders > 0) dropped.Add("PhysBone colliders");
            if (avatar.OtherVrc > 0) dropped.Add("contacts and other VRChat parts");
            if (avatar.OtherScripts > 0) dropped.Add($"{avatar.OtherScripts} other missing script{(avatar.OtherScripts == 1 ? "" : "s")}");
            if (dropped.Count > 0)
                rows.Add(new CheckRow(Severity.Tip, $"Doesn't carry over: {string.Join(", ", dropped)}. The saved avatar leaves them out."));
        }

        /// <summary>
        /// After Save: each PhysBone of <paramref name="source"/> becomes jiggle on <paramref name="savedPrefab"/>, a whole PhysBone
        /// or none of it, first ones first, within Full Trust's jiggle bones. Returns the PhysBones left out.
        /// </summary>
        internal static List<string> AddPhysBones(GameObject savedPrefab, GameObject source)
        {
            var left = new List<string>();
            var avatar = VrcReader.Read(source);
            if (avatar == null || savedPrefab == null) return left;
            try
            {
                var most = SdkBridge.LimitsFor(SafetyLevel.FullTrust).JiggleBones;
                var used = SdkBridge.MeasureOf(savedPrefab).JiggleBones;
                var humanoid = AvatarRigCheck.HumanoidBones(savedPrefab);
                // Paths start at the source's root: from a prefab saved from the avatar under a wrapper, leave the wrapper out.
                var wrapper = avatar.HasDescriptor && avatar.DescriptorObject.Length > 0 && savedPrefab.transform.Find(avatar.DescriptorObject) == null
                    ? avatar.DescriptorObject + "/" : null;
                string Local(string path) => wrapper == null ? path : path == avatar.DescriptorObject ? "" : path.StartsWith(wrapper, StringComparison.Ordinal) ? path.Substring(wrapper.Length) : "\u0000";
                foreach (var physBone in avatar.PhysBones)
                {
                    // The reader's result is cached: work on copies of its paths.
                    var rootPath = Local(physBone.Root);
                    var ignore = physBone.Ignore.Select(Local).ToList();
                    var root = Find(savedPrefab, rootPath);
                    var label = root != null ? root.name : physBone.Root.Substring(physBone.Root.LastIndexOf('/') + 1);
                    var bones = root == null ? new List<Transform>() : Starts(root, ignore, savedPrefab, humanoid);
                    var adding = bones.Where(b => !JiggleSetup.Jiggled(savedPrefab, b)).ToList();
                    if (bones.Count > 0 && adding.Count == 0) continue;
                    // Each save reimports the prefab: skip a PhysBone that can't fit before adding any of it.
                    if (adding.Count == 0 || used + adding.Sum(b => JiggleSetup.NewChain(b, savedPrefab).Count) > most)
                    {
                        left.Add(label);
                        continue;
                    }
                    var rigs = new List<Transform>();
                    try
                    {
                        foreach (var bone in adding)
                        {
                            JiggleSetup.AddRig(savedPrefab, AnimationUtility.CalculateTransformPath(bone, savedPrefab.transform), Stiffness(physBone));
                            rigs.Add(bone);
                        }
                    }
                    catch (InvalidOperationException) { }
                    used = SdkBridge.MeasureOf(savedPrefab).JiggleBones;
                    if (rigs.Count == adding.Count && used <= most) continue;
                    // Not all of it went on, or it counted higher than its chains suggested: take it back off.
                    foreach (var bone in rigs)
                        if (bone.GetComponents<JiggleRig>().LastOrDefault() is JiggleRig rig) JiggleSetup.RemoveRig(savedPrefab, rig);
                    used = SdkBridge.MeasureOf(savedPrefab).JiggleBones;
                    left.Add(label);
                }
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                left.Add("the rest (an error stopped it)");
            }
            return left;
        }

        static Transform Find(GameObject prefab, string path) => path.Length == 0 ? prefab.transform : prefab.transform.Find(path);

        /// <summary>
        /// Where a PhysBone's jiggle starts: its root, or, when the root is a body bone (a head with hair strands), each of
        /// the root's children that isn't a body bone or left out by the PhysBone.
        /// </summary>
        static List<Transform> Starts(Transform root, List<string> ignore, GameObject prefab, HashSet<Transform> humanoid)
        {
            var ignored = new HashSet<Transform>(ignore.Select(p => Find(prefab, p)).Where(t => t != null));
            if (!humanoid.Contains(root) && root != prefab.transform) return new List<Transform> { root };
            return root.Cast<Transform>().Where(c => !humanoid.Contains(c) && !ignored.Contains(c) && !humanoid.Any(h => h.IsChildOf(c))).ToList();
        }

        /// <summary>PhysBone pull and stiffness (0..1 each, firmer as they rise) as our 0..1 jiggle stiffness.</summary>
        static float Stiffness(VrcReader.PhysBone physBone) =>
            Mathf.Clamp01(0.2f + 0.4f * Mathf.Clamp01(physBone.Pull) + 0.4f * Mathf.Clamp01(physBone.Stiffness));

        static IEnumerable<Material> Materials(GameObject target) =>
            target.GetComponentsInChildren<Renderer>(true).SelectMany(r => r.sharedMaterials).Where(m => m != null).Distinct();

        // -------------------------------------------------------------------------------------------------------------
        // Materials

        // VRChat SDK's Quest shaders by file ID, for materials whose shader isn't in the project.
        static readonly Dictionary<string, string> VrcMobile = new Dictionary<string, string>
        {
            { "affc81f3d164d734d8f13053effb1c5c", "VRChat/Mobile/Toon Lit" },
            { "0b7113dea2069fc4e8943843eff19f70", "VRChat/Mobile/Standard Lite" },
            { "2dcd9e0568e0a6f45b92c60ba2eb16a0", "VRChat/Mobile/Diffuse" },
            { "f8c1f8ac363df824899534a0b30eef00", "VRChat/Mobile/Bumped Diffuse" },
            { "528d55c4e8adab14b974ca665ed1b996", "VRChat/Mobile/Bumped Mapped Specular" },
            { "584dc70fbb9834e48beb29e3206e3ca0", "VRChat/Mobile/Bumped Mapped Specular" },
            { "b1f7ecc80417c414b9d62ce541d5bcbf", "VRChat/Mobile/Lightmapped" },
            { "3ad043b7f9839cb48a75a9238d433dec", "VRChat/Mobile/MatCap Lit" },
            { "9200bec112b65ec4fbbbd33fa89c20f4", "VRChat/Mobile/Particles/Additive" },
            { "8b39b95ac85682040beff730e0cfc77a", "VRChat/Mobile/Particles/Alpha Blended" },
            { "d5b89f0c74ccf5049ba803c14a090378", "VRChat/Mobile/Particles/Multiply" },
        };

        const string Missing = "missing shader";

        /// <summary>
        /// "Poiyomi", "lilToon" or "VRChat Mobile" for a material of those, also when its shader isn't in the project, and
        /// "missing shader" for any other material without its shader that has a main texture or colour; null otherwise.
        /// </summary>
        internal static string ToonFamily(Material material)
        {
            if (material == null) return null;
            var name = material.shader != null ? material.shader.name.ToLowerInvariant() : "";
            if (name.Contains("poiyomi")) return "Poiyomi";
            if (name.Contains("liltoon")) return "lilToon";
            if (name.StartsWith("vrchat/mobile/", StringComparison.Ordinal)) return "VRChat Mobile";
            if (Supported(material)) return null;
            var saved = Saved.Of(material);
            if (saved.Floats.ContainsKey("shader_master_label") || saved.Floats.ContainsKey("_ShaderOptimizerEnabled")) return "Poiyomi";
            if (saved.Floats.ContainsKey("_lilToonVersion")) return "lilToon";
            if (VrcMobile.ContainsKey(ShaderGuid(material) ?? "")) return "VRChat Mobile";
            return saved.Textures.ContainsKey("_MainTex") || saved.Colors.ContainsKey("_Color") ? Missing : null;
        }

        /// <summary>The main texture a material keeps saved while its shader is missing (it can't be read through the error shader).</summary>
        internal static Texture SavedMainTexture(Material material)
        {
            if (material == null || Supported(material)) return null;
            var textures = Saved.Of(material).Textures;
            foreach (var name in new[] { "_BaseMap", "_MainTex" })
                if (textures.TryGetValue(name, out var saved) && saved.texture != null) return saved.texture;
            return null;
        }

        /// <summary>The file ID of the shader a material asset names, also when that shader isn't in the project.</summary>
        static string ShaderGuid(Material material)
        {
            var path = AssetDatabase.GetAssetPath(material);
            if (!path.EndsWith(".mat", StringComparison.OrdinalIgnoreCase)) return null;
            foreach (var line in System.IO.File.ReadLines(System.IO.Path.GetFullPath(path)))
            {
                var at = line.IndexOf("m_Shader:", StringComparison.Ordinal);
                if (at < 0) continue;
                var guid = line.IndexOf("guid: ", at, StringComparison.Ordinal);
                return guid >= 0 && line.Length >= guid + 38 ? line.Substring(guid + 6, 32) : null;
            }
            return null;
        }

        /// <summary>
        /// Moves a <see cref="ToonFamily"/> material, also one whose shader is missing, to the app's BS/Mobile shaders: Poiyomi
        /// and lilToon to Toon (Toon Outline when it has an outline), VRChat's Quest shaders to their BS/Mobile match, anything
        /// else to Toon. Carries main texture and colour, normal map, emission, cutout, cull, shadow colour and map. Settings
        /// with the same names (shadow border and blur, matcap, rim) keep their values. Edits the material itself: pass a copy.
        /// False when it isn't one of them or the app's shaders can't be loaded.
        /// </summary>
        internal static bool ToToon(Material material) => ToToon(material, material);

        /// <summary>
        /// <see cref="ToToon(Material)"/> on <paramref name="material"/>, a copy of <paramref name="source"/>: an in-memory copy
        /// has no file, so its shader file ID and saved values are read from the source.
        /// </summary>
        internal static bool ToToon(Material material, Material source)
        {
            if (material == null) return false;
            source = source != null ? source : material;
            var family = ToonFamily(source);
            if (family == null) return false;
            if (Supported(material))
            {
                Undo.RecordObject(material, "Make material Toon");
                var done = MobileShaders.ConvertToAppShader(material);
                Save(material);
                return done;
            }

            var saved = Saved.Of(source);
            if (family != "Poiyomi" && family != "lilToon") return ToMobile(material, family, saved, ShaderGuid(source));
            var poiyomi = family == "Poiyomi";
            // A missing lilToon shader takes its outline variant's name with it: lilToon materials become plain Toon.
            var outline = poiyomi && saved.Float("_EnableOutlines") > 0.5f;
            var target = outline ? "BS/Mobile/Toon Outline" : "BS/Mobile/Toon";
            Undo.RecordObject(material, "Make material Toon");
            if (!MobileShaders.ConvertInPlace(material, target)) return false;
            var shader = material.shader;

            // What Unity kept under the same names (MobileShaders reads nothing from a missing shader, so set them again).
            foreach (var pair in saved.Floats) SetIf(material, shader, pair.Key, f: pair.Value);
            foreach (var pair in saved.Colors) SetIf(material, shader, pair.Key, c: pair.Value);
            foreach (var pair in saved.Textures) SetIf(material, shader, pair.Key, t: pair.Value.texture);

            if (saved.Textures.TryGetValue("_MainTex", out var main))
            {
                material.SetTexture("_BaseMap", main.texture);
                material.SetTextureScale("_BaseMap", main.scale);
                material.SetTextureOffset("_BaseMap", main.offset);
            }
            material.SetColor("_BaseColor", saved.Colors.TryGetValue("_Color", out var color) ? color : Color.white);

            var emissionOn = saved.Float(poiyomi ? "_EnableEmission" : "_UseEmission") > 0.5f;
            var emission = emissionOn && saved.Colors.TryGetValue("_EmissionColor", out var e) ? e : Color.black;
            if (poiyomi) emission *= Mathf.Clamp(saved.Float("_EmissionStrength", 1f), 0f, 100f);
            material.SetColor("_EmissionColor", emission);
            if (!emissionOn) material.SetTexture("_EmissionMap", null);
            if (!poiyomi && saved.Float("_UseBumpMap") < 0.5f) material.SetTexture("_BumpMap", null);
            if (!poiyomi && saved.Float("_UseShadow") < 0.5f) material.SetFloat("_ShadowStrength", 0f);

            material.SetFloat("_RenderMode", (float)Mode(saved, poiyomi));
            if (poiyomi)
            {
                // Poiyomi's 0 (ramp) and 5 (flat) mean the same here; its other lighting types become the step.
                var lighting = Mathf.Round(saved.Float("_LightingMode", 1f));
                material.SetFloat("_LightingMode", lighting == 0f || lighting == 5f ? lighting : 1f);
            }
            else material.SetFloat("_LightingMode", 1f);

            MobileShaders.SetupKeywordsAndRenderState(material);
            Save(material);
            return true;
        }

        /// <summary>A VRChat Quest material or one on an unknown missing shader: Standard-style names (_MainTex, _Color, _Mode).</summary>
        static bool ToMobile(Material material, string family, Saved saved, string shaderGuid)
        {
            var vrc = family == Missing ? null : VrcMobile.TryGetValue(shaderGuid ?? "", out var n) ? n : null;
            // VRChat's Toon Lit becomes our Toon, not the plainer Toon Lit.
            var target = vrc != null && vrc != "VRChat/Mobile/Toon Lit" ? MobileShaders.MobileNameFor(vrc, null) : "BS/Mobile/Toon";
            Undo.RecordObject(material, "Make material BS/Mobile");
            if (!MobileShaders.ConvertInPlace(material, target)) return false;
            var shader = material.shader;
            foreach (var pair in saved.Floats) SetIf(material, shader, pair.Key, f: pair.Value);
            foreach (var pair in saved.Colors) SetIf(material, shader, pair.Key, c: pair.Value);
            foreach (var pair in saved.Textures) SetIf(material, shader, pair.Key, t: pair.Value.texture);

            if (saved.Textures.TryGetValue("_MainTex", out var main) && shader.FindPropertyIndex("_BaseMap") >= 0)
            {
                material.SetTexture("_BaseMap", main.texture);
                material.SetTextureScale("_BaseMap", main.scale);
                material.SetTextureOffset("_BaseMap", main.offset);
            }
            // A material keeps values from shaders it had before. Of VRChat's Quest shaders only Standard Lite reads a colour
            // and emission, and only it and the Bumped ones a normal map: a Toon Lit material can carry Standard's black _Color.
            var standardLite = vrc == "VRChat/Mobile/Standard Lite";
            var color = saved.Colors.TryGetValue("_Color", out var c) && (vrc == null || standardLite) ? c : Color.white;
            if (vrc == null && color.maxColorComponent <= 0f && main.texture != null) color = Color.white;
            if (shader.FindPropertyIndex("_BaseColor") >= 0) material.SetColor("_BaseColor", color);
            // VRChat's Quest shaders, but Lightmapped and the particles, multiply by vertex colour: vrcfox paints its colours that way.
            if (vrc != null && !vrc.Contains("Lightmapped") && !vrc.Contains("Particles") && shader.FindPropertyIndex("_VertexColor") >= 0)
                material.SetFloat("_VertexColor", 1f);
            if (vrc != null && !standardLite)
            {
                if (shader.FindPropertyIndex("_EmissionColor") >= 0) material.SetColor("_EmissionColor", Color.black);
                if (!vrc.Contains("Bumped") && shader.FindPropertyIndex("_BumpMap") >= 0) material.SetTexture("_BumpMap", null);
            }
            if (shader.FindPropertyIndex("_Smoothness") >= 0 && saved.Floats.TryGetValue("_Glossiness", out var gloss))
                material.SetFloat("_Smoothness", gloss);
            if (shader.FindPropertyIndex("_MaskMap") >= 0 && saved.Textures.TryGetValue("_MetallicGlossMap", out var metal) && metal.texture != null)
            {
                // Standard's metallic map: R metallic, A smoothness; its G isn't occlusion.
                material.SetTexture("_MaskMap", metal.texture);
                material.SetFloat("_Metallic", 1f);
                if (shader.FindPropertyIndex("_OcclusionStrength") >= 0) material.SetFloat("_OcclusionStrength", 0f);
            }
            if (shader.FindPropertyIndex("_EmissionColor") >= 0 && saved.Keywords.Count > 0 && !saved.Keywords.Contains("_EMISSION"))
                material.SetColor("_EmissionColor", Color.black);
            if (shader.FindPropertyIndex("_LightingMode") >= 0) material.SetFloat("_LightingMode", 1f);

            if (shader.FindPropertyIndex("_RenderMode") >= 0 && !target.StartsWith("BS/Mobile/Particles", StringComparison.Ordinal))
            {
                // Standard's _Mode: 0 opaque, 1 cutout, 2 fade, 3 transparent; else its keywords.
                var mode = saved.Floats.TryGetValue("_Mode", out var m) ? (int)Mathf.Round(m)
                    : saved.Keywords.Contains("_ALPHATEST_ON") ? 1 : saved.Keywords.Contains("_ALPHABLEND_ON") || saved.Keywords.Contains("_ALPHAPREMULTIPLY_ON") ? 2 : 0;
                material.SetFloat("_RenderMode", (float)(mode == 1 ? MobileShaders.RenderMode.Cutout : mode >= 2 ? MobileShaders.RenderMode.Transparent : MobileShaders.RenderMode.Opaque));
            }
            MobileShaders.SetupKeywordsAndRenderState(material);
            Save(material);
            return true;
        }

        static MobileShaders.RenderMode Mode(Saved saved, bool poiyomi)
        {
            if (poiyomi)
                switch ((int)Mathf.Round(saved.Float("_Mode")))
                {
                    case 1: return MobileShaders.RenderMode.Cutout;
                    case 2: case 3: case 9: return MobileShaders.RenderMode.Transparent;
                    case 4: case 5: return MobileShaders.RenderMode.Additive;
                    case 6: case 7: return MobileShaders.RenderMode.Multiply;
                    default: return MobileShaders.RenderMode.Opaque;
                }
            // lilToon: 0 normal, 1 cutout, 2 transparent, 3 and up refraction, fur and gem, drawn as transparent here.
            var mode = (int)Mathf.Round(saved.Float("_TransparentMode"));
            return mode == 0 ? MobileShaders.RenderMode.Opaque : mode == 1 ? MobileShaders.RenderMode.Cutout : MobileShaders.RenderMode.Transparent;
        }

        static bool Supported(Material material) =>
            material.shader != null && material.shader.isSupported && material.shader.name != "Hidden/InternalErrorShader";

        static void SetIf(Material m, Shader shader, string name, float? f = null, Color? c = null, Texture t = null)
        {
            var index = shader.FindPropertyIndex(name);
            if (index < 0 || name == "_RenderMode" || name.StartsWith("_SrcBlend") || name.StartsWith("_DstBlend") || name == "_ZWrite") return;
            switch (shader.GetPropertyType(index))
            {
                case UnityEngine.Rendering.ShaderPropertyType.Float:
                case UnityEngine.Rendering.ShaderPropertyType.Range:
                    if (f.HasValue) m.SetFloat(name, f.Value);
                    break;
                case UnityEngine.Rendering.ShaderPropertyType.Color:
                case UnityEngine.Rendering.ShaderPropertyType.Vector:
                    if (c.HasValue) m.SetColor(name, c.Value);
                    break;
                case UnityEngine.Rendering.ShaderPropertyType.Texture:
                    if (f == null && c == null) m.SetTexture(name, t);
                    break;
            }
        }

        static void Save(Material material)
        {
            EditorUtility.SetDirty(material);
            AssetDatabase.SaveAssetIfDirty(material);
        }

        /// <summary>A material's saved values, also those its current shader doesn't declare.</summary>
        sealed class Saved
        {
            public readonly Dictionary<string, float> Floats = new Dictionary<string, float>();
            public readonly Dictionary<string, Color> Colors = new Dictionary<string, Color>();
            public readonly Dictionary<string, (Texture texture, Vector2 scale, Vector2 offset)> Textures = new Dictionary<string, (Texture, Vector2, Vector2)>();
            /// <summary>Its keywords, also those its current shader doesn't know.</summary>
            public readonly HashSet<string> Keywords = new HashSet<string>();

            public float Float(string name, float fallback = 0f) => Floats.TryGetValue(name, out var v) ? v : fallback;

            public static Saved Of(Material material)
            {
                var saved = new Saved();
                var serialized = new SerializedObject(material);
                var old = serialized.FindProperty("m_ShaderKeywords");
                if (old != null && old.propertyType == SerializedPropertyType.String)
                    saved.Keywords.UnionWith(old.stringValue.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries));
                foreach (var list in new[] { "m_ValidKeywords", "m_InvalidKeywords" })
                {
                    var keywords = serialized.FindProperty(list);
                    for (var i = 0; keywords != null && keywords.isArray && i < keywords.arraySize; i++)
                        saved.Keywords.Add(keywords.GetArrayElementAtIndex(i).stringValue);
                }
                var properties = serialized.FindProperty("m_SavedProperties");
                if (properties == null) return saved;
                foreach (var (list, read) in new (string, Action<SerializedProperty, string>)[]
                {
                    ("m_Floats", (p, n) => saved.Floats[n] = p.floatValue),
                    ("m_Colors", (p, n) => saved.Colors[n] = p.colorValue),
                    ("m_TexEnvs", (p, n) => saved.Textures[n] = (p.FindPropertyRelative("m_Texture").objectReferenceValue as Texture,
                        p.FindPropertyRelative("m_Scale").vector2Value, p.FindPropertyRelative("m_Offset").vector2Value)),
                })
                {
                    var array = properties.FindPropertyRelative(list);
                    for (var i = 0; array != null && i < array.arraySize; i++)
                    {
                        var entry = array.GetArrayElementAtIndex(i);
                        var key = entry.FindPropertyRelative("first");
                        var value = entry.FindPropertyRelative("second");
                        if (key != null && value != null) read(value, key.stringValue);
                    }
                }
                return saved;
            }
        }
    }
}
