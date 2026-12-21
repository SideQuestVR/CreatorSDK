using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

namespace BS.AvatarCreator
{
    /// <summary>
    /// Material checks and fixes of the Check step: textures still packed in the model file, textures the file points to that
    /// aren't found, empty slots and shaders our renderer can't draw (pink).
    /// </summary>
    internal static class AvatarMaterials
    {
        const string Lit = "Universal Render Pipeline/Lit";
        static readonly string[] BuiltIn = { "Standard", "Legacy Shaders/", "Mobile/", "Autodesk Interactive", "Particles/Standard", "Nature/", "Unlit/" };
        static readonly Regex TextureName = new Regex(@"[\w\-. ]{1,120}\.(?:png|jpe?g|tga|tiff?|psd|bmp|exr)", RegexOptions.IgnoreCase);

        internal static Texture MainTexture(Material material)
        {
            if (material == null) return null;
            if (material.HasProperty("_BaseMap") && material.GetTexture("_BaseMap") != null) return material.GetTexture("_BaseMap");
            if (material.HasProperty("_MainTex") && material.GetTexture("_MainTex") != null) return material.GetTexture("_MainTex");
            return VrcSetup.SavedMainTexture(material);
        }

        static IEnumerable<Material> Materials(GameObject target) =>
            target.GetComponentsInChildren<Renderer>(true).SelectMany(r => r.sharedMaterials).Where(m => m != null).Distinct();

        /// <summary>Images packed inside the model file (FBX embedded media), counted by their file signatures.</summary>
        static int EmbeddedImages(byte[] file)
        {
            int count = 0;
            for (int i = 0; i + 4 < file.Length; i++)
                if ((file[i] == 0x89 && file[i + 1] == 0x50 && file[i + 2] == 0x4E && file[i + 3] == 0x47)
                    || (file[i] == 0xFF && file[i + 1] == 0xD8 && file[i + 2] == 0xFF && (file[i + 3] & 0xF0) == 0xE0))
                    count++;
            return count;
        }

        /// <summary>Texture file names the model file mentions.</summary>
        static List<string> Referenced(byte[] file) =>
            TextureName.Matches(Encoding.GetEncoding("ISO-8859-1").GetString(file)).Cast<Match>()
                .Select(m => Path.GetFileName(m.Value.Trim())).Where(n => n.Length > 4).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        static byte[] FileOf(ModelImporter importer)
        {
            try { return importer != null && importer.assetPath.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase) ? File.ReadAllBytes(importer.assetPath) : null; }
            catch (IOException) { return null; }
        }

        /// <summary>
        /// Unpacks textures packed inside the model file into the Textures folder beside it and reimports, so its materials pick them up
        /// (Unity leaves packed textures unused). Only when a material is missing its texture. Returns the folder, or null.
        /// </summary>
        internal static string UnpackEmbedded(ModelImporter importer, GameObject model)
        {
            if (importer == null || model == null || !Materials(model).Any(m => MainTexture(m) == null)) return null;
            var file = FileOf(importer);
            if (file == null || EmbeddedImages(file) == 0) return null;
            var parent = Path.GetDirectoryName(importer.assetPath).Replace('\\', '/');
            // A "Textures" folder beside the model is where the importer looks for its textures.
            var folder = $"{parent}/Textures";
            var made = !AssetDatabase.IsValidFolder(folder);
            if (made) AssetDatabase.CreateFolder(parent, "Textures");
            if (!importer.ExtractTextures(folder))
            {
                if (made) AssetDatabase.DeleteAsset(folder);
                return null;
            }
            AssetDatabase.Refresh();
            importer.SaveAndReimport();
            return folder;
        }

        static readonly Regex Primitive = new Regex(@"^((Ico|UV|Quad)?Sphere|Cube|Cylinder|Cone|Torus|Plane|Circle|Grid|Suzanne|Monkey)(\.\d+)?$", RegexOptions.IgnoreCase);

        /// <summary>
        /// Leftovers from the 3D app: an unskinned mesh named like one of its default shapes (Icosphere, Cube...) hanging outside the
        /// skeleton, so it would stand still while the body moves. Save leaves them out.
        /// </summary>
        internal static List<Renderer> Leftovers(GameObject target)
        {
            var found = new List<Renderer>();
            if (target == null) return found;
            var bones = new HashSet<Transform>(target.GetComponentsInChildren<SkinnedMeshRenderer>(true).SelectMany(s => s.bones).Where(b => b != null));
            foreach (var renderer in target.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (!Primitive.IsMatch(renderer.name) || renderer.transform == target.transform) continue;
                var onBone = false;
                for (var t = renderer.transform.parent; t != null && !onBone; t = t.parent) onBone = bones.Contains(t);
                if (!onBone && renderer.GetComponentsInChildren<Renderer>(true).Length == 1) found.Add(renderer);
            }
            return found;
        }

        /// <summary>Editable materials that could use their mesh's vertex colours (not all one colour) but have them off.</summary>
        static List<Material> VertexColorIgnored(GameObject target)
        {
            var found = new List<Material>();
            foreach (var renderer in target.GetComponentsInChildren<Renderer>(true))
            {
                var mesh = renderer is SkinnedMeshRenderer skinned ? skinned.sharedMesh : renderer.GetComponent<MeshFilter>()?.sharedMesh;
                if (mesh == null || !mesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.Color)) continue;
                var colors = mesh.colors32;
                if (colors.Length == 0 || colors.All(c => c.r == colors[0].r && c.g == colors[0].g && c.b == colors[0].b)) continue;
                foreach (var m in renderer.sharedMaterials)
                    if (m != null && m.HasProperty("_VertexColor") && m.GetFloat("_VertexColor") < 0.5f && !found.Contains(m)
                        && AssetDatabase.GetAssetPath(m).EndsWith(".mat", StringComparison.OrdinalIgnoreCase))
                        found.Add(m);
            }
            return found;
        }

        internal static List<CheckRow> Run(GameObject target, ModelImporter importer, Action changed)
        {
            var rows = new List<CheckRow>();
            if (target == null) return rows;
            foreach (var renderer in target.GetComponentsInChildren<Renderer>(true))
                if (renderer.sharedMaterials.Any(m => m == null))
                    rows.Add(new CheckRow(Severity.Blocks, $"\"{renderer.name}\" has an empty material slot: that part shows pink.") { Ping = renderer.gameObject });

            var leftovers = Leftovers(target);
            if (leftovers.Count > 0)
                rows.Add(new CheckRow(Severity.Tip, $"{string.Join(", ", leftovers.Take(3).Select(r => $"\"{r.name}\""))}{(leftovers.Count > 3 ? $" and {leftovers.Count - 3} more" : "")}"
                    + $" {(leftovers.Count == 1 ? "looks like a shape" : "look like shapes")} left over in the 3D app, outside the skeleton: Save leaves {(leftovers.Count == 1 ? "it" : "them")} out.")
                { Ping = leftovers[0].gameObject });

            var toon = new List<Material>();
            foreach (var material in Materials(target))
            {
                var shader = material.shader;
                var name = shader != null ? shader.name : "";
                if (shader != null && shader.isSupported && !BuiltIn.Any(name.StartsWith) && name != "Hidden/InternalErrorShader") continue;
                // VRChat's shaders (Poiyomi, lilToon, VRChat Mobile) aren't here: Save converts them, as it does for a VRChat avatar.
                if (VrcSetup.ToonFamily(material) != null)
                {
                    toon.Add(material);
                    continue;
                }
                var editable = AssetDatabase.GetAssetPath(material).EndsWith(".mat", StringComparison.OrdinalIgnoreCase);
                rows.Add(new CheckRow(Severity.Blocks, $"Material \"{material.name}\" uses {(name.Length > 0 ? name : "no shader")}, which our renderer can't draw: it shows pink."
                    + (editable ? "" : " Extract it (model Materials tab) to change it."))
                {
                    Ping = material, FixLabel = editable ? "Make it URP Lit" : null,
                    Fix = editable ? () => { ToLit(material); changed(); } : null,
                });
            }

            if (toon.Count > 0)
            {
                var families = string.Join(" and ", toon.Select(VrcSetup.ToonFamily).Distinct().Select(f => f == "missing shader" ? "missing" : f));
                rows.Add(new CheckRow(Severity.Tip, $"{(toon.Count == 1 ? $"\"{toon[0].name}\" uses a" : $"{toon.Count} materials use")} {families} shader{(toon.Count == 1 ? "" : "s")}:"
                    + $" Save gives the avatar {(toon.Count == 1 ? "a Toon copy of it, with its" : "Toon copies of them, with their")} textures and colours.") { Ping = toon[0] });
            }

            var ignored = VertexColorIgnored(target);
            if (ignored.Count > 0)
                rows.Add(new CheckRow(Severity.Tip, $"{(ignored.Count == 1 ? $"\"{ignored[0].name}\"'s mesh has" : $"{ignored.Count} materials' meshes have")} vertex colours the material leaves out."
                    + " If the colours look wrong or flat, use them.")
                {
                    Ping = ignored[0], FixLabel = "Use vertex colours",
                    Fix = () => { foreach (var m in ignored) { Undo.RecordObject(m, "Use vertex colours"); m.SetFloat("_VertexColor", 1f); EditorUtility.SetDirty(m); } changed(); },
                });

            var untextured = Materials(target).Where(m => MainTexture(m) == null).ToList();
            var file = FileOf(importer);
            if (untextured.Count == 0 || file == null) return rows;
            var wanted = Referenced(file);
            if (wanted.Count == 0) return rows;
            var found = wanted.Where(n => AssetDatabase.FindAssets(Path.GetFileNameWithoutExtension(n) + " t:Texture2D")
                .Select(AssetDatabase.GUIDToAssetPath).Any(p => Path.GetFileName(p).Equals(n, StringComparison.OrdinalIgnoreCase))).ToList();
            var missing = wanted.Except(found, StringComparer.OrdinalIgnoreCase).ToList();
            // Textures its materials already show are no help to the untextured ones.
            var used = new HashSet<string>(Materials(target).SelectMany(m => m.GetTexturePropertyNames().Select(m.GetTexture)).Where(t => t != null)
                .Select(t => Path.GetFileName(AssetDatabase.GetAssetPath(t))), StringComparer.OrdinalIgnoreCase);
            found.RemoveAll(used.Contains);
            missing.RemoveAll(used.Contains);
            if (found.Count == 0 && missing.Count == 0 && EmbeddedImages(file) == 0)
                rows.Add(new CheckRow(Severity.Differs, $"{untextured.Count} material(s) show without texture: the model file names none for them."
                    + " Give them their textures in your 3D app, or set them on extracted materials.") { Ping = untextured[0] });
            if (EmbeddedImages(file) > 0)
                rows.Add(new CheckRow(Severity.Differs, "Its textures are packed inside the model file and aren't used yet.")
                {
                    Ping = untextured[0], FixLabel = "Unpack textures",
                    Fix = () => { UnpackEmbedded(importer, AssetDatabase.LoadAssetAtPath<GameObject>(importer.assetPath)); changed(); },
                });
            else if (found.Count > 0 && importer.materialSearch != ModelImporterMaterialSearch.Everywhere)
                rows.Add(new CheckRow(Severity.Differs, $"{untextured.Count} material(s) show without texture: {string.Join(", ", found.Take(3))} {(found.Count == 1 ? "is" : "are")} elsewhere in the project.")
                {
                    Ping = untextured[0], FixLabel = "Use them",
                    Fix = () => { importer.materialSearch = ModelImporterMaterialSearch.Everywhere; importer.SaveAndReimport(); changed(); },
                });
            if (missing.Count > 0)
                rows.Add(new CheckRow(Severity.Differs, $"{untextured.Count} material(s) show without texture: the model wants {string.Join(", ", missing.Take(3))}{(missing.Count > 3 ? $" and {missing.Count - 3} more" : "")}, not in the project. Put {(missing.Count == 1 ? "it" : "them")} next to the model.")
                {
                    Ping = untextured[0], FixLabel = "Reimport",
                    Fix = () => { importer.SaveAndReimport(); changed(); },
                });
            return rows;
        }

        /// <summary>Moves a built-in pipeline material to URP Lit, keeping its colour, textures, normal map, emission and cutout.</summary>
        internal static void ToLit(Material material)
        {
            Undo.RecordObject(material, "Make material URP Lit");
            var color = material.HasProperty("_Color") ? material.GetColor("_Color") : Color.white;
            var main = material.HasProperty("_MainTex") ? material.GetTexture("_MainTex") : null;
            var normal = material.HasProperty("_BumpMap") ? material.GetTexture("_BumpMap") : null;
            var emission = material.HasProperty("_EmissionMap") ? material.GetTexture("_EmissionMap") : null;
            var emissionColor = material.HasProperty("_EmissionColor") ? material.GetColor("_EmissionColor") : Color.black;
            var cutoff = material.HasProperty("_Cutoff") ? material.GetFloat("_Cutoff") : 0.5f;
            var cutout = material.IsKeywordEnabled("_ALPHATEST_ON") || material.renderQueue == (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
            material.shader = Shader.Find(Lit);
            material.SetColor("_BaseColor", color);
            if (main != null) material.SetTexture("_BaseMap", main);
            if (normal != null) { material.SetTexture("_BumpMap", normal); material.EnableKeyword("_NORMALMAP"); }
            if (emission != null || emissionColor.maxColorComponent > 0f)
            {
                material.SetTexture("_EmissionMap", emission);
                material.SetColor("_EmissionColor", emissionColor);
                material.EnableKeyword("_EMISSION");
            }
            if (cutout)
            {
                material.SetFloat("_AlphaClip", 1f);
                material.SetFloat("_Cutoff", cutoff);
                material.EnableKeyword("_ALPHATEST_ON");
                material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
            }
            EditorUtility.SetDirty(material);
            AssetDatabase.SaveAssetIfDirty(material);
        }
    }
}
