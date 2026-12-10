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
        /// <summary>The descriptor's eye point, local to <paramref name="target"/>'s root; null for anything but a VRChat avatar.</summary>
        internal static Vector3? ViewPosition(GameObject target)
        {
            var avatar = VrcReader.Read(target);
            if (avatar == null || !avatar.HasDescriptor) return null;
            if (avatar.DescriptorObject.Length == 0) return avatar.ViewPosition;
            var holder = target.transform.Find(avatar.DescriptorObject);
            return holder != null ? target.transform.InverseTransformPoint(holder.TransformPoint(avatar.ViewPosition)) : avatar.ViewPosition;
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
            var materials = Materials(target).Where(m => ToonFamily(m) != null).ToList();
            if (materials.Count > 0) carried.Add($"{materials.Count} {ToonFamily(materials[0])} material{(materials.Count == 1 ? "" : "s")} as Toon");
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
                foreach (var physBone in avatar.PhysBones)
                {
                    var root = Find(savedPrefab, physBone.Root);
                    var label = root != null ? root.name : physBone.Root.Substring(physBone.Root.LastIndexOf('/') + 1);
                    var bones = root == null ? new List<Transform>() : Starts(root, physBone, savedPrefab, humanoid);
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
        static List<Transform> Starts(Transform root, VrcReader.PhysBone physBone, GameObject prefab, HashSet<Transform> humanoid)
        {
            var ignored = new HashSet<Transform>(physBone.Ignore.Select(p => Find(prefab, p)).Where(t => t != null));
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

        /// <summary>"Poiyomi" or "lilToon" for a material of either, also when its shader isn't in the project; null otherwise.</summary>
        internal static string ToonFamily(Material material)
        {
            if (material == null) return null;
            var name = material.shader != null ? material.shader.name.ToLowerInvariant() : "";
            if (name.Contains("poiyomi")) return "Poiyomi";
            if (name.Contains("liltoon")) return "lilToon";
            if (Supported(material)) return null;
            var saved = Saved.Of(material);
            return saved.Floats.ContainsKey("shader_master_label") || saved.Floats.ContainsKey("_ShaderOptimizerEnabled") ? "Poiyomi"
                : saved.Floats.ContainsKey("_lilToonVersion") ? "lilToon" : null;
        }

        /// <summary>
        /// Moves a Poiyomi or lilToon material, also one whose shader is missing, to BS/Mobile/Toon (Toon Outline when it has an
        /// outline): main texture and colour, normal map, emission, cutout, cull, shadow colour and map. Toon settings with the
        /// same names (shadow border and blur, matcap, rim) keep their values. Edits the material itself: pass a copy. False when
        /// it isn't one of them or the app's shaders can't be loaded.
        /// </summary>
        internal static bool ToToon(Material material)
        {
            var family = ToonFamily(material);
            if (family == null) return false;
            if (Supported(material))
            {
                Undo.RecordObject(material, "Make material Toon");
                var done = MobileShaders.ConvertToAppShader(material);
                Save(material);
                return done;
            }

            var saved = Saved.Of(material);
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

            public float Float(string name, float fallback = 0f) => Floats.TryGetValue(name, out var v) ? v : fallback;

            public static Saved Of(Material material)
            {
                var saved = new Saved();
                var properties = new SerializedObject(material).FindProperty("m_SavedProperties");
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
