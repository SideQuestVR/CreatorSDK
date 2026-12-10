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
        static string Label(VrmInfo.Spring spring) =>
            spring.Name.Length > 0 ? spring.Name : spring.Bone.Substring(spring.Bone.LastIndexOf('/') + 1);

        internal static List<string> AddSprings(GameObject prefab, VrmInfo info)
        {
            var left = new List<string>();
            try
            {
                var most = SdkBridge.LimitsFor(SafetyLevel.FullTrust).JiggleBones;
                var used = SdkBridge.MeasureOf(prefab).JiggleBones;
                // Whole groups in the VRM's order: a skirt or a pair of pigtails jiggles together or stays still together.
                foreach (var group in info.Springs.GroupBy(s => s.Group ?? s.Bone))
                {
                    var springs = group.Select(s => (s, bone: s.Bone.Length == 0 ? prefab.transform : prefab.transform.Find(s.Bone))).ToList();
                    var label = Label(group.First()) + (springs.Count > 1 ? $" (+{springs.Count - 1})" : "");
                    var adding = springs.Where(p => p.bone != null && !JiggleSetup.Jiggled(prefab, p.bone)).ToList();
                    // Each save reimports the prefab: skip a group that can't fit before adding any of it.
                    if (springs.Any(p => p.bone == null) || used + adding.Sum(p => JiggleSetup.NewChain(p.bone, prefab).Count) > most)
                    {
                        left.Add(label);
                        continue;
                    }
                    var rigs = new List<Transform>();
                    try
                    {
                        foreach (var (spring, bone) in adding)
                        {
                            // VRM stiffness runs 0 (loose) to about 4; ours 0..1.
                            JiggleSetup.AddRig(prefab, spring.Bone, Mathf.Clamp01(0.25f + 0.15f * spring.Stiffness));
                            rigs.Add(bone);
                        }
                    }
                    catch (InvalidOperationException) { }
                    used = SdkBridge.MeasureOf(prefab).JiggleBones;
                    if (rigs.Count == adding.Count && used <= most) continue;
                    // Not all of it went on, or it counted higher than its chains suggested: take the group back off.
                    foreach (var bone in rigs)
                        if (bone.GetComponents<JiggleRig>().LastOrDefault() is JiggleRig rig) JiggleSetup.RemoveRig(prefab, rig);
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
