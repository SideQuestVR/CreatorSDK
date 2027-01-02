using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BS.Security;
using GatorDragonGames.JigglePhysics;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace BS.AvatarCreator
{
    /// <summary>The live preview, the Move step's clip player and the Jiggle step.</summary>
    public sealed partial class AvatarCreatorView
    {
        // The app's own locomotion and fidget clips, shipped with the Creator.
        const string Motion = "Packages/com.sidequest.creator-sdk/Editor/AvatarCreator/Motion";
        const string Packs = Motion + "/Packs";
        const string Fidgets = Motion + "/Idles";
        static readonly string[] Styles = { "Generic", "Male", "Female" };
        static readonly string[] Moves = { "Idle", "Walk", "Run", "StrafeWalk_Left", "StrafeWalk_Right", "Turn_Left", "Jump" };

        [SerializeField] int styleIndex, clipIndex;
        [SerializeField] int handSide;
        [SerializeField] AnimationClip ownClip;
        Slider timeSlider;
        /// <summary>The bone a new jiggle starts at; the jiggling bone being tuned.</summary>
        [SerializeField] string jiggleBone, jiggleEdit;
        /// <summary>The stiffness a new jiggle gets (0..1); -1 until a bone is picked, then its kind's default.</summary>
        float addStiffness = -1f;
        string stiffnessFor;

        Vector2 pressAt;
        bool dragged;
        int heldHandle = -1, viewControl;
        double lastTurn;
        bool heldEye;
        string poseName = "";
        [SerializeField] string recordingPath;
        /// <summary>The VR preview's default motion: a player in a headset, recorded in the app.</summary>
        const string DefaultRecording = Motion + "/Recordings/Headset.csv";
        /// <summary>The same player going down: crouch, crawl, sitting, lying on the belly and the back (Body estimation's floor poses).</summary>
        const string FloorRecording = Motion + "/Recordings/Floor.csv";

        void LoadRecording(string path)
        {
            try
            {
                stage.Recording = MotionRecording.Load(path);
                recordingPath = path;
            }
            catch (System.Exception ex)
            {
                stage.Recording = null;
                recordingError = $"Couldn't read {Path.GetFileName(path)}: {ex.Message}";
            }
        }
        string recordingError;

        void DrawPreview()
        {
            var rect = new Rect(0, 0, view.contentRect.width, view.contentRect.height);
            if (stage == null || stage.Source == null)
            {
                EditorGUI.DrawRect(rect, new Color(0.25f, 0.26f, 0.29f));
                EditorGUI.LabelField(VisibleRect(rect), "Drag an avatar FBX or prefab here", new GUIStyle(EditorStyles.centeredGreyMiniLabel) { fontSize = 15 });
                return;
            }
            var e = Event.current;
            var visible = VisibleRect(rect);
            // A drag that started in the view keeps going (and ends) wherever the mouse goes.
            bool inside = rect.Contains(e.mousePosition), held = viewControl != 0 && GUIUtility.hotControl == viewControl;
            if (inside || held)
            {
                bool pan = e.button == 2 || e.button == 1 || (e.button == 0 && (e.shift || e.alt));
                switch (held ? e.GetTypeForControl(viewControl) : e.type)
                {
                    case EventType.MouseDown when inside && !held:
                        pressAt = e.mousePosition;
                        dragged = false;
                        heldHandle = e.button == 0 && !pan ? stage.HandleAt(e.mousePosition, rect) : -1;
                        heldEye = e.button == 0 && !pan && stage.EyeAt(e.mousePosition, rect);
                        if (heldHandle >= 0)
                        {
                            stage.BeginEdit();
                            if (heldHandle < AvatarPreviewStage.Dots && stage.Selected != heldHandle)
                            {
                                stage.Selected = heldHandle;
                                Refresh();
                            }
                        }
                        GUIUtility.hotControl = viewControl = GUIUtility.GetControlID(FocusType.Passive);
                        view.Focus();
                        e.Use();
                        break;
                    case EventType.MouseDrag when held:
                        if ((e.mousePosition - pressAt).sqrMagnitude > 16f) dragged = true;
                        if (heldEye) stage.DragEye(e.delta, rect);
                        else if (heldHandle >= 0) stage.DragHandle(heldHandle, e.delta, rect);
                        else if (pan) stage.PanBy(e.delta, rect.height);
                        else
                        {
                            // Jiggle: the avatar turns, so its jiggle swings; else the camera goes round it (Q/E turn it, as a player).
                            // Turned the way the mouse drags its near side, as the orbit looks elsewhere.
                            if (step == Step.Jiggle) stage.Spin -= e.delta.x * 0.6f;
                            else stage.Yaw += e.delta.x * 0.5f;
                            stage.Pitch = Mathf.Clamp(stage.Pitch + e.delta.y * 0.3f, -30f, 60f);
                        }
                        e.Use();
                        break;
                    case EventType.MouseUp when held:
                        GUIUtility.hotControl = viewControl = 0;
                        if (heldEye && dragged) SaveEye();
                        else if (!dragged && e.button == 0 && heldHandle < 0 && !heldEye)
                        {
                            if (stage.Handles && stage.Selected >= 0)
                            {
                                stage.Selected = -1;
                                Refresh();
                            }
                            ClickInView(e.mousePosition, rect);
                        }
                        heldHandle = -1;
                        heldEye = false;
                        e.Use();
                        break;
                    case EventType.ScrollWheel when inside && stage.HandleAt(e.mousePosition, rect) is var turning && turning >= 0:
                        // Over a handle, the wheel turns it: the head looks round, a controller twists.
                        if (EditorApplication.timeSinceStartup - lastTurn > 0.6) stage.BeginEdit();
                        lastTurn = EditorApplication.timeSinceStartup;
                        stage.TurnHandle(turning, e.delta.y * 4f);
                        e.Use();
                        break;
                    case EventType.ScrollWheel when inside:
                        // On Optimize with LOD on Auto: far enough out for the app's distance to pick every LOD.
                        var most = step == Step.Optimize && stage.ForcedLod < 0 ? 40f : 3f;
                        var before = stage.Zoom;
                        stage.Zoom = Mathf.Clamp(stage.Zoom * (1f + e.delta.y * 0.04f), 0.15f, most);
                        // Zooming out pulls the pan back in step, so all the way out is the whole avatar again.
                        if (stage.Zoom > before) stage.Pan *= (most - stage.Zoom) / Mathf.Max(1e-4f, most - before);
                        e.Use();
                        break;
                    case EventType.MouseMove when inside:
                        stage.HoverAt(e.mousePosition, rect);
                        stage.HoverEye(e.mousePosition, rect);
                        view.MarkDirtyRepaint();
                        break;
                }
            }
            if (e.type == EventType.KeyDown && e.keyCode == KeyCode.F)
            {
                stage.Frame();
                e.Use();
            }
            DriveKeys(e);
            if (e.type == EventType.Repaint)
            {
                stage.ViewShift = visible.center.x - rect.center.x;
                stage.Draw(rect);
            }
            var hint = new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.LowerCenter, normal = { textColor = new Color(1f, 1f, 1f, 0.55f) } };
            GUI.Label(new Rect(visible.x, visible.yMax - 20, visible.width, 18),
                step == Step.Jiggle ? "Drag to spin the avatar (jiggle swings) · right-drag to pan · scroll to zoom · F to frame"
                : step == Step.Check ? "T-pose · drag to orbit · right-drag to pan · scroll to zoom · F to frame"
                : step == Step.Face ? "Face · drag to orbit · scroll to zoom"
                : step == Step.Optimize ? (compareOriginal ? "Original" : "Optimized") + (previewRemote ? " · Remote · LOD slider above" : " · Local (LOD 0)") + " · drag to orbit · F to frame"
                : Showing == PreviewShows.Locomotion ? "Click, then WASD walk · Shift runs · Q/E turn · C crouch · Space jump · drag orbits"
                : "Drag to orbit · right-drag to pan · scroll to zoom · F to frame", hint);
        }

        static readonly KeyCode[] DriveKeyCodes = { KeyCode.W, KeyCode.A, KeyCode.S, KeyCode.D, KeyCode.Q, KeyCode.E, KeyCode.C, KeyCode.Space };

        /// <summary>The Move step's FlexaBody preview walks with the keyboard, as a player does.</summary>
        void DriveKeys(Event e)
        {
            if (stage.Mode != AvatarPreviewStage.PreviewMode.VR || (stage.Handles && !stage.Desktop)) return;
            if (e.type != EventType.KeyDown && e.type != EventType.KeyUp) return;
            stage.Run = e.shift;
            if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Home)
            {
                stage.ResetDrive();
                e.Use();
                return;
            }
            if (Array.IndexOf(DriveKeyCodes, e.keyCode) < 0) return;
            bool wasShowing = stage.ShowSlot != null;
            if (e.type == EventType.KeyDown)
            {
                // Held keys repeat: only the first press counts for C and Space.
                if (!heldKeys.Add(e.keyCode) && (e.keyCode == KeyCode.C || e.keyCode == KeyCode.Space)) { e.Use(); return; }
                stage.KeyDown(e.keyCode);
            }
            else
            {
                heldKeys.Remove(e.keyCode);
                stage.KeyUp(e.keyCode);
            }
            if (wasShowing) Refresh();
            e.Use();
        }

        readonly HashSet<KeyCode> heldKeys = new HashSet<KeyCode>();

        /// <summary>The part of the view nothing floats over: all of it, since the steps moved to the Builder.</summary>
        static Rect VisibleRect(Rect rect) => rect;

        /// <summary>A click in the view: on the Jiggle step it picks the bone under the cursor.</summary>
        void ClickInView(Vector2 at, Rect rect)
        {
            if (step != Step.Jiggle) return;
            var path = stage.PickAt(at, rect);
            if (path == null) return;
            if (stage.JigglingPaths != null && stage.JigglingPaths.Contains(path)) jiggleEdit = path;
            else jiggleBone = path;
            Refresh();
        }

        // ------------------------------------------------------------------ Move

        static AnimationClip ClipIn(string path) =>
            AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>().FirstOrDefault(c => !c.name.StartsWith("__preview__"));

        List<(string name, string path)> BuiltInClips()
        {
            var list = Moves.Select(m => (m.Replace('_', ' '), $"{Packs}/{Styles[styleIndex]}/{m}.fbx")).Where(c => AssetDatabase.LoadAssetAtPath<GameObject>(c.Item2) != null).ToList();
            if (AssetDatabase.IsValidFolder(Fidgets))
                list.AddRange(AssetDatabase.FindAssets("t:Model", new[] { Fidgets })
                    .Select(AssetDatabase.GUIDToAssetPath)
                    .Select(p => (Path.GetFileNameWithoutExtension(p).Replace("Fidget_", "Fidget: "), p)));
            return list;
        }

        void MovePage()
        {
            if (RigBlocked)
            {
                Text("Fix the skeleton in Setup first.");
                return;
            }
            Text("Locomotion and hand gestures: pick them under the preview; their settings show above it.");
            var prefab = SavedPrefab;
            string menu = null;
            if (prefab == null) menu = "save first";
            else
            {
                var (emotes, toggles) = ReadMenu(prefab);
                menu = $"{emotes.Count} emotes, {toggles.Count} toggles";
            }
            Group("Emotes and toggles", menu, MenuControls);
            string space = "save first";
            if (prefab != null)
            {
                var (arm, leg) = BodyVolumes.SpaceOf(prefab);
                space = arm + leg == 0 ? "off" : $"arm {arm}, leg {leg}";
            }
            Group("Arm and leg space", space, BodyControls);
            Group("As others see it", stage.ShowOthers ? ObjectNames.NicifyVariableName(stage.OthersLevel.ToString()) : "off", ViewControls);
        }

        void VrControls()
        {
            if (stage.VrError != null)
            {
                Text("FlexaBody can't drive this avatar: " + stage.VrError);
                return;
            }
            const string headsetPlayer = "VR headset", desktopPlayer = "Desktop (2D)";
            var who = new PopupField<string>("Player", new List<string> { headsetPlayer, desktopPlayer }, stage.Desktop ? 1 : 0)
            {
                tooltip = "Players in a headset get FlexaBody's tracked body; players on a desktop get the locomotion clips on the whole body.",
            };
            who.RegisterValueChangedCallback(e => { ShowPreview(PreviewShows.Locomotion); stage.Desktop = e.newValue == desktopPlayer; Refresh(); });
            page.Add(who);
            if (stage.Desktop)
            {
                Help("A player without a headset: the locomotion clips pose the whole body, as the app does in 2D. Click the view, then W A S D walk (Shift runs), Q and E turn, C crouches, Space jumps.");
                var pace = new Slider("Speed", 0.1f, 2f) { value = stage.Speed, showInputField = true };
                pace.RegisterValueChangedCallback(e => stage.Speed = e.newValue);
                page.Add(pace);
                return;
            }
            Help("Head and controllers move as a player's would; FlexaBody solves the body as in the app. The orange dot is the eye point: where the player's view sits.");
            var style = Styles[Mathf.Clamp(styleIndex, 0, Styles.Length - 1)];
            stage.WalkClip = ClipIn($"{Packs}/{style}/Walk.fbx");
            stage.IdleClip = ClipIn($"{Packs}/{style}/Idle.fbx");
            // One headset recording (the default), walking with the stick, or a recording of your own. Posing by hand is its own preview.
            const string headset = "Headset recording", floor = "Floor: crawl, sit, lie down", walk = "Walk with stick", load = "Load a recording…";
            var defaultPath = Path.GetFullPath(DefaultRecording);
            var floorPath = Path.GetFullPath(FloorRecording);
            bool onFloor = stage.Recording != null && string.Equals(recordingPath, floorPath, System.StringComparison.OrdinalIgnoreCase);
            if (!stage.Handles && stage.Recording == null && stage.Track != MotionTracks.Walk) LoadRecording(defaultPath);
            var own = stage.Recording != null && !onFloor && !string.Equals(recordingPath, defaultPath, System.StringComparison.OrdinalIgnoreCase);
            var options = new List<string> { headset, floor, walk };
            if (own) options.Insert(1, "Recorded: " + stage.Recording.Name);
            options.Add(load);
            var current = stage.Recording == null ? walk : own ? options[1] : onFloor ? floor : headset;
            var motion = new PopupField<string>("Motion", options, current);
            motion.RegisterValueChangedCallback(e =>
            {
                ShowPreview(PreviewShows.Locomotion);
                stage.Desktop = false;
                stage.TrackTime = 0f;
                stage.Playing = true;
                stage.Handles = false;
                gestureHandles = false;
                stage.ResetDrive();
                recordingError = null;
                if (e.newValue == walk)
                {
                    stage.Recording = null;
                    stage.Track = MotionTracks.Walk;
                }
                else if (e.newValue == headset) LoadRecording(defaultPath);
                else if (e.newValue == floor) LoadRecording(floorPath);
                else if (e.newValue == load)
                {
                    var path = EditorUtility.OpenFilePanel("Body recording", Directory.Exists(MotionRecording.Folder) ? MotionRecording.Folder : "", "csv");
                    if (!string.IsNullOrEmpty(path)) LoadRecording(path);
                }
                Refresh();
            });
            page.Add(motion);
            if (!string.IsNullOrEmpty(recordingError)) page.Add(RowElement(new CheckRow(Severity.Blocks, recordingError)));
            if (stage.Handles) PoseControls();
            else
            {
                if (stage.Recording != null)
                {
                    Help($"{stage.Recording.Name}: {stage.Recording.Length:0} s of a player in VR. Walking and turning with the stick are left out; the moves in the room play.");
                    if (string.Equals(recordingPath, Path.GetFullPath(FloorRecording), System.StringComparison.OrdinalIgnoreCase))
                        Help(stage.BodyEstimation
                            ? "Body estimation reads the floor poses from the head and hands, as in the app: crawling, sitting, lying on the belly and the back."
                            : "Body estimation is off: players with it off keep standing legs. Turn it on below to see the floor poses.");
                    if (stage.Recording.HeadTravel < 0.05f)
                        page.Add(RowElement(new CheckRow(Severity.Differs, "The head hardly moves in this recording: it was made without a headset. Record one in VR (Menu > Debug > Body recording).")));
                }
            }
            var speed = new Slider("Speed", 0.1f, 2f) { value = stage.Speed, showInputField = true };
            speed.RegisterValueChangedCallback(e => stage.Speed = e.newValue);
            page.Add(speed);
            Group("Preview options", null, () => PreviewOptions());
        }

        /// <summary>The Moves preview's switches: body estimation, fly, sit, the eye point.</summary>
        void PreviewOptions()
        {
            var estimation = new Toggle("Body estimation")
            {
                value = stage.BodyEstimation,
                tooltip = "The player's Body Estimation setting (Comfort tab): the hips and legs follow the real body, kneeling and crawling too. Off: the procedural walk.",
            };
            estimation.RegisterValueChangedCallback(e => { stage.BodyEstimation = e.newValue; Refresh(); });
            page.Add(estimation);
            var sit = new Toggle("Sit on a seat")
            {
                value = stage.Seated,
                tooltip = "Seated as on an app seat without a pose of its own: the head and hands keep the motion. W A S D stands up.",
            };
            sit.RegisterValueChangedCallback(e => { stage.Seated = e.newValue; Refresh(); });
            var fly = new Toggle("Fly")
            {
                value = stage.Flying,
                tooltip = "Flying with wings, as the app's bird flight: arms spread, the body lies along the flight. A and D bank.",
            };
            fly.RegisterValueChangedCallback(e => { stage.Flying = e.newValue; Refresh(); });
            page.Add(fly);
            stage.SeatChanged -= Refresh;
            stage.SeatChanged += Refresh;
            page.Add(sit);
            var eye = new Toggle("Show eye point") { value = stage.ShowEye };
            eye.RegisterValueChangedCallback(e => stage.ShowEye = e.newValue);
            page.Add(eye);
        }

        /// <summary>Test posing, like the app's seat pose editor: help, Undo, Reset, Mirror, and poses kept on this computer.</summary>
        void PoseControls()
        {
            Help("Drag the dots: the head (mint), controllers, feet and knees (left blue, right pink). Click one to turn it: "
                + "the far yellow dot aims it, the near orange one rolls it; scroll over a dot to turn it round. A foot or knee you drag "
                + "stays put (white band); the others step with FlexaBody. FlexaBody solves the body as you go.");
            var row = new VisualElement { style = { flexDirection = FlexDirection.Row, flexWrap = Wrap.Wrap, marginTop = 2, marginBottom = 4 } };
            void Button(string label, string tip, System.Action click, bool enabled = true)
            {
                var b = new Button(() => { click(); Refresh(); }) { text = label, tooltip = tip };
                b.SetEnabled(enabled);
                row.Add(b);
            }
            Button("Undo", "Undo the last drag, turn, mirror or load", stage.UndoPose, stage.CanUndo);
            Button("Reset", "A standing player; FlexaBody steps the feet again", () => { stage.BeginEdit(); stage.ResetHandles(); });
            Button("Mirror L → R", "The right side copies the left, mirrored", () => stage.Mirror(0));
            Button("Mirror R → L", "The left side copies the right, mirrored", () => stage.Mirror(1));
            Button("Free the feet", "FlexaBody places the feet again", () => { stage.BeginEdit(); stage.LegPosed[0] = stage.LegPosed[1] = false; },
                stage.LegPosed[0] || stage.LegPosed[1]);
            page.Add(row);

            var saved = TestPoses.All();
            if (saved.Count > 0)
            {
                const string pick = "Load a test pose…";
                var names = new List<string> { pick };
                names.AddRange(saved.Select(p => p.Name));
                var load = new PopupField<string>("Test poses", names, 0);
                load.RegisterValueChangedCallback(e =>
                {
                    var pose = saved.FirstOrDefault(p => p.Name == e.newValue);
                    if (pose == null) return;
                    stage.BeginEdit();
                    stage.Apply(pose);
                    poseName = pose.Name;
                    Refresh();
                });
                page.Add(load);
            }
            var saveRow = new VisualElement { style = { flexDirection = FlexDirection.Row, marginBottom = 4 } };
            var name = new TextField("Save as") { value = poseName, style = { flexGrow = 1 } };
            name.RegisterValueChangedCallback(e => poseName = e.newValue);
            saveRow.Add(name);
            var save = new Button(() =>
            {
                var pose = stage.Snapshot();
                pose.Name = string.IsNullOrWhiteSpace(poseName) ? $"Pose {saved.Count + 1}" : poseName.Trim();
                TestPoses.Save(pose);
                poseName = pose.Name;
                Refresh();
            }) { text = "Save", tooltip = "Keeps this pose on this computer, for every avatar" };
            saveRow.Add(save);
            if (saved.Any(p => p.Name == poseName))
                saveRow.Add(new Button(() => { TestPoses.Delete(poseName); poseName = ""; Refresh(); }) { text = "Delete", tooltip = "Forgets the pose with this name" });
            page.Add(saveRow);
        }

        void HandControls()
        {
            Heading("Hands");
            var names = AppOnlyPreview.GestureNames;
            if (!stage.HasGestures || names.Length == 0)
            {
                Text("Needs all five fingers mapped on both hands.");
                return;
            }
            var sides = new[] { "Both", "Left", "Right" };
            var sidePick = new PopupField<string>("Hand", sides.ToList(), Mathf.Clamp(handSide, 0, 2));
            stage.FocusSide = handSide == 1 ? 0 : 1;
            sidePick.RegisterValueChangedCallback(e => { handSide = sides.ToList().IndexOf(e.newValue); stage.FocusSide = handSide == 1 ? 0 : 1; Refresh(); });
            page.Add(sidePick);
            var grid = new VisualElement { style = { flexDirection = FlexDirection.Row, flexWrap = Wrap.Wrap } };
            var emoji = UnityEngine.Resources.Load<UnityEngine.TextCore.Text.FontAsset>("NotoColorEmoji");
            for (int g = -1; g < names.Length; g++)
            {
                // Off is the relaxed hand already.
                if (g >= 0 && names[g] == "Neutral") continue;
                int gesture = g;
                bool on = (handSide != 2 && stage.Gesture[0] == g) || (handSide == 2 && stage.Gesture[1] == g);
                var name = g < 0 ? "Off" : names[g];
                var icon = g < 0 ? null : GestureIcon(name);
                bool drawn = icon != null && emoji != null && emoji.HasCharacters(icon, out _, false, true);
                var button = new Button(() =>
                {
                    cycleGestures = false;
                    if (handSide != 2) stage.Gesture[0] = gesture;
                    if (handSide != 1) stage.Gesture[1] = gesture;
                    PoseArmsFor(gesture);
                    if (gesture < 0) stage.Show(null);
                    Refresh();
                }) { text = drawn ? icon : name, tooltip = name, style = { width = 52, height = 44, fontSize = drawn ? 24 : 11, marginRight = 4, marginBottom = 4, paddingLeft = 0, paddingRight = 0 } };
                if (drawn) button.style.unityFontDefinition = FontDefinition.FromSDFFont(emoji);
                Round(button, 8);
                if (on) button.style.backgroundColor = new Color(0.27f, 0.45f, 0.75f);
                grid.Add(button);
            }
            page.Add(grid);
            foreach (var problem in stage.FingerProblems)
                page.Add(RowElement(new CheckRow(Severity.Differs, problem + " Check that finger's bone roll in your 3D app.")));
        }

        void BodyControls()
        {
            Heading("Arm and leg space");
            var prefab = SavedPrefab;
            if (prefab == null)
            {
                Text("Save the avatar first (end of Setup).");
                return;
            }
            var (arm, leg) = BodyVolumes.SpaceOf(prefab);
            var armSlider = new SliderInt("Arm space", 0, 10) { value = arm, showInputField = true, tooltip = "0: off. 1: hands stop at the body's skin. Higher: more room round the body and elbows further out (for bulky or armoured avatars)." };
            var legSlider = new SliderInt("Leg space", 0, 10) { value = leg, showInputField = true, tooltip = "Feet further apart and knees out (thick thighs, skirts, armour)." };
            void Changed()
            {
                // The preview keeps what it shows. Nothing is saved until the slider is let go.
                try
                {
                    stage.SetBodySpace(armSlider.value, legSlider.value);
                    bodyError = null;
                }
                catch (System.InvalidOperationException ex) { bodyError = "Couldn't fit the body shape: " + ex.Message; }
                pendingSpace = (armSlider.value, legSlider.value);
            }
            foreach (var slider in new[] { armSlider, legSlider })
            {
                slider.RegisterCallback<PointerUpEvent>(_ => CommitBodySpace(), TrickleDown.TrickleDown);
                slider.RegisterCallback<FocusOutEvent>(_ => CommitBodySpace());
            }
            armSlider.RegisterValueChangedCallback(_ => Changed());
            legSlider.RegisterValueChangedCallback(_ => Changed());
            page.Add(armSlider);
            page.Add(legSlider);
            if (!string.IsNullOrEmpty(bodyError)) page.Add(RowElement(new CheckRow(Severity.Blocks, bodyError)));
            if (arm > 0)
            {
                var show = new Toggle("Show the body shape") { value = stage.ShowVolumes };
                show.RegisterValueChangedCallback(e => stage.ShowVolumes = e.newValue);
                page.Add(show);
                page.Add(new Button(() => SaveBodySpace(prefab, arm, leg, true)) { text = "Fit the body shape again", tooltip = "After changing the mesh." });
            }
            Help("Like Mixamo's Character Arm-Space and Leg-Space, done by FlexaBody for a headset player (the Idle preview is one; in 2D the clips pose the body): hands and elbows keep that far from the body, feet and knees go out. Others see the result. Try a hand handle on the belly.");
        }

        (int arm, int leg)? pendingSpace;

        /// <summary>Saves the arm and leg space the sliders were left at (after the pointer is up).</summary>
        void CommitBodySpace()
        {
            if (pendingSpace is not var (arm, leg)) return;
            pendingSpace = null;
            var prefab = SavedPrefab;
            if (prefab == null || BodyVolumes.SpaceOf(prefab) == (arm, leg)) return;
            // The shown copy has it already; it's built again only when the body shape comes or goes.
            bool shapeChanges = BodyVolumes.HasShape(prefab) != (arm > 0);
            Later(() => SaveBodySpace(prefab, arm, leg, false, shapeChanges));
        }

        void SaveBodySpace(GameObject prefab, int arm, int leg, bool refit, bool rebuild = true)
        {
            try
            {
                BodyVolumes.Set(prefab, arm, leg, refit);
                bodyError = null;
            }
            catch (System.InvalidOperationException ex) { bodyError = "Couldn't set the body space: " + ex.Message; }
            if (rebuild) stage.Show(null);
            Refresh();
        }

        string bodyError;

        void ViewControls()
        {
            Heading("As others see it");
            var others = new Toggle("Show the others' view beside yours") { value = stage.ShowOthers };
            others.RegisterValueChangedCallback(e => { stage.ShowOthers = e.newValue; Refresh(); });
            page.Add(others);
            var levels = new List<SafetyLevel> { SafetyLevel.FullTrust, SafetyLevel.Balanced, SafetyLevel.Safe };
            var labels = levels.Select(l => ObjectNames.NicifyVariableName(l.ToString())).ToList();
            var level = new PopupField<string>("Their level", labels, Mathf.Max(0, levels.IndexOf(stage.OthersLevel)));
            level.RegisterValueChangedCallback(e => { stage.OthersLevel = levels[labels.IndexOf(e.newValue)]; Refresh(); });
            page.Add(level);
            if (stage.ShowOthers)
            {
                if (stage.OthersNotes.Count == 0) Text($"At {labels[levels.IndexOf(stage.OthersLevel)]} they get all of it.");
                foreach (var note in stage.OthersNotes) Text("• " + note);
            }
            Help($"The right copy gets only what is sent: {AppOnlyPreview.SyncedBones.Length} body and finger bones, 30 times a second, {AppOnlyPreview.RemoteDelay * 1000f:0} ms late. Eyes, jaw, twist and extra bones stay at rest unless jiggle moves them, and your avatar's own Animator doesn't run for them.");
        }

        void PlayBuiltIn(bool play)
        {
            var clips = BuiltInClips();
            if (clips.Count == 0) return;
            stage.Play(ClipIn(clips[Mathf.Clamp(clipIndex, 0, clips.Count - 1)].path), play);
        }

        void UpdateTimeSlider()
        {
            if (timeSlider == null || stage == null || stage.Clip == null || timeSlider.panel == null) return;
            timeSlider.highValue = Mathf.Max(0.01f, stage.Clip.length);
            timeSlider.SetValueWithoutNotify(stage.Time);
        }

        // ------------------------------------------------------------------ Jiggle

        void JigglePage()
        {
            if (RigBlocked)
            {
                Text("Fix the skeleton in Setup first.");
                return;
            }
            if (SavedPrefab == null)
            {
                Text("Needs the saved prefab · saved once the skeleton works");
                return;
            }

            // One level at a time: Full Trust is the saved prefab; Balanced and Safe may have versions of their own.
            LevelTabs();
            var prefab = LevelVersionControls();
            if (prefab == null) return;
            var used = SdkBridge.MeasureOf(prefab).JiggleBones;
            var limit = SdkBridge.LimitsFor(jiggleLevel).JiggleBones;
            page.Add(new Label($"Jiggle bones · {used} of {limit}") { style = { marginBottom = 2, color = used > limit ? new StyleColor(Yellow) : new StyleColor(StyleKeyword.Null) } });
            var bar = new VisualElement { style = { height = 8, backgroundColor = new Color(0.25f, 0.26f, 0.28f), marginBottom = 4 } };
            bar.Add(new VisualElement { style = { height = 8, width = Length.Percent(Mathf.Min(100f, 100f * used / Mathf.Max(1, limit))), backgroundColor = used > limit ? Yellow : Green } });
            page.Add(bar);
            Help("Past the count: extra bones stay still for that level · runs on each viewer's device, not sent");


            var rigs = prefab.GetComponentsInChildren<JiggleRig>(true);
            stage.JigglingPaths = rigs.SelectMany(JiggleSetup.MovedBy).Select(b => JiggleSetup.PathOf(b, prefab)).Distinct().ToList();
            stage.SelectedBonePath = jiggleEdit;
            Heading("Jiggling now");
            if (rigs.Length == 0) Text("Nothing jiggles yet: add a chain below.");
            else Help("Each chain's slider sets all its bones; open it to set each bone. Click a green bone on the avatar to jump to it.");
            foreach (var rig in rigs) page.Add(RigCard(prefab, rig));

            Heading("Add jiggle");
            var bones = JiggleSetup.Bones(prefab);
            if (!bones.Any(b => !b.Jiggles)) Text(bones.Count > 0 ? "Every bone outside the skeleton jiggles already." : "This avatar has no bones outside the skeleton.");
            else AddJiggle(prefab, bones);
        }

        static readonly Color ListBack = new Color(0.19f, 0.195f, 0.21f), RowHover = new Color(0.27f, 0.28f, 0.31f), RowPicked = new Color(0.2f, 0.32f, 0.55f);

        /// <summary>One jiggling chain: its name, a slider for the whole chain, and (folded) one per bone.</summary>
        VisualElement RigCard(GameObject prefab, JiggleRig rig)
        {
            var root = JiggleSetup.RootOf(rig);
            var rootPath = root != null ? JiggleSetup.PathOf(root, prefab) : null;
            var bones = JiggleSetup.BoneStiffness(rig);
            var paths = bones.Select(b => JiggleSetup.PathOf(b.bone, prefab)).ToList();
            var values = new Dictionary<string, float>();
            for (int i = 0; i < bones.Count; i++) values[paths[i]] = bones[i].stiffness;
            bool holdsEdit = jiggleEdit != null && values.ContainsKey(jiggleEdit);

            var card = new VisualElement { style = { backgroundColor = Card, marginBottom = 6, paddingTop = 6, paddingBottom = 6, paddingLeft = 10, paddingRight = 6, borderLeftWidth = 3, borderLeftColor = Green } };
            Round(card, 5);
            var head = new VisualElement { style = { flexDirection = FlexDirection.Row, alignItems = Align.Center } };
            head.Add(new Label(root != null ? Short(root.name) : "(no root bone)") { style = { unityFontStyleAndWeight = FontStyle.Bold, flexGrow = 1, flexShrink = 1, overflow = Overflow.Hidden } });
            head.Add(Chip(bones.Count == 1 ? "1 bone" : $"{bones.Count} bones", Green));
            var remove = new Button(() =>
            {
                JiggleSetup.RemoveRig(prefab, rig);
                jiggleEdit = null;
                stage.Show(null);
                Refresh();
            }) { text = "✕", tooltip = "Stop this chain jiggling" };
            remove.style.width = 24;
            head.Add(remove);
            card.Add(head);
            if (root != null)
            {
                head.RegisterCallback<PointerEnterEvent>(_ => stage.ListHoverPath = JiggleSetup.PathOf(root, prefab));
                head.RegisterCallback<PointerLeaveEvent>(_ => stage.ListHoverPath = null);
            }

            var sliders = new List<Slider>();
            var whole = StiffnessSlider("Soft ↔ Stiff", values.Count > 0 ? values.Values.Average() : 0.5f, v =>
            {
                foreach (var key in values.Keys.ToList()) values[key] = v;
                foreach (var each in sliders) each.SetValueWithoutNotify(v);
                JiggleSetup.LiveStiffness(prefab, rig, stage?.Instance, values);
            }, () => CommitStiffness(prefab, rig, rootPath, values));
            card.Add(whole);

            if (bones.Count > 1)
            {
                var fold = new Foldout { text = "Each bone", value = holdsEdit };
                fold.style.marginTop = 2;
                for (int i = 0; i < bones.Count; i++)
                {
                    var path = paths[i];
                    var depth = 0;
                    for (var t = bones[i].bone; t != root && t != null; t = t.parent) depth++;
                    var row = new VisualElement { style = { flexDirection = FlexDirection.Row, alignItems = Align.Center, paddingLeft = 4, paddingRight = 4, height = 22 } };
                    Round(row, 3);
                    if (path == jiggleEdit) row.style.backgroundColor = RowPicked;
                    var name = new Label(Short(bones[i].bone.name)) { style = { width = 130, paddingLeft = 10 * depth, overflow = Overflow.Hidden, flexShrink = 0 } };
                    row.Add(name);
                    var slider = StiffnessSlider(null, bones[i].stiffness, v =>
                    {
                        values[path] = v;
                        JiggleSetup.LiveStiffness(prefab, rig, stage?.Instance, values);
                    }, () => CommitStiffness(prefab, rig, rootPath, values));
                    slider.style.flexGrow = 1;
                    sliders.Add(slider);
                    row.Add(slider);
                    row.RegisterCallback<PointerEnterEvent>(_ => stage.ListHoverPath = path);
                    row.RegisterCallback<PointerLeaveEvent>(_ => stage.ListHoverPath = null);
                    row.RegisterCallback<PointerDownEvent>(_ => { jiggleEdit = path; stage.SelectedBonePath = path; }, TrickleDown.TrickleDown);
                    fold.Add(row);
                }
                card.Add(fold);
                if (holdsEdit) card.schedule.Execute(() => (card.GetFirstAncestorOfType<ScrollView>())?.ScrollTo(card));
            }
            return card;
        }

        /// <summary>A 0..1 slider that applies <paramref name="live"/> as it moves and <paramref name="commit"/> once let go.</summary>
        static Slider StiffnessSlider(string label, float value, Action<float> live, Action commit)
        {
            var slider = new Slider(label, 0f, 1f) { value = value, tooltip = "Soft swings freely; stiff springs back to its rest shape" };
            slider.style.flexGrow = 1;
            slider.style.marginLeft = 0;
            bool held = false, pending = false;
            slider.RegisterValueChangedCallback(e =>
            {
                live(e.newValue);
                pending = true;
                if (!held) slider.schedule.Execute(() => { if (pending && !held) { pending = false; commit(); } }).ExecuteLater(400);
            });
            slider.RegisterCallback<PointerDownEvent>(_ => held = true, TrickleDown.TrickleDown);
            slider.RegisterCallback<PointerCaptureOutEvent>(_ =>
            {
                held = false;
                if (pending) { pending = false; commit(); }
            }, TrickleDown.TrickleDown);
            return slider;
        }

        void CommitStiffness(GameObject prefab, JiggleRig rig, string rootPath, Dictionary<string, float> values)
        {
            // Saving the prefab can swap its components: find the rig again by its root bone.
            rig = prefab.GetComponentsInChildren<JiggleRig>(true).FirstOrDefault(x => rig == x || (rootPath != null && JiggleSetup.RootOf(x) is Transform b && JiggleSetup.PathOf(b, prefab) == rootPath));
            if (rig == null) return;
            // The preview took the values as the slider moved: only the prefab is saved, the preview keeps running.
            JiggleSetup.SetStiffness(prefab, rig, new Dictionary<string, float>(values));
        }


        internal enum PreviewShows { Idle, Locomotion, Hands, Posing }

        /// <summary>What the preview shows.</summary>
        [SerializeField] PreviewShows previewShows;
        PreviewShows Showing => previewShows;

        bool cycleGestures;
        int cycledGesture = -1;

        /// <summary>The preview's Idle / Locomotion / Hands choice and LOD slider, above the 3D view.</summary>
        void BuildPreviewBar()
        {
            if (previewBar == null) return;
            previewBar.Clear();
            BuildPreviewControls();
            if (source == null) return;
            var shows = Showing;
            // What the player does is picked on the Moves and Face steps; Setup and Jiggle stand still.
            if (PlayerStep)
            foreach (PreviewShows option in System.Enum.GetValues(typeof(PreviewShows)))
            {
                var label = option == PreviewShows.Hands ? "Hand gestures" : option.ToString();
                var b = new Button(() => { ShowPreview(option); Refresh(); }) { text = label, style = { marginLeft = 0, marginRight = 2 } };
                if (option == shows) Primary(b);
                b.style.height = StyleKeyword.Null;
                previewBar.Add(b);
            }
            // An avatar with LOD groups: a slider through its levels (Auto: the camera's distance picks, as in the app).
            // Levels of detail are compared on the Optimize step.
            int lods = stage != null && step == Step.Optimize ? stage.LodCount : 0;
            // Local: the wearer's own view, always the whole mesh. Remote: other players', whose distance picks the level.
            if (stage != null && step == Step.Optimize)
                foreach (var remote in new[] { false, true })
                {
                    var b = new Button(() =>
                    {
                        previewRemote = remote;
                        stage.ForcedLod = remote ? -1 : 0;
                        Refresh();
                    })
                    {
                        text = remote ? "Remote" : "Local",
                        tooltip = remote ? "As other players see it: its levels of detail, by distance or with the LOD slider." : "As you see yourself wearing it: always the whole mesh (LOD 0).",
                        style = { marginLeft = remote ? 0 : 12, marginRight = 2 },
                    };
                    if (remote == previewRemote) Primary(b);
                    b.style.height = StyleKeyword.Null;
                    previewBar.Add(b);
                }
            if (lods > 1 && previewRemote)
            {
                string Shows(int level) => level < 0 ? "Auto" : $"LOD {level} · {stage.LodTriangles(level):N0} triangles";
                var info = new Label(Shows(stage.ForcedLod)) { style = { marginLeft = 6, unityTextAlign = TextAnchor.MiddleLeft, color = Grey } };
                var slider = new SliderInt("LOD", -1, lods - 1) { value = Mathf.Min(stage.ForcedLod, lods - 1), style = { width = 160, marginLeft = 12 } };
                slider.labelElement.style.minWidth = 0;
                slider.tooltip = "Go through the avatar's levels of detail; far left is Auto, as the app picks them by distance.";
                slider.RegisterValueChangedCallback(e =>
                {
                    stage.ForcedLod = e.newValue;
                    info.text = Shows(e.newValue);
                    view?.MarkDirtyRepaint();
                });
                previewBar.Add(slider);
                previewBar.Add(info);
            }
            // Only what the step needs: bones on Setup, Jiggle and Moves; the first-person head on Moves. Face tests are in its panel.
            if (stage != null && (step == Step.Check || step == Step.Jiggle || step == Step.Move))
            {
                Toggle FaceToggle(string label, bool on, string tip, System.Action<bool> set)
                {
                    var t = new Toggle(label) { value = on, tooltip = tip, style = { marginLeft = 12 } };
                    t.labelElement.style.minWidth = StyleKeyword.Auto;
                    t.RegisterValueChangedCallback(e => set(e.newValue));
                    previewBar.Add(t);
                    return t;
                }
                if (step == Step.Move) FaceToggle("No head", stage.HideHead, "Hides the head, as the wearer's own camera does in the app.", on => { stage.HideHead = on; view?.MarkDirtyRepaint(); });
                FaceToggle("Bones", stage.ShowBones, "Draws the skeleton, fingers too, over the avatar.", on => { stage.ShowBones = on; view?.MarkDirtyRepaint(); });
            }
        }

        /// <summary>
        /// Right above the 3D view, the settings for what it shows: Locomotion (the player, the motion and the avatar's
        /// locomotion style) or Hand gestures (the hand poses). Idle has none.
        /// </summary>
        void BuildPreviewControls(bool readClips = true)
        {
            if (previewControls == null) return;
            previewControls.Clear();
            // The 2D player's clips come from the avatar's locomotion style, whichever settings are on show.
            if (readClips && source != null && stage != null)
            {
                ReadLocomotion(SavedPrefab);
                stage.SlotClip = SlotClip;
            }
            bool show = source != null && stage != null && Showing != PreviewShows.Idle && !RigBlocked && PlayerStep;
            previewControls.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
            if (!show) return;
            var outer = page;
            var outerHelp = helpTarget;
            var outerTitle = groupTitle;
            page = previewControls.contentContainer;
            helpTarget = null;
            groupTitle = null;
            try
            {
                if (Showing == PreviewShows.Locomotion)
                {
                    VrControls();
                    Group("Locomotion", pickedStyle?.ToString() ?? "Automatic", LocomotionControls);
                }
                else if (Showing == PreviewShows.Posing) PoseControls();
                else HandControls();
            }
            finally
            {
                page = outer;
                helpTarget = outerHelp;
                groupTitle = outerTitle;
            }
        }

        /// <summary>
        /// Sets what the preview shows. Idle: the headset player's FlexaBody body standing still (so arm and leg space show).
        /// Locomotion: a 2D player's walk (W A S D), or a headset player's motion. Hand gestures: a close-up going through them.
        /// </summary>
        void ShowPreview(PreviewShows shows)
        {
            if (stage == null) return;
            previewShows = shows;
            cycleGestures = shows == PreviewShows.Hands;
            if (shows != PreviewShows.Hands && stage.FocusHands)
            {
                stage.FocusHands = false;
                stage.ShowGestureArms = false;
                stage.Gesture[0] = stage.Gesture[1] = -1;
                stage.Show(null);
            }
            stage.EyeEdit = false;
            stage.Mode = AvatarPreviewStage.PreviewMode.VR;
            stage.Playing = true;
            switch (shows)
            {
                case PreviewShows.Idle:
                    stage.Desktop = false;
                    stage.Handles = false;
                    gestureHandles = false;
                    stage.Recording = null;
                    stage.Track = MotionTracks.Idle;
                    stage.TrackTime = 0f;
                    stage.ResetDrive();
                    break;
                case PreviewShows.Locomotion:
                    stage.Handles = false;
                    gestureHandles = false;
                    stage.Desktop = true;
                    if (stage.Track == MotionTracks.Idle) stage.Track = 0;
                    break;
                case PreviewShows.Posing:
                    // A headset player posed by hand: drag the dots, FlexaBody solves the body.
                    stage.Desktop = false;
                    stage.Recording = null;
                    gestureHandles = false;
                    if (!stage.Handles)
                    {
                        stage.Handles = true;
                        stage.ResetHandles();
                    }
                    stage.ResetDrive();
                    break;
                case PreviewShows.Hands:
                    stage.Handles = false;
                    gestureHandles = false;
                    stage.Desktop = true;
                    stage.FocusHands = true;
                    stage.ShowGestureArms = true;
                    stage.Yaw = stage.Spin + 180f;
                    cycledGesture = -1;
                    NextGesture();
                    break;
            }
        }

        /// <summary>The steps whose preview is the player (FlexaBody, locomotion, gestures); the others show the avatar standing.</summary>
        bool PlayerStep => step == Step.Move;

        /// <summary>The step the preview was last set up for.</summary>
        Step? previewStep;

        /// <summary>
        /// The preview for the open step. Setup: the avatar alone in its T-pose. Jiggle: a relaxed A-pose that dragging spins,
        /// so the jiggle swings. Moves and Face: the player, as picked under the preview.
        /// </summary>
        void ApplyStepPreview()
        {
            if (stage == null) return;
            previewStep = step;
            stage.FocusFace = step == Step.Face;
            // A step's preview options don't carry over to steps without them.
            if (step != Step.Move && stage.HideHead) stage.HideHead = false;
            if (step != Step.Check && step != Step.Jiggle && step != Step.Move) stage.ShowBones = false;
            if (step != Step.Optimize && stage.ForcedLod != -1) stage.ForcedLod = -1;
            if (step == Step.Optimize && !previewRemote) stage.ForcedLod = 0;
            if (step != Step.Optimize && stage.Zoom > 3f) stage.Zoom = 1f;
            // Talking and eyes are tried on the Face step only.
            if (step != Step.Face)
            {
                stage.Talk = stage.Eyes = false;
                stage.Viseme = -1;
            }
            if (PlayerStep)
            {
                stage.TPose = false;
                ShowPreview(previewShows);
                return;
            }
            cycleGestures = false;
            gestureHandles = false;
            stage.FocusHands = false;
            stage.ShowGestureArms = false;
            stage.Gesture[0] = stage.Gesture[1] = -1;
            stage.Handles = false;
            stage.Desktop = false;
            stage.Recording = null;
            stage.Mode = AvatarPreviewStage.PreviewMode.Animation;
            stage.Stop();
            stage.TPose = step == Step.Check;
            stage.RelaxAtRest = true;
            stage.Spin = 0f;
            stage.Yaw = 180f;
            stage.Pitch = 8f;
        }

        /// <summary>In the hand gestures preview: the next gesture on both hands.</summary>
        void NextGesture()
        {
            if (!cycleGestures || stage == null || !stage.HasGestures || Showing != PreviewShows.Hands) return;
            var names = AppOnlyPreview.GestureNames;
            if (names.Length == 0) return;
            cycledGesture = (cycledGesture + 1) % names.Length;
            if (names[cycledGesture] == "Neutral" && names.Length > 1) cycledGesture = (cycledGesture + 1) % names.Length;
            stage.Gesture[0] = stage.Gesture[1] = cycledGesture;
            view?.MarkDirtyRepaint();
            // The gesture buttons above the preview light up the one on show.
            BuildPreviewControls(readClips: false);
        }

        /// <summary>The play / pause icon under the avatar: shown when there is something to animate.</summary>
        void BuildTransport()
        {
            if (play == null) return;
            bool shown = stage != null && source != null && !RigBlocked && PlayerStep;
            play.style.display = shown ? DisplayStyle.Flex : DisplayStyle.None;
            if (!shown) return;
            play.style.backgroundImage = new StyleBackground((Texture2D)EditorGUIUtility.IconContent(stage.Playing ? "PauseButton" : "PlayButton").image);
            play.tooltip = stage.Playing ? "Pause" : "Animate";
        }

        void TogglePlay()
        {
            if (stage.Mode == AvatarPreviewStage.PreviewMode.Animation && stage.Clip == null)
            {
                if (ownClip != null) stage.Play(ownClip, true);
                else PlayBuiltIn(true);
            }
            else
            {
                stage.Playing = !stage.Playing;
                // Paused: the relaxed pose, not the frozen frame.
                stage.ShowFrame = false;
            }
            BuildTransport();
        }

        /// <summary>The emoji for an app gesture name; null when there's none.</summary>
        static string GestureIcon(string gesture) => gesture switch
        {
            "Neutral" => "🤚",     // raised back of hand
            "Ok Sign" => "👌",
            "Victory" => "✌",
            "Rock N Roll" => "🤘",
            "Hand Gun" => "👉",     // finger gun
            "Pointing" => "👆",     // ☝ has no colour glyph in Noto
            "Thumbs Up" => "👍",
            "Clench" => "✊",
            "Heart" => "🫶",       // heart hands
            "Flat" => "✋",
            _ => null,
        };

        /// <summary>
        /// Where a player holds each hand to show a gesture (x to the hand's side, y from the eyes, z ahead; turn in degrees),
        /// for the right hand: the left is mirrored. Static so a review can tune it live.
        /// </summary>
        static readonly Dictionary<string, (Vector3 at, Vector3 euler)> GestureArms = new Dictionary<string, (Vector3, Vector3)>
        {
            // Hands up at the sides of the head, wider than the shoulders, elbows down, palm out.
            ["Victory"] = (new Vector3(0.32f, -0.14f, 0.12f), new Vector3(-80f, 0f, 0f)),
            ["Ok Sign"] = (new Vector3(0.2f, -0.08f, 0.25f), new Vector3(-70f, 0f, 0f)),
            // Up over the head.
            ["Rock N Roll"] = (new Vector3(0.25f, 0.25f, 0.12f), new Vector3(-85f, 0f, 0f)),
            // Arm out ahead.
            ["Pointing"] = (new Vector3(0.18f, -0.22f, 0.55f), Vector3.zero),
            ["Hand Gun"] = (new Vector3(0.18f, -0.22f, 0.55f), Vector3.zero),
            ["Flat"] = (new Vector3(0.18f, -0.25f, 0.5f), new Vector3(-80f, 0f, 0f)),
            // In front of the chest.
            ["Thumbs Up"] = (new Vector3(0.15f, -0.45f, 0.35f), Vector3.zero),
            ["Clench"] = (new Vector3(0.25f, -0.1f, 0.25f), new Vector3(-80f, 0f, -90f)),
            // Both hands together in front of the chest.
            // At face height, palms facing each other, knuckles tipped 33° in: the index tips and the thumb tips point at each
            // other and meet, the index fingers in a dip at the top, the thumbs at the point below.
            ["Heart"] = (new Vector3(0.137f, 0.02f, 0.48f), new Vector3(-54.1f, -63.8f, 68.3f)),
        };

        /// <summary>
        /// Where a player holds a hand to show <paramref name="gesture"/> (an app gesture name), in the play space with eyes at
        /// <paramref name="eye"/>; null for none (the hand stays where it is). <paramref name="side"/> 0 is left.
        /// </summary>
        internal static Pose? GesturePose(string gesture, int side, float eye)
        {
            (Vector3 at, Vector3 euler)? p = GestureArms.TryGetValue(gesture, out var arm) ? arm : null;
            if (p == null) return null;
            var (at, euler) = p.Value;
            if (side == 0)
            {
                at.x = -at.x;
                euler.y = -euler.y;
                euler.z = -euler.z;
            }
            return new Pose(new Vector3(at.x, eye + at.y, at.z), Quaternion.Euler(euler));
        }

        /// <summary>Puts the controllers where a player shows the gesture: the arms follow through FlexaBody.</summary>
        // The handles are on because a gesture posed the arms (not "Pose it yourself").
        bool gestureHandles;

        void PoseArmsFor(int gesture)
        {
            if (stage.Mode != AvatarPreviewStage.PreviewMode.VR || stage.Desktop) return;
            var names = AppOnlyPreview.GestureNames;
            if (gesture < 0 && gestureHandles)
            {
                // Off: the handles the gesture brought go, and the motion plays again.
                gestureHandles = false;
                stage.Handles = false;
                LoadRecording(Path.GetFullPath(DefaultRecording));
                return;
            }
            if (!stage.Handles)
            {
                gestureHandles = true;
                stage.Handles = true;
                stage.Recording = null;
                stage.ResetHandles();
            }
            var eye = AvatarPreviewStage.PlayerHeight * AvatarPreviewStage.EyeShare;
            MotionTracks.Evaluate(0, 0f, eye, out _, out var restLeft, out var restRight);
            for (int side = 0; side < 2; side++)
            {
                if ((side == 0 && handSide == 2) || (side == 1 && handSide == 1)) continue;
                var pose = gesture >= 0 && gesture < names.Length ? GesturePose(names[gesture], side, eye) : null;
                stage.HandlePoses[1 + side] = pose ?? (side == 0 ? restLeft : restRight);
            }
        }

        /// <summary>A bone name without its rig's prefix ("mixamorig:Hips" → "Hips").</summary>
        static string Short(string name) => name.Substring(name.LastIndexOf(':') + 1);

        void AddJiggle(GameObject prefab, List<JiggleSetup.BoneEntry> bones)
        {
            var picked = bones.FindIndex(b => !b.Jiggles && JiggleSetup.PathOf(b.Bone, prefab) == jiggleBone);
            if (picked < 0) picked = bones.FindIndex(b => !b.Jiggles && b.Suggested);
            if (picked < 0) picked = bones.FindIndex(b => !b.Jiggles);
            var entry = bones[picked];
            var path = JiggleSetup.PathOf(entry.Bone, prefab);
            jiggleBone = path;
            if (stiffnessFor != path || addStiffness < 0f)
            {
                // A new pick starts at the stiffness its kind suggests (hair, tail, ears, cloth, soft body).
                stiffnessFor = path;
                addStiffness = JiggleSetup.PresetFor(entry.Bone).Stiffness;
            }

            Help("Pick the first bone that should move, on the avatar or in the list: it and every bone below it jiggle. ★ looks like hair, a tail, ears or cloth.");
            var list = new ScrollView { style = { maxHeight = 260, marginBottom = 8, backgroundColor = ListBack, paddingTop = 4, paddingBottom = 4, paddingRight = 2 } };
            Round(list, 6);
            Transform group = null;
            VisualElement chosen = null;
            var adding = JiggleSetup.NewChain(entry.Bone, prefab);
            var inPick = new HashSet<Transform>(adding);
            for (int i = 0; i < bones.Count; i++)
            {
                var b = bones[i];
                if (b.Group != group || i == 0)
                {
                    group = b.Group;
                    var title = new Label((group == null || group == prefab.transform ? "AVATAR ROOT" : Short(group.name).ToUpperInvariant()))
                    { style = { color = Grey, fontSize = 9, unityFontStyleAndWeight = FontStyle.Bold, marginLeft = 8, marginTop = i == 0 ? 2 : 8, marginBottom = 2, letterSpacing = 1 } };
                    list.Add(title);
                }
                var bonePath = JiggleSetup.PathOf(b.Bone, prefab);
                var current = i == picked;
                var row = new VisualElement { style = { flexDirection = FlexDirection.Row, alignItems = Align.Center, height = 20, marginLeft = 4, marginRight = 4, paddingRight = 6 } };
                Round(row, 3);
                // Guide lines down the tree, one per level.
                for (int d = 0; d < b.Depth; d++)
                    row.Add(new VisualElement { style = { width = 12, height = 20, borderLeftWidth = 1, borderLeftColor = new Color(0.36f, 0.37f, 0.4f), marginLeft = d == 0 ? 10 : 0, flexShrink = 0 } });
                if (b.Depth == 0) row.Add(new VisualElement { style = { width = 10, flexShrink = 0 } });
                var dot = new VisualElement { style = { width = 7, height = 7, marginRight = 6, flexShrink = 0, backgroundColor = b.Jiggles ? Green : current || (!b.Jiggles && inPick.Contains(b.Bone)) ? Yellow : new Color(0.55f, 0.57f, 0.62f) } };
                Round(dot, 3.5f);
                row.Add(dot);
                row.Add(new Label(Short(b.Bone.name)) { style = { flexGrow = 1, flexShrink = 1, overflow = Overflow.Hidden, color = b.Jiggles ? Green : current ? Color.white : new Color(0.86f, 0.87f, 0.9f), unityFontStyleAndWeight = current ? FontStyle.Bold : FontStyle.Normal } });
                if (b.Suggested && !b.Jiggles) row.Add(new Label("★") { style = { color = Yellow, marginRight = 4 } });
                // What adding here would swing: its bones down to the end, stopping at chains that jiggle already.
                var swings = b.Jiggles ? 0 : bones.Count(o => !o.Jiggles && o.Bone.IsChildOf(b.Bone) && !bones.Any(j => j.Jiggles && o.Bone.IsChildOf(j.Bone)));
                row.Add(new Label(b.Jiggles ? "jiggles" : swings > 1 ? $"{swings} bones" : "1 bone") { style = { color = Grey, fontSize = 10 } });
                if (current) { row.style.backgroundColor = RowPicked; chosen = row; }
                else if (!b.Jiggles && inPick.Contains(b.Bone)) row.style.backgroundColor = new Color(0.3f, 0.28f, 0.16f);
                var hoverBack = row.style.backgroundColor;
                row.RegisterCallback<PointerEnterEvent>(_ =>
                {
                    stage.ListHoverPath = bonePath;
                    if (!current) row.style.backgroundColor = RowHover;
                });
                row.RegisterCallback<PointerLeaveEvent>(_ =>
                {
                    stage.ListHoverPath = null;
                    row.style.backgroundColor = hoverBack;
                });
                var jiggles = b.Jiggles;
                row.RegisterCallback<ClickEvent>(_ =>
                {
                    if (jiggles) jiggleEdit = bonePath;
                    else jiggleBone = bonePath;
                    Refresh();
                });
                list.Add(row);
            }
            page.Add(list);
            if (chosen != null) list.schedule.Execute(() => list.ScrollTo(chosen));

            stage.PickPaths = bones.Where(b => !b.Jiggles).Select(b => JiggleSetup.PathOf(b.Bone, prefab)).ToList();
            stage.HighlightPaths = adding.Select(b => JiggleSetup.PathOf(b, prefab)).ToList();

            var feel = StiffnessSlider("Soft ↔ Stiff", addStiffness, v => addStiffness = v, () => { });
            page.Add(feel);
            var count = Mathf.Max(1, adding.Count);
            previewAddAction = () =>
            {
                JiggleSetup.AddRig(prefab, path, addStiffness);
                jiggleEdit = path;
                jiggleBone = null;
                addStiffness = -1f;
                stage.Show(null);
                Refresh();
            };
            var label = count > 1 ? $"Add jiggle: {Short(entry.Bone.name)} and {count - 1} below" : $"Add jiggle: {Short(entry.Bone.name)}";
            if (previewAdd != null)
            {
                previewAdd.text = label;
                previewAdd.tooltip = "Pick a bone on the avatar, then add it and the bones below it as a jiggle chain";
            }
            var add = new Button(previewAddAction) { text = label, style = { marginTop = 6 } };
            Primary(add);
            page.Add(add);
            if (count == 1) Text("A bone alone swings on its own end, like a breast, belly or bum.");
        }
    }
}
