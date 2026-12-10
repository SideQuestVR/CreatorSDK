using System.Collections.Generic;
using System.IO;
using System.Linq;
using BS.Security;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace BS.AvatarCreator
{
    /// <summary>
    /// The Creator SDK's Avatar Creator, the Make page of the Builder's Avatars tab: drop an avatar model in, fix its rig with
    /// buttons, see its limits per safety level, and save the prefab the Upload page takes. Its 3D view is the
    /// <see cref="AvatarPreviewWindow"/>. One per editor; it outlives script reloads as a hidden object.
    /// </summary>
    public sealed partial class AvatarCreatorView : ScriptableObject
    {
        enum Step { Check, Jiggle, Move, Save }

        static readonly string[] StepNames = { "Check", "Jiggle", "Move", "Save prefab" };
        static readonly Color Red = new Color(0.9f, 0.33f, 0.29f), Yellow = new Color(0.95f, 0.79f, 0.3f),
            Grey = new Color(0.6f, 0.63f, 0.65f), Green = new Color(0.48f, 0.85f, 0.56f), Blue = new Color(0.23f, 0.44f, 0.85f),
            RailBack = new Color(0.12f, 0.125f, 0.135f, 0.9f), Card = new Color(0.25f, 0.255f, 0.27f, 0.92f), BarBack = new Color(0.12f, 0.125f, 0.135f, 0.9f);
        const string Folder = "Assets/CustomAvatars";

        [SerializeField] GameObject source;
        [SerializeField] string avatarName = "";
        [SerializeField] Step step;
        [SerializeField] string unpackedTo;

        AvatarPreviewStage stage;
        /// <summary>The 3D view, while the preview window is open.</summary>
        IMGUIContainer view;
        List<CheckRow> rigRows = new List<CheckRow>(), materialRows = new List<CheckRow>();
        List<string> problems = new List<string>(), warnings = new List<string>();
        /// <summary>The Make page: the avatar card (<see cref="rail"/>), then the sections (<see cref="list"/>); <see cref="page"/> is the open section's body.</summary>
        VisualElement panel, rail, page;
        ScrollView list;
        Button play;

        static AvatarCreatorView instance;

        internal static AvatarCreatorView Instance
        {
            get
            {
                if (instance != null) return instance;
                instance = Resources.FindObjectsOfTypeAll<AvatarCreatorView>().FirstOrDefault();
                if (instance == null) instance = CreateInstance<AvatarCreatorView>();
                instance.hideFlags = HideFlags.HideAndDontSave;
                return instance;
            }
        }

        [InitializeOnLoadMethod]
        static void OfferToBuilder()
        {
            BS.SDKEditor.AvatarBuilderView.CreatorPanel = () => Instance.BuildPanel();
            BS.SDKEditor.AvatarBuilderView.CreatorFocused = () => { if (instance != null) instance.Refresh(); };
            BS.SDKEditor.AvatarBuilderView.OpenAvatarCreator = prefab =>
            {
                BuilderWindow.ShowAvatarsPage(make: true);
                if (prefab != null) Instance.SetSource(prefab);
            };
        }

        string PrefabPath => $"{Folder}/{avatarName}/{avatarName}.prefab";
        bool SourceIsModel => source != null && PrefabUtility.GetPrefabAssetType(source) == PrefabAssetType.Model;
        /// <summary>A VRChat avatar's prefab: its scripts are missing here, so like a model it gets a copy of its own.</summary>
        bool SourceIsVrc => source != null && !SourceIsModel && VrcSetup.AvatarRoot(source) != null;
        bool SourceNeedsCopy => SourceIsModel || SourceIsVrc;
        GameObject AtPrefabPath => SourceNeedsCopy ? AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath) : null;
        /// <summary>A prefab at the save path made from another model: the name is taken.</summary>
        bool NameTaken => AtPrefabPath != null && !MadeFrom(PrefabPath, source);
        GameObject SavedPrefab => !SourceNeedsCopy ? source : NameTaken ? null : AtPrefabPath;
        /// <summary>What the checks judge: the saved prefab when there is one (that's what the Builder builds), else the model.</summary>
        GameObject Target => SavedPrefab != null ? SavedPrefab : source;
        bool RigBlocked => rigRows.Any(r => r.Severity == Severity.Blocks);
        bool MaterialsBlocked => materialRows.Any(r => r.Severity == Severity.Blocks);

        void OnDisable()
        {
            AvatarTestDrive.Changed -= DriveChanged;
            stage?.Dispose();
            stage = null;
        }

        /// <summary>The preview, made when the page or the 3D view first needs it.</summary>
        void EnsureStage()
        {
            if (stage != null) return;
            stage = new AvatarPreviewStage();
            stage.GestureArm = (side, gesture) => gesture < AppOnlyPreview.GestureNames.Length ? GesturePose(AppOnlyPreview.GestureNames[gesture], side, 0f) : null;
            stage.Changed += () => { view?.MarkDirtyRepaint(); UpdateTimeSlider(); };
            stage.EmoteEnded = () => Later(Refresh);
            AvatarTestDrive.Changed -= DriveChanged;
            AvatarTestDrive.Changed += DriveChanged;
        }

        /// <summary>Runs <paramref name="action"/> once the current event is done.</summary>
        void Later(System.Action action) => EditorApplication.delayCall += () =>
        {
            if (this != null) action();
        };

        /// <summary>The Make page: the avatar's name, the steps as tabs, then the step's page. A new one each time the Builder builds its tab.</summary>
        VisualElement BuildPanel()
        {
            EnsureStage();
            panel = new VisualElement { style = { flexGrow = 1, backgroundColor = RailBack } };
            rail = new VisualElement { style = { flexShrink = 0, marginTop = 10, marginLeft = 12, marginRight = 12, marginBottom = 6, paddingTop = 10, paddingBottom = 10, paddingLeft = 12, paddingRight = 12, backgroundColor = Card } };
            Round(rail, 8);
            panel.Add(rail);
            list = new ScrollView { style = { flexGrow = 1, paddingLeft = 12, paddingRight = 12, paddingBottom = 12 } };
            panel.Add(list);
            AcceptDrops(panel);
            Refresh();
            return panel;
        }

        /// <summary>The 3D view in <paramref name="root"/> (the preview window's), with play / pause under the avatar.</summary>
        internal void BuildPreview(VisualElement root)
        {
            EnsureStage();
            view = new IMGUIContainer(DrawPreview) { focusable = true, style = { position = Position.Absolute, left = 0, top = 0, right = 0, bottom = 0 } };
            view.RegisterCallback<FocusOutEvent>(_ => { heldKeys.Clear(); stage?.ReleaseKeys(); });
            root.Add(view);
            var playRow = new VisualElement { pickingMode = PickingMode.Ignore, style = { position = Position.Absolute, left = 0, right = 0, bottom = 34, flexDirection = FlexDirection.Row, justifyContent = Justify.Center } };
            play = new Button(TogglePlay) { tooltip = "Animate (Space jumps)", style = { width = 40, height = 40, backgroundColor = new Color(0.12f, 0.125f, 0.135f, 0.75f), unityBackgroundImageTintColor = new Color(0.9f, 0.91f, 0.93f), backgroundSize = new BackgroundSize(new Length(50, LengthUnit.Percent), new Length(50, LengthUnit.Percent)) } };
            Round(play, 20);
            Border(play, 0, Grey);
            playRow.Add(play);
            root.Add(playRow);
            AcceptDrops(root);
            if (rail != null) Refresh();
            else
            {
                if (stage.Source != Target) stage.Show(Target);
                BuildTransport();
            }
        }

        internal void PreviewClosed()
        {
            view = null;
            play = null;
            heldKeys.Clear();
            stage?.ReleaseKeys();
        }

        /// <summary>Opens the 3D view beside the Builder, without taking the focus from it.</summary>
        static void ShowPreview()
        {
            if (!EditorWindow.HasOpenInstances<AvatarPreviewWindow>()) AvatarPreviewWindow.Open();
        }

        void Refresh()
        {
            if (this == null) return;
            if (source == null) step = Step.Check;
            rigRows = source != null ? AvatarRigCheck.Run(Target, Refresh) : new List<CheckRow>();
            materialRows = source != null ? AvatarMaterials.Run(Target, AvatarRigCheck.ImporterOf(source), Refresh) : new List<CheckRow>();
            problems = new List<string>();
            warnings = new List<string>();
            if (source != null && !RigBlocked)
            {
                problems = SdkBridge.Problems(Target, warnings, out _, out _);
                problems.RemoveAll(p => p.StartsWith("It needs a humanoid rig"));
            }
            if (stage != null && stage.Source != Target) stage.Show(Target);
            if (stage != null) stage.RelaxAtRest = step == Step.Move;
            if (rail != null && rail.panel != null)
            {
                BuildRail();
                BuildPage();
            }
            BuildTransport();
            view?.MarkDirtyRepaint();
        }

        /// <summary>The avatar card: which avatar, where it is saved, and what to do with it.</summary>
        void BuildRail()
        {
            rail.Clear();
            var title = new VisualElement { style = { flexDirection = FlexDirection.Row, alignItems = Align.FlexEnd, marginBottom = 8 } };
            title.Add(new Label("Avatar Creator") { style = { unityFontStyleAndWeight = FontStyle.Bold, fontSize = 14, marginRight = 8 } });
            if (SavedPrefab != null)
                title.Add(new Label(AssetDatabase.GetAssetPath(SavedPrefab)) { style = { color = Grey, fontSize = 11, flexShrink = 1, overflow = Overflow.Hidden, textOverflow = TextOverflow.Ellipsis } });
            rail.Add(title);
            var field = new ObjectField("Avatar") { objectType = typeof(GameObject), allowSceneObjects = false, value = source };
            field.RegisterValueChangedCallback(e => SetSource(e.newValue as GameObject));
            rail.Add(field);
            if (source == null)
            {
                rail.Add(new Label("Drag an avatar FBX, VRM, VRChat prefab or a prefab made from one onto this page, or pick it above. Its rig is made Humanoid for you.") { style = { whiteSpace = WhiteSpace.Normal, color = Grey, marginTop = 6 } });
                return;
            }
            var buttons = new VisualElement { style = { flexDirection = FlexDirection.Row, flexWrap = Wrap.Wrap, marginTop = 8 } };
            var preview = new Button(() => AvatarPreviewWindow.Open()) { text = "Preview", tooltip = "The Avatar Preview window: the avatar in 3D, as players see it." };
            var edit = new Button(() => AssetDatabase.OpenAsset(SavedPrefab)) { text = "Edit in Unity", tooltip = "Opens the saved prefab in Unity's prefab mode." };
            edit.SetEnabled(SavedPrefab != null);
            var upload = new Button(OpenInBuilder) { text = "Upload it", tooltip = "The Avatars tab's Upload page, with this prefab in every slot it fits." };
            upload.SetEnabled(SavedPrefab != null);
            Primary(upload);
            upload.style.height = StyleKeyword.Null;
            foreach (var b in new[] { preview, edit, upload })
            {
                b.style.marginLeft = 0;
                b.style.marginRight = 6;
                buttons.Add(b);
            }
            rail.Add(buttons);
            if (SavedPrefab == null)
                rail.Add(new Label("Save it in Setup first: Jiggle, Edit in Unity and Upload work on the saved prefab.") { style = { whiteSpace = WhiteSpace.Normal, color = Grey, fontSize = 11, marginTop = 6 } });
        }

        /// <summary>A section's name and its state: blocked (red), needs a look (yellow), done (green) or optional (grey).</summary>
        (string name, string chip, Color color) SectionOf(Step s)
        {
            var rows = rigRows.Concat(materialRows).ToList();
            var blocks = rows.Count(r => r.Severity == Severity.Blocks) + problems.Count;
            var differs = rows.Count(r => r.Severity == Severity.Differs);
            return s switch
            {
                Step.Check when blocks > 0 => ("Setup", $"{blocks} blocking", Red),
                Step.Check when SavedPrefab == null => ("Setup", "not saved", Yellow),
                Step.Check when differs > 0 => ("Setup", "needs a look", Yellow),
                Step.Check => ("Setup", "done", Green),
                Step.Jiggle when SavedPrefab == null => ("Jiggle", "save first", Grey),
                Step.Jiggle => ("Jiggle", Done(Step.Jiggle) ? "done" : "optional", Done(Step.Jiggle) ? Green : Grey),
                _ => ("Moves", "try it", Grey),
            };
        }

        bool Done(Step s) => s switch
        {
            Step.Check => source != null && !RigBlocked && problems.Count == 0 && !MaterialsBlocked,
            Step.Jiggle => SavedPrefab != null && SavedPrefab.GetComponentsInChildren<GatorDragonGames.JigglePhysics.JiggleRig>(true).Length > 0,
            Step.Save => source != null && SavedPrefab != null,
            _ => false,
        };

        /// <summary>
        /// The sections, one open at a time: Setup (rig, look, eye, feet, then Save), Jiggle and Moves. The open one is the
        /// step the 3D view follows.
        /// </summary>
        void BuildPage()
        {
            CommitBodySpace();
            list.Clear();
            if (stage != null)
            {
                stage.HighlightPaths = null;
                stage.PickPaths = null;
                stage.JigglingPaths = null;
                stage.SelectedBonePath = stage.ListHoverPath = null;
                stage.Circle = false;
                if (step != Step.Check) stage.EyeEdit = false;
            }
            if (step == Step.Save || (uint)step >= StepNames.Length) step = Step.Check;
            if (source == null) return;
            foreach (var s in new[] { Step.Check, Step.Jiggle, Step.Move })
            {
                var open = s == step;
                var (name, chip, color) = SectionOf(s);
                var header = new VisualElement { style = { flexDirection = FlexDirection.Row, alignItems = Align.Center, height = 32, marginTop = 6, paddingLeft = 8, paddingRight = 4, backgroundColor = open ? Card : Color.clear, borderBottomWidth = 1, borderBottomColor = new Color(0.32f, 0.33f, 0.35f) } };
                Round(header, 5);
                header.Add(new Label(open ? "▾" : "▸") { style = { width = 14, color = Grey } });
                header.Add(new Label(name) { style = { flexGrow = 1, unityFontStyleAndWeight = FontStyle.Bold, fontSize = 13 } });
                header.Add(Chip(chip, color));
                if (!open)
                {
                    header.RegisterCallback<ClickEvent>(_ => { step = s; ShowPreview(); Refresh(); });
                    header.RegisterCallback<PointerEnterEvent>(_ => header.style.backgroundColor = new Color(Card.r, Card.g, Card.b, 0.5f));
                    header.RegisterCallback<PointerLeaveEvent>(_ => header.style.backgroundColor = Color.clear);
                }
                list.Add(header);
                if (!open) continue;
                page = new VisualElement { style = { paddingLeft = 6, paddingTop = 8, paddingBottom = 6 } };
                list.Add(page);
                switch (s)
                {
                    case Step.Check:
                        CheckPage();
                        Heading("Save");
                        SavePage();
                        break;
                    case Step.Jiggle: JigglePage(); break;
                    case Step.Move: MovePage(); break;
                }
            }
        }

        // ------------------------------------------------------------------ steps

        /// <summary>Any avatar model (FBX) or prefab dragged onto the page or the 3D view loads it.</summary>
        void AcceptDrops(VisualElement root)
        {
            root.RegisterCallback<DragUpdatedEvent>(_ =>
            {
                var ok = Dropped() != null;
                DragAndDrop.visualMode = ok ? DragAndDropVisualMode.Copy : DragAndDropVisualMode.Rejected;
                Border(root, ok ? 3 : 0, Blue);
            }, TrickleDown.TrickleDown);
            root.RegisterCallback<DragLeaveEvent>(_ => Border(root, 0, Blue), TrickleDown.TrickleDown);
            root.RegisterCallback<DragExitedEvent>(_ => Border(root, 0, Blue), TrickleDown.TrickleDown);
            root.RegisterCallback<DragPerformEvent>(_ =>
            {
                Border(root, 0, Blue);
                var go = Dropped();
                if (go == null) return;
                DragAndDrop.AcceptDrag();
                SetSource(go);
            }, TrickleDown.TrickleDown);
        }

        static GameObject Dropped()
        {
            var go = DragAndDrop.objectReferences.OfType<GameObject>().FirstOrDefault();
            return go != null && EditorUtility.IsPersistent(go) ? go : null;
        }

        void SetSource(GameObject go)
        {
            source = go != null ? go.transform.root.gameObject : null;
            unpackedTo = null;
            avatarName = source != null ? CleanName(source.name) : "";
            unpackedTo = Prepare(source);
            // A VRChat avatar is converted straight away: every check judges the copy, not the prefab with missing scripts.
            if (SourceIsVrc && AtPrefabPath == null) SavePrefab();
            if (source != null) ShowPreview();
            if (stage != null) stage.Frame();
            step = Step.Check;
            Refresh();
        }

        /// <summary>Rig and look together: meters against each level, then what the skeleton and materials need.</summary>
        void CheckPage()
        {
            var target = Target;
            if (!RigBlocked)
            {
                var have = SdkBridge.MeasureOf(target);
                var limits = new[] { SafetyLevel.Safe, SafetyLevel.Balanced, SafetyLevel.FullTrust }.Select(SdkBridge.LimitsFor).ToArray();
                page.Add(Meter("Triangles", have.Triangles, limits.Select(l => (float)l.Triangles).ToArray(), v => $"{v:N0}"));
                page.Add(Meter("Materials", have.Materials, limits.Select(l => (float)l.Materials).ToArray(), v => $"{v:0}"));
                page.Add(Meter("Jiggle bones", have.JiggleBones, limits.Select(l => (float)l.JiggleBones).ToArray(), v => $"{v:0}"));
                page.Add(Meter("Meshes + textures", have.DataBytes / (1024f * 1024f), limits.Select(l => l.DataBytes / (1024f * 1024f)).ToArray(), v => $"{v:0.#} MB"));
                var legend = new Label("Marks: Safe · Balanced · Full Trust. Past a mark, players at that level see a safer version you make, or your usual look.") { style = { whiteSpace = WhiteSpace.Normal, fontSize = 10, color = Grey, marginBottom = 4 } };
                page.Add(legend);
            }

            Heading("Skeleton");
            var importer = AvatarRigCheck.ImporterOf(source);
            foreach (var row in rigRows.OrderByDescending(r => r.Severity))
            {
                page.Add(RowElement(row));
                if (row.MissingHumanBone == null || importer == null) continue;
                var names = new List<string> { "(pick a bone)" };
                names.AddRange(AvatarRigCheck.BoneNames(AssetDatabase.LoadAssetAtPath<GameObject>(importer.assetPath)));
                var pick = new PopupField<string>(names, 0) { style = { marginLeft = 18, marginBottom = 6 } };
                var human = row.MissingHumanBone;
                pick.RegisterValueChangedCallback(e =>
                {
                    if (e.newValue == names[0]) return;
                    AvatarRigCheck.AssignBone(importer, human, e.newValue);
                    Refresh();
                });
                page.Add(pick);
            }
            if (RigBlocked) return;

            EyeControls();
            SoleControls();

            Heading("First-person view");
            page.Add(RowElement(FirstPersonHeadRow(target)));

            Heading("Materials");
            if (!string.IsNullOrEmpty(unpackedTo))
                page.Add(RowElement(new CheckRow(Severity.Ok, $"Unpacked the textures packed in the file to {unpackedTo}, so its materials use them.") { Ping = AssetDatabase.LoadAssetAtPath<Object>(unpackedTo) }));
            if (materialRows.Count == 0) page.Add(RowElement(new CheckRow(Severity.Ok, "Every material is drawn by our renderer with its textures.")));
            foreach (var row in materialRows.OrderByDescending(r => r.Severity)) page.Add(RowElement(row));
            if (problems.Count + warnings.Count == 0) return;
            Heading("For the Builder");
            foreach (var problem in problems) page.Add(RowElement(new CheckRow(Severity.Blocks, problem) { Ping = target }));
            foreach (var warning in warnings) page.Add(RowElement(new CheckRow(Severity.Tip, warning) { Ping = target }));
        }

        /// <summary>A value against the three levels' limits: a bar with a mark per level, green inside Safe, yellow inside Full Trust, red past it.</summary>
        static VisualElement Meter(string label, float value, float[] limits, System.Func<float, string> format)
        {
            var box = new VisualElement { style = { marginBottom = 8 } };
            var top = new VisualElement { style = { flexDirection = FlexDirection.Row } };
            top.Add(new Label(label) { style = { flexGrow = 1 } });
            var color = value <= limits[0] ? Green : value <= limits[2] ? Yellow : Red;
            var fits = value <= limits[0] ? "fits Safe" : value <= limits[1] ? "fits Balanced" : value <= limits[2] ? "Full Trust only" : "over every level";
            top.Add(new Label($"{format(value)}  ·  {fits}") { style = { unityFontStyleAndWeight = FontStyle.Bold, color = color } });
            box.Add(top);
            var scale = limits[2] * 1.15f;
            var bar = new VisualElement { style = { height = 8, marginTop = 3, backgroundColor = new Color(0.3f, 0.31f, 0.33f) } };
            Round(bar, 4);
            var fill = new VisualElement { style = { position = Position.Absolute, left = 0, top = 0, bottom = 0, width = Length.Percent(Mathf.Clamp01(value / scale) * 100f), backgroundColor = color } };
            Round(fill, 4);
            bar.Add(fill);
            foreach (var limit in limits)
                bar.Add(new VisualElement { style = { position = Position.Absolute, top = -2, bottom = -2, width = 2, left = Length.Percent(limit / scale * 100f), backgroundColor = new Color(0.9f, 0.9f, 0.92f, 0.8f) } });
            box.Add(bar);
            var marks = new VisualElement { style = { flexDirection = FlexDirection.Row, height = 12 } };
            for (int i = 0; i < limits.Length; i++)
                marks.Add(new Label(format(limits[i])) { style = { position = Position.Absolute, left = Length.Percent(limits[i] / scale * 100f), translate = new Translate(Length.Percent(-50), 0), fontSize = 9, color = Grey } });
            box.Add(marks);
            return box;
        }

        void SavePage()
        {
            if (!SourceNeedsCopy)
            {
                Text("This prefab is what the Builder takes.");
            }
            else
            {
                var nameField = new TextField("Name") { value = avatarName };
                page.Add(nameField);
                var path = new Label(PrefabPath) { style = { whiteSpace = WhiteSpace.Normal, marginBottom = 6, color = Grey } };
                page.Add(path);
                if (SavedPrefab == null)
                {
                    var save = new Button(SavePrefab) { text = "Save prefab" };
                    Primary(save);
                    var taken = new Label("Another avatar already uses this name. Pick another one.") { style = { color = Yellow, whiteSpace = WhiteSpace.Normal } };
                    void Sync()
                    {
                        path.text = PrefabPath;
                        taken.style.display = NameTaken ? DisplayStyle.Flex : DisplayStyle.None;
                        save.SetEnabled((!RigBlocked || SourceIsVrc) && !NameTaken && AtPrefabPath == null);
                    }
                    // Only the path and the button change while typing: rebuilding the page would swallow the next click.
                    nameField.RegisterValueChangedCallback(e =>
                    {
                        avatarName = CleanName(e.newValue);
                        Sync();
                    });
                    Sync();
                    page.Add(save);
                    page.Add(taken);
                    if (RigBlocked) Text("Fix the skeleton in the Check step first.");
                    return;
                }
                nameField.SetEnabled(false);
                Text("Saved. Changes you make to it (jiggle, extra parts) stay; saving again won't overwrite it.");
            }
            page.Add(new Button(() => EditorGUIUtility.PingObject(SavedPrefab)) { text = "Show prefab" });
            if (problems.Count > 0) Text($"{problems.Count} blocking problem(s) left: the Builder will refuse it until they are fixed (see Check).");
            TestDriveControls();
        }

        void SavePrefab()
        {
            if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets", "CustomAvatars");
            if (!AssetDatabase.IsValidFolder($"{Folder}/{avatarName}")) AssetDatabase.CreateFolder(Folder, avatarName);
            if (AssetDatabase.LoadMainAssetAtPath(PrefabPath) != null)
            {
                Refresh();
                return;
            }
            SaveAvatarPrefab(source, PrefabPath);
            Refresh();
        }

        /// <summary>
        /// What dropping a model in does: its rig goes Humanoid (only a skinned model: a prop dropped by mistake keeps its rig)
        /// and textures packed inside the FBX are unpacked. The folder they went to, or null.
        /// </summary>
        internal static string Prepare(GameObject source)
        {
            var importer = source != null ? AvatarRigCheck.ImporterOf(source) : null;
            var model = importer != null ? AssetDatabase.LoadAssetAtPath<GameObject>(importer.assetPath) : null;
            if (model == null || model.GetComponentInChildren<SkinnedMeshRenderer>(true) == null) return null;
            AvatarRigCheck.MakeHumanoid(importer, out _);
            // Unity leaves textures packed inside an FBX unused: unpack them so the materials look right from the start.
            return AvatarMaterials.UnpackEmbedded(importer, model);
        }

        /// <summary>The Save step: the model with its skin on the real bones and its sole points, as a prefab at <paramref name="path"/> (named as the file).</summary>
        internal static bool SaveAvatarPrefab(GameObject source, string path)
        {
            var scene = EditorSceneManager.NewPreviewScene();
            try
            {
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(source, scene);
                instance.name = System.IO.Path.GetFileNameWithoutExtension(path);
                var view = VrcSetup.ViewPosition(source);
                if (view != null) instance = VrcCopy(instance, source, path);
                SkinFollow.Apply(instance);
                SolePoints.Write(instance);
                EyeFinder.Write(instance, view);
                PrefabUtility.SaveAsPrefabAsset(instance, path, out var ok);
                if (!ok) Debug.LogError($"[Avatar Creator] Couldn't save {path}.");
                else if (view != null)
                {
                    // An unpacked copy no longer says what it came from: its importer keeps the source's GUID.
                    var importer = AssetImporter.GetAtPath(path);
                    importer.userData = "source:" + AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(source));
                    importer.SaveAndReimport();
                    var left = VrcSetup.AddPhysBones(AssetDatabase.LoadAssetAtPath<GameObject>(path), source);
                    if (left.Count > 0) Debug.Log($"[Avatar Creator] Its PhysBones became jiggle rigs, all but {string.Join(", ", left)}: those would pass Full Trust's jiggle bones.");
                }
                else if (VrmSetup.InfoOf(source) is VrmInfo vrm && vrm.Springs.Count > 0)
                {
                    var left = VrmSetup.AddSprings(AssetDatabase.LoadAssetAtPath<GameObject>(path), vrm);
                    if (left.Count > 0) Debug.Log($"[Avatar Creator] Its VRM spring chains became jiggle rigs, all but {string.Join(", ", left)}: those would pass Full Trust's jiggle bones.");
                }
                return ok;
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scene);
            }
        }

        /// <summary>
        /// A VRChat avatar's copy stands alone (not a variant of its prefab, whose VRChat scripts are missing here): unpacked,
        /// its missing scripts dropped, its Poiyomi and lilToon materials copied beside it as our Toon.
        /// </summary>
        static GameObject VrcCopy(GameObject instance, GameObject source, string path)
        {
            PrefabUtility.UnpackPrefabInstance(instance, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            // A scene setup around the avatar (lights, a mirror) stays behind: the descriptor's object is the avatar.
            var root = VrcSetup.AvatarRoot(source);
            if (!string.IsNullOrEmpty(root) && instance.transform.Find(root) is Transform avatar)
            {
                avatar.SetParent(null, true);
                avatar.name = instance.name;
                Object.DestroyImmediate(instance);
                instance = avatar.gameObject;
            }
            foreach (var t in instance.GetComponentsInChildren<Transform>(true))
                GameObjectUtility.RemoveMonoBehavioursWithMissingScript(t.gameObject);
            var folder = System.IO.Path.GetDirectoryName(path).Replace('\\', '/') + "/" + instance.name + " Materials";
            var copies = new Dictionary<Material, Material>();
            foreach (var renderer in instance.GetComponentsInChildren<Renderer>(true))
                renderer.sharedMaterials = renderer.sharedMaterials.Select(m =>
                {
                    // Unity's own Default-Material can't be changed in place, so it gets a converted copy too.
                    bool builtIn = m != null && AssetDatabase.GetAssetPath(m).StartsWith("Resources/");
                    if (m == null || (!builtIn && VrcSetup.ToonFamily(m) == null)) return m;
                    if (copies.TryGetValue(m, out var copy)) return copy;
                    copy = new Material(m) { name = m.name };
                    if (!(builtIn ? MobileShaders.ConvertToAppShader(copy) : VrcSetup.ToToon(copy, m))) { Object.DestroyImmediate(copy); return copies[m] = m; }
                    if (!AssetDatabase.IsValidFolder(folder)) AssetDatabase.CreateFolder(System.IO.Path.GetDirectoryName(folder).Replace('\\', '/'), System.IO.Path.GetFileName(folder));
                    // A second Save refreshes its earlier copy (same GUID) rather than adding another.
                    var at = $"{folder}/{m.name}.mat";
                    var earlier = AssetDatabase.LoadAssetAtPath<Material>(at);
                    if (earlier != null && !copies.ContainsValue(earlier))
                    {
                        EditorUtility.CopySerialized(copy, earlier);
                        Object.DestroyImmediate(copy);
                        return copies[m] = earlier;
                    }
                    AssetDatabase.CreateAsset(copy, AssetDatabase.GenerateUniqueAssetPath(at));
                    return copies[m] = copy;
                }).ToArray();
            return instance;
        }

        /// <summary>Whether the prefab at <paramref name="path"/> was saved from <paramref name="source"/>.</summary>
        static bool MadeFrom(string path, GameObject source)
        {
            var saved = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (saved == null) return false;
            if (PrefabUtility.GetCorrespondingObjectFromOriginalSource(saved) == source) return true;
            return AssetImporter.GetAtPath(path)?.userData == "source:" + AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(source));
        }

        void OpenInBuilder()
        {
            if (SavedPrefab != null && !BuilderWindow.ShowAvatarUpload(SavedPrefab))
                Debug.LogWarning("[Avatar Creator] The Builder's Avatars tab isn't showing: sign in there (custom avatars need level 50), then press Upload again.");
        }

        /// <summary>What the wearer sees of their own head: the Builder splits it off (or hides whole head meshes) so it stays out of their view.</summary>
        static CheckRow FirstPersonHeadRow(GameObject target)
        {
            var animator = target != null ? target.GetComponentInChildren<Animator>(true) : null;
            var head = animator != null ? FirstPersonHeadMesh.HeadOf(animator) : null;
            if (head == null)
                return new CheckRow(Severity.Differs, "No head bone found: your own view would show the inside of your head. Map the Head bone in the rig.");
            int split = 0, whole = 0;
            foreach (var skin in animator.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (skin.sharedMesh == null || skin.bones.Length == 0 || !FirstPersonHeadMesh.TouchesHead(skin, head, out var allHead)) continue;
                if (allHead) whole++;
                else split++;
            }
            var parts = new List<string>();
            if (split > 0) parts.Add(split == 1 ? "1 mesh is split at the neck" : $"{split} meshes are split at the neck");
            if (whole > 0) parts.Add(whole == 1 ? "1 head-only mesh is hidden" : $"{whole} head-only meshes are hidden");
            if (parts.Count == 0)
                return new CheckRow(Severity.Tip, "Nothing is skinned to the head bone, so nothing is hidden from your own view.");
            return new CheckRow(Severity.Ok, $"Your own view leaves your head out: {string.Join(", ", parts)} when it builds{(split > 0 ? ", with the neck tucked in" : "")}. Others, mirrors and selfies see all of it.");
        }

        // ------------------------------------------------------------------ UI bits

        /// <summary>The page's title when the page is empty, else a section heading with a rule above it.</summary>
        void Heading(string text)
        {
            if (page.childCount > 0) page.Add(new VisualElement { style = { height = 1, backgroundColor = new Color(0.32f, 0.33f, 0.35f), marginTop = 10, marginBottom = 8 } });
            page.Add(new Label(text) { style = { unityFontStyleAndWeight = FontStyle.Bold, fontSize = 13, marginBottom = 6 } });
        }

        static void Round(VisualElement e, float r)
        {
            e.style.borderTopLeftRadius = r; e.style.borderTopRightRadius = r;
            e.style.borderBottomLeftRadius = r; e.style.borderBottomRightRadius = r;
        }

        static void Border(VisualElement e, float width, Color color)
        {
            e.style.borderTopWidth = width; e.style.borderBottomWidth = width; e.style.borderLeftWidth = width; e.style.borderRightWidth = width;
            e.style.borderTopColor = color; e.style.borderBottomColor = color; e.style.borderLeftColor = color; e.style.borderRightColor = color;
        }

        static void Primary(Button b)
        {
            b.style.backgroundColor = Blue;
            b.style.color = Color.white;
            b.style.height = 28;
            b.style.unityFontStyleAndWeight = FontStyle.Bold;
            Round(b, 5);
            Border(b, 0, Blue);
        }

        static Label Chip(string text, Color color)
        {
            var chip = new Label(text) { style = { color = color, fontSize = 11, paddingLeft = 8, paddingRight = 8, height = 20, unityTextAlign = TextAnchor.MiddleCenter, marginRight = 6, backgroundColor = new Color(color.r * 0.25f, color.g * 0.25f, color.b * 0.25f, 0.9f) } };
            Round(chip, 10);
            return chip;
        }

        void Text(string text) =>
            page.Add(new Label(text) { style = { whiteSpace = WhiteSpace.Normal, marginBottom = 6, color = Grey } });

        static VisualElement RowElement(CheckRow row)
        {
            var color = row.Severity switch { Severity.Blocks => Red, Severity.Differs => Yellow, Severity.Tip => Grey, _ => Green };
            var element = new VisualElement { style = { flexDirection = FlexDirection.Row, alignItems = Align.Center, marginBottom = 5, paddingTop = 6, paddingBottom = 6, paddingLeft = 8, paddingRight = 6, backgroundColor = Card, borderLeftWidth = 3, borderLeftColor = color } };
            Round(element, 5);
            var text = new Label(row.Text) { style = { whiteSpace = WhiteSpace.Normal, flexGrow = 1, flexShrink = 1 } };
            if (row.Ping != null)
            {
                text.tooltip = "Click to show it";
                text.RegisterCallback<ClickEvent>(_ => EditorGUIUtility.PingObject(row.Ping));
            }
            element.Add(text);
            if (row.Fix != null && row.FixLabel != null)
            {
                var fix = new Button(row.Fix) { text = row.FixLabel, style = { marginLeft = 6, flexShrink = 0 } };
                Primary(fix);
                fix.style.height = 24;
                fix.style.unityFontStyleAndWeight = FontStyle.Normal;
                element.Add(fix);
            }
            return element;
        }

        static string CleanName(string name)
        {
            var clean = new string((name ?? "").Where(c => !Path.GetInvalidFileNameChars().Contains(c)).ToArray()).Trim(' ', '.', '~');
            return clean.Length > 0 ? clean : "Avatar";
        }
    }
}
