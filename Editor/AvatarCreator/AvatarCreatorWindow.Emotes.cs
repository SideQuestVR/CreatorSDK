using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace BS.AvatarCreator
{
    public sealed partial class AvatarCreatorWindow
    {
        static readonly string[] PartNames = { "Full body", "Upper body", "Legs" };
        static readonly string[] PartTips =
        {
            "The whole body plays it; in VR the view stays put. Moving ends it.",
            "Spine, head and arms play it; the legs keep walking.",
            "Hips and legs play it; tracked head and hands stay the player's.",
        };
        const string NoPart = "(none)";

        // The menu as the page edits it: parts by their path under the prefab's root, so edits land on the saved prefab.
        sealed class EmoteRow
        {
            public BSAvatarMenu.Emote Data;
            public string Effect = "";
        }

        sealed class ToggleRow
        {
            public string Name = "", Emoji = "1f3a9";
            public bool On;
            public List<(string path, bool hide)> Parts = new List<(string, bool)>();
        }

        string menuError;

        void MenuControls()
        {
            var prefab = SavedPrefab;
            if (prefab == null)
            {
                Heading("Emotes and toggles");
                Text("Emotes and toggles are stored in your avatar prefab: save it first (Save prefab step).");
                return;
            }
            var (emotes, toggles) = ReadMenu(prefab);
            var parts = SwitchableParts(prefab);
            var font = UnityEngine.Resources.Load<UnityEngine.TextCore.Text.FontAsset>("NotoColorEmoji");
            void Save() => SaveMenu(prefab, emotes, toggles);

            Heading("Emotes");
            Text("Humanoid clips players pick from their avatar's row in the emoji menu, in VR and 2D. An effect (particles, a light, a sound) can show while one plays.");
            for (int i = 0; i < emotes.Count; i++)
            {
                int index = i;
                var row = emotes[i];
                var card = MenuCard();
                bool playing = stage.EmoteIndex == index;
                var check = row.Data;
                check.effect = null;
                var problem = BSAvatarMenu.Problem(check, null);
                card.Add(NameRow(font, row.Data.emoji, row.Data.name,
                    e => { row.Data.emoji = e; Save(); }, n => { row.Data.name = n; Save(); },
                    playing ? "Stop" : "Play", problem == null, () =>
                    {
                        if (playing) stage.StopEmote();
                        else menuError = stage.PlayEmote(index) ? null : "Couldn't play it on this avatar: save it, then try again.";
                        Refresh();
                    },
                    () => { emotes.RemoveAt(index); Save(); }));
                var clip = new ObjectField("Animation") { objectType = typeof(AnimationClip), allowSceneObjects = false, value = row.Data.clip };
                clip.RegisterValueChangedCallback(e =>
                {
                    row.Data.clip = e.newValue as AnimationClip;
                    if (string.IsNullOrWhiteSpace(row.Data.name) && row.Data.clip != null) row.Data.name = EmoteName(row.Data.clip.name);
                    Save();
                });
                card.Add(clip);
                var options = new VisualElement { style = { flexDirection = FlexDirection.Row, alignItems = Align.Center } };
                int partIndex = Mathf.Clamp((int)row.Data.part, 0, PartNames.Length - 1);
                var part = new PopupField<string>("Plays on", PartNames.ToList(), partIndex) { tooltip = PartTips[partIndex], style = { flexGrow = 1 } };
                part.RegisterValueChangedCallback(e => { row.Data.part = (BSAvatarMenu.Part)Array.IndexOf(PartNames, e.newValue); Save(); });
                options.Add(part);
                var loop = new Toggle("Loop") { value = row.Data.loop, tooltip = "Plays until the player moves or picks it again; else once." };
                loop.RegisterValueChangedCallback(e => { row.Data.loop = e.newValue; Save(); });
                options.Add(loop);
                card.Add(options);
                card.Add(PartPopup("Effect", parts, row.Effect, "A part shown only while it plays. Keep it switched off in the prefab.", v => { row.Effect = v; Save(); }));
                if (problem != null) card.Add(Warning(problem));
                page.Add(card);
            }
            if (emotes.Count < BSAvatarMenu.MaxEmotes)
                page.Add(new Button(() =>
                {
                    emotes.Add(new EmoteRow { Data = new BSAvatarMenu.Emote { emoji = "1f483", part = BSAvatarMenu.Part.FullBody } });
                    Save();
                }) { text = "Add an emote", tooltip = "Up to " + BSAvatarMenu.MaxEmotes + ", each up to " + BSAvatarMenu.MaxSeconds.ToString("0") + " s." });

            Heading("Toggles");
            Text("Parts players show and hide from the same row: a hat, wings, a prop. Everyone in the room sees the change.");
            int bits = stage.MenuToggles >= 0 ? stage.MenuToggles : toggles.Select((t, i) => t.On ? 1 << i : 0).Sum();
            for (int i = 0; i < toggles.Count; i++)
            {
                int index = i;
                var row = toggles[i];
                var card = MenuCard();
                bool shownOn = (bits & (1 << index)) != 0;
                card.Add(NameRow(font, row.Emoji, row.Name,
                    e => { row.Emoji = e; Save(); }, n => { row.Name = n; Save(); },
                    shownOn ? "Turn off" : "Turn on", true, () => { stage.MenuToggles = bits ^ (1 << index); Refresh(); },
                    () => { toggles.RemoveAt(index); stage.MenuToggles = -1; Save(); }));
                var on = new Toggle("Starts on") { value = row.On };
                on.RegisterValueChangedCallback(e => { row.On = e.newValue; stage.MenuToggles = -1; Save(); });
                card.Add(on);
                for (int k = 0; k < row.Parts.Count; k++)
                {
                    int slot = k;
                    var line = new VisualElement { style = { flexDirection = FlexDirection.Row, alignItems = Align.Center } };
                    var mode = new PopupField<string>(new List<string> { "Shows", "Hides" }, row.Parts[k].hide ? 1 : 0) { style = { width = 64 } };
                    mode.RegisterValueChangedCallback(e => { row.Parts[slot] = (row.Parts[slot].path, e.newValue == "Hides"); Save(); });
                    line.Add(mode);
                    var pick = PartPopup(null, parts, row.Parts[k].path, null, v => { if (v == "") row.Parts.RemoveAt(slot); else row.Parts[slot] = (v, row.Parts[slot].hide); Save(); });
                    pick.style.flexGrow = 1;
                    line.Add(pick);
                    line.Add(new Button(() => { row.Parts.RemoveAt(slot); Save(); }) { text = "✕", style = { width = 24 } });
                    card.Add(line);
                }
                if (row.Parts.Count < BSAvatarMenu.MaxToggleParts)
                    card.Add(PartPopup("Add a part", parts, "", "Picks a part this toggle shows (switch it to Hides after).", v => { if (v != "") { row.Parts.Add((v, false)); Save(); } }));
                var problem = ToggleProblem(row);
                if (problem != null) card.Add(Warning(problem));
                page.Add(card);
            }
            if (toggles.Count < BSAvatarMenu.MaxToggles)
                page.Add(new Button(() => { toggles.Add(new ToggleRow()); Save(); }) { text = "Add a toggle", tooltip = "Up to " + BSAvatarMenu.MaxToggles + "." });
            if (!string.IsNullOrEmpty(menuError)) page.Add(RowElement(new CheckRow(Severity.Blocks, menuError)));
        }

        static VisualElement MenuCard()
        {
            var card = new VisualElement { style = { backgroundColor = Card, paddingTop = 6, paddingBottom = 6, paddingLeft = 8, paddingRight = 6, marginBottom = 5 } };
            Round(card, 6);
            return card;
        }

        static Label Warning(string text) => new Label(text) { style = { color = Yellow, whiteSpace = WhiteSpace.Normal, marginTop = 2 } };

        static VisualElement NameRow(UnityEngine.TextCore.Text.FontAsset font, string emoji, string name, Action<string> setEmoji, Action<string> setName,
            string action, bool actionEnabled, Action onAction, Action remove)
        {
            var row = new VisualElement { style = { flexDirection = FlexDirection.Row, alignItems = Align.Center } };
            var glyph = new TextField { value = BSAvatarMenu.EmojiText(emoji), isDelayed = true, maxLength = 16, tooltip = "Its emoji: paste one (Win + . opens the emoji picker).", style = { width = 44, height = 30, fontSize = 18 } };
            if (font != null) glyph.style.unityFontDefinition = FontDefinition.FromSDFFont(font);
            glyph.RegisterValueChangedCallback(e => setEmoji(BSAvatarMenu.EmojiId(e.newValue.Trim())));
            row.Add(glyph);
            var field = new TextField { value = name ?? "", isDelayed = true, maxLength = BSAvatarMenu.MaxNameLength, tooltip = "Its name in the menu.", style = { flexGrow = 1 } };
            field.RegisterValueChangedCallback(e => setName(e.newValue.Trim()));
            row.Add(field);
            var button = new Button(onAction) { text = action, style = { width = 64 } };
            button.SetEnabled(actionEnabled);
            row.Add(button);
            row.Add(new Button(remove) { text = "✕", tooltip = "Remove it.", style = { width = 24 } });
            return row;
        }

        static PopupField<string> PartPopup(string label, List<string> parts, string value, string tooltip, Action<string> set)
        {
            var choices = new List<string> { NoPart };
            choices.AddRange(parts);
            if (!string.IsNullOrEmpty(value) && !choices.Contains(value)) choices.Add(value);
            var popup = new PopupField<string>(label, choices, string.IsNullOrEmpty(value) ? NoPart : value) { tooltip = tooltip };
            popup.RegisterValueChangedCallback(e => set(e.newValue == NoPart ? "" : e.newValue));
            return popup;
        }

        static string ToggleProblem(ToggleRow row)
        {
            if (string.IsNullOrWhiteSpace(row.Name)) return "It has no name.";
            if (!BSAvatarMenu.IsEmojiId(row.Emoji)) return "It has no emoji.";
            if (!row.Parts.Any(p => !string.IsNullOrEmpty(p.path))) return "It shows or hides nothing: add a part.";
            return null;
        }

        static string EmoteName(string clipName)
        {
            var bar = clipName.LastIndexOf('|');
            var name = bar >= 0 ? clipName.Substring(bar + 1) : clipName;
            return name.Length > BSAvatarMenu.MaxNameLength ? name.Substring(0, BSAvatarMenu.MaxNameLength) : name;
        }

        /// <summary>
        /// The parts a toggle or an effect may switch: those under the root with something to show (a renderer, particles, a
        /// light, a sound) or holding such parts, but no bone of the skeleton or its ancestors (switching those off would
        /// take the body with them).
        /// </summary>
        static List<string> SwitchableParts(GameObject prefab)
        {
            var root = prefab.transform;
            var skeleton = BSAvatarMenu.Skeleton(root);
            var shows = new HashSet<Transform>();
            foreach (var c in prefab.GetComponentsInChildren<Component>(true))
            {
                if (c is Renderer || c is ParticleSystem || c is Light || c is AudioSource)
                    for (var t = c.transform; t != null && t != root; t = t.parent) shows.Add(t);
            }
            // A part is saved by its path: one that names another part first (a sibling of the same name) can't be picked.
            return shows.Where(t => !skeleton.Contains(t))
                .Select(t => (t, path: AnimationUtility.CalculateTransformPath(t, root)))
                .Where(p => root.Find(p.path) == p.t)
                .Select(p => p.path).OrderBy(p => p, StringComparer.Ordinal).ToList();
        }

        static (List<EmoteRow>, List<ToggleRow>) ReadMenu(GameObject prefab)
        {
            var emotes = new List<EmoteRow>();
            var toggles = new List<ToggleRow>();
            if (!prefab.TryGetComponent<BSAvatarMenu>(out var menu)) return (emotes, toggles);
            var root = prefab.transform;
            string Path(GameObject go) => BSAvatarMenu.IsPart(go, root) ? AnimationUtility.CalculateTransformPath(go.transform, root) : "";
            foreach (var emote in menu.emotes ?? Array.Empty<BSAvatarMenu.Emote>())
                emotes.Add(new EmoteRow { Data = emote, Effect = Path(emote.effect) });
            foreach (var toggle in menu.toggles ?? Array.Empty<BSAvatarMenu.Toggle>())
            {
                var row = new ToggleRow { Name = toggle.name ?? "", Emoji = toggle.emoji ?? "", On = toggle.on };
                foreach (var go in toggle.show ?? Array.Empty<GameObject>()) row.Parts.Add((Path(go), false));
                foreach (var go in toggle.hide ?? Array.Empty<GameObject>()) row.Parts.Add((Path(go), true));
                toggles.Add(row);
            }
            return (emotes, toggles);
        }

        void SaveMenu(GameObject prefab, List<EmoteRow> emotes, List<ToggleRow> toggles)
        {
            rootVisualElement.schedule.Execute(() =>
            {
                var lost = new List<string>();
                JiggleSetup.EditPrefab(prefab, root =>
                {
                    GameObject Find(string path)
                    {
                        if (string.IsNullOrEmpty(path)) return null;
                        var t = root.transform.Find(path);
                        if (t == null) lost.Add(path);
                        return t != null ? t.gameObject : null;
                    }
                    var menu = root.GetComponent<BSAvatarMenu>();
                    if (emotes.Count == 0 && toggles.Count == 0)
                    {
                        if (menu != null) DestroyImmediate(menu, true);
                        return;
                    }
                    if (menu == null) menu = root.AddComponent<BSAvatarMenu>();
                    menu.emotes = emotes.Select(e => { var d = e.Data; d.effect = Find(e.Effect); return d; }).ToArray();
                    menu.toggles = toggles.Select(t => new BSAvatarMenu.Toggle
                    {
                        name = t.Name,
                        emoji = t.Emoji,
                        on = t.On,
                        show = t.Parts.Where(p => !p.hide).Select(p => Find(p.path)).Where(g => g != null).ToArray(),
                        hide = t.Parts.Where(p => p.hide).Select(p => Find(p.path)).Where(g => g != null).ToArray(),
                    }).ToArray();
                });
                menuError = lost.Count > 0 ? "Not found in the prefab, so left out: " + string.Join(", ", lost) + ". Rename or pick the part again." : null;
                stage.StopEmote();
                // The preview's copy is built again from the saved prefab.
                stage.Show(null);
                Refresh();
            });
        }
    }
}
