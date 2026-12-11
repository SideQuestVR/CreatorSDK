using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Unity.Collections;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace BS.SDKEditor.Objects
{
    /// <summary>
    /// Merges a version's materials into fewer: materials of one BS/Mobile shader family and render state share one material
    /// whose textures are atlases. Colours, emission, shadow colour, metallic/smoothness, matcap and outline amounts go into the
    /// atlases, so each part keeps its look; other settings that differ take the most common value. Meshes, materials and
    /// atlases are new copies in "&lt;version&gt; Textures"; the originals stay as they are.
    /// </summary>
    internal static class MaterialCombiner
    {
        const string Toon = "BS/Mobile/Toon", ToonOutline = "BS/Mobile/Toon Outline", Pbr = "BS/Mobile/PBR";
        const int Padding = 8;

        // Settings an atlas carries, or that the group key keeps equal.
        static readonly HashSet<string> Baked = new HashSet<string>
        {
            "_BaseMap", "_BaseColor", "_BumpMap", "_EmissionMap", "_EmissionColor", "_ShadowColorTex", "_ShadowColor", "_ShadowColorMapOn",
            "_MatcapMask", "_MatcapEnable", "_OutlineMask", "_LineWidth", "_MaskMap", "_Metallic", "_Smoothness", "_OcclusionStrength",
            "_RenderMode", "_Cull", "_ZWrite", "_SrcBlend", "_DstBlend", "_SrcBlendAlpha", "_DstBlendAlpha", "_AlphaToMask", "_QueueOffset",
            "_VertexColor", "_LightingMode", "_ToonRamp", "_Matcap",
        };

        sealed class Use
        {
            internal Renderer Renderer;
            internal int Sub;
            internal Vector2 Cell;
        }

        sealed class Part
        {
            internal Material Material;
            internal readonly List<Use> Uses = new List<Use>();
            internal Rect Rect;
            internal Vector4 St;
        }

        /// <summary>
        /// Merges <paramref name="version"/>'s materials. <paramref name="atlasSize"/> caps each atlas's side. With
        /// <paramref name="full"/>, every solid material becomes one Toon material and every see-through one another (PBR parts
        /// lose their metal look). Returns what it did, or why nothing could be merged.
        /// </summary>
        internal static string Combine(GameObject version, int atlasSize, bool full, out bool merged)
        {
            merged = false;
            var path = AssetDatabase.GetAssetPath(version);
            var folder = $"{Path.GetDirectoryName(path).Replace('\\', '/')}/{version.name} Textures";
            var root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                var before = Distinct(root);
                var parts = Parts(root);
                var groups = Groups(parts.Values.Where(p => p.Uses.Count > 0), full);
                if (groups.Count == 0) return $"{before} materials · none can share: other shaders, tiled UVs or one each";

                if (!AssetDatabase.IsValidFolder(folder))
                    AssetDatabase.CreateFolder(Path.GetDirectoryName(folder).Replace('\\', '/'), Path.GetFileName(folder));
                var replace = new Dictionary<Material, Material>();
                var index = 0;
                foreach (var group in groups)
                {
                    var combined = Build(group, atlasSize, folder, $"{version.name} {++index}", full);
                    foreach (var part in group) replace[part.Material] = combined;
                }
                Remap(root, groups.SelectMany(g => g).ToDictionary(p => p.Material), replace, folder);
                PrefabUtility.SaveAsPrefabAsset(root, path);
                AssetDatabase.SaveAssets();
                merged = true;
                return $"Materials {before} → {Distinct(root)}";
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        static int Distinct(GameObject root) =>
            root.GetComponentsInChildren<Renderer>(true).SelectMany(r => r.sharedMaterials).Where(m => m != null).Distinct().Count();

        static Mesh MeshOf(Renderer renderer) =>
            renderer is SkinnedMeshRenderer skinned ? skinned.sharedMesh
            : renderer is MeshRenderer ? renderer.GetComponent<MeshFilter>()?.sharedMesh : null;

        /// <summary>Each material that could go in an atlas, with where it is drawn. One that can't has no uses.</summary>
        static Dictionary<Material, Part> Parts(GameObject root)
        {
            var parts = new Dictionary<Material, Part>();
            var blocked = new HashSet<Material>();
            var uvs = new List<Vector2>();
            foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                var materials = renderer.sharedMaterials;
                var mesh = MeshOf(renderer);
                var fits = mesh != null && mesh.isReadable && materials.Length == mesh.subMeshCount && mesh.HasVertexAttribute(VertexAttribute.TexCoord0);
                if (fits) mesh.GetUVs(0, uvs);
                for (var i = 0; i < materials.Length; i++)
                {
                    var material = materials[i];
                    if (material == null) continue;
                    if (!fits || !Mergeable(material) || mesh.GetTopology(i) != MeshTopology.Triangles) { blocked.Add(material); continue; }
                    var st = material.HasProperty("_BaseMap") ? material.GetVector("_BaseMap_ST") : new Vector4(1, 1, 0, 0);
                    // Drawn from one tile of the texture only: a repeating one can't share an atlas.
                    var min = new Vector2(float.MaxValue, float.MaxValue);
                    var max = new Vector2(float.MinValue, float.MinValue);
                    foreach (var v in mesh.GetIndices(i))
                    {
                        var uv = new Vector2(uvs[v].x * st.x + st.z, uvs[v].y * st.y + st.w);
                        min = Vector2.Min(min, uv);
                        max = Vector2.Max(max, uv);
                    }
                    var cell = new Vector2(Mathf.Floor(min.x + 1e-4f), Mathf.Floor(min.y + 1e-4f));
                    if (max.x - cell.x > 1.001f || max.y - cell.y > 1.001f) { blocked.Add(material); continue; }
                    if (!parts.TryGetValue(material, out var part)) parts[material] = part = new Part { Material = material, St = st };
                    part.Uses.Add(new Use { Renderer = renderer, Sub = i, Cell = cell });
                }
            }
            foreach (var material in blocked)
                if (parts.TryGetValue(material, out var part)) part.Uses.Clear();
            return parts;
        }

        static bool Mergeable(Material material) =>
            material.shader != null && (material.shader.name == Toon || material.shader.name == ToonOutline || material.shader.name == Pbr);

        /// <summary>Materials that can share one: the same family and render state; matcaps split by their texture.</summary>
        static List<List<Part>> Groups(IEnumerable<Part> parts, bool full)
        {
            var groups = new List<List<Part>>();
            foreach (var family in parts.GroupBy(p => full ? FullKey(p) : Key(p)))
            {
                // A full bake keeps one matcap: the one most parts use.
                if (full) { if (family.Count() > 1) groups.Add(family.ToList()); continue; }
                var withMatcap = family.Where(p => p.Material.HasProperty("_MatcapEnable") && p.Material.GetFloat("_MatcapEnable") > 0.5f)
                    .GroupBy(p => p.Material.GetTexture("_Matcap")).Select(g => g.ToList()).OrderByDescending(g => g.Count).ToList();
                var rest = family.Where(p => withMatcap.All(g => !g.Contains(p))).ToList();
                if (withMatcap.Count == 0) withMatcap.Add(rest);
                else withMatcap[0].AddRange(rest);
                groups.AddRange(withMatcap.Where(g => g.Count > 1));
            }
            return groups;
        }

        /// <summary>For a full bake: solid parts all share; see-through ones share when they blend the same way.</summary>
        static string FullKey(Part part)
        {
            var m = part.Material;
            if (m.renderQueue < 2500) return "solid";
            float F(string name) => m.HasProperty(name) ? m.GetFloat(name) : 0f;
            return string.Join("|", "blend", F("_SrcBlend"), F("_DstBlend"));
        }

        static bool Cutout(Material m) => m.IsKeywordEnabled("_ALPHATEST_ON") || (m.HasProperty("_RenderMode") && Mathf.RoundToInt(m.GetFloat("_RenderMode")) == 1);

        static string Key(Part part)
        {
            var m = part.Material;
            float F(string name) => m.HasProperty(name) ? m.GetFloat(name) : 0f;
            var family = m.shader.name == Pbr ? "pbr" : "toon";
            var lighting = F("_LightingMode");
            var ramp = family == "toon" && lighting < 0.5f && m.GetTexture("_ToonRamp") is Texture r ? r.GetInstanceID() : 0;
            return string.Join("|", family, m.renderQueue, F("_RenderMode"), F("_Cull"), F("_ZWrite"), F("_SrcBlend"), F("_DstBlend"),
                F("_AlphaToMask"), m.IsKeywordEnabled("_ALPHATEST_ON"), F("_VertexColor"), lighting, ramp);
        }

        // ------------------------------------------------------------------ atlases

        static Material Build(List<Part> group, int atlasSize, string folder, string name, bool full)
        {
            var outline = group.Any(p => p.Material.shader.name == ToonOutline);
            var pbr = group.All(p => p.Material.shader.name == Pbr);
            // Solid and cut-out parts together: the cut-out ones keep their holes, the solid ones none.
            var cutout = group.Any(p => p.Material.renderQueue < 2500 && Cutout(p.Material));
            var shader = Shader.Find(pbr ? Pbr : outline ? ToonOutline : Toon);
            var lead = group.OrderByDescending(p => p.Material.shader == shader).ThenByDescending(p => p.Uses.Count).First().Material;
            var result = new Material(lead) { name = name, shader = shader };
            Majority(result, group.Select(p => p.Material).Where(m => m.shader == shader).DefaultIfEmpty(lead).ToList());

            // Layout: each part keeps its base map's size, the atlas shrinks them all when they don't fit.
            var dummies = group.Select(p => new Texture2D(BlockSize(p.Material), BlockSize(p.Material), TextureFormat.Alpha8, false)).ToArray();
            var layout = new Texture2D(4, 4, TextureFormat.Alpha8, false);
            var rects = layout.PackTextures(dummies, Padding, atlasSize, false);
            var width = layout.width;
            var height = layout.height;
            foreach (var t in dummies) UnityEngine.Object.DestroyImmediate(t);
            UnityEngine.Object.DestroyImmediate(layout);
            for (var i = 0; i < group.Count; i++) group[i].Rect = rects[i];

            bool On(Material m, string keyword) => m.IsKeywordEnabled(keyword);
            float F(Material m, string p, float fallback = 0f) => m.HasProperty(p) ? m.GetFloat(p) : fallback;
            Color C(Material m, string p, Color fallback) => m.HasProperty(p) ? m.GetColor(p) : fallback;

            // Base colour times the base map.
            Set(result, "_BaseMap", Atlas(group, width, height, "_BaseMap", true, false, (m, c) =>
            {
                var tint = C(m, "_BaseColor", Color.white);
                var alpha = cutout && !Cutout(m) ? 1f : c.a * tint.a;
                return new Color(c.r * tint.linear.r, c.g * tint.linear.g, c.b * tint.linear.b, alpha);
            }, Color.white), folder, name + " Base", TextureImporterType.Default, true);
            result.SetColor("_BaseColor", Color.white);
            result.SetVector("_BaseMap_ST", new Vector4(1, 1, 0, 0));

            if (group.Any(p => On(p.Material, "_NORMALMAP") && p.Material.GetTexture("_BumpMap") != null))
            {
                Set(result, "_BumpMap", Atlas(group, width, height, "_BumpMap", false, true,
                    (m, c) => On(m, "_NORMALMAP") ? c : Flat, Flat), folder, name + " Normal", TextureImporterType.NormalMap, false);
                result.EnableKeyword("_NORMALMAP");
            }

            var glow = group.Where(p => On(p.Material, "_EMISSION")).Select(p => C(p.Material, "_EmissionColor", Color.black).linear)
                .Select(c => Mathf.Max(c.r, Mathf.Max(c.g, c.b))).DefaultIfEmpty(0f).Max();
            if (glow > 0f)
            {
                Set(result, "_EmissionMap", Atlas(group, width, height, "_EmissionMap", true, false, (m, c) =>
                {
                    if (!On(m, "_EMISSION")) return Color.black;
                    var e = C(m, "_EmissionColor", Color.black).linear;
                    return new Color(c.r * e.r / glow, c.g * e.g / glow, c.b * e.b / glow, 1f);
                }, Color.white), folder, name + " Emission", TextureImporterType.Default, true, 2);
                result.SetColor("_EmissionColor", new Color(glow, glow, glow, 1f).gamma);
                result.EnableKeyword("_EMISSION");
                result.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            }
            else
            {
                result.DisableKeyword("_EMISSION");
            }

            if (!pbr)
            {
                var shadows = group.Select(p => C(p.Material, "_ShadowColor", PbrShadow)).Distinct().Count();
                if (shadows > 1 || group.Any(p => F(p.Material, "_ShadowColorMapOn") > 0.5f))
                {
                    Set(result, "_ShadowColorTex", Atlas(group, width, height, "_ShadowColorTex", true, false, (m, c) =>
                    {
                        var s = C(m, "_ShadowColor", PbrShadow).linear;
                        var on = F(m, "_ShadowColorMapOn") > 0.5f;
                        var mix = on ? new Color(Mathf.Lerp(1, c.r, c.a), Mathf.Lerp(1, c.g, c.a), Mathf.Lerp(1, c.b, c.a)) : Color.white;
                        return new Color(s.r * mix.r, s.g * mix.g, s.b * mix.b, 1f);
                    }, Color.white), folder, name + " Shadow", TextureImporterType.Default, true, 2);
                    result.SetColor("_ShadowColor", Color.white);
                    result.SetFloat("_ShadowColorMapOn", 1f);
                }

                var matcaps = group.Where(p => F(p.Material, "_MatcapEnable") > 0.5f).GroupBy(p => p.Material.GetTexture("_Matcap"))
                    .OrderByDescending(g => g.Count()).FirstOrDefault();
                if (matcaps != null)
                {
                    var chosen = matcaps.Key;
                    Set(result, "_MatcapMask", Atlas(group, width, height, "_MatcapMask", false, false, (m, c) =>
                    {
                        var a = F(m, "_MatcapEnable") > 0.5f && m.GetTexture("_Matcap") == chosen ? c.r * C(m, "_MatcapColor", Color.white).a : 0f;
                        return new Color(a, a, a, 1f);
                    }, Color.white), folder, name + " Matcap Mask", TextureImporterType.Default, false, 4);
                    // The matcap's own settings come from the parts that have one.
                    var source = matcaps.OrderByDescending(p => p.Uses.Count).First().Material;
                    result.SetTexture("_Matcap", source.GetTexture("_Matcap"));
                    foreach (var p in new[] { "_MatcapIntensity", "_MatcapBorder", "_MatcapReplace", "_MatcapMultiply", "_MatcapAdd" })
                        if (source.HasProperty(p)) result.SetFloat(p, source.GetFloat(p));
                    result.SetFloat("_MatcapEnable", 1f);
                    var matcap = C(source, "_MatcapColor", Color.white);
                    result.SetColor("_MatcapColor", new Color(matcap.r, matcap.g, matcap.b, 1f));
                }

                if (outline)
                {
                    var widest = group.Where(p => p.Material.shader.name == ToonOutline).Max(p => F(p.Material, "_LineWidth"));
                    if (widest > 0f)
                    {
                        Set(result, "_OutlineMask", Atlas(group, width, height, "_OutlineMask", false, false, (m, c) =>
                        {
                            var w = m.shader.name == ToonOutline ? c.r * F(m, "_LineWidth") / widest : 0f;
                            return new Color(w, w, w, 1f);
                        }, Color.white), folder, name + " Outline Mask", TextureImporterType.Default, false, 4);
                        result.SetFloat("_LineWidth", widest);
                    }
                }
            }
            else if (group.Any(p => p.Material.GetTexture("_MaskMap") != null)
                     || group.Select(p => (F(p.Material, "_Metallic"), F(p.Material, "_Smoothness", 0.5f), F(p.Material, "_OcclusionStrength", 1f))).Distinct().Count() > 1)
            {
                Set(result, "_MaskMap", Atlas(group, width, height, "_MaskMap", false, false, (m, c) =>
                    new Color(c.r * F(m, "_Metallic"), Mathf.Lerp(1f, c.g, F(m, "_OcclusionStrength", 1f)), c.b, c.a * F(m, "_Smoothness", 0.5f)),
                    Color.white), folder, name + " Mask", TextureImporterType.Default, false, 2);
                result.SetFloat("_Metallic", 1f);
                result.SetFloat("_Smoothness", 1f);
                result.SetFloat("_OcclusionStrength", 1f);
            }

            if (full)
            {
                // Render state for the whole group: cut-out when any part is, double-sided when any part is.
                if (result.renderQueue < 2500) result.SetFloat("_RenderMode", cutout ? 1f : 0f);
                if (group.Any(p => F(p.Material, "_Cull", 2f) < 0.5f)) result.SetFloat("_Cull", 0f);
                var normal = result.IsKeywordEnabled("_NORMALMAP");
                var emission = result.IsKeywordEnabled("_EMISSION");
                MobileShaders.SetupKeywordsAndRenderState(result);
                if (normal) result.EnableKeyword("_NORMALMAP");
                if (emission) result.EnableKeyword("_EMISSION");
            }
            AssetDatabase.CreateAsset(result, AssetDatabase.GenerateUniqueAssetPath($"{folder}/{name}.mat"));
            return result;
        }

        static readonly Color Flat = new Color(0.5f, 0.5f, 1f, 1f);

        // How a PBR part's shadows look once it is Toon: a soft grey.
        static readonly Color PbrShadow = new Color(0.75f, 0.75f, 0.8f, 1f);

        static int BlockSize(Material m)
        {
            var main = m.HasProperty("_BaseMap") ? m.GetTexture("_BaseMap") : null;
            return main == null ? 64 : Mathf.Clamp(Mathf.Max(main.width, main.height), 64, 2048);
        }

        /// <summary>Settings no atlas carries, when they differ: the value most of the group's materials have.</summary>
        static void Majority(Material result, List<Material> members)
        {
            var shader = result.shader;
            for (var i = 0; i < shader.GetPropertyCount(); i++)
            {
                var name = shader.GetPropertyName(i);
                if (Baked.Contains(name) || !members.All(m => m.HasProperty(name))) continue;
                switch (shader.GetPropertyType(i))
                {
                    case ShaderPropertyType.Float:
                    case ShaderPropertyType.Range:
                        result.SetFloat(name, members.GroupBy(m => m.GetFloat(name)).OrderByDescending(g => g.Count()).First().Key);
                        break;
                    case ShaderPropertyType.Color:
                        result.SetColor(name, members.GroupBy(m => m.GetColor(name)).OrderByDescending(g => g.Count()).First().Key);
                        break;
                    case ShaderPropertyType.Vector:
                        if (name.EndsWith("_ST")) break;
                        result.SetVector(name, members.GroupBy(m => m.GetVector(name)).OrderByDescending(g => g.Count()).First().Key);
                        break;
                }
            }
        }

        /// <summary>
        /// One atlas: each part's <paramref name="property"/> texture (or <paramref name="missing"/>), scaled into its block,
        /// changed by <paramref name="bake"/> in linear colour, its edges stretched into the padding.
        /// </summary>
        static Texture2D Atlas(List<Part> group, int width, int height, string property, bool srgb, bool normal,
            Func<Material, Color, Color> bake, Color missing)
        {
            var pixels = new Color32[width * height];
            var pad = Padding / 2;
            foreach (var part in group)
            {
                var m = part.Material;
                var x0 = Mathf.RoundToInt(part.Rect.x * width);
                var y0 = Mathf.RoundToInt(part.Rect.y * height);
                var w = Mathf.Max(1, Mathf.RoundToInt(part.Rect.width * width));
                var h = Mathf.Max(1, Mathf.RoundToInt(part.Rect.height * height));
                var source = m.HasProperty(property) ? m.GetTexture(property) : null;
                var block = Read(source, w, h, srgb, normal, missing);
                var baked = new Color32[block.Length];
                for (var i = 0; i < block.Length; i++)
                {
                    var c = block[i];
                    if (srgb) c = new Color(Mathf.GammaToLinearSpace(c.r), Mathf.GammaToLinearSpace(c.g), Mathf.GammaToLinearSpace(c.b), c.a);
                    c = bake(m, c);
                    if (srgb) c = new Color(Mathf.LinearToGammaSpace(Mathf.Clamp01(c.r)), Mathf.LinearToGammaSpace(Mathf.Clamp01(c.g)), Mathf.LinearToGammaSpace(Mathf.Clamp01(c.b)), Mathf.Clamp01(c.a));
                    baked[i] = c;
                }
                for (var y = Mathf.Max(0, y0 - pad); y < Mathf.Min(height, y0 + h + pad); y++)
                for (var x = Mathf.Max(0, x0 - pad); x < Mathf.Min(width, x0 + w + pad); x++)
                    pixels[y * width + x] = baked[Mathf.Clamp(y - y0, 0, h - 1) * w + Mathf.Clamp(x - x0, 0, w - 1)];
            }
            var atlas = new Texture2D(width, height, TextureFormat.RGBA32, false, !srgb);
            atlas.SetPixels32(pixels);
            atlas.Apply();
            return atlas;
        }

        /// <summary>A texture's pixels at <paramref name="w"/> × <paramref name="h"/>, read on the GPU so any format works.</summary>
        static Color[] Read(Texture source, int w, int h, bool srgb, bool normal, Color missing)
        {
            if (source == null) return Enumerable.Repeat(missing, w * h).ToArray();
            var rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, srgb ? RenderTextureReadWrite.sRGB : RenderTextureReadWrite.Linear);
            var active = RenderTexture.active;
            try
            {
                Graphics.Blit(source, rt);
                RenderTexture.active = rt;
                var read = new Texture2D(w, h, TextureFormat.RGBA32, false, !srgb);
                read.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                read.Apply();
                var pixels = read.GetPixels();
                UnityEngine.Object.DestroyImmediate(read);
                var packed = normal && AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(source)) is TextureImporter ti && ti.textureType == TextureImporterType.NormalMap;
                if (packed)
                    for (var i = 0; i < pixels.Length; i++)
                    {
                        // As UnpackNormalmapRGorAG: x in R (BC5) or A (DXT5nm), y in G.
                        var p = pixels[i];
                        var nx = p.r * p.a * 2f - 1f;
                        var ny = p.g * 2f - 1f;
                        var nz = Mathf.Sqrt(Mathf.Max(0f, 1f - nx * nx - ny * ny));
                        pixels[i] = new Color(nx * 0.5f + 0.5f, ny * 0.5f + 0.5f, nz * 0.5f + 0.5f, 1f);
                    }
                return pixels;
            }
            finally
            {
                RenderTexture.active = active;
                RenderTexture.ReleaseTemporary(rt);
            }
        }

        static void Set(Material material, string property, Texture2D atlas, string folder, string name, TextureImporterType type, bool srgb, int shrink = 1)
        {
            var atlasWidth = atlas.width;
            var atlasHeight = atlas.height;
            var path = AssetDatabase.GenerateUniqueAssetPath($"{folder}/{name}.png");
            File.WriteAllBytes(path, atlas.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(atlas);
            AssetDatabase.ImportAsset(path);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = type;
            importer.sRGBTexture = srgb;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.mipmapEnabled = true;
            importer.textureCompression = TextureImporterCompression.Compressed;
            // Masks and glow carry less detail than the colours: smaller, so the version stays small.
            importer.maxTextureSize = Mathf.ClosestPowerOfTwo(Mathf.Max(64, Mathf.Max(atlasWidth, atlasHeight) / shrink));
            importer.alphaIsTransparency = srgb && property == "_BaseMap";
            importer.SaveAndReimport();
            material.SetTexture(property, AssetDatabase.LoadAssetAtPath<Texture2D>(path));
        }

        // ------------------------------------------------------------------ meshes

        /// <summary>
        /// Each renderer that draws a merged material gets a copy of its mesh: UVs moved into the atlas blocks (vertices shared by
        /// parts in different blocks split), and parts that now share a material drawn as one.
        /// </summary>
        static void Remap(GameObject root, Dictionary<Material, Part> parts, Dictionary<Material, Material> replace, string folder)
        {
            var copies = new Dictionary<(Mesh, string), Mesh>();
            foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                var materials = renderer.sharedMaterials;
                if (!materials.Any(m => m != null && replace.ContainsKey(m))) continue;
                var mesh = MeshOf(renderer);
                var signature = string.Join(",", materials.Select(m => m != null ? m.GetInstanceID() : 0));
                if (!copies.TryGetValue((mesh, signature), out var copy))
                {
                    copy = Rebuild(mesh, materials, parts, replace, out var finals);
                    AssetDatabase.CreateAsset(copy, AssetDatabase.GenerateUniqueAssetPath($"{folder}/{mesh.name}.asset"));
                    copies[(mesh, signature)] = copy;
                    copy.name = mesh.name;
                    // Kept with the mesh so a second renderer with the same mesh and materials gets the same list.
                    finalsByMesh[copy] = finals;
                }
                if (renderer is SkinnedMeshRenderer skinned) skinned.sharedMesh = copy;
                else renderer.GetComponent<MeshFilter>().sharedMesh = copy;
                renderer.sharedMaterials = finalsByMesh[copy];
            }
            finalsByMesh.Clear();
        }

        static readonly Dictionary<Mesh, Material[]> finalsByMesh = new Dictionary<Mesh, Material[]>();

        static Mesh Rebuild(Mesh source, Material[] materials, Dictionary<Material, Part> parts, Dictionary<Material, Material> replace, out Material[] finals)
        {
            var uvs = new List<Vector2>();
            source.GetUVs(0, uvs);
            var map = new List<int>();
            var newUvs = new List<Vector2>();
            var seen = new Dictionary<(int, int), int>();
            var subs = new List<(Material material, List<int> indices)>();
            for (var i = 0; i < materials.Length; i++)
            {
                var material = materials[i];
                var part = material != null && replace.ContainsKey(material) ? parts[material] : null;
                var use = part?.Uses.FirstOrDefault(u => u.Sub == i && MeshOf(u.Renderer) == source);
                var final = part != null ? replace[material] : material;
                var target = subs.FindIndex(s => s.material == final && final != null);
                if (target < 0) { subs.Add((final, new List<int>())); target = subs.Count - 1; }
                // A vertex is the same vertex only within the same placement.
                var placement = part == null ? -1 : i;
                foreach (var v in source.GetIndices(i))
                {
                    if (!seen.TryGetValue((v, placement), out var n))
                    {
                        n = map.Count;
                        seen[(v, placement)] = n;
                        map.Add(v);
                        var uv = uvs[v];
                        if (part != null)
                        {
                            var cell = use?.Cell ?? Vector2.zero;
                            var local = new Vector2(uv.x * part.St.x + part.St.z - cell.x, uv.y * part.St.y + part.St.w - cell.y);
                            uv = new Vector2(part.Rect.x + Mathf.Clamp01(local.x) * part.Rect.width, part.Rect.y + Mathf.Clamp01(local.y) * part.Rect.height);
                        }
                        newUvs.Add(uv);
                    }
                    subs[target].indices.Add(n);
                }
            }
            finals = subs.Select(s => s.material).ToArray();

            var mesh = new Mesh { name = source.name, indexFormat = map.Count > 65535 ? IndexFormat.UInt32 : source.indexFormat };
            T[] Pick<T>(T[] all) => all != null && all.Length == source.vertexCount ? map.Select(i => all[i]).ToArray() : null;
            mesh.vertices = Pick(source.vertices);
            if (Pick(source.normals) is Vector3[] normals) mesh.normals = normals;
            if (Pick(source.tangents) is Vector4[] tangents) mesh.tangents = tangents;
            if (Pick(source.colors32) is Color32[] colors) mesh.colors32 = colors;
            mesh.SetUVs(0, newUvs);
            for (var channel = 1; channel < 8; channel++)
            {
                if (!source.HasVertexAttribute((VertexAttribute)((int)VertexAttribute.TexCoord0 + channel))) continue;
                var list = new List<Vector4>();
                source.GetUVs(channel, list);
                mesh.SetUVs(channel, map.Select(i => list[i]).ToList());
            }

            var perVertex = source.GetBonesPerVertex();
            if (perVertex.Length == source.vertexCount)
            {
                var weights = source.GetAllBoneWeights();
                var starts = new int[perVertex.Length];
                for (int i = 0, at = 0; i < perVertex.Length; at += perVertex[i], i++) starts[i] = at;
                var counts = new NativeArray<byte>(map.Count, Allocator.Temp);
                var picked = new List<BoneWeight1>();
                for (var i = 0; i < map.Count; i++)
                {
                    counts[i] = perVertex[map[i]];
                    for (var k = 0; k < perVertex[map[i]]; k++) picked.Add(weights[starts[map[i]] + k]);
                }
                var all = new NativeArray<BoneWeight1>(picked.ToArray(), Allocator.Temp);
                mesh.SetBoneWeights(counts, all);
                counts.Dispose();
                all.Dispose();
            }
            mesh.bindposes = source.bindposes;

            var dv = new Vector3[source.vertexCount];
            var dn = new Vector3[source.vertexCount];
            var dt = new Vector3[source.vertexCount];
            for (var s = 0; s < source.blendShapeCount; s++)
            for (var f = 0; f < source.GetBlendShapeFrameCount(s); f++)
            {
                source.GetBlendShapeFrameVertices(s, f, dv, dn, dt);
                mesh.AddBlendShapeFrame(source.GetBlendShapeName(s), source.GetBlendShapeFrameWeight(s, f),
                    map.Select(i => dv[i]).ToArray(), map.Select(i => dn[i]).ToArray(), map.Select(i => dt[i]).ToArray());
            }

            mesh.subMeshCount = subs.Count;
            for (var i = 0; i < subs.Count; i++) mesh.SetTriangles(subs[i].indices, i, false);
            mesh.bounds = source.bounds;
            return mesh;
        }
    }
}
