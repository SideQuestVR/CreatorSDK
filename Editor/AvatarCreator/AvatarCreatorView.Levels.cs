using System.Linq;
using BS.SDKEditor.Objects;
using BS.Security;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace BS.AvatarCreator
{
    /// <summary>
    /// The safety levels' own versions of the avatar: Full Trust is the saved prefab; Balanced and Safe may each have a
    /// variant of it ("&lt;name&gt; Balanced.prefab") with their own jiggle. The upload's slots follow them.
    /// </summary>
    public sealed partial class AvatarCreatorView
    {
        static readonly SafetyLevel[] TrustFirst = { SafetyLevel.FullTrust, SafetyLevel.Balanced, SafetyLevel.Safe };

        /// <summary>The level the Jiggle and Optimize pages show.</summary>
        [SerializeField] SafetyLevel jiggleLevel = SafetyLevel.FullTrust;

        static string LevelName(SafetyLevel level) => level == SafetyLevel.FullTrust ? "Full Trust" : level.ToString();

        /// <summary>A level's own version: the saved prefab for Full Trust, else its variant when it has one.</summary>
        GameObject OwnVersion(SafetyLevel level)
        {
            var main = SavedPrefab;
            if (main == null) return null;
            // Full Trust is the saved prefab, unless Optimize gave it a copy of its own.
            if (level == SafetyLevel.FullTrust) return AssetDatabase.LoadAssetAtPath<GameObject>(LevelVersions.PathFor(main, level)) ?? main;
            var inSetup = BSContentSetup.Find(main)?.For(level);
            if (inSetup != null && inSetup != main) return inSetup;
            return AssetDatabase.LoadAssetAtPath<GameObject>(LevelVersions.PathFor(main, level));
        }

        /// <summary>What the 3D view shows: on the Jiggle page, the version of the level being edited.</summary>
        GameObject PreviewTarget => step == Step.Jiggle && OwnVersion(jiggleLevel) is GameObject own ? own
            : step == Step.Optimize && SavedPrefab != null ? (compareOriginal ? SavedPrefab : OwnVersion(jiggleLevel) ?? SavedPrefab)
            : Target;

        /// <summary>
        /// The upload's slots as the versions are: each level its own version, else the saved prefab where it fits (Full Trust
        /// always). Made the first time a level gets a version of its own.
        /// </summary>
        void SyncSetup()
        {
            var main = SavedPrefab;
            if (main == null) return;
            GameObject SlotFor(SafetyLevel level)
            {
                var own = OwnVersion(level);
                if (own != null && own != main) return own;
                return level == SafetyLevel.FullTrust || SdkBridge.FitProblem(main, level) == null ? main : null;
            }
            var safe = SlotFor(SafetyLevel.Safe);
            var balanced = SlotFor(SafetyLevel.Balanced);
            var fullTrust = SlotFor(SafetyLevel.FullTrust);
            var setup = BSContentSetup.Find(main);
            if (setup == null)
            {
                if (safe == main && balanced == main) return; // one version in every slot: nothing to keep
                BSContentSetup.Create(safe, balanced, fullTrust, null);
                return;
            }
            Undo.RecordObject(setup, "Avatar versions");
            setup.Set(safe, balanced, fullTrust, setup.SafeShaders);
            EditorUtility.SetDirty(setup);
            AssetDatabase.SaveAssetIfDirty(setup);
        }

        /// <summary>Gives <paramref name="level"/> a version of its own, copied from <paramref name="from"/>'s (lined up as that one was).</summary>
        void MakeVersion(SafetyLevel level, SafetyLevel from)
        {
            if (NewVersion(level, OwnVersion(from) ?? SavedPrefab) == null) return;
            jiggleEdit = null;
            stage?.Show(null);
            Refresh();
        }

        /// <summary>Saves a version of <paramref name="source"/> for <paramref name="level"/>, lined up as it is, into the upload's slots.</summary>
        GameObject NewVersion(SafetyLevel level, GameObject source)
        {
            var main = SavedPrefab;
            var made = LevelVersions.Make(main, level, source);
            if (made == null)
            {
                Debug.LogWarning($"[Avatar Creator] Couldn't save a {LevelName(level)} version of {main.name}.");
                return null;
            }
            SyncSetup();
            var setup = BSContentSetup.Find(main);
            if (setup != null && setup.FitFor(source) is BSContentSetup.AvatarFit lined)
            {
                Undo.RecordObject(setup, "Line up the new version");
                setup.SetFit(made, lined.bones);
                EditorUtility.SetDirty(setup);
                AssetDatabase.SaveAssetIfDirty(setup);
            }
            return made;
        }

        void DeleteVersion(SafetyLevel level)
        {
            var own = OwnVersion(level);
            if (own == null || own == SavedPrefab) return;
            if (!EditorUtility.DisplayDialog($"Delete the {LevelName(level)} version?",
                    $"{AssetDatabase.GetAssetPath(own)} and the smaller textures only it used go to the trash. {LevelName(level)} players then get the next safer version, or the Full Trust one with the extra jiggle taken off.",
                    "Delete", "Keep it"))
                return;
            var setup = BSContentSetup.Find(SavedPrefab);
            if (setup != null && setup.RemoveFit(own)) EditorUtility.SetDirty(setup);
            LevelVersions.Delete(own);
            SyncSetup();
            jiggleEdit = null;
            stage?.Show(null);
            Refresh();
        }

        /// <summary>The Jiggle page's level tabs: Full Trust, Balanced, Safe, each marked with whether it has its own version.</summary>
        void LevelTabs()
        {
            var row = new VisualElement { style = { flexDirection = FlexDirection.Row, flexWrap = Wrap.Wrap, marginBottom = 6 } };
            foreach (var level in TrustFirst)
            {
                var own = level == SafetyLevel.FullTrust || OwnVersion(level) != null;
                var tab = new Button(() => { jiggleLevel = level; jiggleEdit = null; stage?.Show(null); Refresh(); })
                {
                    text = own ? LevelName(level) : $"{LevelName(level)}  <color=#9AA0A6>· shared</color>",
                    tooltip = own ? $"{LevelName(level)} players get this version's jiggle." : $"{LevelName(level)} has no version of its own: it gets a more trusting level's, with jiggle past {SdkBridge.LimitsFor(level).JiggleBones} bones taken off.",
                    style = { marginLeft = 0, marginRight = 4 },
                };
                if (level == jiggleLevel) Primary(tab);
                tab.style.height = StyleKeyword.Null;
                row.Add(tab);
            }
            page.Add(row);
        }

        /// <summary>
        /// Under the tabs: the level's own version with a Delete button, or, without one, what it gets now and buttons that make
        /// one from another level's.
        /// </summary>
        /// <returns>The version to edit, or null when the level has none.</returns>
        GameObject LevelVersionControls()
        {
            if (jiggleLevel == SafetyLevel.FullTrust) return OwnVersion(SafetyLevel.FullTrust);
            var own = OwnVersion(jiggleLevel);
            var limit = SdkBridge.LimitsFor(jiggleLevel).JiggleBones;
            if (own != null)
            {
                var line = new VisualElement { style = { flexDirection = FlexDirection.Row, alignItems = Align.Center, marginBottom = 6 } };
                var name = new Label($"Own version · {own.name}") { tooltip = "Click to show it", style = { flexGrow = 1, flexShrink = 1, color = Grey, whiteSpace = WhiteSpace.Normal } };
                name.RegisterCallback<ClickEvent>(_ => EditorGUIUtility.PingObject(own));
                line.Add(name);
                line.Add(new Button(() => DeleteVersion(jiggleLevel)) { text = "Delete version", tooltip = "Back to sharing a more trusting level's version." });
                page.Add(line);
                return own;
            }
            // As the app picks: the level's slot, else the next safer one; the saved prefab sits in each slot it fits.
            string gets = null;
            for (var at = jiggleLevel; at >= SafetyLevel.Safe && gets == null; at--)
            {
                var safer = at != jiggleLevel ? OwnVersion(at) : null;
                var candidate = safer != null && safer != SavedPrefab ? safer : SdkBridge.FitProblem(SavedPrefab, at) == null ? SavedPrefab : null;
                // Judged by the viewer's own limits, as the app judges it.
                if (candidate != null && SdkBridge.FitProblem(candidate, jiggleLevel) == null)
                    gets = candidate == SavedPrefab ? "Full Trust version" : $"{LevelName(at)} version";
            }
            Text(gets != null
                ? $"Uses {gets} · jiggle past {limit} bones off"
                : "No version fits · they see your usual look");
            var make = new VisualElement { style = { flexDirection = FlexDirection.Row, flexWrap = Wrap.Wrap } };
            foreach (var from in TrustFirst)
            {
                if (from == jiggleLevel || (from != SafetyLevel.FullTrust && OwnVersion(from) == null)) continue;
                var button = new Button(() => MakeVersion(jiggleLevel, from)) { text = $"Make from {LevelName(from)}", style = { marginLeft = 0, marginRight = 6 } };
                if (from == SafetyLevel.FullTrust) Primary(button);
                button.style.height = StyleKeyword.Null;
                make.Add(button);
            }
            page.Add(make);
            return null;
        }
    }
}
