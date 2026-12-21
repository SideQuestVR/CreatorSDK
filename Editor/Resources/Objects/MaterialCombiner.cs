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
    /// atlases, so each part keeps its look; other settings that differ take the most common value. Only the texture the UVs
    /// use goes in: each UV island (with those it overlaps) gets a block cut from its texture, repeating textures included.
    /// Meshes, materials and atlases are new copies in "&lt;version&gt; Textures"; the originals stay as they are.
    /// </summary>
    internal static class MaterialCombiner
    {
        const string Toon = "BS/Mobile/Toon", ToonOutline = "BS/Mobile/Toon Outline", Pbr = "BS/Mobile/PBR";
        const int Padding = 8;

        // An island over this many texture repeats (a tiled floor, say) keeps its own material.
        const float MostRepeats = 4f;

        // Past this many blocks a material goes in whole: padding around each would cost more than it saves.
        const int MostBlocks = 128;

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
            // Each vertex the part draws, and the island it is in (an index into the part's islands).
            internal readonly Dictionary<int, int> Island = new Dictionary<int, int>();
        }

        /// <summary>A piece of a material's texture: where it is in the texture (after tiling and offset) and in the atlas.</summary>
        sealed class Block
        {
            internal Rect Source;
            internal Rect Target;
            internal int Width, Height;
            // One colour all over: every UV goes to the block's middle.
            internal bool Flat;
        }

        sealed class Part
        {
            internal Material Material;
            internal readonly List<Use> Uses = new List<Use>();
            internal readonly List<Rect> Islands = new List<Rect>();
            internal readonly List<Block> Blocks = new List<Block>();
            internal int[] BlockOf;
            internal Vector4 St;
            internal bool Solid;
        }

        // The textures an atlas is made from.
        static readonly string[] Maps = { "_BaseMap", "_BumpMap", "_EmissionMap", "_ShadowColorTex", "_MatcapMask", "_OutlineMask", "_MaskMap" };

        /// <summary>
        /// True when <paramref name="material"/> is one colour all over: each of its maps is missing or a single colour
        /// (read small on the GPU), so a tiny block holds it.
        /// </summary>
        static bool IsSolid(Material material)
        {
            foreach (var name in Maps)
            {
                if (!material.HasProperty(name) || !(material.GetTexture(name) is Texture texture)) continue;
                var pixels = ReadAt(texture, 16, 16, false, false);
                var first = pixels[0];
                foreach (var c in pixels)
                    if (Mathf.Abs(c.r - first.r) > 2f / 255f || Mathf.Abs(c.g - first.g) > 2f / 255f || Mathf.Abs(c.b - first.b) > 2f / 255f
                        || Mathf.Abs(c.a - first.a) > 2f / 255f)
                        return false;
            }
            return true;
        }

        // Texture space the atlases need against the whole textures, for the report.
        static long _usedArea, _wholeArea;
        static int _solid;

        /// <summary>
        /// Merges <paramref name="version"/>'s materials. <paramref name="atlasSize"/> caps each atlas's side. With
        /// <paramref name="full"/>, every solid material becomes one Toon material and every see-through one another (PBR parts
        /// lose their metal look). Returns what it did, or why nothing could be merged.
        /// </summary>
        internal static string Combine(GameObject version, int atlasSize, bool full, out bool merged) =>
            Combine(version, atlasSize, full, null, out merged);

        /// <summary>
        /// As above; materials on other shaders (URP Lit, Standard...) first become BS/Mobile copies, picked as the Safe upload
        /// picks them: <paramref name="choices"/>, else the app's closest match.
        /// </summary>
        internal static string Combine(GameObject version, int atlasSize, bool full, IReadOnlyList<BSContentVariants.ShaderChoice> choices, out bool merged)
        {
            merged = false;
            var path = AssetDatabase.GetAssetPath(version);
            var folder = $"{Path.GetDirectoryName(path).Replace('\\', '/')}/{version.name} Textures";
            var root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                var before = Distinct(root);
                _usedArea = _wholeArea = 0;
                _solid = 0;
                var converted = ConvertForeign(root, choices);
                var parts = Parts(root);
                var groups = Groups(parts.Values.Where(p => p.Uses.Count > 0), full);
                if (groups.Count == 0)
                {
                    foreach (var copy in converted) UnityEngine.Object.DestroyImmediate(copy);
                    return $"{before} materials · none can share: other shaders, tiled UVs or one each";
                }

                if (!AssetDatabase.IsValidFolder(folder))
                    AssetDatabase.CreateFolder(Path.GetDirectoryName(folder).Replace('\\', '/'), Path.GetFileName(folder));
                var replace = new Dictionary<Material, Material>();
                var index = 0;
                foreach (var group in groups)
                {
                    // A full bake's solid atlas keeps a strip free for the far LODs' photos (BodyPhotos).
                    var strip = full && group.Any(p => p.Material.renderQueue < 2500);
                    var combined = Build(group, atlasSize, folder, $"{version.name} {++index}", full, strip);
                    foreach (var part in group) replace[part.Material] = combined;
                }
                Remap(root, groups.SelectMany(g => g).ToDictionary(p => p.Material), replace, folder);
                // Converted materials that weren't merged are drawn as they are: saved beside the atlases.
                var kept = root.GetComponentsInChildren<Renderer>(true).SelectMany(r => r.sharedMaterials).Where(m => m != null).ToHashSet();
                foreach (var copy in converted)
                {
                    if (kept.Contains(copy)) AssetDatabase.CreateAsset(copy, AssetDatabase.GenerateUniqueAssetPath($"{folder}/{copy.name}.mat"));
                    else UnityEngine.Object.DestroyImmediate(copy);
                }
                PrefabUtility.SaveAsPrefabAsset(root, path);
                AssetDatabase.SaveAssets();
                merged = true;
                var saved = _wholeArea > 0 ? Mathf.RoundToInt(100f * (1f - (float)_usedArea / _wholeArea)) : 0;
                return $"Materials {before} → {Distinct(root)}" + (converted.Count > 0 ? $" · {converted.Count} switched to BS shaders" : "")
                       + (saved > 0 ? $" · texture space −{saved}%" : "")
                       + (_solid > 0 ? $" · {_solid} single-colour" : "");
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        /// <summary>
        /// Gives each renderer a BS/Mobile copy of every material on another shader (not yet saved). A broken material (its
        /// shader missing) stays as it is. Returns the copies.
        /// </summary>
        static List<Material> ConvertForeign(GameObject root, IReadOnlyList<BSContentVariants.ShaderChoice> choices)
        {
            var copies = new Dictionary<Material, Material>();
            foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                var materials = renderer.sharedMaterials;
                var changed = false;
                for (var i = 0; i < materials.Length; i++)
                {
                    var material = materials[i];
                    if (material == null || material.shader == null || Mergeable(material) || MobileShaders.IsMobile(material.shader.name)) continue;
                    if (material.shader.name == "Hidden/InternalErrorShader" || !material.shader.isSupported) continue;
                    if (!copies.TryGetValue(material, out var copy))
                    {
                        var from = material.shader.name;
                        var chosen = choices?.FirstOrDefault(c => c.shader == from && MobileShaders.IsMobile(c.mobileShader)).mobileShader;
                        copy = new Material(material) { name = material.name };
                        if (!MobileShaders.ConvertInPlace(copy, chosen ?? MobileShaders.MobileNameFor(from, material)) || !Mergeable(copy))
                        {
                            UnityEngine.Object.DestroyImmediate(copy);
                            copy = null;
                        }
                        copies[material] = copy;
                    }
                    if (copy == null) continue;
                    materials[i] = copy;
                    changed = true;
                }
                if (changed) renderer.sharedMaterials = materials;
            }
            return copies.Values.Where(c => c != null).ToList();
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
                // The editor reads any mesh (Read/Write only matters in a player).
                var fits = mesh != null && materials.Length == mesh.subMeshCount && mesh.HasVertexAttribute(VertexAttribute.TexCoord0);
                if (fits) mesh.GetUVs(0, uvs);
                for (var i = 0; i < materials.Length; i++)
                {
                    var material = materials[i];
                    if (material == null) continue;
                    if (!fits || !Mergeable(material) || mesh.GetTopology(i) != MeshTopology.Triangles) { blocked.Add(material); continue; }
                    var st = material.HasProperty("_BaseMap") ? material.GetVector("_BaseMap_ST") : new Vector4(1, 1, 0, 0);
                    if (!parts.TryGetValue(material, out var part)) parts[material] = part = new Part { Material = material, St = st, Solid = IsSolid(material) };
                    var use = new Use { Renderer = renderer, Sub = i };
                    if (!AddIslands(part, use, mesh.GetIndices(i), uvs)) { blocked.Add(material); continue; }
                    part.Uses.Add(use);
                }
            }
            foreach (var material in blocked)
                if (parts.TryGetValue(material, out var part)) part.Uses.Clear();
            foreach (var part in parts.Values.Where(p => p.Uses.Count > 0)) MakeBlocks(part);
            return parts;
        }

        /// <summary>
        /// The islands of one drawn part: triangles joined by shared vertices, each with the texture area it covers. False
        /// when one covers more than <see cref="MostRepeats"/> repeats of the texture.
        /// </summary>
        static bool AddIslands(Part part, Use use, int[] indices, List<Vector2> uvs)
        {
            var parent = new Dictionary<int, int>();
            int Find(int v)
            {
                if (!parent.TryGetValue(v, out var p)) { parent[v] = v; return v; }
                while (p != v) { var up = parent[p]; parent[v] = up; v = p; p = up; }
                return v;
            }
            for (var t = 0; t + 2 < indices.Length; t += 3)
            {
                var a = Find(indices[t]);
                var b = Find(indices[t + 1]);
                var c = Find(indices[t + 2]);
                parent[b] = a;
                parent[Find(c)] = a;
            }
            var st = part.St;
            var islandOf = new Dictionary<int, int>();
            foreach (var v in parent.Keys.ToList())
            {
                var root = Find(v);
                var uv = new Vector2(uvs[v].x * st.x + st.z, uvs[v].y * st.y + st.w);
                if (!islandOf.TryGetValue(root, out var island))
                {
                    island = part.Islands.Count;
                    islandOf[root] = island;
                    part.Islands.Add(new Rect(uv, Vector2.zero));
                }
                var rect = part.Islands[island];
                part.Islands[island] = Rect.MinMaxRect(Mathf.Min(rect.xMin, uv.x), Mathf.Min(rect.yMin, uv.y), Mathf.Max(rect.xMax, uv.x), Mathf.Max(rect.yMax, uv.y));
                use.Island[v] = island;
            }
            return part.Solid || islandOf.Values.All(i => part.Islands[i].width * part.Islands[i].height <= MostRepeats);
        }

        /// <summary>
        /// The part's blocks: its islands on the texel grid with a texel to spare, those that touch or overlap joined (mirrored
        /// halves share one). Too many, and the whole used area is one block.
        /// </summary>
        static void MakeBlocks(Part part)
        {
            if (part.Solid)
            {
                part.Blocks.Add(new Block { Source = new Rect(0f, 0f, 1f, 1f), Width = 4, Height = 4, Flat = true });
                part.BlockOf = new int[part.Islands.Count];
                return;
            }
            var size = BlockSize(part.Material);
            var texel = 1f / size;
            Rect Snap(Rect r) => Rect.MinMaxRect(Mathf.Floor(r.xMin / texel - 1f) * texel, Mathf.Floor(r.yMin / texel - 1f) * texel,
                Mathf.Ceil(r.xMax / texel + 1f) * texel, Mathf.Ceil(r.yMax / texel + 1f) * texel);
            var rects = part.Islands.Select(Snap).ToList();
            var members = Enumerable.Range(0, rects.Count).Select(i => new List<int> { i }).ToList();
            for (var changed = true; changed;)
            {
                changed = false;
                var order = Enumerable.Range(0, rects.Count).OrderBy(i => rects[i].xMin).ToList();
                var gone = new bool[rects.Count];
                foreach (var a in order)
                {
                    if (gone[a]) continue;
                    foreach (var b in order)
                    {
                        if (b == a || gone[b]) continue;
                        if (rects[b].xMin > rects[a].xMax) break;
                        if (rects[b].xMax < rects[a].xMin || rects[b].yMin > rects[a].yMax || rects[b].yMax < rects[a].yMin) continue;
                        rects[a] = Rect.MinMaxRect(Mathf.Min(rects[a].xMin, rects[b].xMin), Mathf.Min(rects[a].yMin, rects[b].yMin),
                            Mathf.Max(rects[a].xMax, rects[b].xMax), Mathf.Max(rects[a].yMax, rects[b].yMax));
                        members[a].AddRange(members[b]);
                        gone[b] = true;
                        changed = true;
                    }
                }
                var keep = Enumerable.Range(0, rects.Count).Where(i => !gone[i]).ToList();
                rects = keep.Select(i => rects[i]).ToList();
                members = keep.Select(i => members[i]).ToList();
            }
            if (rects.Count > MostBlocks)
            {
                var all = rects.Aggregate((x, y) => Rect.MinMaxRect(Mathf.Min(x.xMin, y.xMin), Mathf.Min(x.yMin, y.yMin), Mathf.Max(x.xMax, y.xMax), Mathf.Max(x.yMax, y.yMax)));
                rects = new List<Rect> { all };
                members = new List<List<int>> { Enumerable.Range(0, part.Islands.Count).ToList() };
            }
            part.BlockOf = new int[part.Islands.Count];
            for (var b = 0; b < rects.Count; b++)
            {
                part.Blocks.Add(new Block
                {
                    Source = rects[b],
                    Width = Mathf.Clamp(Mathf.CeilToInt(rects[b].width * size), 4, 4096),
                    Height = Mathf.Clamp(Mathf.CeilToInt(rects[b].height * size), 4, 4096),
                });
                foreach (var island in members[b]) part.BlockOf[island] = b;
            }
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
                // A lone solid material too: its atlas keeps the far LODs' photo strip.
                if (full) { if (family.Count() > 1 || family.Any(p => p.Material.renderQueue < 2500)) groups.Add(family.ToList()); continue; }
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

        static Material Build(List<Part> group, int atlasSize, string folder, string name, bool full, bool strip = false)
        {
            var outline = group.Any(p => p.Material.shader.name == ToonOutline);
            var pbr = group.All(p => p.Material.shader.name == Pbr);
            // Solid and cut-out parts together: the cut-out ones keep their holes, the solid ones none.
            var cutout = group.Any(p => p.Material.renderQueue < 2500 && Cutout(p.Material));
            var shader = Shader.Find(pbr ? Pbr : outline ? ToonOutline : Toon);
            var lead = group.OrderByDescending(p => p.Material.shader == shader).ThenByDescending(p => p.Uses.Count).First().Material;
            var result = new Material(lead) { name = name, shader = shader };
            Majority(result, group.Select(p => p.Material).Where(m => m.shader == shader).DefaultIfEmpty(lead).ToList());

            // Layout: each block keeps its base map's texel size, the atlas shrinks them all when they don't fit.
            var blocks = group.SelectMany(p => p.Blocks).ToList();
            var dummies = blocks.Select(b => new Texture2D(b.Width, b.Height, TextureFormat.Alpha8, false)).ToArray();
            var layout = new Texture2D(4, 4, TextureFormat.Alpha8, false);
            var rects = layout.PackTextures(dummies, Padding, atlasSize, false);
            var width = layout.width;
            var height = layout.height;
            foreach (var t in dummies) UnityEngine.Object.DestroyImmediate(t);
            UnityEngine.Object.DestroyImmediate(layout);
            if (strip)
            {
                // Square, at least 1024, the blocks pressed into the top: the bottom strip is the photos'.
                width = height = Mathf.Min(atlasSize, Mathf.Max(BodyPhotos.MinAtlas, Mathf.Max(width, height)));
                for (var i = 0; i < rects.Length; i++)
                    rects[i] = new Rect(rects[i].x, BodyPhotos.Strip + rects[i].y * (1f - BodyPhotos.Strip), rects[i].width, rects[i].height * (1f - BodyPhotos.Strip));
            }
            for (var i = 0; i < blocks.Count; i++) blocks[i].Target = rects[i];
            _usedArea += blocks.Sum(b => (long)b.Width * b.Height);
            _wholeArea += group.Sum(p => (long)BlockSize(p.Material) * BlockSize(p.Material));
            _solid += group.Count(p => p.Solid);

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
                var source = m.HasProperty(property) ? m.GetTexture(property) : null;
                var texture = Read(source, srgb, normal);
                foreach (var piece in part.Blocks)
                {
                var x0 = Mathf.RoundToInt(piece.Target.x * width);
                var y0 = Mathf.RoundToInt(piece.Target.y * height);
                var w = Mathf.Max(1, Mathf.RoundToInt(piece.Target.width * width));
                var h = Mathf.Max(1, Mathf.RoundToInt(piece.Target.height * height));
                var baked = new Color32[w * h];
                for (var i = 0; i < baked.Length; i++)
                {
                    var u = piece.Source.xMin + (i % w + 0.5f) / w * piece.Source.width;
                    var v = piece.Source.yMin + (i / w + 0.5f) / h * piece.Source.height;
                    var c = texture.Pixels == null ? missing : texture.Sample(u, v);
                    if (srgb) c = new Color(Mathf.GammaToLinearSpace(c.r), Mathf.GammaToLinearSpace(c.g), Mathf.GammaToLinearSpace(c.b), c.a);
                    c = bake(m, c);
                    if (srgb) c = new Color(Mathf.LinearToGammaSpace(Mathf.Clamp01(c.r)), Mathf.LinearToGammaSpace(Mathf.Clamp01(c.g)), Mathf.LinearToGammaSpace(Mathf.Clamp01(c.b)), Mathf.Clamp01(c.a));
                    baked[i] = c;
                }
                for (var y = Mathf.Max(0, y0 - pad); y < Mathf.Min(height, y0 + h + pad); y++)
                for (var x = Mathf.Max(0, x0 - pad); x < Mathf.Min(width, x0 + w + pad); x++)
                    pixels[y * width + x] = baked[Mathf.Clamp(y - y0, 0, h - 1) * w + Mathf.Clamp(x - x0, 0, w - 1)];
                }
            }
            var atlas = new Texture2D(width, height, TextureFormat.RGBA32, false, !srgb);
            atlas.SetPixels32(pixels);
            atlas.Apply();
            return atlas;
        }

        /// <summary>A texture's pixels, to sample anywhere (its own repeat or clamp), filtered between texels.</summary>
        sealed class TexturePixels
        {
            internal Color32[] Pixels;
            internal int Width, Height;
            internal TextureWrapMode WrapU, WrapV;

            internal Color Sample(float u, float v)
            {
                var fx = u * Width - 0.5f;
                var fy = v * Height - 0.5f;
                var x = Mathf.FloorToInt(fx);
                var y = Mathf.FloorToInt(fy);
                var tx = fx - x;
                var ty = fy - y;
                int X(int i) => Wrap(i, Width, WrapU);
                int Y(int i) => Wrap(i, Height, WrapV);
                Color P(int px, int py) => Pixels[Y(py) * Width + X(px)];
                return Color.Lerp(Color.Lerp(P(x, y), P(x + 1, y), tx), Color.Lerp(P(x, y + 1), P(x + 1, y + 1), tx), ty);
            }

            static int Wrap(int i, int n, TextureWrapMode mode)
            {
                switch (mode)
                {
                    case TextureWrapMode.Clamp: return Mathf.Clamp(i, 0, n - 1);
                    case TextureWrapMode.Mirror:
                    case TextureWrapMode.MirrorOnce:
                        var m = ((i % (2 * n)) + 2 * n) % (2 * n);
                        return m < n ? m : 2 * n - 1 - m;
                    default: return ((i % n) + n) % n;
                }
            }
        }

        /// <summary>A texture's own pixels (up to 2048 a side), read on the GPU so any format works; none without one.</summary>
        static TexturePixels Read(Texture source, bool srgb, bool normal)
        {
            if (source == null) return new TexturePixels();
            var w = Mathf.Clamp(source.width, 1, 2048);
            var h = Mathf.Clamp(source.height, 1, 2048);
            var read = ReadAt(source, w, h, srgb, normal);
            return new TexturePixels { Pixels = read.Select(c => (Color32)c).ToArray(), Width = w, Height = h, WrapU = source.wrapModeU, WrapV = source.wrapModeV };
        }

        static Color[] ReadAt(Texture source, int w, int h, bool srgb, bool normal)
        {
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
            var seen = new Dictionary<(int, int, int), int>();
            var subs = new List<(Material material, List<int> indices)>();
            for (var i = 0; i < materials.Length; i++)
            {
                var material = materials[i];
                var part = material != null && replace.ContainsKey(material) ? parts[material] : null;
                var use = part?.Uses.FirstOrDefault(u => u.Sub == i && MeshOf(u.Renderer) == source);
                var final = part != null ? replace[material] : material;
                var target = subs.FindIndex(s => s.material == final && final != null);
                if (target < 0) { subs.Add((final, new List<int>())); target = subs.Count - 1; }
                // A vertex is the same vertex only within the same placement (part and block).
                foreach (var v in source.GetIndices(i))
                {
                    var block = part != null && use != null && use.Island.TryGetValue(v, out var island) ? part.Blocks[part.BlockOf[island]] : null;
                    var placement = (part == null ? -1 : i, block == null ? -1 : part.Blocks.IndexOf(block));
                    if (!seen.TryGetValue((v, placement.Item1, placement.Item2), out var n))
                    {
                        n = map.Count;
                        seen[(v, placement.Item1, placement.Item2)] = n;
                        map.Add(v);
                        var uv = uvs[v];
                        if (block != null && block.Flat) uv = block.Target.center;
                        else if (block != null)
                        {
                            var local = new Vector2((uv.x * part.St.x + part.St.z - block.Source.xMin) / block.Source.width,
                                (uv.y * part.St.y + part.St.w - block.Source.yMin) / block.Source.height);
                            uv = new Vector2(block.Target.x + local.x * block.Target.width, block.Target.y + local.y * block.Target.height);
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
