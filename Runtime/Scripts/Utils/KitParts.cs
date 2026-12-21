using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace BS
{
    /// <summary>
    /// One part of a spawned kit asset that a material can go on: a mesh below the asset's root, and one of that
    /// mesh's material slots. A mesh's lower-detail copies (its LOD levels) are the same part, so a material put on
    /// the part shows at every distance.
    /// </summary>
    public sealed class KitPart
    {
        /// <summary>
        /// What <see cref="BSMaterial"/>'s <c>part</c> names: "/" for the mesh on the asset's root, "/Door/Handle" for
        /// one below it, "#2" after the second of two meshes with one name, "@1" last for a mesh's second slot.
        /// </summary>
        public string Key { get; }

        /// <summary>The mesh's own name, for a list of parts.</summary>
        public string Name { get; }

        /// <summary>Which of the mesh's material slots this is.</summary>
        public int Slot { get; }

        /// <summary>How many material slots the mesh has.</summary>
        public int SlotCount { get; internal set; }

        /// <summary>The renderers that draw this part: one, or one per LOD level.</summary>
        public IReadOnlyList<Renderer> Renderers => renderers;

        /// <summary>What the part drew when the asset spawned, renderer by renderer. A slot can hold none.</summary>
        public IReadOnlyList<Material> Originals => originals;

        internal readonly List<Renderer> renderers = new List<Renderer>(1);
        internal readonly List<int> slots = new List<int>(1);
        internal readonly List<Material> originals = new List<Material>(1);

        internal KitPart(string key, string name, int slot)
        {
            Key = key;
            Name = name;
            Slot = slot;
        }
    }

    /// <summary>Works out the parts of a spawned kit asset. See <see cref="KitPart"/>.</summary>
    public static class KitParts
    {
        /// <summary>The <c>part</c> that means every part of the asset.</summary>
        public const string All = "*";

        /// <summary>The key of the mesh on the asset's root.</summary>
        public const string Root = "/";

        public static readonly IReadOnlyList<KitPart> None = new List<KitPart>();

        /// <summary>
        /// The parts below <paramref name="root"/>, in the order Unity lists its renderers (parents before children,
        /// siblings in their own order). The same hierarchy always gives the same keys.
        /// </summary>
        public static List<KitPart> Build(Transform root)
        {
            var parts = new List<KitPart>();
            if (root == null) return parts;

            // Which LOD level lists each renderer. A renderer in none is whole on its own.
            Dictionary<Renderer, int> levels = null;
            foreach (var group in root.GetComponentsInChildren<LODGroup>(true))
            {
                var lods = group.GetLODs();
                for (int level = 0; level < lods.Length; level++)
                {
                    var listed = lods[level].renderers;
                    if (listed == null) continue;
                    foreach (var renderer in listed)
                    {
                        if (renderer == null) continue;
                        levels ??= new Dictionary<Renderer, int>();
                        if (!levels.ContainsKey(renderer)) levels[renderer] = level;
                    }
                }
            }

            var byKey = new Dictionary<string, KitPart>(System.StringComparer.Ordinal);
            // How many meshes of one name each level has had, so the second "Glass" is "Glass#2" at every level.
            var seen = new Dictionary<(string, int), int>();
            var path = new StringBuilder();
            var names = new List<string>();

            foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                if (!(renderer is MeshRenderer) && !(renderer is SkinnedMeshRenderer)) continue;
                var materials = renderer.sharedMaterials;
                if (materials.Length == 0) continue;

                int level = -1;
                bool inLod = levels != null && levels.TryGetValue(renderer, out level);
                if (!inLod) level = -1;

                names.Clear();
                for (var t = renderer.transform; t != null && t != root; t = t.parent)
                {
                    // "Tree_LOD0" and "Tree_LOD1" are one part, "Tree"; an object that is only the level ("LOD0") drops out.
                    var name = inLod ? WithoutLodSuffix(t.name) : t.name;
                    if (name.Length > 0) names.Add(name);
                }
                path.Clear();
                for (int i = names.Count - 1; i >= 0; i--) path.Append('/').Append(names[i]);
                if (path.Length == 0) path.Append(Root);

                var mesh = path.ToString();
                seen.TryGetValue((mesh, level), out var count);
                seen[(mesh, level)] = ++count;
                if (count > 1) mesh += "#" + count;
                var display = names.Count > 0 ? names[0] : WithoutClone(root.name);

                for (int slot = 0; slot < materials.Length; slot++)
                {
                    var key = slot == 0 ? mesh : mesh + "@" + slot;
                    if (!byKey.TryGetValue(key, out var part))
                    {
                        part = new KitPart(key, display, slot);
                        byKey[key] = part;
                        parts.Add(part);
                    }
                    part.SlotCount = Mathf.Max(part.SlotCount, materials.Length);
                    part.renderers.Add(renderer);
                    part.slots.Add(slot);
                    part.originals.Add(materials[slot]);
                }
            }
            return parts;
        }

        /// <summary>A name without its LOD level: "Tree_LOD0", "Tree LOD1" and "Tree.lod2" are all "Tree".</summary>
        internal static string WithoutLodSuffix(string name)
        {
            if (string.IsNullOrEmpty(name)) return "";
            int end = name.Length;
            int digits = end;
            while (digits > 0 && char.IsDigit(name[digits - 1])) digits--;
            if (digits == end || digits < 3) return name;
            int cut = digits - 3;
            bool apart = cut == 0 || name[cut - 1] == '_' || name[cut - 1] == ' ' || name[cut - 1] == '-' || name[cut - 1] == '.';
            // Run into the name ("TreeLOD0") it has to be in capitals, or "Explod3" would lose its end.
            var how = apart ? System.StringComparison.OrdinalIgnoreCase : System.StringComparison.Ordinal;
            if (string.Compare(name, cut, "LOD", 0, 3, how) != 0) return name;
            if (cut > 0 && apart) cut--;
            return name.Substring(0, cut);
        }

        static string WithoutClone(string name)
        {
            const string clone = "(Clone)";
            return name != null && name.EndsWith(clone, System.StringComparison.Ordinal) ? name.Substring(0, name.Length - clone.Length) : name ?? "";
        }
    }
}
