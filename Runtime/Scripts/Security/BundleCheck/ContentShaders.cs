using System.Collections.Generic;
using UnityEngine;

namespace BS.Security
{
    /// <summary>
    /// What draws another player's custom avatar or inventory object (Shane, 2026-12-08; one rule for PC and Quest):
    /// <list type="bullet">
    /// <item>The owner's own copy (the spawner's, the wearer's) keeps every shader it was built with.</item>
    /// <item>Other players' copies at Balanced and Full Trust keep their own shaders too.</item>
    /// <item>Other players' copies at Safe are drawn with the 15 built-in shaders only: a material on a shader named like one of
    /// ours (<c>BS/Mobile/*</c>) gets the app's own shader of that name; any other gets the built-in shader the creator chose for
    /// it in the Builder (<see cref="BSContentVariants.SafeShaderFor"/>), or else the closest by the porting map
    /// (<see cref="MobileShaders.MobileNameFor"/>), keeping its look as far as that shader can.</item>
    /// </list>
    /// The app's shaders come from references (<see cref="MobileShaders.AppShader"/>), never Shader.Find, which could find a
    /// bundle's shader of the same name. TextMeshPro sets its renderer's material from its own font material when it wakes, so on
    /// a Safe copy its text is drawn with the app's own font and material instead.
    /// </summary>
    internal static class ContentShaders
    {
#if GREENFIELD_PROJECT
        // Loading the set early only saves the first swap a moment: it is references, so it is never a bundle's.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Warm() => MobileShaders.Warm();
#endif

        /// <summary>
        /// Gives every renderer under <paramref name="content"/> (inactive, not yet woken) materials it may draw with here;
        /// <paramref name="ownersCopy"/>: the copy on its owner's own device. The copies made are returned, to be destroyed with it.
        /// </summary>
        internal static List<Material> Apply(GameObject content, bool ownersCopy, SafetyLevel level = SafetyLevel.Safe, BSContentVariants choices = null)
        {
            var made = new List<Material>();
            Apply(content, ownersCopy, level, choices, made);
            return made;
        }

        /// <summary>The same, adding each material it makes to <paramref name="made"/> as it goes (so a throw part way loses none).</summary>
        internal static void Apply(GameObject content, bool ownersCopy, SafetyLevel level, BSContentVariants choices, List<Material> made)
        {
            // The owner's own copy, and other players' at Balanced and up, are left as built, their text too.
            if (content == null || ownersCopy || ContentSafety.RemoteKeepsShaders(level)) return;
            ReplaceTextFonts(content);
            var safe = new Dictionary<Material, Material>();
            foreach (var renderer in content.GetComponentsInChildren<Renderer>(true))
            {
                var colours = HasVertexColours(renderer);
                var materials = renderer.sharedMaterials;
                var changed = false;
                for (var i = 0; i < materials.Length; i++)
                {
                    var drawn = SafeVersion(materials[i], choices, colours, safe, made);
                    changed |= drawn != materials[i];
                    materials[i] = drawn;
                }
                if (changed) renderer.sharedMaterials = materials;
                if (renderer is ParticleSystemRenderer particles && particles.trailMaterial != null)
                    particles.trailMaterial = SafeVersion(particles.trailMaterial, choices, colours, safe, made);
            }
        }

        /// <summary>Whether the mesh it draws has vertex colours (a shader we don't know may have drawn with them).</summary>
        static bool HasVertexColours(Renderer renderer)
        {
            Mesh mesh = null;
            if (renderer is SkinnedMeshRenderer skinned) mesh = skinned.sharedMesh;
            else if (renderer.TryGetComponent<MeshFilter>(out var filter)) mesh = filter.sharedMesh;
            return mesh != null && mesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.Color);
        }

        /// <summary>
        /// TextMeshPro writes its font's material back onto its renderer (and its sub-meshes') whenever it redraws, so swapping
        /// the renderer's material holds only until the text wakes. A Safe copy's text takes the app's own default font and
        /// material (a TextMeshPro shader is never one of ours); sub-meshes the bundle brought go, and TextMeshPro makes its own for
        /// the app font's fallbacks. Text with no app font to take is switched off.
        /// </summary>
        static void ReplaceTextFonts(GameObject content)
        {
            var texts = content.GetComponentsInChildren<TMPro.TMP_Text>(true);
            if (texts.Length == 0) return;
            foreach (var sub in content.GetComponentsInChildren<TMPro.TMP_SubMesh>(true)) Object.DestroyImmediate(sub);
            var font = TMPro.TMP_Settings.instance != null ? TMPro.TMP_Settings.defaultFontAsset : null;
            foreach (var text in texts)
            {
                if (text == null) continue;
                if (font == null || font.material == null)
                {
                    text.enabled = false;
                    continue;
                }
                text.font = font;
                text.fontSharedMaterial = font.material;
            }
        }

        /// <summary>
        /// The app's version of a material of <paramref name="renderer"/>, chosen as for a Safe copy, for drawing something the
        /// creator's own shader can't. The same material back when it is on an app shader already, or there is none to use.
        /// The copies made are kept in <paramref name="known"/> and added to <paramref name="made"/>, for the caller to destroy.
        /// </summary>
        internal static Material AppVersion(Material material, Renderer renderer, BSContentVariants choices, Dictionary<Material, Material> known, List<Material> made)
        {
            if (material == null || material.shader == null) return material;
            if (known.TryGetValue(material, out var before)) return before != null ? before : material;
            var name = material.shader.name;
            if (MobileShaders.IsMobile(name) && material.shader == MobileShaders.AppShader(name)) return material;
            var drawn = SafeVersion(material, choices, HasVertexColours(renderer), known, made);
            return drawn != null ? drawn : material;
        }

        static Material SafeVersion(Material material, BSContentVariants choices, bool vertexColours, Dictionary<Material, Material> safe, List<Material> made)
        {
            if (material == null) return null;
            if (safe.TryGetValue(material, out var known)) return known;
            var from = material.shader != null ? material.shader.name : "";
            var ours = MobileShaders.IsMobile(from);
            var chosen = ours ? from : choices != null ? choices.SafeShaderFor(from) : null;
            var target = chosen ?? MobileShaders.MobileNameFor(from, material);
            var shader = MobileShaders.AppShader(target);
            if (shader == null)
            {
                // No shader of ours at all (a broken build): nothing of the bundle's draws instead (Unity's error colour).
                safe[material] = null;
                return null;
            }
            var copy = new Material(material) { name = material.name };
            MobileShaders.ConvertInPlace(copy, shader);
            // A shader the porting map doesn't know may have drawn with the mesh's vertex colours; ours draw them when told to.
            if (!ours && chosen == null && vertexColours && MobileShaders.IsUnknownShader(from) && copy.HasProperty("_VertexColor"))
                copy.SetFloat("_VertexColor", 1f);
            made.Add(copy);
            safe[material] = copy;
            return copy;
        }
    }
}
