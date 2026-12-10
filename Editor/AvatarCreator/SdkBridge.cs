using System;
using System.Collections.Generic;
using System.Reflection;
using BS.Security;
using UnityEditor;
using UnityEngine;

namespace BS.AvatarCreator
{
    /// <summary>
    /// The Creator SDK internals the prototype uses, reached by reflection so the SDK stays untouched. Goes away when the
    /// window moves into BS.SDKEditor.
    /// </summary>
    internal static class SdkBridge
    {
        const BindingFlags Any = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        static readonly Assembly Sdk = typeof(SafetyLevel).Assembly;
        static readonly Type Rules = Sdk.GetType("BS.Security.BundleAvatarRules", true);
        static readonly Type Safety = Sdk.GetType("BS.Security.ContentSafety", true);
        static readonly object AvatarKind = Enum.Parse(Sdk.GetType("BS.Security.PlayerContentKind", true), "Avatar");

        internal struct Measure
        {
            internal long Triangles, DataBytes;
            internal int Materials, JiggleBones, Lights, AudioSources, ParticleSystems;
        }

        /// <summary>What the Builder would refuse (problems) and what it would warn about, judged by the SDK's own avatar rules.</summary>
        internal static List<string> Problems(GameObject root, List<string> warnings, out int bones, out bool humanoid)
        {
            var args = new object[] { root, null, warnings };
            var problems = (List<string>)Rules.GetMethod("Problems", Any).Invoke(null, args);
            var summary = args[1];
            bones = summary != null ? (int)summary.GetType().GetField("Bones", Any).GetValue(summary) : 0;
            humanoid = summary != null && (bool)summary.GetType().GetField("Humanoid", Any).GetValue(summary);
            return problems;
        }

        internal static Measure MeasureOf(GameObject root)
        {
            var m = Safety.GetMethod("MeasureOf", Any).Invoke(null, new object[] { root });
            return new Measure
            {
                Triangles = Get<long>(m, "Triangles"), DataBytes = Get<long>(m, "DataBytes"), Materials = Get<int>(m, "Materials"),
                JiggleBones = Get<int>(m, "JiggleBones"), Lights = Get<int>(m, "Lights"), AudioSources = Get<int>(m, "AudioSources"),
                ParticleSystems = Get<int>(m, "ParticleSystems"),
            };
        }

        internal static Measure LimitsFor(SafetyLevel level)
        {
            var l = Safety.GetMethod("LimitsFor", Any).Invoke(null, new[] { AvatarKind, level });
            return new Measure
            {
                Triangles = Get<int>(l, "Triangles"), DataBytes = Get<long>(l, "DataBytes"), Materials = Get<int>(l, "Materials"),
                JiggleBones = Get<int>(l, "JiggleBones"), Lights = Get<int>(l, "Lights"), AudioSources = Get<int>(l, "AudioSources"),
                ParticleSystems = Get<int>(l, "ParticleSystems"),
            };
        }

        /// <summary>Why <paramref name="version"/> can't be the version for <paramref name="level"/>; null when it fits.</summary>
        internal static string FitProblem(GameObject version, SafetyLevel level)
        {
            var method = Safety.GetMethod("FitProblem", Any, null, new[] { typeof(GameObject), AvatarKind.GetType(), typeof(SafetyLevel) }, null);
            return (string)method.Invoke(null, new[] { version, AvatarKind, level });
        }

        /// <summary>
        /// The version a viewer at <paramref name="level"/> gets (the level's own or the next safer that fits), as the app picks
        /// it before stripping; null when none fits, with <paramref name="reason"/> saying why.
        /// </summary>
        internal static GameObject VersionFor(GameObject root, SafetyLevel level, out string reason)
        {
            var choice = Safety.GetMethod("Choose", Any).Invoke(null, new object[] { root, AvatarKind, level });
            var type = choice.GetType();
            reason = (string)type.GetField("Reason", Any).GetValue(choice);
            return (GameObject)type.GetField("Version", Any).GetValue(choice);
        }

        /// <summary>
        /// Takes off another player's copy what <paramref name="level"/> doesn't run, as the app does for each viewer.
        /// Only for a preview copy: never the creator's prefab.
        /// </summary>
        internal static void StripFor(GameObject copy, SafetyLevel level, List<string> notes) =>
            Safety.GetMethod("Strip", Any).Invoke(null, new object[] { copy, AvatarKind, level, notes });

        /// <summary>The bones one jiggle rig moves, counted as the SDK counts them for the limits.</summary>
        internal static int JiggleBonesOf(Component rig) => (int)Safety.GetMethod("JiggleBonesOf", Any).Invoke(null, new object[] { rig });

        /// <summary>Opens the Builder's Avatars tab with <paramref name="prefab"/> in every slot it fits. False when the tab isn't showing.</summary>
        internal static bool OpenInBuilder(GameObject prefab)
        {
            BuilderWindow.ShowTab(BuilderTab.Avatars);
            var window = EditorWindow.GetWindow<BuilderWindow>();
            var view = typeof(BuilderWindow).GetField("avatarsView", Any)?.GetValue(window);
            var setPrefab = view?.GetType().GetMethod("SetPrefab", Any);
            if (setPrefab == null) return false;
            setPrefab.Invoke(view, new object[] { prefab, true });
            return Equals(typeof(BuilderWindow).GetField("activeTab", Any)?.GetValue(window), BuilderTab.Avatars);
        }

        static T Get<T>(object o, string field) => (T)Convert.ChangeType(o.GetType().GetField(field, Any).GetValue(o), typeof(T));
    }
}
