using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using BS.Security;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace BS.SDKEditor.Objects
{
    /// <summary>
    /// The view's three slots: the Safe, Balanced and Full Trust versions of the object or avatar. Any may be empty, and the
    /// same prefab may sit in several. Each slot has its own checklist (the kind's rules, its level's limits, and what other
    /// players' copies at that level lose); the Safe version also needs a built-in shader picked for each other shader it
    /// uses, and the build waits until every one is. The slots and picks are kept in a <see cref="BSContentSetup"/> beside the
    /// first slot's prefab, made on the first change. One .bee holds every version (<see cref="ObjectBundleBuilder"/>).
    /// </summary>
    public sealed partial class ObjectsView
    {
        // Kept through script reloads, which a build ends with. With a setup, they are what it holds.
        [SerializeField] GameObject _safe;
        [SerializeField] GameObject _balanced;
        [SerializeField] GameObject _fullTrust;
        [SerializeField] List<BSContentVariants.ShaderChoice> _picks = new List<BSContentVariants.ShaderChoice>();
        [SerializeField] BSContentSetup _setup;

        sealed class SlotView
        {
            internal SafetyLevel Level;
            internal ObjectField Field;
            internal Label Facts;
            internal VisualElement List;
            internal VisualElement Meters;
        }

        [NonSerialized] SlotView[] _slotViews;
        /// <summary>The Safe version's shaders that need a pick, as last scanned.</summary>
        List<ObjectUploadLogic.SafeShader> _shaders = new List<ObjectUploadLogic.SafeShader>();
        VisualElement _shaderSection, _shaderList;
        Label _shaderSummary;
        // What the checks and the pictures were last made from.
        string _checkedKey = "";
        string _picturedKey;

        PlayerContentKind Kind => _avatars ? PlayerContentKind.Avatar : PlayerContentKind.Object;

        GameObject Slot(SafetyLevel level) => level == SafetyLevel.Safe ? _safe : level == SafetyLevel.Balanced ? _balanced : _fullTrust;

        /// <summary>The first slot's prefab, Safe first: the setup is named after it and kept beside it, and uploads are noted by it.</summary>
        GameObject Prefab => _safe != null ? _safe : _balanced != null ? _balanced : _fullTrust;

        /// <summary>The version the owner's own copy is, the most trusting one: the upload's pictures and numbers are its.</summary>
        GameObject OwnersPrefab => _fullTrust != null ? _fullTrust : _balanced != null ? _balanced : _safe;

        /// <summary>Each different prefab in the slots, the first slot's first.</summary>
        IEnumerable<GameObject> Prefabs => ObjectUploadLogic.Levels.Select(Slot).Where(prefab => prefab != null).Distinct();

        bool Holds(GameObject prefab) => prefab != null && (_safe == prefab || _balanced == prefab || _fullTrust == prefab);

        // ---------------------------------------------------------------- window

        void BuildSlots(VisualElement content)
        {
            _checkSection = Element("builder__checklist", content);
            var heading = Element("checklist__heading", _checkSection);
            Text(W("Versions", "Avatar versions"), "checklist__title", heading);
            Element("checklist__spacer", heading);
            _checkSummary = Text("", "checklist__summary", _checkSection);
            _slotViews = new SlotView[ObjectUploadLogic.Levels.Length];
            for (var i = 0; i < _slotViews.Length; i++)
            {
                var level = ObjectUploadLogic.Levels[i];
                var slot = new SlotView { Level = level };
                var block = Element("objects__slot", _checkSection);
                slot.Field = new ObjectField(ContentSafety.Name(level))
                {
                    objectType = typeof(GameObject),
                    allowSceneObjects = false,
                    tooltip = ObjectUploadLogic.SlotTooltip(Kind, level),
                };
                slot.Field.AddToClassList("objects__field");
                // Only the field's own change: its parts send events up too.
                slot.Field.RegisterValueChangedCallback(e =>
                {
                    if (e.target == slot.Field) PickSlot(level, slot.Field.value as GameObject);
                });
                block.Add(slot.Field);
                slot.Facts = Text("", "builder__value", block);
                slot.Facts.AddToClassList("alt-muted");
                slot.Facts.AddToClassList("objects__slot-facts");
                slot.List = Element("checklist__list", block);
                slot.Meters = Element("objects__meters", block);
                _slotViews[i] = slot;
            }
            Text(W("Own level's version, else next safer · empty slots OK · one prefab can fill several · everyone downloads all: share meshes + textures",
                   "Own level's version, else next safer · empty slots OK · one prefab can fill several · each needs a humanoid rig · everyone downloads all: share meshes + textures"),
                "checklist__hint", _checkSection);

            _shaderSection = Element("builder__checklist", content);
            var shaderHeading = Element("checklist__heading", _shaderSection);
            Text("Safe version's shaders", "checklist__title", shaderHeading);
            Element("checklist__spacer", shaderHeading);
            _shaderSummary = Text("", "checklist__summary", _shaderSection);
            _shaderList = Element("checklist__list", _shaderSection);
            Show(_shaderSection, false);
        }

        // ----------------------------------------------------------------- slots

        /// <summary>
        /// Shows <paramref name="prefab"/>: its setup when it has one; else, when it isn't in a slot already, a new one with it in
        /// every slot it fits. <paramref name="chosen"/>: the creator picked it, so its name is used.
        /// </summary>
        internal void SetPrefab(GameObject prefab, bool chosen)
        {
            if (prefab != null) prefab = prefab.transform.root.gameObject;
            var before = Prefab;
            var setup = prefab != null ? BSContentSetup.Find(prefab) : null;
            if (setup != null)
            {
                Open(setup);
            }
            else if (prefab == null)
            {
                Close();
            }
            else if (!Holds(prefab))
            {
                // Nothing is saved until the creator changes something.
                _setup = null;
                _picks = new List<BSContentVariants.ShaderChoice>();
                var slots = ObjectUploadLogic.SlotsFor(prefab, Kind);
                _safe = slots.Contains(SafetyLevel.Safe) ? prefab : null;
                _balanced = slots.Contains(SafetyLevel.Balanced) ? prefab : null;
                _fullTrust = slots.Contains(SafetyLevel.FullTrust) ? prefab : null;
            }
            SlotsChanged(before, chosen);
        }

        /// <summary>The creator put <paramref name="picked"/> (or nothing) in one slot.</summary>
        void PickSlot(SafetyLevel level, GameObject picked)
        {
            if (picked != null) picked = picked.transform.root.gameObject;
            if (picked == Slot(level))
            {
                ShowSlotFields();
                return;
            }
            var before = Prefab;
            var theirs = picked != null ? BSContentSetup.Find(picked) : null;
            if (theirs != null && theirs != _setup)
            {
                // A prefab with a setup of its own opens it, as it was left.
                Open(theirs);
            }
            else
            {
                var safe = level == SafetyLevel.Safe ? picked : _safe;
                var balanced = level == SafetyLevel.Balanced ? picked : _balanced;
                var fullTrust = level == SafetyLevel.FullTrust ? picked : _fullTrust;
                if (safe == null && balanced == null && fullTrust == null)
                {
                    // The last one out: the setup keeps what it had, for the next time one of its prefabs is picked.
                    Close();
                }
                else
                {
                    if (before == null) Close();
                    _safe = safe;
                    _balanced = balanced;
                    _fullTrust = fullTrust;
                    Save("Change " + ContentSafety.Name(level) + " version");
                }
            }
            SlotsChanged(before, true);
        }

        void Open(BSContentSetup setup)
        {
            _setup = setup;
            _safe = setup.For(SafetyLevel.Safe);
            _balanced = setup.For(SafetyLevel.Balanced);
            _fullTrust = setup.For(SafetyLevel.FullTrust);
            _picks = setup.SafeShaders.ToList();
        }

        void Close()
        {
            _setup = null;
            _safe = _balanced = _fullTrust = null;
            _picks = new List<BSContentVariants.ShaderChoice>();
        }

        /// <summary>Writes the slots and picks to the setup, with Undo; makes the setup the first time.</summary>
        void Save(string undoName)
        {
            if (Prefab == null) return;
            if (_setup == null)
            {
                // Null when it couldn't be saved (it says why): they stay in the view, and the next change tries again.
                _setup = BSContentSetup.Create(_safe, _balanced, _fullTrust, _picks);
                return;
            }
            Undo.RecordObject(_setup, undoName);
            _setup.Set(_safe, _balanced, _fullTrust, _picks);
            EditorUtility.SetDirty(_setup);
            AssetDatabase.SaveAssetIfDirty(_setup);
        }

        /// <summary>Takes up a change to the setup made elsewhere (Undo, its inspector). True when there was one.</summary>
        bool ReadSetup()
        {
            if (ReferenceEquals(_setup, null)) return false;
            if (_setup == null)
            {
                // Deleted: the slots stay in the view until a change makes another.
                _setup = null;
                return false;
            }
            var picks = _setup.SafeShaders;
            if (_safe == _setup.For(SafetyLevel.Safe) && _balanced == _setup.For(SafetyLevel.Balanced) && _fullTrust == _setup.For(SafetyLevel.FullTrust)
                && SamePicks(_picks, picks))
                return false;
            Open(_setup);
            return true;
        }

        static bool SamePicks(IReadOnlyList<BSContentVariants.ShaderChoice> a, IReadOnlyList<BSContentVariants.ShaderChoice> b)
        {
            if (a.Count != b.Count) return false;
            for (var i = 0; i < a.Count; i++)
            {
                if (!string.Equals(a[i].shader, b[i].shader, StringComparison.Ordinal) || !string.Equals(a[i].mobileShader, b[i].mobileShader, StringComparison.Ordinal))
                    return false;
            }
            return true;
        }

        void OnUndoRedo()
        {
            if (_busy || !ReadSetup()) return;
            // The file says what the window shows.
            AssetDatabase.SaveAssetIfDirty(_setup);
            ShowSlots();
        }

        void SlotsChanged(GameObject before, bool chosen)
        {
            var first = Prefab;
            if (chosen && first != before)
            {
                if (first != null && string.IsNullOrEmpty(_updatingKey)) UseDetailsFor(first, before);
                _heroYaw = ObjectView.HeroYaw;
                SetMessage("", false);
            }
            _builtBytes = 0;
            // A window that has only just been opened: CreateGUI shows it.
            ShowSlots();
        }

        /// <summary>Shows the slots as they are: the fields, the checks, the shader picks, and new pictures when the owner's version changed.</summary>
        void ShowSlots()
        {
            if (_slotViews == null) return;
            ShowSlotFields();
            RefreshFields();
            CheckSlots();
            var pictured = PicturedKey();
            if (pictured == _picturedKey || _busy) return;
            _picturedKey = pictured;
            ClearPictures();
            WantPictures();
        }

        void ShowSlotFields()
        {
            if (_slotViews == null) return;
            foreach (var slot in _slotViews) slot.Field.SetValueWithoutNotify(Slot(slot.Level));
        }

        /// <summary>The object any of the slots' prefabs was last uploaded as, the first slot's first.</summary>
        string MappedKey()
        {
            var mappings = ObjectMappings.Load();
            foreach (var prefab in Prefabs)
            {
                var key = mappings.KeyFor(GuidOf(prefab));
                if (!string.IsNullOrEmpty(key)) return key;
            }
            return null;
        }

        // ---------------------------------------------------------------- checks

        void Tick()
        {
            if (!_busy && !EditorApplication.isCompiling && !EditorApplication.isUpdating)
            {
                // Saving a prefab, or anything it uses, shows up as a new hash.
                if (ReadSetup())
                {
                    _builtBytes = 0;
                    ShowSlots();
                }
                else if (ChecksKey() != _checkedKey)
                {
                    _builtBytes = 0;
                    CheckSlots();
                }
                var pictured = PicturedKey();
                if (pictured != _picturedKey)
                {
                    _picturedKey = pictured;
                    WantPictures();
                }
            }
            RefreshControls();
        }

        string ChecksKey()
        {
            var key = new StringBuilder();
            foreach (var level in ObjectUploadLogic.Levels) AppendKey(key, Slot(level)).Append(IsOpenAndUnsaved(Slot(level)) ? "*;" : ";");
            // An avatar's slots also show whether each is lined up with the robot.
            if (_avatars && _setup != null) key.Append(_setup.FitsKey);
            return key.ToString();
        }

        string PicturedKey() => AppendKey(new StringBuilder(), OwnersPrefab).ToString();

        static StringBuilder AppendKey(StringBuilder key, GameObject prefab) =>
            prefab == null ? key.Append('-') : key.Append(AssetDatabase.GetAssetPath(prefab)).Append('@').Append(HashOf(prefab).ToString());

        /// <summary>
        /// Checks every slot, and scans the Safe version for shaders to pick. A prefab in several slots is checked in full in the
        /// first; the others add only what their level says about it.
        /// </summary>
        void CheckSlots()
        {
            _checkedKey = ChecksKey();
            _checks = new List<ObjectCheck>();
            _summary = null;
            var filled = ObjectUploadLogic.Levels.Where(level => Slot(level) != null).ToList();
            var checkedIn = new Dictionary<GameObject, SafetyLevel>();
            var summaries = new Dictionary<GameObject, BundleObjectRules.Summary>();
            var hasGraphs = false;
            for (var i = 0; i < ObjectUploadLogic.Levels.Length; i++)
            {
                var level = ObjectUploadLogic.Levels[i];
                var prefab = Slot(level);
                var checks = new List<ObjectCheck>();
                if (prefab == null)
                {
                    var note = FallbackNote(level, filled);
                    if (note != null) checks.Add(new ObjectCheck(ObjectCheckSeverity.Info, note));
                }
                else
                {
                    var problems = new List<string>();
                    var warnings = new List<string>();
                    BundleObjectRules.Summary summary = null;
                    var hasRenderers = true;
                    var unsaved = false;
                    var same = checkedIn.TryGetValue(prefab, out var firstIn);
                    if (!same)
                    {
                        checkedIn[prefab] = level;
                        problems = KindProblems(prefab, warnings, out summary);
                        summaries[prefab] = summary;
                        hasGraphs |= summary.HasGraphs;
                        hasRenderers = prefab.GetComponentsInChildren<Renderer>(true).Length > 0;
                        unsaved = IsOpenAndUnsaved(prefab);
                    }
                    // Over the level's triangles, materials, data or jiggle: the bars under the slot say it.
                    warnings.AddRange(ObjectUploadLogic.TakenOff(prefab, Kind, level).Where(line => !line.StartsWith("Its jiggle rigs")));
                    checks = ObjectUploadLogic.Checks(problems, warnings, summary, hasRenderers, unsaved);
                    if (same) checks.Add(new ObjectCheck(ObjectCheckSeverity.Info, ObjectUploadLogic.SameAsText(firstIn)));
                }
                _checks.AddRange(checks);

                var view = _slotViews?[i];
                if (view == null) continue;
                view.Facts.text = prefab != null && summaries.TryGetValue(prefab, out var facts) ? ObjectUploadLogic.FactsText(facts) : "";
                Show(view.Facts, view.Facts.text.Length > 0);
                view.List.Clear();
                // An avatar version's first row: whether it is lined up with the robot, and Align.
                var fitRow = _avatars && prefab != null;
                Show(view.List, checks.Count > 0 || fitRow);
                if (fitRow) view.List.Add(FitRow(prefab, checks.Count == 0));
                for (var row = 0; row < checks.Count; row++) view.List.Add(CheckRow(checks[row], row == checks.Count - 1));
                view.Meters.Clear();
                if (prefab != null) LevelMeters(prefab, level, view.Meters);
                else EmptySlotFit(level, view.Meters);
                Show(view.Meters, view.Meters.childCount > 0);
            }
            var owner = OwnersPrefab;
            if (owner != null && summaries.TryGetValue(owner, out var ownSummary))
            {
                _summary = ownSummary;
                _summary.HasGraphs |= hasGraphs;
            }
            _shaders = ObjectUploadLogic.ShadersToPick(_safe);

            if (_checkSection == null) return;
            _checkSummary.text = Prefab == null
                ? W("Put a prefab in at least one slot. Each is a version of your object for players at that safety level.",
                    "Put a prefab in at least one slot. Each is a version of your avatar for players at that safety level.")
                : ObjectUploadLogic.ChecksSummary(_checks);
            Show(_pictureSection, OwnersPrefab != null && !_avatars);
            RefreshShaders();
            RefreshControls();
        }

        List<string> KindProblems(GameObject prefab, List<string> warnings, out BundleObjectRules.Summary summary)
        {
            List<string> problems;
            if (_avatars)
            {
                problems = BundleAvatarRules.Problems(prefab, out var avatar, warnings);
                summary = avatar.AsObjectSummary();
                problems.AddRange(ObjectUploadLogic.ScriptProblems(ValidateVisualScripting.CollectDisallowedInAvatar(prefab)));
            }
            else
            {
                problems = BundleObjectRules.Problems(prefab, out summary, warnings);
                problems.AddRange(ObjectUploadLogic.ScriptProblems(ValidateVisualScripting.CollectDisallowedInObject(prefab)));
            }
            return problems;
        }

        /// <summary>Who an empty slot leaves out and what they get, in a few words.</summary>
        string FallbackNote(SafetyLevel empty, ICollection<SafetyLevel> filled)
        {
            if (filled.Count == 0) return null;
            var who = ContentSafety.Name(empty) + (empty == SafetyLevel.Safe ? " (Quest default)" : empty == SafetyLevel.Balanced ? " (PC default)" : "");
            for (var at = (int)empty - 1; at >= 1; at--)
                if (filled.Contains((SafetyLevel)at)) return $"{who} → your {ContentSafety.Name((SafetyLevel)at)} version";
            return who + W(" → placeholder box", " → your usual look");
        }

        // ---------------------------------------------------------- level meters

        /// <summary>
        /// The version against its level's limits, a bar each: triangles, materials, jiggle bones, meshes and textures. Over the
        /// data limit, a button gives it smaller textures until it fits.
        /// </summary>
        void LevelMeters(GameObject prefab, SafetyLevel level, VisualElement parent)
        {
            var have = ContentSafety.MeasureOf(prefab);
            var limits = ContentSafety.LimitsFor(Kind, level);
            const float MB = 1024f * 1024f;
            Meter("Triangles", have.Triangles, limits.Triangles, v => $"{v:N0}", true, parent);
            Meter("Materials", have.Materials, limits.Materials, v => $"{v:0}", true, parent);
            if (_avatars || have.JiggleBones > 0) Meter("Jiggle bones", have.JiggleBones, limits.JiggleBones, v => $"{v:0}", false, parent);
            Meter("Meshes + textures", have.DataBytes / MB, limits.DataBytes / MB, v => $"{v:0.#} MB", true, parent);
            var row = new VisualElement { style = { flexDirection = FlexDirection.Row } };
            if (have.DataBytes > limits.DataBytes || have.Materials > limits.Materials)
                row.Add(OptimizeButton($"Optimize for {ContentSafety.Name(level)}",
                    "Own copy for this level · materials merged into atlases · textures shrunk to fit · original untouched", () => Optimize(level, false)));
            if (_avatars)
                row.Add(OptimizeButton("Full bake",
                    "Own copy for this level · one mesh with LODs (fewer triangles far away; over the level's limit, a lighter LOD becomes full detail) · one solid + one see-through material · PBR parts turn Toon · toggled parts stay apart", () => Optimize(level, true)));
            if (row.childCount > 0) parent.Add(row);
        }

        Button OptimizeButton(string text, string tooltip, System.Action clicked)
        {
            var button = new Button(clicked) { text = text, tooltip = tooltip };
            button.AddToClassList("objects__meter-fit");
            button.SetEnabled(!_busy);
            return button;
        }

        /// <summary>
        /// An empty slot whose level a more trusting version misses only by its data (meshes and textures): a button that makes
        /// this level a version of it with smaller textures.
        /// </summary>
        void EmptySlotFit(SafetyLevel level, VisualElement parent)
        {
            var from = FitSource(level);
            if (from == null) return;
            var have = ContentSafety.MeasureOf(from);
            var limits = ContentSafety.LimitsFor(Kind, level);
            if (have.Triangles > limits.Triangles || (have.Materials <= limits.Materials && have.DataBytes <= limits.DataBytes)) return;
            parent.Add(OptimizeButton($"Make an optimized {ContentSafety.Name(level)} version",
                $"Copy of {from.name} · materials merged into atlases · textures shrunk to fit", () => Optimize(level, false)));
        }

        /// <summary>The version a new one for <paramref name="level"/> is made from: the next more trusting slot's.</summary>
        GameObject FitSource(SafetyLevel level)
        {
            foreach (var other in ObjectUploadLogic.Levels.Where(l => l > level).OrderBy(l => l))
                if (Slot(other) != null) return Slot(other);
            return null;
        }

        /// <summary>A value against one limit: a bar with the limit marked. Past it: red when the version is refused, yellow when the extra is taken off.</summary>
        static void Meter(string label, float value, float limit, Func<float, string> format, bool refused, VisualElement parent)
        {
            var box = Element("objects__meter", parent);
            var top = Element("objects__meter-top", box);
            Text(label, "objects__meter-label", top);
            var over = value > limit;
            var text = Text($"{format(value)} of {format(limit)}{(over ? refused ? " · over" : " · the rest is taken off" : "")}", "objects__meter-value", top);
            if (over) text.AddToClassList(refused ? "alt-negative" : "alt-warning");
            var bar = Element("objects__meter-bar", box);
            var scale = Mathf.Max(limit, value) * 1.1f;
            var fill = Element("objects__meter-fill", bar);
            fill.style.width = Length.Percent(scale > 0 ? Mathf.Clamp01(value / scale) * 100f : 0f);
            fill.AddToClassList(!over ? "objects__meter-fill--fits" : refused ? "objects__meter-fill--over" : "objects__meter-fill--warn");
            var mark = Element("objects__meter-mark", bar);
            mark.style.left = Length.Percent(scale > 0 ? limit / scale * 100f : 0f);
        }

        /// <summary>
        /// Brings the version in <paramref name="level"/>'s slot under that level's data limit. A prefab in other slots too gets a
        /// version of its own for this level first (lined up as it was), so the others keep their textures.
        /// </summary>
        void Optimize(SafetyLevel level, bool full)
        {
            var prefab = Slot(level) ?? FitSource(level);
            if (prefab == null || _busy) return;
            var version = prefab;
            // Never changes the prefab itself: only a level's own copy.
            if (Slot(level) == null || !LevelVersions.IsVersion(prefab, level) || ObjectUploadLogic.Levels.Any(l => l != level && Slot(l) == prefab))
            {
                version = LevelVersions.Make(prefab, level, prefab);
                if (version == null)
                {
                    SetMessage($"Couldn't save a {ContentSafety.Name(level)} version of {prefab.name}.", true);
                    return;
                }
                var before = Prefab;
                if (level == SafetyLevel.Safe) _safe = version;
                else if (level == SafetyLevel.Balanced) _balanced = version;
                else _fullTrust = version;
                Save($"Make a {ContentSafety.Name(level)} version");
                if (_avatars && _setup != null && _setup.FitFor(prefab) is BSContentSetup.AvatarFit lined)
                {
                    Undo.RecordObject(_setup, "Line up the new version");
                    _setup.SetFit(version, lined.bones);
                    EditorUtility.SetDirty(_setup);
                    AssetDatabase.SaveAssetIfDirty(_setup);
                }
                if (before != Prefab) SlotsChanged(before, false);
            }
            var limits = ContentSafety.LimitsFor(Kind, level);
            var notes = new List<string>();
            var failed = false;
            try
            {
                EditorUtility.DisplayProgressBar("Optimize", "Merging materials", 0.3f);
                if (full || ContentSafety.MeasureOf(version).Materials > limits.Materials)
                    notes.Add(MaterialCombiner.Combine(version, 2048, full, _picks, out _));
                if (full)
                {
                    EditorUtility.DisplayProgressBar("Optimize", "Merging meshes", 0.55f);
                    notes.Add(MeshMerger.Merge(version));
                    EditorUtility.DisplayProgressBar("Optimize", "Making LODs", 0.65f);
                    notes.Add(MeshMerger.AddLods(version, limits.Triangles));
                }
                EditorUtility.DisplayProgressBar("Optimize", "Shrinking textures", 0.7f);
                var problem = LevelVersions.FitData(version, Kind, level);
                if (problem != null) { notes.Add(problem); failed = true; }
            }
            catch (System.Exception e)
            {
                Debug.LogException(e);
                notes.Add("Failed: " + e.Message);
                failed = true;
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
            var have = ContentSafety.MeasureOf(version);
            if (have.Materials > limits.Materials) { notes.Add($"still {have.Materials} of {limits.Materials} materials"); failed = true; }
            if (have.Triangles > limits.Triangles) { notes.Add("triangles: reduce in Blender"); failed = true; }
            notes.Add($"{ContentSafety.Megabytes(have.DataBytes)} MB");
            SetMessage($"{version.name} · " + string.Join(" · ", notes), failed);
            ShowSlots();
        }

        // ---------------------------------------------------------- Safe shaders

        void RefreshShaders()
        {
            if (_shaderSection == null) return;
            Show(_shaderSection, _safe != null);
            _shaderSummary.text = ObjectUploadLogic.ShadersSummary(_shaders.Count, ObjectUploadLogic.Unpicked(_shaders, _picks));
            _shaderList.Clear();
            Show(_shaderList, _shaders.Count > 0);
            for (var i = 0; i < _shaders.Count; i++) _shaderList.Add(ShaderRow(_shaders[i], i == _shaders.Count - 1));
        }

        VisualElement ShaderRow(ObjectUploadLogic.SafeShader shader, bool last)
        {
            var picked = ObjectUploadLogic.PickFor(_picks, shader.Name);
            var row = Element("checklist-row");
            row.AddToClassList("checklist-row--compact");
            row.AddToClassList("objects__shader");
            if (last) row.AddToClassList("checklist-row--last");
            var icon = Element("checklist-row__icon", row);
            if (EditorGUIUtility.IconContent(picked == null ? "console.warnicon.sml" : "TestPassed").image is Texture2D image) icon.style.backgroundImage = new StyleBackground(image);
            var body = Element("checklist-row__body", row);
            Text(shader.Name, "checklist-row__title", body);
            var materials = shader.Materials == 1 ? "1 material" : shader.Materials + " materials";
            var details = Text(picked == null ? materials + ". Not picked yet: pick a built-in shader, or confirm the one shown." : materials + ".", "checklist-row__details", body);
            if (picked == null) details.AddToClassList("alt-warning");

            var actions = Element("checklist-row__actions", row);
            var choice = new DropdownField
            {
                choices = MobileShaders.Names.ToList(),
                tooltip = "The built-in shader other players' Safe copies draw these materials with.",
            };
            choice.AddToClassList("objects__shader-choice");
            choice.SetValueWithoutNotify(picked ?? shader.Suggested);
            // Only the dropdown's own change: the text inside it sends one up too.
            choice.RegisterValueChangedCallback(e =>
            {
                if (e.target == choice) PickShader(shader.Name, choice.value);
            });
            actions.Add(choice);
            if (picked == null) RowButton("Confirm", "Use the built-in shader shown for it.", () => PickShader(shader.Name, choice.value), actions);
            return row;
        }

        void PickShader(string shader, string mobileShader)
        {
            if (_busy || !MobileShaders.IsMobile(mobileShader)) return;
            _picks = ObjectUploadLogic.WithPick(_picks, shader, mobileShader);
            Save("Pick a built-in shader");
            RefreshShaders();
            RefreshControls();
        }
    }
}
