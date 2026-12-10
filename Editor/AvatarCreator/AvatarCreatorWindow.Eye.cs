using System.Linq;
using SideQuest.FlexaBody;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace BS.AvatarCreator
{
    /// <summary>Check step: where the player's view sits on the avatar, placed by dragging a dot on the face.</summary>
    public sealed partial class AvatarCreatorWindow
    {
        void EyeControls()
        {
            Heading("Eye point");
            var bones = AvatarRigCheck.HumanBones(Target);
            bool eyeBones = bones.ContainsKey("LeftEye") || bones.ContainsKey("RightEye");
            var share = stage.EyeHeightShare;
            if (stage.EyeAuthored) page.Add(RowElement(new CheckRow(Severity.Ok, "Set by you.")));
            else if (eyeBones) page.Add(RowElement(new CheckRow(Severity.Ok, "Found between the eye bones. Check it sits where the eyes look out.")));
            else if (stage.EyeSource != EyeFinder.Source.None) page.Add(RowElement(new CheckRow(stage.EyeSource == EyeFinder.Source.HeadMesh ? Severity.Tip : Severity.Ok,
                EyeFinder.Describe(stage.EyeSource) + " Save stores it; check it sits between the eyes.")));
            else page.Add(RowElement(new CheckRow(Severity.Differs, "Guessed from the head (it has no eye bones). Place it between the eyes.")));
            if (share > 0f && (share < 0.82f || share > 0.97f))
                page.Add(RowElement(new CheckRow(Severity.Tip, $"It sits at {share:P0} of the avatar's height; people's eyes are at about 93%. Fine for a creature with a big head or long ears; else move it.")));
            Text("Where the player's view sits: players see from here, and the app sizes the avatar so this point is at their eye height. "
                + "Between the eyes, at the front of the face, works best.");

            var prefab = SavedPrefab;
            var row = new VisualElement { style = { flexDirection = FlexDirection.Row, flexWrap = Wrap.Wrap, marginBottom = 4 } };
            var place = new Button(() =>
            {
                stage.EyeEdit = !stage.EyeEdit;
                if (stage.EyeEdit)
                {
                    stage.Mode = AvatarPreviewStage.PreviewMode.Animation;
                    stage.Stop();
                    stage.FocusHands = false;
                    stage.Spin = 0f;
                    stage.Yaw = 180f;
                    stage.Pitch = 0f;
                    stage.Zoom = 1f;
                    stage.Pan = Vector2.zero;
                }
                else stage.Frame();
                Refresh();
            }) { text = stage.EyeEdit ? "Done" : "Place it", tooltip = "Shows the eye point on the face: drag it in the side and front views" };
            if (!stage.EyeEdit) Primary(place);
            row.Add(place);
            if (stage.EyeEdit)
            {
                row.Add(new Button(() => { stage.Spin = 0f; stage.Yaw = 180f; stage.Pitch = 0f; }) { text = "Front" });
                row.Add(new Button(() => { stage.Spin = 0f; stage.Yaw = 90f; stage.Pitch = 0f; }) { text = "Side" });
            }
            if (stage.EyeAuthored && prefab != null)
                row.Add(new Button(() => SaveEye(remove: true)) { text = "Use the found point", tooltip = "Removes your eye point: the eye bones or the head decide again" });
            page.Add(row);
            if (stage.EyeEdit)
                Text(prefab != null
                    ? "Drag the googly eyes onto the avatar's eyes: up and down, and forward and back in the side view. They stay centred between the eyes. The small dots show where the view looks. It saves when you let go."
                    : "Drag the googly eyes to try it. It is stored in your avatar prefab: save it in the Save step to keep it.");
            if (!string.IsNullOrEmpty(eyeError)) page.Add(RowElement(new CheckRow(Severity.Blocks, eyeError)));
        }

        string eyeError;

        /// <summary>Whether the prefab carries its measured sole points (FlexaBody can't measure them in the app).</summary>
        void SoleControls()
        {
            var prefab = SavedPrefab;
            if (prefab == null) return;
            if (SolePoints.Stored(prefab))
            {
                page.Add(RowElement(new CheckRow(Severity.Ok, "Feet: the soles are measured and stored, so it stands on the floor.")));
                return;
            }
            var misplaced = SolePoints.Misplaced(prefab);
            page.Add(RowElement(new CheckRow(misplaced != null ? Severity.Blocks : Severity.Differs, misplaced != null
                ? $"Feet: the stored soles are {misplaced:0.##} m from the feet (measured on a broken skeleton), so the app would size the avatar wrong. Measure them again."
                : "Feet: the soles aren't stored. The app can't measure this model's mesh, so it guesses and the avatar floats or sinks a few centimetres.")
            {
                FixLabel = "Measure the soles",
                Fix = () =>
                {
                    bool ok = false;
                    JiggleSetup.EditPrefab(prefab, root => ok = SolePoints.Write(root));
                    if (!ok) Debug.LogWarning("[Avatar Creator] The feet have no mesh of their own to measure the soles from.");
                    stage.Show(null);
                    Refresh();
                },
            }));
        }

        /// <summary>Stores the dragged eye point in the prefab as a FlexaBodyEye transform under the head (or removes it).</summary>
        void SaveEye(bool remove = false)
        {
            var prefab = SavedPrefab;
            if (prefab == null) return;
            var local = stage.EyeLocal;
            try
            {
                JiggleSetup.EditPrefab(prefab, root =>
                {
                    var marker = root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == HumanoidAvatarBinder.EyePointName);
                    if (remove)
                    {
                        if (marker != null) Object.DestroyImmediate(marker.gameObject);
                        return;
                    }
                    if (!AvatarRigCheck.HumanBones(root).TryGetValue("Head", out var head)) throw new System.InvalidOperationException("It needs a Head bone.");
                    if (marker == null)
                    {
                        marker = new GameObject(HumanoidAvatarBinder.EyePointName).transform;
                        marker.SetParent(head, false);
                    }
                    else if (marker.parent != head) marker.SetParent(head, false);
                    marker.localPosition = local;
                    marker.localRotation = Quaternion.identity;
                    marker.localScale = Vector3.one;
                });
                eyeError = null;
            }
            catch (System.InvalidOperationException ex) { eyeError = "Couldn't save the eye point: " + ex.Message; }
            stage.Show(null);
            Refresh();
        }
    }
}
