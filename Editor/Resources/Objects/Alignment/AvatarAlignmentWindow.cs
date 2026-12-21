using System;
using System.Collections.Generic;
using System.Linq;
using BS.SDKEditor.Setup;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UIElements;

namespace BS.SDKEditor.Objects
{
    /// <summary>
    /// The Builder's Align, for one avatar prefab: the stage in the Scene view (<see cref="AvatarAlignmentStage"/>) with the robot
    /// as a ghost in a T-pose and a copy of the avatar over it, and this panel beside it. Auto Align turns the copy's arms, hands,
    /// fingers, legs and feet to the robot's (<see cref="AvatarAlignment"/>); a bone picked here or by its dot in the Scene view
    /// turns with the Scene view's rotate tool, with Undo; Mirror turns the same bone on the other side the mirrored way; Reset
    /// goes back to the prefab's own pose. Save keeps the pose in the Builder's setup for the prefab
    /// (<see cref="BSContentSetup.SetFit"/>), and the build puts it on the avatar's copy (<see cref="BSAvatarFit"/>). The prefab
    /// is never changed. Closing it (or the stage) goes back to the scenes that were open, asking first about a pose not saved.
    /// </summary>
    internal sealed class AvatarAlignmentWindow : EditorWindow
    {
        const string BuilderStyleSheetPath = PackageManagerUtility.PACKAGE_DIRECTORY_PATH + "/Editor/Resources/Builder/BuilderWindow.uss";
        const string StyleSheetPath = PackageManagerUtility.PACKAGE_DIRECTORY_PATH + "/Editor/Resources/Objects/ObjectsWindow.uss";
        // Set while this editor session has the view open: a window brought back by a restart has nothing to go back to.
        const string SessionKey = "BS.SDKEditor.AvatarAlignment.Open";

        static readonly Color DotColour = new Color(1f, 1f, 1f, 0.9f);
        static readonly Color TurnedColour = new Color(0.35f, 0.63f, 0.91f, 1f);
        static readonly Color SelectedColour = new Color(0.84f, 0.26f, 0.49f, 1f);
        static readonly Color LineColour = new Color(1f, 1f, 1f, 0.45f);

        /// <summary>The bones listed, grouped as a person would look for them.</summary>
        static readonly (string Name, (HumanBodyBones Bone, string Label)[] Bones)[] Groups =
        {
            ("Torso and head", new[]
            {
                (HumanBodyBones.Hips, "Hips"), (HumanBodyBones.Spine, "Spine"), (HumanBodyBones.Chest, "Chest"),
                (HumanBodyBones.UpperChest, "Upper chest"), (HumanBodyBones.Neck, "Neck"), (HumanBodyBones.Head, "Head"),
            }),
            ("Left arm", Arm(true)), ("Left hand", Hand(true)),
            ("Right arm", Arm(false)), ("Right hand", Hand(false)),
            ("Left leg", Leg(true)), ("Left foot", Foot(true)),
            ("Right leg", Leg(false)), ("Right foot", Foot(false)),
        };

        static (HumanBodyBones, string)[] Arm(bool left) => new[]
        {
            (Side(left, "Shoulder"), "Shoulder"), (Side(left, "UpperArm"), "Upper arm"), (Side(left, "LowerArm"), "Forearm"), (Side(left, "Hand"), "Hand"),
        };

        static (HumanBodyBones, string)[] Hand(bool left)
        {
            var bones = new List<(HumanBodyBones, string)>();
            foreach (var finger in new[] { "Thumb", "Index", "Middle", "Ring", "Little" })
            {
                bones.Add((Side(left, finger + "Proximal"), finger + " 1"));
                bones.Add((Side(left, finger + "Intermediate"), finger + " 2"));
                bones.Add((Side(left, finger + "Distal"), finger + " 3"));
            }
            return bones.ToArray();
        }

        static (HumanBodyBones, string)[] Leg(bool left) => new[] { (Side(left, "UpperLeg"), "Upper leg"), (Side(left, "LowerLeg"), "Lower leg") };

        static (HumanBodyBones, string)[] Foot(bool left) => new[] { (Side(left, "Foot"), "Foot"), (Side(left, "Toes"), "Toes") };

        static HumanBodyBones Side(bool left, string part) => (HumanBodyBones)Enum.Parse(typeof(HumanBodyBones), (left ? "Left" : "Right") + part);

        static IEnumerable<HumanBodyBones> Listed => Groups.SelectMany(group => group.Bones.Select(entry => entry.Bone));

        static string LabelOf(HumanBodyBones bone)
        {
            foreach (var group in Groups)
            {
                foreach (var (listed, label) in group.Bones)
                {
                    if (listed != bone) continue;
                    var side = bone.ToString().StartsWith("Left", StringComparison.Ordinal) ? "Left " : bone.ToString().StartsWith("Right", StringComparison.Ordinal) ? "Right " : "";
                    return side + (side.Length > 0 ? label.ToLowerInvariant() : label);
                }
            }
            return bone.ToString();
        }

        // Kept through script reloads: the view is made again from them.
        [SerializeField] GameObject _prefab;
        [SerializeField] BSContentSetup _setup;
        [SerializeField] List<BSContentSetup.FitBone> _working = new List<BSContentSetup.FitBone>();
        [SerializeField] bool _hasWorking;
        [SerializeField] bool _dirty;
        [SerializeField] bool _mirror = true;
        [SerializeField] bool _showRobot = true;
        [SerializeField] string _status = "";
        [SerializeField] bool _statusIsError;

        [NonSerialized] AvatarAlignmentStage _stage;
        /// <summary>Each bone's local rotation when last looked at: a difference is a turn someone made.</summary>
        [NonSerialized] Quaternion[] _last;
        /// <summary>Closing the stage on purpose (to open another, or with the window): no questions.</summary>
        [NonSerialized] bool _leaving;
        static bool s_quitting;

        VisualElement _content, _groups;
        Label _title, _summary, _statusLabel, _selectedLabel;
        Button _autoAlign, _reset, _save, _resetBone;
        Toggle _mirrorToggle, _robotToggle;
        readonly Dictionary<HumanBodyBones, Button> _boneButtons = new Dictionary<HumanBodyBones, Button>();
        /// <summary>The copy's listed bones, by their transforms.</summary>
        readonly Dictionary<Transform, HumanBodyBones> _listed = new Dictionary<Transform, HumanBodyBones>();

        bool Ready => _stage != null && _stage.IsReady && StageUtility.GetCurrentStage() == _stage;

        // ------------------------------------------------------------------------------------------------------- opening

        /// <summary>Opens Align for <paramref name="prefab"/>, saving into <paramref name="setup"/> (the Builder's setup that holds it).</summary>
        internal static void Open(GameObject prefab, BSContentSetup setup)
        {
            if (prefab == null || setup == null) return;
            var inspector = Type.GetType("UnityEditor.InspectorWindow,UnityEditor");
            var window = inspector != null ? GetWindow<AvatarAlignmentWindow>("Align Avatar", true, inspector) : GetWindow<AvatarAlignmentWindow>("Align Avatar", true);
            window.minSize = new Vector2(320f, 360f);
            // Already open for it: as it is.
            if (window._prefab == prefab && window.Ready) return;
            if (window._prefab != null && window._dirty && window.Ready && !window.AskToSave()) return;
            window.Begin(prefab, setup);
        }

        void Begin(GameObject prefab, BSContentSetup setup)
        {
            _prefab = prefab;
            _setup = setup;
            _dirty = false;
            _hasWorking = false;
            _working = new List<BSContentSetup.FitBone>();
            var fit = setup.FitFor(prefab);
            SetStatus(fit == null ? "Auto-aligned. Check the fingers and feet; Save keeps any change."
                : AvatarFits.IsOutOfDate(fit, prefab) ? "This is the saved alignment, but the model's pose has changed since it was saved. Check it, or Reset and Auto Align again."
                : "This is the saved alignment.", fit != null && AvatarFits.IsOutOfDate(fit, prefab));
            SessionState.SetBool(SessionKey, true);
            OpenStage(fit?.bones ?? AvatarFits.Auto(prefab));
        }

        void OpenStage(IEnumerable<BSContentSetup.FitBone> pose)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                SetStatus("Stop Play mode to align an avatar.", true);
                return;
            }
            Leave();
            var stage = AvatarAlignmentStage.Create(_prefab, pose);
            _stage = stage;
            _last = null;
            StageUtility.GoToStage(stage, true);
            if (StageUtility.GetCurrentStage() != stage)
            {
                _stage = null;
                SetStatus("The alignment view couldn't open.", true);
            }
            else if (stage.Problem != null)
            {
                SetStatus(stage.Problem, true);
            }
            BuildGroups();
            Refresh();
        }

        /// <summary>Back to the scenes that were open, from any alignment stage, without asking.</summary>
        void Leave()
        {
            if (!(StageUtility.GetCurrentStage() is AvatarAlignmentStage)) return;
            _leaving = true;
            try
            {
                StageUtility.GoToMainStage();
            }
            finally
            {
                _leaving = false;
            }
        }

        // ------------------------------------------------------------------------------------------------------ lifetime

        void OnEnable()
        {
            AvatarAlignmentStage.Closing += OnStageClosing;
            EditorApplication.update += Poll;
            EditorApplication.quitting += OnQuitting;
            SceneView.duringSceneGui += OnSceneGUI;
            Undo.undoRedoPerformed += OnUndoRedo;
            Selection.selectionChanged += OnSelectionChanged;
            if (_prefab == null) return;
            if (!SessionState.GetBool(SessionKey, false))
            {
                // Brought back by a restart: there is no view to go back to.
                _prefab = null;
                EditorApplication.delayCall += () =>
                {
                    if (this != null) Close();
                };
                return;
            }
            // After a script reload: the stage went with the old scripts, so it is made again, as it was.
            EditorApplication.delayCall += Resume;
        }

        void OnDisable()
        {
            AvatarAlignmentStage.Closing -= OnStageClosing;
            EditorApplication.update -= Poll;
            EditorApplication.quitting -= OnQuitting;
            SceneView.duringSceneGui -= OnSceneGUI;
            Undo.undoRedoPerformed -= OnUndoRedo;
            Selection.selectionChanged -= OnSelectionChanged;
        }

        static void OnQuitting() => s_quitting = true;

        void Resume()
        {
            if (this == null || _prefab == null || Ready) return;
            if (_setup == null) _setup = BSContentSetup.Find(_prefab);
            if (StageUtility.GetCurrentStage() is AvatarAlignmentStage current && current.IsReady && current.Prefab == _prefab)
            {
                // The stage outlived the reload.
                _stage = current;
                _last = null;
                BuildGroups();
                Refresh();
                return;
            }
            OpenStage(_hasWorking ? _working : _setup != null ? _setup.FitFor(_prefab)?.bones : null);
        }

        void OnDestroy()
        {
            SessionState.EraseBool(SessionKey);
            if (s_quitting || _stage == null || StageUtility.GetCurrentStage() != _stage) return;
            if (_dirty && _stage.IsReady && EditorUtility.DisplayDialog("Save the alignment?",
                    $"You haven't saved how \"{_prefab.name}\" lines up with the robot.", "Save", "Don't save"))
                Save();
            _stage = null;
            Leave();
        }

        /// <summary>The stage is closing (its breadcrumb, another scene or prefab opened, Play mode): this goes with it.</summary>
        void OnStageClosing(AvatarAlignmentStage stage)
        {
            if (stage != _stage) return;
            if (!_leaving && _dirty && stage.IsReady && _prefab != null && EditorUtility.DisplayDialog("Save the alignment?",
                    $"You haven't saved how \"{_prefab.name}\" lines up with the robot.", "Save", "Don't save"))
                Save();
            _stage = null;
            if (_leaving) return;
            _prefab = null;
            _dirty = false;
            EditorApplication.delayCall += () =>
            {
                if (this != null) Close();
            };
        }

        /// <summary>True to go on (saved, or the creator chose not to), false to stay.</summary>
        bool AskToSave()
        {
            var answer = EditorUtility.DisplayDialogComplex("Save the alignment?", $"You haven't saved how \"{_prefab.name}\" lines up with the robot.",
                "Save", "Cancel", "Don't save");
            if (answer == 1) return false;
            if (answer == 0) Save();
            return true;
        }

        // --------------------------------------------------------------------------------------------------------- panel

        void CreateGUI()
        {
            var root = rootVisualElement;
            foreach (var path in new[] { BuilderStyleSheetPath, SdkSetupWindow.ChecklistStyleSheetPath, StyleSheetPath })
            {
                var styles = AssetDatabase.LoadAssetAtPath<StyleSheet>(path);
                if (styles != null) root.styleSheets.Add(styles);
            }
            root.AddToClassList("builder");
            root.AddToClassList(EditorGUIUtility.isProSkin ? "builder--dark" : "builder--light");

            var scroll = new ScrollView(ScrollViewMode.Vertical) { horizontalScrollerVisibility = ScrollerVisibility.Hidden };
            scroll.AddToClassList("builder__scroll");
            root.Add(scroll);
            _content = Element("builder__content", scroll);
            _content.AddToClassList("align");

            var heading = Element("checklist__heading", _content);
            _title = Text("", "checklist__title", heading);
            _summary = Text("The ghost is the robot in a T-pose. Auto Align turns your avatar's arms, hands, fingers, legs and feet to match it. " +
                            "Then pick a bone, here or by its dot in the Scene view, and turn it with the rotate tool (E) to fix what is left: " +
                            "the fingers and feet especially. FlexaBody wears your avatar in the pose you save.", "checklist__summary", _content);

            var buttons = Element("objects__build-row", _content);
            _autoAlign = new Button(AutoAlign) { text = "Auto Align", tooltip = "Turns the arms, hands, fingers, legs and feet to point the robot's way." };
            _autoAlign.AddToClassList("builder__primary-button");
            _autoAlign.AddToClassList("align__primary");
            buttons.Add(_autoAlign);
            _reset = SmallButton("Reset", ResetAll, buttons, "Back to the prefab's own pose.");
            Element("checklist__spacer", buttons);
            _save = SmallButton("Save", Save, buttons, "Keeps this pose for the avatar. The prefab doesn't change.");
            SmallButton("Close", Close, buttons, "Back to your scene.");

            var options = Element("align__options", _content);
            _mirrorToggle = new Toggle("Mirror left and right") { value = _mirror, tooltip = "Turning a bone on one side turns the same bone on the other side the mirrored way." };
            _mirrorToggle.AddToClassList("align__toggle");
            _mirrorToggle.RegisterValueChangedCallback(e =>
            {
                if (e.target == _mirrorToggle) _mirror = e.newValue;
            });
            options.Add(_mirrorToggle);
            _robotToggle = new Toggle("Show the robot") { value = _showRobot };
            _robotToggle.AddToClassList("align__toggle");
            _robotToggle.RegisterValueChangedCallback(e =>
            {
                if (e.target != _robotToggle) return;
                _showRobot = e.newValue;
                if (_stage != null && _stage.Robot != null) _stage.Robot.SetActive(_showRobot);
            });
            options.Add(_robotToggle);

            _statusLabel = Text("", "objects__result", _content);

            var selected = Element("align__selected", _content);
            _selectedLabel = Text("", "builder__value", selected);
            _selectedLabel.AddToClassList("align__selected-name");
            _resetBone = SmallButton("Reset bone", ResetSelected, selected, "Back to the prefab's own turn for this bone.");

            _groups = Element("align__groups", _content);
            Text("Undo and Redo work as usual. Your prefab never changes: the pose is kept in the Builder's setup beside it.", "checklist__hint", _content);

            BuildGroups();
            Refresh();
        }

        void BuildGroups()
        {
            _listed.Clear();
            var bones = _stage != null && _stage.IsReady ? _stage.Bones : null;
            if (bones != null)
            {
                foreach (var bone in Listed)
                {
                    var transform = bones[(int)bone];
                    if (transform != null && transform != _stage.Avatar.transform && !_listed.ContainsKey(transform)) _listed.Add(transform, bone);
                }
            }
            if (_groups == null) return;
            _groups.Clear();
            _boneButtons.Clear();
            foreach (var (name, entries) in Groups)
            {
                var present = entries.Where(entry => bones != null && bones[(int)entry.Bone] is Transform transform && _listed.ContainsKey(transform)).ToList();
                if (present.Count == 0) continue;
                var group = Element("align__group", _groups);
                Text(name, "align__group-title", group);
                var list = Element("align__bones", group);
                foreach (var (bone, label) in present)
                {
                    var button = new Button(() => Select(bone)) { text = label, tooltip = bone.ToString() };
                    button.AddToClassList("align__bone");
                    list.Add(button);
                    _boneButtons[bone] = button;
                }
            }
        }

        void Refresh()
        {
            if (_content == null) return;
            _title.text = _prefab != null ? "Align " + _prefab.name : "Align";
            var ready = Ready;
            _autoAlign.SetEnabled(ready && _stage.RobotAims != null);
            _reset.SetEnabled(ready);
            _save.SetEnabled(ready);
            _mirrorToggle.SetValueWithoutNotify(_mirror);
            _robotToggle.SetValueWithoutNotify(_showRobot);
            _statusLabel.text = _status ?? "";
            _statusLabel.EnableInClassList("alt-negative", _statusIsError);
            Show(_statusLabel, !string.IsNullOrEmpty(_status));

            var selected = SelectedBone();
            _selectedLabel.text = selected.HasValue ? "Selected: " + LabelOf(selected.Value) : "No bone selected.";
            _resetBone.SetEnabled(ready && selected.HasValue);
            foreach (var pair in _boneButtons)
            {
                pair.Value.EnableInClassList("align__bone--selected", selected == pair.Key);
                pair.Value.EnableInClassList("align__bone--turned", ready && IsTurned(pair.Key));
                pair.Value.SetEnabled(ready);
            }
        }

        void SetStatus(string text, bool isError)
        {
            _status = text ?? "";
            _statusIsError = isError;
            Refresh();
        }

        bool IsTurned(HumanBodyBones bone)
        {
            var index = (int)bone;
            var transform = _stage.Bones[index];
            var before = _stage.ImportPose[index];
            return transform != null && before.HasValue && AvatarFits.Degrees(transform.localRotation, before.Value) >= AvatarFits.Unturned;
        }

        // ------------------------------------------------------------------------------------------------------ actions

        void AutoAlign()
        {
            if (!Ready || _stage.RobotAims == null) return;
            Undo.RecordObjects(BoneTransforms(), "Auto Align");
            AvatarAlignment.Align(_stage.Avatar.transform, _stage.Bones, _stage.RobotAims);
            Changed();
            SetStatus("Lined up with the robot. Check the fingers and feet, then Save.", false);
        }

        void ResetAll()
        {
            if (!Ready) return;
            Undo.RecordObjects(BoneTransforms(), "Reset alignment");
            for (var i = 0; i < _stage.Bones.Length; i++)
            {
                if (_stage.Bones[i] != null && _stage.ImportPose[i].HasValue) _stage.Bones[i].localRotation = _stage.ImportPose[i].Value;
            }
            Changed();
            SetStatus("Back to the prefab's own pose.", false);
        }

        void ResetSelected()
        {
            var selected = SelectedBone();
            if (!Ready || !selected.HasValue) return;
            var index = (int)selected.Value;
            if (!_stage.ImportPose[index].HasValue) return;
            Undo.RecordObject(_stage.Bones[index], "Reset bone");
            _stage.Bones[index].localRotation = _stage.ImportPose[index].Value;
            Changed();
        }

        void Save()
        {
            if (_stage == null || !_stage.IsReady || _prefab == null) return;
            if (_setup == null) _setup = BSContentSetup.Find(_prefab);
            if (_setup == null)
            {
                SetStatus("The Builder's setup for this avatar is gone, so the alignment can't be kept. Pick the avatar in the Builder's Avatars tab and press Align again.", true);
                return;
            }
            var fit = AvatarFits.Capture(_stage.Avatar.transform, _stage.Bones, _stage.ImportPose);
            Undo.RecordObject(_setup, "Save alignment");
            _setup.SetFit(_prefab, fit);
            EditorUtility.SetDirty(_setup);
            AssetDatabase.SaveAssetIfDirty(_setup);
            _dirty = false;
            SetStatus(fit.Count == 0 ? "Saved. The avatar's own pose already fits, so it is worn as it is." : "Saved. The avatar is worn in this pose from its next build.", false);
        }

        void Changed()
        {
            _dirty = true;
            Remember();
            KeepWorking();
            Refresh();
            SceneView.RepaintAll();
        }

        Transform[] BoneTransforms() => _stage.Bones.Where(bone => bone != null && bone != _stage.Avatar.transform).Distinct().ToArray();

        // ---------------------------------------------------------------------------------------------------- selection

        HumanBodyBones? SelectedBone()
        {
            if (!Ready) return null;
            var active = Selection.activeTransform;
            return active != null && _listed.TryGetValue(active, out var bone) ? bone : (HumanBodyBones?)null;
        }

        void Select(HumanBodyBones bone)
        {
            if (!Ready) return;
            var transform = _stage.Bones[(int)bone];
            if (transform == null) return;
            Selection.activeTransform = transform;
            if (Tools.current != Tool.Rotate && Tools.current != Tool.Transform) Tools.current = Tool.Rotate;
            SceneView.RepaintAll();
            Refresh();
        }

        void OnSelectionChanged() => Refresh();

        // ------------------------------------------------------------------------------------------- watching the bones

        void Remember()
        {
            if (!Ready)
            {
                _last = null;
                return;
            }
            var bones = _stage.Bones;
            if (_last == null || _last.Length != bones.Length) _last = new Quaternion[bones.Length];
            for (var i = 0; i < bones.Length; i++)
            {
                if (bones[i] != null) _last[i] = bones[i].localRotation;
            }
        }

        void KeepWorking()
        {
            if (!Ready) return;
            _working = AvatarFits.Capture(_stage.Avatar.transform, _stage.Bones, _stage.ImportPose);
            _hasWorking = true;
        }

        /// <summary>Undo or Redo puts both sides back together: what it changed is taken as it is, never mirrored again.</summary>
        void OnUndoRedo()
        {
            if (!Ready || _last == null) return;
            var bones = _stage.Bones;
            for (var i = 0; i < bones.Length; i++)
            {
                if (bones[i] == null || bones[i].localRotation.Equals(_last[i])) continue;
                _dirty = true;
                KeepWorking();
                break;
            }
            Remember();
            Refresh();
            SceneView.RepaintAll();
        }

        /// <summary>
        /// Notices a bone turned outside this panel (the rotate tool, the Inspector, Undo): the pose is then not saved, and with
        /// Mirror on, a turn of one bone with a twin on the other side turns the twin the mirrored way, in the same Undo step.
        /// </summary>
        void Poll()
        {
            if (!Ready) return;
            if (_stage.Robot != null && _stage.Robot.activeSelf != _showRobot) _stage.Robot.SetActive(_showRobot);
            var bones = _stage.Bones;
            if (_last == null)
            {
                Remember();
                return;
            }
            var changed = -1;
            var count = 0;
            for (var i = 0; i < bones.Length; i++)
            {
                if (bones[i] == null || bones[i].localRotation.Equals(_last[i])) continue;
                changed = i;
                count++;
            }
            if (count == 0) return;
            if (_mirror && count == 1 && AvatarAlignment.TryOpposite((HumanBodyBones)changed, out var opposite) && bones[(int)opposite] != null)
            {
                Mirror(changed, (int)opposite);
            }
            _dirty = true;
            Remember();
            KeepWorking();
            Refresh();
        }

        /// <summary>The turn just given to bone <paramref name="from"/>, mirrored left for right about the avatar, given to <paramref name="to"/>.</summary>
        void Mirror(int from, int to)
        {
            var bones = _stage.Bones;
            var root = _stage.Avatar.transform.rotation;
            var parent = bones[from].parent != null ? bones[from].parent.rotation : Quaternion.identity;
            var before = parent * _last[from];
            var turn = Quaternion.Inverse(root) * bones[from].rotation * Quaternion.Inverse(before) * root;
            Undo.RecordObject(bones[to], "Mirror");
            bones[to].rotation = root * AvatarAlignment.Mirrored(turn) * Quaternion.Inverse(root) * bones[to].rotation;
        }

        // ------------------------------------------------------------------------------------------------- scene view

        /// <summary>A dot on each bone to pick it, and lines along the skeleton; turned bones blue, the picked one pink.</summary>
        void OnSceneGUI(SceneView view)
        {
            if (!Ready || Event.current == null || _listed.Count == 0) return;
            var before = Handles.zTest;
            var colour = Handles.color;
            Handles.zTest = CompareFunction.Always;
            try
            {
                Handles.color = LineColour;
                foreach (var transform in _listed.Keys)
                {
                    var parent = ListedParent(transform);
                    if (parent != null) Handles.DrawLine(parent.position, transform.position);
                }
                var selected = SelectedBone();
                foreach (var pair in _listed)
                {
                    var transform = pair.Key;
                    var bone = pair.Value;
                    if (transform == null) continue;
                    var position = transform.position;
                    var size = HandleUtility.GetHandleSize(position) * 0.05f;
                    Handles.color = selected == bone ? SelectedColour : IsTurned(bone) ? TurnedColour : DotColour;
                    if (Handles.Button(position, view.rotation, size, size * 1.5f, Handles.SphereHandleCap)) Select(bone);
                }
            }
            finally
            {
                Handles.zTest = before;
                Handles.color = colour;
            }
        }

        /// <summary>The nearest listed bone above <paramref name="transform"/>, for the skeleton's lines.</summary>
        Transform ListedParent(Transform transform)
        {
            if (transform == null) return null;
            for (var parent = transform.parent; parent != null && parent != _stage.Avatar.transform; parent = parent.parent)
            {
                if (_listed.ContainsKey(parent)) return parent;
            }
            return null;
        }

        // ------------------------------------------------------------------------------------------------------ helpers

        static void Show(VisualElement element, bool show) => element.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;

        static VisualElement Element(string className, VisualElement parent)
        {
            var element = new VisualElement();
            element.AddToClassList(className);
            parent.Add(element);
            return element;
        }

        static Label Text(string text, string className, VisualElement parent)
        {
            var label = new Label(text);
            label.AddToClassList(className);
            parent.Add(label);
            return label;
        }

        static Button SmallButton(string text, Action clicked, VisualElement parent, string tooltip)
        {
            var button = new Button(clicked) { text = text, tooltip = tooltip };
            button.AddToClassList("builder__small-button");
            button.AddToClassList("objects__small-button");
            parent.Add(button);
            return button;
        }
    }
}
