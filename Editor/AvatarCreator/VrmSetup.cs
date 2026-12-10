using System;
using System.Collections.Generic;
using System.Linq;
using BS.Security;
using GatorDragonGames.JigglePhysics;
using UnityEditor;
using UnityEngine;

namespace BS.AvatarCreator
{
    /// <summary>What the Avatar Creator does with a VRM import's extras: its licence in Check, its spring bones as jiggle on Save.</summary>
    internal static class VrmSetup
    {
        /// <summary>The <see cref="VrmInfo"/> of the VRM a model or saved avatar prefab comes from; null for anything else.</summary>
        internal static VrmInfo InfoOf(GameObject target)
        {
            if (target == null) return null;
            var model = PrefabUtility.GetPrefabAssetType(target) == PrefabAssetType.Model ? target : PrefabUtility.GetCorrespondingObjectFromOriginalSource(target);
            var path = model != null ? AssetDatabase.GetAssetPath(model) : null;
            return string.IsNullOrEmpty(path) || !path.EndsWith(".vrm", StringComparison.OrdinalIgnoreCase)
                ? null
                : AssetDatabase.LoadAllAssetsAtPath(path).OfType<VrmInfo>().FirstOrDefault();
        }

        internal static void Rows(List<CheckRow> rows, GameObject target)
        {
            var info = InfoOf(target);
            if (info == null) return;
            var who = info.Author.Length > 0 ? $" by {info.Author.TrimEnd('.')}" : "";
            var licence = info.Licence.Length > 0 ? $" Licence: {info.Licence}." : " It names no licence.";
            var allowed = info.Allowed.Length > 0 ? $" It says: {info.Allowed}." : "";
            rows.Add(new CheckRow(Severity.Tip, $"VRM {info.Version} avatar \"{(info.Title.Length > 0 ? info.Title : target.name)}\"{who}.{licence}{allowed} Upload it only if its licence lets you.")
                { Ping = info });
        }

        /// <summary>
        /// After Save: each VRM spring chain becomes a jiggle rig on the prefab, first ones first, as long as they stay within
        /// Full Trust's jiggle bones. Returns the chains left out.
        /// </summary>
        internal static List<string> AddSprings(GameObject prefab, VrmInfo info)
        {
            var left = new List<string>();
            try
            {
                var most = SdkBridge.LimitsFor(SafetyLevel.FullTrust).JiggleBones;
                var used = SdkBridge.MeasureOf(prefab).JiggleBones;
                foreach (var spring in info.Springs)
                {
                    var label = spring.Name.Length > 0 ? spring.Name : spring.Bone;
                    var bone = spring.Bone.Length == 0 ? prefab.transform : prefab.transform.Find(spring.Bone);
                    if (bone == null) { left.Add(label); continue; }
                    if (JiggleSetup.Jiggled(prefab, bone)) continue;
                    // Each save reimports the prefab: skip a chain that can't fit before adding it.
                    if (used + JiggleSetup.NewChain(bone, prefab).Count > most) { left.Add(label); continue; }
                    try
                    {
                        // VRM stiffness runs 0 (loose) to about 4; ours 0..1.
                        JiggleSetup.AddRig(prefab, spring.Bone, Mathf.Clamp01(0.25f + 0.15f * spring.Stiffness));
                    }
                    catch (InvalidOperationException)
                    {
                        left.Add(label);
                        continue;
                    }
                    used = SdkBridge.MeasureOf(prefab).JiggleBones;
                    if (used <= most) continue;
                    // The count came out higher than the chain suggested: take it back off.
                    var rig = bone.GetComponents<JiggleRig>().LastOrDefault();
                    if (rig != null) JiggleSetup.RemoveRig(prefab, rig);
                    used = SdkBridge.MeasureOf(prefab).JiggleBones;
                    left.Add(label);
                }
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                left.Add("the rest (an error stopped it)");
            }
            return left;
        }
    }
}
