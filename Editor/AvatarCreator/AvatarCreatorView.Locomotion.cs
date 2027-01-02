using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using Slot = BS.BSAvatarLocomotion.Slot;
using Style = BS.BSAvatarLocomotion.Style;

namespace BS.AvatarCreator
{
    public sealed partial class AvatarCreatorView
    {
        const string Shared = Motion + "/Shared";
        static readonly Slot[] AllSlots = (Slot[])Enum.GetValues(typeof(Slot));

        /// <summary>The style's clip for each slot: the same files the app builds its styles from.</summary>
        static string StylePath(Style style, Slot slot)
        {
            string Pack(string pack, string file) => $"{Packs}/{pack}/{file}.fbx";
            string own = slot switch
            {
                Slot.Idle => "Idle",
                Slot.Walk => "Walk",
                Slot.Jog or Slot.Run => "Run",
                Slot.StrafeWalkLeft => "StrafeWalk_Left",
                Slot.StrafeWalkRight => "StrafeWalk_Right",
                Slot.StrafeRunLeft => "StrafeRun_Left",
                Slot.StrafeRunRight => "StrafeRun_Right",
                Slot.TurnLeft => "Turn_Left",
                Slot.TurnRight => "Turn_Right",
                _ => null,
            };
            if (style == Style.Zombie)
            {
                var zombie = slot switch
                {
                    Slot.Idle => "Zombie_Idle",
                    Slot.Walk => "Zombie_Walk",
                    Slot.Jog or Slot.Run => "Zombie_Run",
                    Slot.CrouchIdle => "Zombie_Idle_Crouch",
                    _ => null,
                };
                if (zombie != null) return $"{Shared}/{zombie}.fbx";
            }
            if (own != null)
            {
                var pack = style == Style.Female ? "Female" : style == Style.Robot ? "Generic" : "Male";
                foreach (var candidate in new[] { Pack(pack, own), Pack("Male", own), Pack("Generic", own) })
                    if (AssetDatabase.LoadMainAssetAtPath(candidate) != null) return candidate;
                return null;
            }
            var shared = slot switch
            {
                Slot.WalkBack => "Walk_Backwards",
                Slot.CrouchIdle => "Crouch_Idle",
                Slot.CrouchWalk => "Crouch_Walk",
                Slot.JumpStart => "Jump_Start",
                Slot.Fall => "Freefall",
                Slot.Land => "Jump_Land",
                _ => null,
            };
            return shared != null ? $"{Shared}/{shared}.fbx" : null;
        }

        internal static AnimationClip StyleClip(Style style, Slot slot)
        {
            var path = StylePath(style, slot);
            return path != null ? ClipIn(path) : null;
        }

        /// <summary>The saved prefab's style; null: automatic, as the wearer's usual look walks.</summary>
        Style? pickedStyle;
        /// <summary>The prefab still carries own clips from an earlier version, which the app doesn't play.</summary>
        bool unusedClips;

        /// <summary>The style the preview plays.</summary>
        Style LocomotionStyle => pickedStyle ?? Style.Male;

        AnimationClip SlotClip(Slot slot) => StyleClip(LocomotionStyle, slot);

        void ReadLocomotion(GameObject prefab)
        {
            pickedStyle = null;
            unusedClips = false;
            if (prefab == null || !prefab.TryGetComponent<BSAvatarLocomotion>(out var locomotion)) return;
            if (Enum.IsDefined(typeof(Style), locomotion.style)) pickedStyle = locomotion.style;
            unusedClips = locomotion.clips != null && locomotion.clips.Length > 0;
        }

        void LocomotionControls()
        {
            var prefab = SavedPrefab;
            ReadLocomotion(prefab);
            stage.SlotClip = SlotClip;

            Heading("Locomotion");
            Help("The app's walk style your avatar walks, runs, turns, crouches and jumps with. " +
                 "In VR (FlexaBody): click the view, then W A S D walk (Shift runs), Q and E turn, C crouches, Space jumps, Home goes back.");
            var styles = new List<string> { "Automatic" };
            styles.AddRange(Enum.GetNames(typeof(Style)));
            var style = new PopupField<string>("Style", styles, pickedStyle is Style picked ? (int)picked + 1 : 0)
            {
                tooltip = "Automatic: it walks as the wearer's usual look does (the preview shows Male).",
            };
            style.RegisterValueChangedCallback(e =>
            {
                int index = styles.IndexOf(e.newValue);
                SaveLocomotion(prefab, index > 0 ? (Style)(index - 1) : (Style?)null);
            });
            style.SetEnabled(prefab != null);
            page.Add(style);
            if (prefab == null) Text("Save the avatar to pick a style.");
            if (unusedClips)
                page.Add(RowElement(new CheckRow(Severity.Differs, "This avatar has its own walk clips. The app doesn't play them: it walks with the style above.")
                    { Fix = () => SaveLocomotion(prefab, pickedStyle), FixLabel = "Remove them" }));

            var card = MenuCard();
            foreach (var slot in AllSlots)
            {
                var s = slot;
                var row = new VisualElement { style = { flexDirection = FlexDirection.Row, alignItems = Align.Center } };
                row.Add(new Label(SlotLabel(s)) { style = { flexGrow = 1 } });
                bool showing = stage.Mode == AvatarPreviewStage.PreviewMode.VR && stage.ShowSlot == s;
                row.Add(new Button(() =>
                {
                    if (Showing != PreviewShows.Locomotion) ShowPreview(PreviewShows.Locomotion);
                    stage.ShowSlotClip(showing ? (Slot?)null : s);
                    Refresh();
                }) { text = showing ? "■" : "▶", tooltip = showing ? "Stop" : "Show it on the moving avatar (FlexaBody)", style = { width = 24 } });
                card.Add(row);
            }
            page.Add(card);
        }

        static string SlotLabel(Slot slot)
        {
            var name = BSAvatarLocomotion.ObjectName(slot);
            return char.ToUpperInvariant(name[0]) + name.Substring(1);
        }

        /// <summary>Writes the style to the prefab's root (null: automatic, no component), without any own clips it had.</summary>
        void SaveLocomotion(GameObject prefab, Style? style)
        {
            if (prefab == null) return;
            Later(() =>
            {
                JiggleSetup.EditPrefab(prefab, root =>
                {
                    var locomotion = root.GetComponent<BSAvatarLocomotion>();
                    if (style == null)
                    {
                        if (locomotion != null) DestroyImmediate(locomotion, true);
                        return;
                    }
                    if (locomotion == null) locomotion = root.AddComponent<BSAvatarLocomotion>();
                    locomotion.style = style.Value;
                    locomotion.clips = Array.Empty<BSAvatarLocomotion.Clip>();
                });
                Refresh();
            });
        }
    }
}
