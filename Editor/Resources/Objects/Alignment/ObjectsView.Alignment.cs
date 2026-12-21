using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace BS.SDKEditor.Objects
{
    /// <summary>
    /// The Avatars tab's alignment with the robot: each avatar version's first row says how its prefab is lined up and
    /// opens Adjust (<see cref="AvatarAlignmentWindow"/>). With nothing saved, it is lined up on its own (<see cref="AvatarFits.Auto"/>). The pose is kept in the setup for the prefab (several slots with
    /// the same prefab share it), and the build puts it on that version's copy (<see cref="BSAvatarFit"/>); the prefab never
    /// changes.
    /// </summary>
    public sealed partial class ObjectsView
    {
        readonly List<Button> _fitButtons = new List<Button>();

        VisualElement FitRow(GameObject prefab, bool last)
        {
            var fit = _setup != null ? _setup.FitFor(prefab) : null;
            var outOfDate = fit != null && AvatarFits.IsOutOfDate(fit, prefab);
            var humanoid = BSAvatarFit.HumanBones(prefab) != null;

            var row = Element("checklist-row");
            row.AddToClassList("checklist-row--compact");
            row.AddToClassList("objects__fit");
            if (last) row.AddToClassList("checklist-row--last");
            var icon = Element("checklist-row__icon", row);
            var iconName = !humanoid ? "console.infoicon.sml" : outOfDate ? "console.warnicon.sml" : "TestPassed";
            if (EditorGUIUtility.IconContent(iconName).image is Texture2D image) icon.style.backgroundImage = new StyleBackground(image);
            var body = Element("checklist-row__body", row);
            var auto = fit == null && humanoid;
            var text = Text(!humanoid ? "Not aligned · needs a humanoid rig"
                : auto ? (AvatarFits.AutoKept(prefab) is string kept ? $"Auto-aligned · {kept} kept as modelled" : "Auto-aligned with robot")
                : fit.bones == null || fit.bones.Count == 0 ? "Own pose · not turned"
                : outOfDate ? "Pose changed since adjusting · adjust again"
                : "Aligned with robot · adjusted", "objects__check", body);
            if (outOfDate) text.AddToClassList("alt-warning");

            var actions = Element("checklist-row__actions", row);
            FitButton("Adjust", humanoid ? "Check or fix the pose against the robot (fingers, feet). FlexaBody wears the pose you save." : "It needs a humanoid rig first.",
                () => OpenAlignment(prefab), actions, humanoid);
            if (fit != null) FitButton("Auto", "Forget the saved pose: line it up on its own again.", () => RemoveFit(prefab), actions, true);
            return row;
        }

        void FitButton(string text, string tooltip, System.Action clicked, VisualElement parent, bool usable)
        {
            var button = new Button(clicked) { text = text, tooltip = tooltip, userData = usable };
            button.AddToClassList("checklist-row__action");
            button.SetEnabled(usable && !_busy);
            parent.Add(button);
            _fitButtons.RemoveAll(old => old.panel == null);
            _fitButtons.Add(button);
        }

        void RefreshFitButtons()
        {
            _fitButtons.RemoveAll(button => button.panel == null);
            foreach (var button in _fitButtons) button.SetEnabled(!_busy && button.userData is bool usable && usable);
        }

        void OpenAlignment(GameObject prefab)
        {
            if (_busy || prefab == null) return;
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                SetMessage("Stop Play mode to align an avatar.", true);
                return;
            }
            if (BSAvatarFit.HumanBones(prefab) == null)
            {
                SetMessage("\"" + prefab.name + "\" needs a humanoid rig before it can be aligned.", true);
                return;
            }
            // The alignment is kept in the setup: made now if these slots have none yet.
            if (_setup == null) Save("Align avatar");
            if (_setup == null)
            {
                SetMessage("The Builder couldn't save its setup beside the prefab, so an alignment couldn't be kept. The Console says why.", true);
                return;
            }
            AvatarAlignmentWindow.Open(prefab, _setup);
        }

        void RemoveFit(GameObject prefab)
        {
            if (_busy || _setup == null || _setup.FitFor(prefab) == null) return;
            Undo.RecordObject(_setup, "Remove alignment");
            _setup.RemoveFit(prefab);
            EditorUtility.SetDirty(_setup);
            AssetDatabase.SaveAssetIfDirty(_setup);
            CheckSlots();
        }

        /// <summary>Each slot's prefab's alignment (saved, else automatic), as the build puts it on that version's copy.</summary>
        Dictionary<GameObject, BSAvatarFit.Bone[]> FitsToBuild()
        {
            var fits = new Dictionary<GameObject, BSAvatarFit.Bone[]>();
            if (!_avatars) return fits;
            foreach (var prefab in Prefabs)
            {
                var fit = AvatarFits.Worn(_setup, prefab);
                if (fit != null) fits[prefab] = AvatarFits.ToBuild(fit);
            }
            return fits;
        }
    }
}
