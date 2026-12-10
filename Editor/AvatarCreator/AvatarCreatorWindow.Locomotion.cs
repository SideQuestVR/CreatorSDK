using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using Slot = BS.BSAvatarLocomotion.Slot;
using Style = BS.BSAvatarLocomotion.Style;

namespace BS.AvatarCreator
{
    public sealed partial class AvatarCreatorWindow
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

        static AnimationClip StyleClip(Style style, Slot slot)
        {
            var path = StylePath(style, slot);
            return path != null ? ClipIn(path) : null;
        }

        [SerializeField] int locomotionStyle;
        /// <summary>The avatar's own clips, by slot, as read from the saved prefab.</summary>
        readonly Dictionary<Slot, AnimationClip> ownSlots = new Dictionary<Slot, AnimationClip>();
        string locomotionNote;

        Style LocomotionStyle => (Style)Mathf.Clamp(locomotionStyle, 0, Enum.GetValues(typeof(Style)).Length - 1);

        /// <summary>The clip a slot plays: the avatar's own, or its style's.</summary>
        AnimationClip SlotClip(Slot slot) => ownSlots.TryGetValue(slot, out var own) && own != null ? own : StyleClip(LocomotionStyle, slot);

        void ReadLocomotion(GameObject prefab)
        {
            ownSlots.Clear();
            if (prefab == null) return;
            if (!prefab.TryGetComponent<BSAvatarLocomotion>(out var locomotion))
            {
                locomotionStyle = 0;
                return;
            }
            locomotionStyle = (int)locomotion.style;
            foreach (var entry in locomotion.clips ?? Array.Empty<BSAvatarLocomotion.Clip>())
                if (entry.clip != null) ownSlots[entry.slot] = entry.clip;
        }

        void LocomotionControls()
        {
            var prefab = SavedPrefab;
            ReadLocomotion(prefab);
            stage.SlotClip = SlotClip;

            Heading("Locomotion");
            Text("How it walks, runs, turns, crouches and jumps. Pick a style; any slot can take your own humanoid clip instead. " +
                 "In VR (FlexaBody): click the view, then W A S D walk (Shift runs), Q and E turn, C crouches, Space jumps, Home goes back.");
            var styles = Enum.GetNames(typeof(Style)).ToList();
            var style = new PopupField<string>("Style", styles, (int)LocomotionStyle)
            {
                tooltip = "The app's clips every slot you leave as is plays.",
            };
            style.RegisterValueChangedCallback(e =>
            {
                locomotionStyle = styles.IndexOf(e.newValue);
                SaveLocomotion(prefab);
            });
            style.SetEnabled(prefab != null);
            page.Add(style);
            if (prefab == null) Text("Your own clips are stored in your avatar prefab: save it first (Save prefab step).");

            var card = MenuCard();
            foreach (var slot in AllSlots)
            {
                var s = slot;
                bool own = ownSlots.ContainsKey(s);
                var styleClip = StyleClip(LocomotionStyle, s);
                var row = new VisualElement { style = { flexDirection = FlexDirection.Row, alignItems = Align.Center } };
                var field = new ObjectField(SlotLabel(s))
                {
                    objectType = typeof(AnimationClip),
                    allowSceneObjects = false,
                    value = own ? ownSlots[s] : styleClip,
                    tooltip = own ? "Your clip. ↺ puts the style's back." : "The style's clip. Drop your own humanoid clip here to replace it.",
                    style = { flexGrow = 1, flexShrink = 1 },
                };
                field.labelElement.style.minWidth = 112;
                field.labelElement.style.width = 112;
                if (own) field.labelElement.style.unityFontStyleAndWeight = FontStyle.Bold;
                field.SetEnabled(prefab != null);
                field.RegisterValueChangedCallback(e =>
                {
                    var picked = e.newValue as AnimationClip;
                    if (picked == null || picked == StyleClip(LocomotionStyle, s)) ownSlots.Remove(s);
                    else ownSlots[s] = picked;
                    SaveLocomotion(prefab);
                });
                row.Add(field);
                bool showing = stage.Mode == AvatarPreviewStage.PreviewMode.VR && stage.ShowSlot == s;
                row.Add(new Button(() =>
                {
                    if (stage.Mode != AvatarPreviewStage.PreviewMode.VR)
                    {
                        stage.Mode = AvatarPreviewStage.PreviewMode.VR;
                        stage.Playing = true;
                    }
                    stage.ShowSlotClip(showing ? (Slot?)null : s);
                    Refresh();
                }) { text = showing ? "■" : "▶", tooltip = showing ? "Stop" : "Show it on the moving avatar (FlexaBody)", style = { width = 24 } });
                var reset = new Button(() => { ownSlots.Remove(s); SaveLocomotion(prefab); }) { text = "↺", tooltip = "Back to the style's clip", style = { width = 24 } };
                reset.SetEnabled(own && prefab != null);
                row.Add(reset);
                card.Add(row);
                var picked = own ? ownSlots[s] : null;
                if (picked != null && !picked.humanMotion) card.Add(Warning($"\"{picked.name}\" isn't humanoid: set its model's Rig to Humanoid."));
                else if (picked != null && picked.length > BSAvatarLocomotion.MaxSeconds) card.Add(Warning($"\"{picked.name}\" is longer than {BSAvatarLocomotion.MaxSeconds:0} s."));
            }
            page.Add(card);
            if (!string.IsNullOrEmpty(locomotionNote)) page.Add(RowElement(new CheckRow(Severity.Blocks, locomotionNote)));
        }

        static string SlotLabel(Slot slot)
        {
            var name = BSAvatarLocomotion.ObjectName(slot);
            return char.ToUpperInvariant(name[0]) + name.Substring(1);
        }

        /// <summary>Writes the style and the own clips (with their speeds, measured on this avatar) to the prefab's root.</summary>
        void SaveLocomotion(GameObject prefab)
        {
            if (prefab == null) return;
            var style = LocomotionStyle;
            var clips = ownSlots.Where(kv => kv.Value != null)
                .Select(kv => new BSAvatarLocomotion.Clip { slot = kv.Key, clip = kv.Value, speed = stage.SpeedOf(kv.Value, kv.Key) })
                .OrderBy(c => c.slot).ToArray();
            rootVisualElement.schedule.Execute(() =>
            {
                JiggleSetup.EditPrefab(prefab, root =>
                {
                    var locomotion = root.GetComponent<BSAvatarLocomotion>();
                    if (style == Style.Male && clips.Length == 0)
                    {
                        if (locomotion != null) DestroyImmediate(locomotion, true);
                        return;
                    }
                    if (locomotion == null) locomotion = root.AddComponent<BSAvatarLocomotion>();
                    locomotion.style = style;
                    locomotion.clips = clips;
                    locomotionNote = locomotion.Problem();
                });
                Refresh();
            });
        }
    }
}
