using System.Collections.Generic;
using BS.Security;
using UnityEngine;

namespace BS.AvatarCreator
{
    /// <summary>The Creator SDK's avatar rules and safety limits, in the shapes the Creator's pages use.</summary>
    internal static class SdkBridge
    {
        internal struct Measure
        {
            internal long Triangles, DataBytes;
            internal int Materials, JiggleBones, Lights, AudioSources, ParticleSystems;
        }

        /// <summary>What the Builder would refuse (problems) and what it would warn about, judged by the SDK's own avatar rules.</summary>
        internal static List<string> Problems(GameObject root, List<string> warnings, out int bones, out bool humanoid)
        {
            var problems = BundleAvatarRules.Problems(root, out var summary, warnings);
            bones = summary?.Bones ?? 0;
            humanoid = summary != null && summary.Humanoid;
            return problems;
        }

        internal static Measure MeasureOf(GameObject root)
        {
            var m = ContentSafety.MeasureOf(root);
            return new Measure
            {
                Triangles = m.Triangles, DataBytes = m.DataBytes, Materials = m.Materials, JiggleBones = m.JiggleBones,
                Lights = m.Lights, AudioSources = m.AudioSources, ParticleSystems = m.ParticleSystems,
            };
        }

        internal static Measure LimitsFor(SafetyLevel level)
        {
            var l = ContentSafety.LimitsFor(PlayerContentKind.Avatar, level);
            return new Measure
            {
                Triangles = l.Triangles, DataBytes = l.DataBytes, Materials = l.Materials, JiggleBones = l.JiggleBones,
                Lights = l.Lights, AudioSources = l.AudioSources, ParticleSystems = l.ParticleSystems,
            };
        }

        /// <summary>Why <paramref name="version"/> can't be the version for <paramref name="level"/>; null when it fits.</summary>
        internal static string FitProblem(GameObject version, SafetyLevel level) => ContentSafety.FitProblem(version, PlayerContentKind.Avatar, level);

        /// <summary>
        /// The version a viewer at <paramref name="level"/> gets (the level's own or the next safer that fits), as the app picks
        /// it before stripping; null when none fits, with <paramref name="reason"/> saying why.
        /// </summary>
        internal static GameObject VersionFor(GameObject root, SafetyLevel level, out string reason)
        {
            var choice = ContentSafety.Choose(root, PlayerContentKind.Avatar, level);
            reason = choice.Reason;
            return choice.Version;
        }

        /// <summary>
        /// Takes off another player's copy what <paramref name="level"/> doesn't run, as the app does for each viewer.
        /// Only for a preview copy: never the creator's prefab.
        /// </summary>
        internal static void StripFor(GameObject copy, SafetyLevel level, List<string> notes) =>
            ContentSafety.Strip(copy, PlayerContentKind.Avatar, level, notes);

        /// <summary>The bones one jiggle rig moves, counted as the SDK counts them for the limits.</summary>
        internal static int JiggleBonesOf(Component rig) => ContentSafety.JiggleBonesOf(rig);
    }
}
