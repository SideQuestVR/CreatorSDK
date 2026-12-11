using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UIElements;

namespace BS.AvatarCreator
{
    /// <summary>
    /// The Face tab: how the mouth shows speech (<see cref="BSAvatarFace"/> on the saved prefab). Find fills it from the
    /// VRChat descriptor, the VRM, Oculus or ARKit shape names, a mouth-open shape or the jaw bone; each way can be set by hand:
    /// blendshapes per viseme, a jaw that opens, bone poses per viseme, or a mouth atlas.
    /// </summary>
    public sealed partial class AvatarCreatorView
    {
        sealed class FaceDraft
        {
            public string Mouth;
            public List<BSAvatarFace.Shape> Shapes = new List<BSAvatarFace.Shape>();
            public string Jaw;
            public float JawOpen;
            public Vector3 JawAxis = Vector3.right;
            public List<string> Bones = new List<string>();
            public List<BSAvatarFace.BonePose> Poses = new List<BSAvatarFace.BonePose>();
            public bool[] Captured = new bool[BSAvatarFace.VisemeCount];
            public string Sprite;
            public int SpriteMaterial;
            public string SpriteProperty = "_BaseMap";
            public int Columns = 4, Rows = 4;
            public int[] Cells = Enumerable.Range(0, BSAvatarFace.VisemeCount).ToArray();

            public bool Empty => Shapes.Count == 0 && Jaw == null && Bones.Count == 0 && Sprite == null;
        }

        FaceDraft faceDraft;
        GameObject faceDraftOf;
        string faceFound;
        int captureViseme;

        static string PathIn(Component c, Transform root) => c == null ? null : AnimationUtility.CalculateTransformPath(c.transform, root);

        FaceDraft ReadFace(GameObject prefab)
        {
            var draft = new FaceDraft();
            if (prefab == null || !prefab.TryGetComponent<BSAvatarFace>(out var f)) return draft;
            var root = prefab.transform;
            draft.Mouth = PathIn(f.mouth, root);
            if (draft.Mouth != null) draft.Shapes = (f.shapes ?? Array.Empty<BSAvatarFace.Shape>()).ToList();
            draft.Jaw = PathIn(f.jaw, root);
            draft.JawOpen = f.jawOpen;
            draft.JawAxis = f.jawAxis;
            if (f.bones != null && f.bones.Length > 0 && f.poses != null && f.poses.Length == f.bones.Length * BSAvatarFace.VisemeCount)
            {
                draft.Bones = f.bones.Select(b => PathIn(b, root)).ToList();
                draft.Poses = f.poses.ToList();
                for (int v = 0; v < BSAvatarFace.VisemeCount; v++) draft.Captured[v] = true;
            }
            draft.Sprite = PathIn(f.sprite, root);
            draft.SpriteMaterial = f.spriteMaterial;
            draft.SpriteProperty = string.IsNullOrEmpty(f.spriteProperty) ? "_BaseMap" : f.spriteProperty;
            draft.Columns = f.columns;
            draft.Rows = f.rows;
            if (f.cells != null && f.cells.Length >= BSAvatarFace.VisemeCount) draft.Cells = f.cells.Take(BSAvatarFace.VisemeCount).ToArray();
            return draft;
        }

        /// <summary>Fills the draft from <see cref="FaceSetup.Find"/>, keeping bone poses and the atlas.</summary>
        void FindFace(GameObject prefab)
        {
            var found = FaceSetup.Find(prefab, source);
            var root = prefab.transform;
            faceDraft.Mouth = PathIn(found.Mouth, root);
            faceDraft.Shapes = found.Mouth != null ? found.Shapes : new List<BSAvatarFace.Shape>();
            faceDraft.Jaw = PathIn(found.Jaw, root);
            faceDraft.JawOpen = found.Jaw != null ? found.JawOpen : 0f;
            faceDraft.JawAxis = found.JawAxis;
            faceFound = found.Kind == FaceSetup.Kind.None
                ? "No viseme, ARKit or mouth-open shapes and no jaw bone found: set up bone poses or a mouth atlas below."
                : found.From;
            SaveFace(prefab);
        }

        string FaceState(GameObject prefab)
        {
            if (prefab == null) return "save first";
            if (!prefab.TryGetComponent<BSAvatarFace>(out var f) || !f.HasMouth) return null;
            var ways = new List<string>();
            if (f.mouth != null && f.shapes != null && f.shapes.Length > 0) ways.Add($"{f.shapes.Select(s => s.viseme).Distinct().Count()} visemes");
            if (f.jaw != null && f.jawOpen > 0f) ways.Add("jaw");
            if (f.bones != null && f.bones.Length > 0) ways.Add("bones");
            if (f.sprite != null) ways.Add("atlas");
            return string.Join(", ", ways);
        }

        void FacePage()
        {
            if (RigBlocked)
            {
                Text("Fix the skeleton in Setup first.");
                return;
            }
            var prefab = SavedPrefab;
            if (prefab == null)
            {
                Text("Save the avatar in Setup first: the mouth is set on the saved prefab.");
                return;
            }
            if (faceDraft == null || faceDraftOf != prefab)
            {
                // Read again after a save (null), from scratch for another avatar.
                if (faceDraftOf != null) faceFound = null;
                faceDraft = ReadFace(prefab);
                faceDraftOf = prefab;
            }
            FaceTests();
            Text("How the mouth shows speech in the app: blendshapes, a jaw that opens, bone poses or a mouth atlas, any mix.");
            var row = new VisualElement { style = { flexDirection = FlexDirection.Row, marginBottom = 4 } };
            var find = new Button(() => FindFace(prefab)) { text = "Find it", tooltip = "From the VRChat descriptor, the VRM, Oculus or ARKit shape names, a mouth-open shape or the jaw bone. Replaces the blendshapes and jaw set here.", style = { marginLeft = 0 } };
            Primary(find);
            find.style.height = StyleKeyword.Null;
            row.Add(find);
            var clear = new Button(() => { faceDraft = new FaceDraft(); faceFound = null; SaveFace(prefab); }) { text = "Clear", tooltip = "No mouth set: the app then looks for viseme shapes by name." };
            clear.SetEnabled(!faceDraft.Empty);
            row.Add(clear);
            page.Add(row);
            if (faceFound != null) Text(faceFound);
            else if (faceDraft.Empty) page.Add(Warning("Not set up here: the app only finds shapes with Oculus or VRChat viseme names by itself. Press Find it."));
            string Shapes() => faceDraft.Shapes.Count == 0 ? "off" : $"{faceDraft.Shapes.Select(s => s.viseme).Distinct().Count()} visemes";
            Group("Blendshapes", Shapes(), () => ShapeControls(prefab), open: faceDraft.Shapes.Count > 0);
            Group("Jaw", faceDraft.Jaw == null || faceDraft.JawOpen <= 0f ? "off" : $"{faceDraft.JawOpen:0}°", () => JawControls(prefab));
            Group("Bone poses", faceDraft.Bones.Count == 0 ? "off" : $"{faceDraft.Bones.Count} bones, {faceDraft.Captured.Count(c => c)} of {BSAvatarFace.VisemeCount} posed", () => BoneControls(prefab));
            Group("Mouth atlas", faceDraft.Sprite == null ? "off" : $"{faceDraft.Columns}×{faceDraft.Rows}", () => AtlasControls(prefab));
        }

        /// <summary>Try the face in the 3D view: talk a phrase, hold one viseme, move the eyes.</summary>
        void FaceTests()
        {
            if (stage == null) return;
            var card = new VisualElement { style = { marginBottom = 8, paddingTop = 6, paddingBottom = 4, paddingLeft = 8, paddingRight = 8, backgroundColor = Card } };
            Round(card, 5);
            var toggles = new VisualElement { style = { flexDirection = FlexDirection.Row, alignItems = Align.Center, marginBottom = 4 } };
            toggles.Add(new Label("Test") { style = { unityFontStyleAndWeight = FontStyle.Bold, marginRight = 10 } });
            Toggle Switch(string label, bool on, bool can, string tip, System.Action<bool> set)
            {
                var t = new Toggle(label) { value = on && can, tooltip = can ? tip : tip + " Nothing set up for it yet.", style = { marginRight = 12 } };
                t.labelElement.style.minWidth = StyleKeyword.Auto;
                t.SetEnabled(can);
                t.RegisterValueChangedCallback(e => { set(e.newValue); Refresh(); });
                toggles.Add(t);
                return t;
            }
            Switch("Talk", stage.Talk, stage.CanTalk, "Says a phrase with the mouth set here, as the app's lip sync does.", on => stage.Talk = on);
            Switch("Eyes", stage.Eyes, stage.CanMoveEyes, "Blinks and glances about, with its blink shapes and eye bones.", on => stage.Eyes = on);
            card.Add(toggles);
            // One button per viseme: holds it on the face; again lets go.
            var visemes = new VisualElement { style = { flexDirection = FlexDirection.Row, flexWrap = Wrap.Wrap } };
            for (int v = 0; v < BSAvatarFace.VisemeCount; v++)
            {
                var index = v;
                var b = new Button(() => { stage.Viseme = stage.Viseme == index ? -1 : index; stage.Talk = false; Refresh(); })
                {
                    text = BSAvatarFace.VisemeNames[v],
                    tooltip = $"Holds the {BSAvatarFace.VisemeNames[v]} viseme on the face. Click again to let go.",
                    style = { marginLeft = 0, marginRight = 3, marginBottom = 3, minWidth = 34 },
                };
                if (stage.Viseme == index && !stage.Talk) Primary(b);
                b.style.height = StyleKeyword.Null;
                b.SetEnabled(stage.CanTalk);
                visemes.Add(b);
            }
            card.Add(visemes);
            page.Add(card);
        }

        void ShapeControls(GameObject prefab)
        {
            var root = prefab.transform;
            // The mesh with the most shapes first: its shapes show before one is picked.
            var meshes = root.GetComponentsInChildren<SkinnedMeshRenderer>(true).Where(r => r.sharedMesh != null && r.sharedMesh.blendShapeCount > 0)
                .OrderByDescending(r => r.sharedMesh.blendShapeCount).Select(r => PathIn(r, root)).ToList();
            if (meshes.Count == 0)
            {
                Text("Its meshes have no blendshapes.");
                return;
            }
            const string none = "—";
            // Shown with › : a / would make a submenu of the path.
            string Shown(string path) => path.Replace("/", " › ");
            var shownMesh = faceDraft.Mouth ?? meshes[0];
            var meshField = new DropdownField("Mesh", meshes.Select(Shown).ToList(), Shown(shownMesh)) { tooltip = "The mesh with the mouth's shapes." };
            meshField.RegisterValueChangedCallback(e =>
            {
                var picked = meshes.FirstOrDefault(m => Shown(m) == e.newValue);
                if (picked == null || picked == faceDraft.Mouth) return;
                faceDraft.Mouth = picked;
                faceDraft.Shapes.Clear();
                SaveFace(prefab);
            });
            page.Add(meshField);
            var mesh = root.Find(shownMesh)?.GetComponent<SkinnedMeshRenderer>();
            if (mesh == null) return;
            var names = new List<string> { none }.Concat(FaceSetup.Names(mesh)).ToList();
            var grid = new VisualElement { style = { flexDirection = FlexDirection.Row, flexWrap = Wrap.Wrap } };
            for (int v = 1; v < BSAvatarFace.VisemeCount; v++)
            {
                int viseme = v;
                var mine = faceDraft.Shapes.Where(s => s.viseme == viseme).ToList();
                string shown = mine.Count == 0 ? none : mine.Count == 1 ? mine[0].shape : $"mix of {mine.Count}";
                var choices = mine.Count > 1 ? new List<string> { shown }.Concat(names).ToList() : names;
                var field = new DropdownField(BSAvatarFace.VisemeNames[v], choices, shown)
                {
                    tooltip = mine.Count > 1 ? string.Join("\n", mine.Select(s => $"{s.shape} × {s.weight:0.##}")) : "The shape this viseme shows.",
                    style = { width = 250, marginRight = 6 },
                };
                field.labelElement.style.minWidth = 34;
                field.labelElement.style.width = 34;
                field.RegisterValueChangedCallback(e =>
                {
                    if (e.newValue == shown) return;
                    faceDraft.Mouth = shownMesh;
                    faceDraft.Shapes.RemoveAll(s => s.viseme == viseme);
                    if (e.newValue != none) faceDraft.Shapes.Add(new BSAvatarFace.Shape { viseme = viseme, shape = e.newValue, weight = 1f });
                    SaveFace(prefab);
                });
                grid.Add(field);
            }
            page.Add(grid);
        }

        /// <summary>Bones under the head (the mouth's), as paths; the humanoid jaw first.</summary>
        List<string> HeadBones(GameObject prefab)
        {
            var root = prefab.transform;
            var animator = prefab.GetComponent<Animator>();
            var human = animator != null && animator.avatar != null && animator.avatar.isHuman;
            var head = human ? animator.GetBoneTransform(HumanBodyBones.Head) : null;
            var jaw = human ? animator.GetBoneTransform(HumanBodyBones.Jaw) : null;
            var under = (head != null ? head : root).GetComponentsInChildren<Transform>(true).Where(t => t != head && t.GetComponent<Renderer>() == null);
            var paths = under.Select(t => PathIn(t, root)).ToList();
            if (jaw != null)
            {
                var j = PathIn(jaw, root);
                paths.Remove(j);
                paths.Insert(0, j);
            }
            return paths;
        }

        void JawControls(GameObject prefab)
        {
            const string none = "—";
            var bones = HeadBones(prefab);
            var bone = new DropdownField("Bone", new List<string> { none }.Concat(bones).ToList(), faceDraft.Jaw ?? none) { tooltip = "The bone that opens the mouth. The humanoid jaw comes first." };
            bone.RegisterValueChangedCallback(e =>
            {
                faceDraft.Jaw = e.newValue == none ? null : e.newValue;
                var jaw = faceDraft.Jaw != null ? prefab.transform.Find(faceDraft.Jaw) : null;
                if (jaw != null)
                {
                    faceDraft.JawAxis = FaceSetup.JawAxisOf(jaw, prefab.transform);
                    if (faceDraft.JawOpen <= 0f) faceDraft.JawOpen = 12f;
                }
                SaveFace(prefab);
            });
            page.Add(bone);
            if (faceDraft.Jaw == null) return;
            var open = new Slider("Opens", 0f, BSAvatarFace.MaxJawOpen) { value = faceDraft.JawOpen, showInputField = true, tooltip = "Degrees at a wide-open vowel (aa)." };
            open.RegisterCallback<ChangeEvent<float>>(e => faceDraft.JawOpen = e.newValue);
            open.RegisterCallback<PointerCaptureOutEvent>(_ => SaveFace(prefab));
            open.RegisterCallback<FocusOutEvent>(_ => SaveFace(prefab));
            page.Add(open);
            var flip = new Button(() => { faceDraft.JawAxis = -faceDraft.JawAxis; SaveFace(prefab); }) { text = "Opens the wrong way", tooltip = "Turns it about the other way.", style = { alignSelf = Align.FlexStart, marginLeft = 0 } };
            page.Add(flip);
        }

        void BoneControls(GameObject prefab)
        {
            Text("Pose the mouth bones for each viseme in Unity: Edit in Unity, pose them, pick the viseme here and press Capture. Capture sil (the rest) first.");
            var root = prefab.transform;
            const string add = "Add a bone…";
            for (int i = 0; i < faceDraft.Bones.Count; i++)
            {
                int index = i;
                var line = new VisualElement { style = { flexDirection = FlexDirection.Row, alignItems = Align.Center } };
                line.Add(new Label(faceDraft.Bones[i]) { style = { flexGrow = 1, flexShrink = 1, overflow = Overflow.Hidden, textOverflow = TextOverflow.Ellipsis } });
                line.Add(new Button(() => { RemoveFaceBone(index); SaveFace(prefab); }) { text = "✕", tooltip = "Not posed any more." });
                page.Add(line);
            }
            if (faceDraft.Bones.Count < BSAvatarFace.MaxBones)
            {
                var choices = new List<string> { add }.Concat(HeadBones(prefab).Where(p => !faceDraft.Bones.Contains(p))).ToList();
                var picker = new DropdownField(choices, add);
                picker.RegisterValueChangedCallback(e =>
                {
                    if (e.newValue == add) return;
                    AddFaceBone(root, e.newValue);
                    SaveFace(prefab);
                });
                page.Add(picker);
            }
            if (faceDraft.Bones.Count == 0) return;
            var capture = new VisualElement { style = { flexDirection = FlexDirection.Row, marginTop = 4 } };
            var visemes = BSAvatarFace.VisemeNames.Select((n, v) => faceDraft.Captured[v] ? n + " ✓" : n).ToList();
            var which = new DropdownField(visemes, Mathf.Clamp(captureViseme, 0, visemes.Count - 1)) { style = { width = 90 } };
            which.RegisterValueChangedCallback(_ => captureViseme = which.index);
            capture.Add(which);
            capture.Add(new Button(() => CaptureFacePose(prefab, captureViseme)) { text = "Capture", tooltip = "Takes the bones' pose from the prefab open in Unity's prefab mode." });
            page.Add(capture);
            if (faceDraft.Captured.Any(c => !c)) page.Add(Warning("Not captured yet keep the rest pose: " + string.Join(", ", BSAvatarFace.VisemeNames.Where((n, v) => !faceDraft.Captured[v])) + "."));
        }

        void AddFaceBone(Transform root, string path)
        {
            var bone = root.Find(path);
            if (bone == null) return;
            var rest = new BSAvatarFace.BonePose { position = bone.localPosition, rotation = bone.localRotation };
            int count = faceDraft.Bones.Count;
            var poses = new List<BSAvatarFace.BonePose>();
            for (int v = 0; v < BSAvatarFace.VisemeCount; v++)
            {
                for (int b = 0; b < count; b++) poses.Add(faceDraft.Poses[v * count + b]);
                poses.Add(rest);
            }
            faceDraft.Bones.Add(path);
            faceDraft.Poses = poses;
        }

        void RemoveFaceBone(int index)
        {
            int count = faceDraft.Bones.Count;
            var poses = new List<BSAvatarFace.BonePose>();
            for (int v = 0; v < BSAvatarFace.VisemeCount; v++)
                for (int b = 0; b < count; b++)
                    if (b != index) poses.Add(faceDraft.Poses[v * count + b]);
            faceDraft.Bones.RemoveAt(index);
            faceDraft.Poses = poses;
            if (faceDraft.Bones.Count == 0) faceDraft.Captured = new bool[BSAvatarFace.VisemeCount];
        }

        void CaptureFacePose(GameObject prefab, int viseme)
        {
            var stagePrefab = PrefabStageUtility.GetCurrentPrefabStage();
            if (stagePrefab == null || stagePrefab.assetPath != AssetDatabase.GetAssetPath(prefab))
            {
                faceFound = "Open the avatar with Edit in Unity and pose its mouth bones there, then Capture.";
                Refresh();
                return;
            }
            var root = stagePrefab.prefabContentsRoot.transform;
            int count = faceDraft.Bones.Count;
            var missing = new List<string>();
            for (int b = 0; b < count; b++)
            {
                var bone = root.Find(faceDraft.Bones[b]);
                if (bone == null) { missing.Add(faceDraft.Bones[b]); continue; }
                faceDraft.Poses[viseme * count + b] = new BSAvatarFace.BonePose { position = bone.localPosition, rotation = bone.localRotation };
            }
            faceDraft.Captured[viseme] = true;
            faceFound = missing.Count > 0 ? "Not in the open prefab: " + string.Join(", ", missing) : $"Captured {BSAvatarFace.VisemeNames[viseme]}.";
            captureViseme = Mathf.Min(viseme + 1, BSAvatarFace.VisemeCount - 1);
            SaveFace(prefab);
        }

        void AtlasControls(GameObject prefab)
        {
            Text("A texture of mouths in a grid: the renderer shows the cell of the viseme it hears.");
            var root = prefab.transform;
            const string none = "—";
            var renderers = root.GetComponentsInChildren<Renderer>(true).Select(r => PathIn(r, root)).ToList();
            var pick = new DropdownField("Renderer", new List<string> { none }.Concat(renderers).ToList(), faceDraft.Sprite ?? none);
            pick.RegisterValueChangedCallback(e => { faceDraft.Sprite = e.newValue == none ? null : e.newValue; SaveFace(prefab); });
            page.Add(pick);
            if (faceDraft.Sprite == null) return;
            IntegerField Int(string label, int value, Action<int> set, string tip)
            {
                var f = new IntegerField(label) { value = value, isDelayed = true, tooltip = tip };
                f.RegisterValueChangedCallback(e => { set(e.newValue); SaveFace(prefab); });
                page.Add(f);
                return f;
            }
            Int("Material", faceDraft.SpriteMaterial, v => faceDraft.SpriteMaterial = Mathf.Max(0, v), "Which of the renderer's materials (0 is the first).");
            var property = new TextField("Texture") { value = faceDraft.SpriteProperty, isDelayed = true, tooltip = "The texture property whose tiling picks the cell: _BaseMap, _MainTex …" };
            property.RegisterValueChangedCallback(e => { faceDraft.SpriteProperty = e.newValue.Trim(); SaveFace(prefab); });
            page.Add(property);
            Int("Columns", faceDraft.Columns, v => faceDraft.Columns = Mathf.Clamp(v, 1, 16), "Cells across.");
            Int("Rows", faceDraft.Rows, v => faceDraft.Rows = Mathf.Clamp(v, 1, 16), "Cells down.");
            int cells = Mathf.Min(BSAvatarFace.MaxCells, faceDraft.Columns * faceDraft.Rows);
            var grid = new VisualElement { style = { flexDirection = FlexDirection.Row, flexWrap = Wrap.Wrap, marginTop = 4 } };
            for (int v = 0; v < BSAvatarFace.VisemeCount; v++)
            {
                int viseme = v;
                var f = new IntegerField(BSAvatarFace.VisemeNames[v]) { value = faceDraft.Cells[v], isDelayed = true, tooltip = $"The cell {BSAvatarFace.VisemeNames[v]} shows: 0 to {cells - 1}, left to right, top to bottom.", style = { width = 80, marginRight = 6 } };
                f.labelElement.style.minWidth = 30;
                f.labelElement.style.width = 30;
                f.RegisterValueChangedCallback(e => { faceDraft.Cells[viseme] = Mathf.Clamp(e.newValue, 0, cells - 1); SaveFace(prefab); });
                grid.Add(f);
            }
            page.Add(grid);
        }

        void SaveFace(GameObject prefab)
        {
            var draft = faceDraft;
            Later(() =>
            {
                JiggleSetup.EditPrefab(prefab, root =>
                {
                    var face = root.GetComponent<BSAvatarFace>();
                    if (draft.Empty)
                    {
                        if (face != null) DestroyImmediate(face, true);
                        return;
                    }
                    if (face == null) face = root.AddComponent<BSAvatarFace>();
                    var t = root.transform;
                    face.mouth = draft.Mouth != null ? t.Find(draft.Mouth)?.GetComponent<SkinnedMeshRenderer>() : null;
                    face.shapes = face.mouth != null ? draft.Shapes.ToArray() : Array.Empty<BSAvatarFace.Shape>();
                    face.jaw = draft.Jaw != null ? t.Find(draft.Jaw) : null;
                    face.jawOpen = face.jaw != null ? Mathf.Clamp(draft.JawOpen, 0f, BSAvatarFace.MaxJawOpen) : 0f;
                    face.jawAxis = draft.JawAxis;
                    var bones = draft.Bones.Select(p => t.Find(p)).ToArray();
                    bool bonesOk = bones.Length > 0 && bones.All(b => b != null) && draft.Poses.Count == bones.Length * BSAvatarFace.VisemeCount;
                    face.bones = bonesOk ? bones : Array.Empty<Transform>();
                    face.poses = bonesOk ? draft.Poses.ToArray() : Array.Empty<BSAvatarFace.BonePose>();
                    face.sprite = draft.Sprite != null ? t.Find(draft.Sprite)?.GetComponent<Renderer>() : null;
                    face.spriteMaterial = draft.SpriteMaterial;
                    face.spriteProperty = draft.SpriteProperty;
                    face.columns = draft.Columns;
                    face.rows = draft.Rows;
                    face.cells = draft.Cells.ToArray();
                });
                faceDraftOf = null;
                stage.Show(null);
                Refresh();
            });
        }
    }
}
