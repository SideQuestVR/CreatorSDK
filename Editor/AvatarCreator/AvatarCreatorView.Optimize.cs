using System.Collections.Generic;
using System.Linq;
using BS.SDKEditor.Objects;
using BS.Security;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace BS.AvatarCreator
{
    /// <summary>
    /// The Optimize step: per safety level, the level's version next to the original (triangles, materials, data, meshes,
    /// LODs), Optimize and Full bake, the packed textures, and the 3D view switching between original and optimized.
    /// </summary>
    public sealed partial class AvatarCreatorView
    {
        /// <summary>On the Optimize step: the 3D view shows the saved prefab instead of the level's version.</summary>
        [SerializeField] bool compareOriginal;
        /// <summary>Optimize's preview as other players see the avatar (its levels of detail) rather than as its wearer does (always LOD 0).</summary>
        [SerializeField] bool previewRemote;

        [SerializeField] string optimizeNote;
        [SerializeField] bool optimizeFailed;

        void OptimizePage()
        {
            if (RigBlocked)
            {
                Text("Fix the skeleton in Setup first.");
                return;
            }
            var main = SavedPrefab;
            if (main == null)
            {
                Text("Needs the saved prefab · saved once the skeleton works");
                return;
            }
            LevelTabs();
            var own = OwnVersion(jiggleLevel);
            var version = own != null && own != main ? own : null;
            var limits = SdkBridge.LimitsFor(jiggleLevel);
            var before = SdkBridge.MeasureOf(main);
            var after = version != null ? SdkBridge.MeasureOf(version) : before;

            // Original → this level's version, against the level's limits.
            var table = new VisualElement { style = { marginBottom = 8, paddingTop = 4, paddingBottom = 4, paddingLeft = 8, paddingRight = 8, backgroundColor = Card } };
            Round(table, 5);
            void Row(string name, string was, string now, string limit, bool over)
            {
                var row = new VisualElement { style = { flexDirection = FlexDirection.Row, height = 20, alignItems = Align.Center } };
                row.Add(new Label(name) { style = { width = 80, color = Grey } });
                row.Add(new Label(was) { style = { width = 80, unityTextAlign = TextAnchor.MiddleRight } });
                row.Add(new Label("→") { style = { width = 24, unityTextAlign = TextAnchor.MiddleCenter, color = Grey } });
                row.Add(new Label(now) { style = { width = 80, unityTextAlign = TextAnchor.MiddleRight, color = over ? Yellow : version != null ? Green : new Color(0.85f, 0.85f, 0.85f) } });
                row.Add(new Label(limit) { style = { flexGrow = 1, unityTextAlign = TextAnchor.MiddleRight, color = Grey } });
                table.Add(row);
            }
            var header = new VisualElement { style = { flexDirection = FlexDirection.Row, height = 18 } };
            header.Add(new Label("") { style = { width = 80 } });
            header.Add(new Label("Original") { style = { width = 80, unityTextAlign = TextAnchor.MiddleRight, color = Grey, fontSize = 10 } });
            header.Add(new Label("") { style = { width = 24 } });
            header.Add(new Label(version != null ? LevelName(jiggleLevel) : "No own copy") { style = { width = 80, unityTextAlign = TextAnchor.MiddleRight, color = Grey, fontSize = 10 } });
            header.Add(new Label("Limit") { style = { flexGrow = 1, unityTextAlign = TextAnchor.MiddleRight, color = Grey, fontSize = 10 } });
            table.Add(header);
            Row("Triangles", $"{before.Triangles:N0}", $"{after.Triangles:N0}", $"{limits.Triangles:N0}", after.Triangles > limits.Triangles);
            Row("Materials", $"{before.Materials}", $"{after.Materials}", $"{limits.Materials}", after.Materials > limits.Materials);
            Row("Data", $"{MB(before.DataBytes)} MB", $"{MB(after.DataBytes)} MB", $"{MB(limits.DataBytes)} MB", after.DataBytes > limits.DataBytes);
            Row("Meshes", $"{Meshes(main)}", $"{Meshes(version ?? main)}", "", false);
            Row("LODs", $"{Lods(main)}", $"{Lods(version ?? main)}", "", false);
            page.Add(table);

            // One button: it works on the level's own copy (made from what the level gets now), never the prefab, and bakes
            // fully only when the light pass can't get the counts under the level's limits.
            var measure = version != null ? after : before;
            bool needsBake = measure.Triangles > limits.Triangles || measure.Materials > limits.Materials;
            var buttons = new VisualElement { style = { flexDirection = FlexDirection.Row, flexWrap = Wrap.Wrap, marginBottom = 6 } };
            var optimize = new Button(() => OptimizeLevel(jiggleLevel, needsBake))
            {
                text = $"Optimize for {LevelName(jiggleLevel)}",
                tooltip = needsBake
                    ? "Over the level's triangle or material limit: bakes every material into one atlas (one for see-through parts), merges the meshes that never switch, and adds LODs under the triangle limit."
                    : "Within the level's triangle and material limits: shrinks textures until the data fits, and keeps the meshes and materials as they are.",
                style = { marginLeft = 0, marginRight = 6 },
            };
            Primary(optimize);
            optimize.style.height = StyleKeyword.Null;
            buttons.Add(optimize);
            if (version != null && jiggleLevel != SafetyLevel.FullTrust)
                buttons.Add(new Button(() => { DeleteVersion(jiggleLevel); }) { text = "Delete version", tooltip = "Back to sharing a more trusting level's version.", style = { marginLeft = 0 } });
            page.Add(buttons);
            var over = new List<string>();
            if (measure.Triangles > limits.Triangles) over.Add($"{measure.Triangles:N0} triangles, over {limits.Triangles:N0}");
            if (measure.Materials > limits.Materials) over.Add($"{measure.Materials} materials, over {limits.Materials}");
            Help(needsBake
                ? $"{string.Join(" and ", over)}: Optimize bakes it into one atlas with LODs."
                : "Within the triangle and material limits: Optimize only fits the textures into the data limit.");
            if (!string.IsNullOrEmpty(optimizeNote))
                page.Add(new Label(optimizeNote) { style = { whiteSpace = WhiteSpace.Normal, marginBottom = 6, color = optimizeFailed ? Yellow : Green } });

            // The 3D view: original or optimized.
            if (version != null)
            {
                var compare = new VisualElement { style = { flexDirection = FlexDirection.Row, alignItems = Align.Center, marginBottom = 6 } };
                compare.Add(new Label("Show") { style = { color = Grey, marginRight = 6 } });
                foreach (var original in new[] { true, false })
                {
                    var b = new Button(() => { compareOriginal = original; Refresh(); }) { text = original ? "Original" : "Optimized", style = { marginLeft = 0, marginRight = 2 } };
                    if (compareOriginal == original) Primary(b);
                    b.style.height = StyleKeyword.Null;
                    compare.Add(b);
                }
                page.Add(compare);
                PackedTextures(version);
            }
            else Text($"{LevelName(jiggleLevel)} has no copy of its own yet: Optimize makes one.");
        }

        static long MB(long bytes) => (bytes + 1024 * 1024 - 1) / (1024 * 1024);

        static int Meshes(GameObject root) => root.GetComponentsInChildren<Renderer>(true).Count(r => r is SkinnedMeshRenderer || r is MeshRenderer);

        static int Lods(GameObject root) => root.GetComponentsInChildren<Renderer>(true)
            .Select(r => r is SkinnedMeshRenderer s ? s.sharedMesh : r.GetComponent<MeshFilter>()?.sharedMesh)
            .Where(m => m != null).Select(m => m.lodCount).DefaultIfEmpty(1).Max();

        /// <summary>The version's main colour textures, small, with their sizes: what the atlas packing made.</summary>
        void PackedTextures(GameObject version)
        {
            var maps = version.GetComponentsInChildren<Renderer>(true).SelectMany(r => r.sharedMaterials)
                .Where(m => m != null && m.HasProperty("_BaseMap")).Select(m => m.GetTexture("_BaseMap")).Where(t => t != null).Distinct().Take(4).ToList();
            if (maps.Count == 0) return;
            page.Add(new Label("Colour textures") { style = { color = Grey, marginBottom = 2 } });
            var row = new VisualElement { style = { flexDirection = FlexDirection.Row, flexWrap = Wrap.Wrap } };
            foreach (var map in maps)
            {
                var cell = new VisualElement { style = { width = 112, marginRight = 6, marginBottom = 6 } };
                var image = new Image { image = map, scaleMode = ScaleMode.ScaleToFit, tooltip = AssetDatabase.GetAssetPath(map) + "\n\nClick to show it.", style = { width = 112, height = 112, backgroundColor = BarBack } };
                image.RegisterCallback<ClickEvent>(_ => EditorGUIUtility.PingObject(map));
                cell.Add(image);
                cell.Add(new Label($"{map.width}×{map.height}") { style = { fontSize = 10, color = Grey, unityTextAlign = TextAnchor.MiddleCenter } });
                row.Add(cell);
            }
            page.Add(row);
        }

        /// <summary>
        /// Optimizes <paramref name="level"/>'s own copy, made first from what the level gets now (its own, else the next more
        /// trusting level's, else the saved prefab). Full Trust gets a copy too: the prefab itself never changes.
        /// </summary>
        void OptimizeLevel(SafetyLevel level, bool full)
        {
            var main = SavedPrefab;
            if (main == null) return;
            var version = OwnVersion(level);
            if (version == null || version == main)
            {
                var from = TrustFirst.TakeWhile(l => l != level).Reverse().Select(OwnVersion).FirstOrDefault(v => v != null) ?? main;
                version = NewVersion(level, from);
                if (version == null)
                {
                    optimizeNote = $"Couldn't save a {LevelName(level)} version.";
                    optimizeFailed = true;
                    Refresh();
                    return;
                }
            }
            var picks = BSContentSetup.Find(main)?.SafeShaders;
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var (notes, failed) = LevelVersions.Optimize(version, PlayerContentKind.Avatar, level, full, picks);
            SyncSetup();
            optimizeNote = string.Join(" · ", notes.Where(n => !string.IsNullOrEmpty(n))) + $" · {watch.Elapsed.TotalSeconds:0} s";
            optimizeFailed = failed;
            compareOriginal = false;
            jiggleEdit = null;
            stage?.Show(null);
            Refresh();
        }
    }
}
