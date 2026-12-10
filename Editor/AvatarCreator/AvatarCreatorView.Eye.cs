using System.Linq;
using SideQuest.FlexaBody;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace BS.AvatarCreator
{
    /// <summary>Check step: where the player's view sits on the avatar, placed by dragging a dot on the face.</summary>
    public sealed partial class AvatarCreatorView
    {
        void EyeControls()
        {
            Heading("Eye point");
            var bones = AvatarRigCheck.HumanBones(Target);
            bool eyeBones = bones.ContainsKey("LeftEye") || bones.ContainsKey("RightEye");
            var share = stage.EyeHeightShare;
            if (!stage.EyeAuthored && !eyeBones && stage.EyeSource == EyeFinder.Source.None)
                page.Add(RowElement(new CheckRow(Severity.Differs, "Guessed from the head (no eye bones). Place it between the eyes.")));
            if (share > 0f && (share < 0.82f || share > 0.97f))
                page.Add(RowElement(new CheckRow(Severity.Tip, $"At {share:P0} of the height (people: about 93%). Fine for a big head or long ears.")));
            Help("Where the player's view sits: players see from here, and the app sizes the avatar so this point is at their eye height. "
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
                else
                {
                    ShowPreview(previewShows);
                    stage.Frame();
                }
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
                    ? "Drag the googly eyes onto the avatar's eyes (Side: forward and back). It saves when you let go."
                    : "Drag the googly eyes to try it. Save the avatar to keep it.");
            if (!string.IsNullOrEmpty(eyeError)) page.Add(RowElement(new CheckRow(Severity.Blocks, eyeError)));
        }

        string eyeError;

        /// <summary>The eye point's state for its group's header.</summary>
        string EyeState()
        {
            var bones = AvatarRigCheck.HumanBones(Target);
            if (stage.EyeAuthored) return "set by you";
            if (bones.ContainsKey("LeftEye") || bones.ContainsKey("RightEye")) return "from the eye bones";
            return stage.EyeSource != EyeFinder.Source.None ? "found on the face: check it" : "guessed: place it";
        }

        bool EyeNeedsLook()
        {
            var bones = AvatarRigCheck.HumanBones(Target);
            return !stage.EyeAuthored && !bones.ContainsKey("LeftEye") && !bones.ContainsKey("RightEye") && stage.EyeSource == EyeFinder.Source.None;
        }

        /// <summary>Whether the prefab carries its measured sole points (FlexaBody can't measure them in the app).</summary>
        void SoleControls()
        {
            var prefab = SavedPrefab;
            if (prefab == null) return;
            if (SolePoints.Stored(prefab))
            {
                Row(new CheckRow(Severity.Ok, "Feet: the soles are measured and stored, so it stands on the floor."));
                return;
            }
            var misplaced = SolePoints.Misplaced(prefab);
            Row(new CheckRow(misplaced != null ? Severity.Blocks : Severity.Differs, misplaced != null
                ? $"Feet: the stored soles are {misplaced:0.##} m off. Measure them again."
                : "Feet: soles not measured, so it may float or sink a little.")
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
            });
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
