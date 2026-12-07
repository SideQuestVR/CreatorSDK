using System.Collections.Generic;
using UnityEngine;

namespace BS.Security
{
    /// <summary>
    /// What draws player content on Android (Quest), where a bundle's compiled shader can hang the GPU (Shane, 2026-12-07):
    /// <list type="bullet">
    /// <item>A material on a shader named like one of ours (<c>BS/Mobile/*</c>): on someone else's copy it is drawn with the
    /// app's own shader of that name; the owner's own copy may keep the bundle's version of it (their own shader code, on their
    /// own device).</item>
    /// <item>Any other shader, on every copy: the app's basic Unlit (<c>BS/Mobile/Unlit</c>), keeping its main texture, colour
    /// and transparency.</item>
    /// </list>
    /// On PC every copy keeps its shaders. The app's shaders come from references (<see cref="MobileShaders.AppShader"/>), never
    /// Shader.Find, which could find a bundle's shader of the same name. TextMeshPro sets its renderer's material from its own
    /// font material when it wakes, so on Android its text is drawn with the app's own font and material instead.
    /// </summary>
    internal static class ContentShaders
    {
        /// <summary>Tests: as if on Android.</summary>
        internal static bool ForceForTests;

#if GREENFIELD_PROJECT
        // Loading the set early only saves the first swap a moment: it is references, so it is never a bundle's.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Warm() => MobileShaders.Warm();
#endif

        internal static bool AppliesHere =>
#if UNITY_ANDROID && !UNITY_EDITOR
            true;
#else
            ForceForTests;
#endif

        /// <summary>
        /// Gives every renderer under <paramref name="content"/> (inactive, not yet woken) materials it may draw with on this
        /// device; <paramref name="ownersCopy"/>: the copy on its owner's own device. The copies made are returned, to be
        /// destroyed with it.
        /// </summary>
        internal static List<Material> Apply(GameObject content, bool ownersCopy)
        {
            var made = new List<Material>();
            Apply(content, ownersCopy, made);
            return made;
        }

        /// <summary>The same, adding each material it makes to <paramref name="made"/> as it goes (so a throw part way loses none).</summary>
        internal static void Apply(GameObject content, bool ownersCopy, List<Material> made)
        {
            if (content == null || !AppliesHere) return;
            ReplaceTextFonts(content);
            var safe = new Dictionary<Material, Material>();
            foreach (var renderer in content.GetComponentsInChildren<Renderer>(true))
            {
                var materials = renderer.sharedMaterials;
                var changed = false;
                for (var i = 0; i < materials.Length; i++)
                {
                    var drawn = SafeVersion(materials[i], ownersCopy, safe, made);
                    changed |= drawn != materials[i];
                    materials[i] = drawn;
                }
                if (changed) renderer.sharedMaterials = materials;
                if (renderer is ParticleSystemRenderer particles && particles.trailMaterial != null)
                    particles.trailMaterial = SafeVersion(particles.trailMaterial, ownersCopy, safe, made);
            }
        }

        /// <summary>
        /// TextMeshPro writes its font's material back onto its renderer (and its sub-meshes') whenever it redraws, so swapping
        /// the renderer's material holds only until the text wakes. Every copy's text on Android takes the app's own default
        /// font and material (a TextMeshPro shader is never one of ours); sub-meshes the bundle brought go, and TextMeshPro makes
        /// its own for the app font's fallbacks. Text with no app font to take is switched off.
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

        static Material SafeVersion(Material material, bool ownersCopy, Dictionary<Material, Material> safe, List<Material> made)
        {
            if (material == null) return null;
            if (safe.TryGetValue(material, out var known)) return known;
            var from = material.shader != null ? material.shader.name : "";
            var ours = MobileShaders.IsMobile(from);
            if (ours && ownersCopy)
            {
                // The owner's own device: their version of one of our shaders.
                safe[material] = material;
                return material;
            }
            var shader = MobileShaders.AppShader(ours ? from : MobileShaders.Unlit);
            if (shader == null)
            {
                // No shader of ours at all (a broken build): nothing of the bundle's draws instead (Unity's error colour).
                safe[material] = null;
                return null;
            }
            var copy = new Material(material) { name = material.name };
            MobileShaders.ConvertInPlace(copy, shader);
            made.Add(copy);
            safe[material] = copy;
            return copy;
        }
    }
}
