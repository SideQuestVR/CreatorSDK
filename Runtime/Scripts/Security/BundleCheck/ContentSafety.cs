using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace BS.Security
{
    /// <summary>
    /// How much of another player's custom avatar or inventory object runs on this device. Off (not shown) is a setting, not a
    /// level. The owner's own copy (the wearer's, the spawner's) always has everything, whatever anyone's level.
    /// </summary>
    public enum SafetyLevel : byte
    {
        /// <summary>Remote copies: no scripts, the Safe components, the 15 built-in shaders.</summary>
        Safe = 1,
        /// <summary>Remote copies: scripts (owner-only nodes stay the owner's), the Balanced components, their own shaders.</summary>
        Balanced = 2,
        /// <summary>Remote copies: everything the owner's copy has. The riskiest.</summary>
        FullTrust = 3,
    }

    /// <summary>What another player's copy may come to at one level.</summary>
    internal sealed class SafetyLimits
    {
        internal int Triangles, Materials, ParticleSystems, Particles, Lights, AudioSources, JiggleBones;
        /// <summary>Trail and line renderers together; -1: no count of their own (objects).</summary>
        internal int TrailsAndLines = -1;
        internal long DataBytes;
    }

    /// <summary>What one version of some content comes to, measured on the prefab or on a copy that has not woken.</summary>
    internal sealed class SafetyMeasure
    {
        internal long Triangles, Particles, DataBytes;
        internal int Materials, ParticleSystems, Lights, AudioSources, JiggleBones, TrailsAndLines;
    }

    /// <summary>What can keep a version from a level: what can't be taken off a copy.</summary>
    internal enum SafetyLimit
    {
        Triangles,
        Materials,
        DataBytes,
    }

    /// <summary>One limit of a level that a version is over: what it has, and what the level allows.</summary>
    internal struct SafetyExcess
    {
        internal SafetyLimit Limit;
        internal long Has, Allows;
    }

    /// <summary>One slot looked at for a viewer: no version made for it, or the limits of the viewer's level its version is over.</summary>
    internal sealed class SafetyVerdict
    {
        internal SafetyLevel Slot;
        internal bool Missing;
        /// <summary>Empty: it fits (or is <see cref="Missing"/>).</summary>
        internal List<SafetyExcess> Over = new List<SafetyExcess>();
    }

    /// <summary>The version a viewer gets, and why when there is none or it isn't the one for their level.</summary>
    internal struct SafetyChoice
    {
        /// <summary>The prefab (a child of the loaded root, or the root itself) to copy; null: none fits.</summary>
        internal GameObject Version;
        /// <summary>The level that version was made for.</summary>
        internal SafetyLevel MadeFor;
        /// <summary>Empty when the viewer's own level's version was used.</summary>
        internal string Reason;
        /// <summary>
        /// The slots that were missing or didn't fit, the viewer's own first, then the safer ones. A prefab in a second slot isn't
        /// judged again: one root made before the levels is one verdict.
        /// </summary>
        internal List<SafetyVerdict> Refused;
        /// <summary>The root has no versions of its own (made before the levels): one prefab in every slot.</summary>
        internal bool OneVersion;
    }

    /// <summary>
    /// The safety levels (Shane, 2026-12-08): the limits of each, which version of a piece of content a viewer gets, and what
    /// is taken off another player's copy before it wakes. One rule for PC and Quest.
    /// </summary>
    internal static class ContentSafety
    {
        const long MB = 1024L * 1024;

        // Index by (int)SafetyLevel; 0 unused.
        static readonly SafetyLimits[] avatarLimits =
        {
            null,
            new SafetyLimits { Triangles = 32000, Materials = 4, ParticleSystems = 1, Particles = 30, Lights = 0, AudioSources = 0, JiggleBones = 12, TrailsAndLines = 0, DataBytes = 32 * MB },
            new SafetyLimits { Triangles = 50000, Materials = 8, ParticleSystems = 2, Particles = 200, Lights = 1, AudioSources = 2, JiggleBones = 16, TrailsAndLines = 2, DataBytes = 48 * MB },
            new SafetyLimits { Triangles = 70000, Materials = 16, ParticleSystems = 4, Particles = 300, Lights = 1, AudioSources = 2, JiggleBones = 24, TrailsAndLines = 4, DataBytes = 64 * MB },
        };

        static readonly SafetyLimits[] objectLimits =
        {
            null,
            new SafetyLimits { Triangles = 32000, Materials = 4, ParticleSystems = 0, Particles = 0, Lights = 0, AudioSources = 0, JiggleBones = 12, DataBytes = 32 * MB },
            new SafetyLimits { Triangles = 50000, Materials = 8, ParticleSystems = 1, Particles = 100, Lights = 1, AudioSources = 2, JiggleBones = 16, DataBytes = 48 * MB },
            new SafetyLimits { Triangles = 70000, Materials = 16, ParticleSystems = 2, Particles = 200, Lights = 4, AudioSources = 4, JiggleBones = 24, DataBytes = 64 * MB },
        };

        /// <summary>The default for players who haven't chosen: Safe on Quest (Android), Balanced elsewhere.</summary>
        internal static SafetyLevel DeviceDefault =>
#if UNITY_ANDROID && !UNITY_EDITOR
            SafetyLevel.Safe;
#else
            SafetyLevel.Balanced;
#endif

        internal static SafetyLimits LimitsFor(PlayerContentKind kind, SafetyLevel level) =>
            (kind == PlayerContentKind.Avatar ? avatarLimits : objectLimits)[Clamp(level)];

        static int Clamp(SafetyLevel level) => Math.Max(1, Math.Min(3, (int)level));

        /// <summary>Whether another player's copy at <paramref name="level"/> keeps a component of this role.</summary>
        internal static bool RemoteKeeps(ContentRole role, SafetyLevel level) => role != ContentRole.Refused && (int)role <= Clamp(level);

        /// <summary>Whether another player's copy runs its scripts at all.</summary>
        internal static bool RemoteRunsScripts(SafetyLevel level) => level >= SafetyLevel.Balanced;

        /// <summary>Whether another player's copy runs the nodes marked for the owner's copy (attach, haptics, the player's info).</summary>
        internal static bool RemoteRunsOwnerNodes(SafetyLevel level) => level >= SafetyLevel.FullTrust;

        /// <summary>Whether another player's copy keeps its own shaders; at Safe it is drawn with the 15 built-in ones.</summary>
        internal static bool RemoteKeepsShaders(SafetyLevel level) => level >= SafetyLevel.Balanced;

        internal static string Name(SafetyLevel level) =>
            level == SafetyLevel.Safe ? "Safe" : level == SafetyLevel.Balanced ? "Balanced" : "Full Trust";

        // ------------------------------------------------------------------------------------------------------- versions

        /// <summary>
        /// The version another player at <paramref name="level"/> gets from a loaded root: the one made for their level, else the
        /// next safer one that exists, each only if it fits their level's limits. A root without <see cref="BSContentVariants"/>
        /// (made before the levels) is the same prefab in all three slots.
        /// </summary>
        internal static SafetyChoice Choose(GameObject loadedRoot, PlayerContentKind kind, SafetyLevel level)
        {
            var choice = new SafetyChoice { Reason = "", Refused = new List<SafetyVerdict>() };
            if (loadedRoot == null) return choice;
            var variants = loadedRoot.GetComponent<BSContentVariants>();
            choice.OneVersion = variants == null;
            var limits = LimitsFor(kind, level);
            var reasons = new List<string>();
            var judged = new List<GameObject>();
            for (var at = Clamp(level); at >= 1; at--)
            {
                var made = (SafetyLevel)at;
                var candidate = variants != null ? variants.For(made) : loadedRoot;
                if (candidate == null)
                {
                    choice.Refused.Add(new SafetyVerdict { Slot = made, Missing = true });
                    reasons.Add("no " + Name(made) + " version");
                    continue;
                }
                // The same prefab in a safer slot too: it didn't fit above, and the limits are the viewer's either way.
                if (judged.Contains(candidate)) continue;
                judged.Add(candidate);
                var over = Excesses(MeasureFor(candidate, limits), limits);
                if (over.Count > 0)
                {
                    choice.Refused.Add(new SafetyVerdict { Slot = made, Over = over });
                    reasons.Add((choice.OneVersion ? "it " : "the " + Name(made) + " version ") + Describe(over, Name(level)));
                    continue;
                }
                choice.Version = candidate;
                choice.MadeFor = made;
                choice.Reason = at == Clamp(level) ? "" : string.Join("; ", reasons);
                return choice;
            }
            choice.Reason = string.Join("; ", reasons);
            return choice;
        }

        /// <summary>
        /// The least trusting level above <paramref name="level"/> at which another player would get one of a loaded root's
        /// versions; null when none would, Full Trust included.
        /// </summary>
        internal static SafetyLevel? ShownFrom(GameObject loadedRoot, PlayerContentKind kind, SafetyLevel level)
        {
            for (var at = Clamp(level) + 1; at <= 3; at++)
            {
                if (Choose(loadedRoot, kind, (SafetyLevel)at).Version != null) return (SafetyLevel)at;
            }
            return null;
        }

        /// <summary>The version the owner's own copy is: the most trusting one there is (no level limits apply to it).</summary>
        internal static GameObject OwnersVersion(GameObject loadedRoot, out SafetyLevel madeFor)
        {
            madeFor = SafetyLevel.FullTrust;
            if (loadedRoot == null) return null;
            var variants = loadedRoot.GetComponent<BSContentVariants>();
            if (variants == null) return loadedRoot;
            for (var at = 3; at >= 1; at--)
            {
                var candidate = variants.For((SafetyLevel)at);
                if (candidate == null) continue;
                madeFor = (SafetyLevel)at;
                return candidate;
            }
            return null;
        }

        /// <summary>
        /// Every limit of a level a version is over, triangles first; empty when it fits. Only what can't be taken off counts:
        /// triangles, materials, data. Lights, sounds, particles and jiggle bones past the level's counts are taken off the copy
        /// instead (<see cref="Strip"/>).
        /// </summary>
        internal static List<SafetyExcess> Excesses(SafetyMeasure measure, SafetyLimits limits)
        {
            var over = new List<SafetyExcess>();
            if (measure.Triangles > limits.Triangles) over.Add(new SafetyExcess { Limit = SafetyLimit.Triangles, Has = measure.Triangles, Allows = limits.Triangles });
            if (measure.Materials > limits.Materials) over.Add(new SafetyExcess { Limit = SafetyLimit.Materials, Has = measure.Materials, Allows = limits.Materials });
            if (measure.DataBytes > limits.DataBytes) over.Add(new SafetyExcess { Limit = SafetyLimit.DataBytes, Has = measure.DataBytes, Allows = limits.DataBytes });
            return over;
        }

        /// <summary>
        /// What keeps a version from a level, in plain words ("has 82,000 triangles (Safe allows 32,000) and 6 materials (Safe
        /// allows 4)"); null when it fits.
        /// </summary>
        internal static string FitProblem(SafetyMeasure measure, SafetyLimits limits, string levelName)
        {
            var over = Excesses(measure, limits);
            return over.Count == 0 ? null : Describe(over, levelName);
        }

        /// <summary>"has 82,000 triangles (Safe allows 32,000), 6 materials (Safe allows 4) and 40 MB of meshes and textures (Safe allows 32 MB)".</summary>
        static string Describe(List<SafetyExcess> over, string levelName)
        {
            var parts = new List<string>(over.Count);
            foreach (var excess in over)
            {
                switch (excess.Limit)
                {
                    case SafetyLimit.Triangles:
                        parts.Add($"{excess.Has:N0} triangles ({levelName} allows {excess.Allows:N0})");
                        break;
                    case SafetyLimit.Materials:
                        parts.Add($"{excess.Has} materials ({levelName} allows {excess.Allows})");
                        break;
                    default:
                        parts.Add($"{Megabytes(excess.Has)} MB of meshes and textures ({levelName} allows {Megabytes(excess.Allows)} MB)");
                        break;
                }
            }
            var last = parts.Count - 1;
            return "has " + (last == 0 ? parts[0] : string.Join(", ", parts.GetRange(0, last)) + " and " + parts[last]);
        }

        /// <summary>Whole megabytes, rounded up: 64 MB and a byte is over 64 MB, so it can't read as 64.</summary>
        internal static long Megabytes(long bytes) => (bytes + MB - 1) / MB;

        internal static string FitProblem(GameObject version, PlayerContentKind kind, SafetyLevel level) =>
            FitProblem(MeasureFor(version, LimitsFor(kind, level)), LimitsFor(kind, level), Name(level));

        /// <summary>
        /// Measures a prefab, or a copy that has not woken (inactive parts included), as made: mesh particles count at their
        /// systems' full Max Particles. (One method of this name: the Avatar Creator finds it by name.)
        /// </summary>
        internal static SafetyMeasure MeasureOf(GameObject root) => Measure(root, null);

        /// <summary>
        /// The same, as another player's copy at a level with <paramref name="limits"/> comes out: mesh particles count as that
        /// copy draws them, its particle systems past the level's count taken off and their particles clamped, as
        /// <see cref="Strip"/> does.
        /// </summary>
        internal static SafetyMeasure MeasureFor(GameObject root, SafetyLimits limits) => Measure(root, limits);

        static SafetyMeasure Measure(GameObject root, SafetyLimits limits)
        {
            var m = new SafetyMeasure();
            if (root == null) return m;
            var materials = new HashSet<Material>();
            var systems = 0;
            var particlesLeft = limits != null ? (long)limits.Particles : long.MaxValue;
            foreach (var component in root.GetComponentsInChildren<Component>(true))
            {
                switch (component)
                {
                    case Renderer renderer:
                        foreach (var material in renderer.sharedMaterials)
                            if (material != null) materials.Add(material);
                        if (renderer is TrailRenderer || renderer is LineRenderer) m.TrailsAndLines++;
                        if (renderer is SkinnedMeshRenderer skinned) m.Triangles += BundleObjectRules.TrianglesOf(skinned.sharedMesh);
                        break;
                    case MeshFilter filter:
                        m.Triangles += BundleObjectRules.TrianglesOf(filter.sharedMesh);
                        break;
                    case Light _:
                        m.Lights++;
                        break;
                    case AudioSource _:
                        m.AudioSources++;
                        break;
                    case ParticleSystem particles:
                        m.ParticleSystems++;
                        var made = (long)Math.Max(0, particles.main.maxParticles);
                        m.Particles += made;
                        // Each particle drawn as a mesh is that mesh's triangles; Strip's order and clamping.
                        var drawn = made;
                        if (limits != null)
                        {
                            if (++systems > limits.ParticleSystems || particlesLeft <= 0) drawn = 0;
                            else
                            {
                                drawn = Math.Min(made, particlesLeft);
                                particlesLeft -= drawn;
                            }
                        }
                        if (drawn > 0) m.Triangles += BundleObjectRules.MeshParticleTrianglesOf(particles.GetComponent<ParticleSystemRenderer>()) * drawn;
                        break;
                }
                if (component != null && component.GetType().FullName == BundleObjectRules.JiggleRigType) m.JiggleBones += JiggleBonesOf(component);
            }
            m.Materials = materials.Count;
            // Alike on every platform, so a PC, a Quest and the Builder agree.
            m.DataBytes = BundleObjectRules.LevelBytesOf(root);
            return m;
        }

        // ------------------------------------------------------------------------------------------------------ jiggle bones

        static FieldInfo rigDataField;
        static FieldInfo rootBoneField, excludeRootField, excludedField;

        /// <summary>
        /// The bones one jiggle rig moves: its root bone's tree, less its excluded branches (and the root when excluded). The SDK
        /// names the package's type rather than referencing it, so its data is read by its field names; when they can't be read,
        /// the rig's own tree counts.
        /// </summary>
        internal static int JiggleBonesOf(Component rig)
        {
            if (rig == null) return 0;
            Transform root = null;
            var excludeRoot = false;
            Transform[] excluded = null;
            try
            {
                rigDataField ??= rig.GetType().GetField("jiggleRigData", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                var data = rigDataField?.GetValue(rig);
                if (data != null)
                {
                    var type = data.GetType();
                    rootBoneField ??= type.GetField("rootBone");
                    excludeRootField ??= type.GetField("excludeRoot");
                    excludedField ??= type.GetField("excludedTransforms");
                    root = rootBoneField?.GetValue(data) as Transform;
                    excludeRoot = excludeRootField?.GetValue(data) is bool b && b;
                    excluded = excludedField?.GetValue(data) as Transform[];
                }
            }
            catch (Exception)
            {
                root = null;
            }
            if (root == null) return rig.transform.GetComponentsInChildren<Transform>(true).Length;
            var skip = excluded != null ? new HashSet<Transform>(excluded) : null;
            var count = 0;
            var stack = new Stack<Transform>();
            stack.Push(root);
            while (stack.Count > 0 && count < 100000)
            {
                var t = stack.Pop();
                if (t == null || (skip != null && skip.Contains(t))) continue;
                if (!(t == root && excludeRoot)) count++;
                for (var i = 0; i < t.childCount; i++) stack.Push(t.GetChild(i));
            }
            return count;
        }

        /// <summary>
        /// A camera of player content draws to a texture only: one with none would draw over the viewer's own view. Switched off
        /// on every copy (the owner's too) before it wakes; the Builder refuses one, but a bundle can be made without the Builder.
        /// </summary>
        internal static void DisableScreenCameras(GameObject content)
        {
            if (content == null) return;
            foreach (var camera in content.GetComponentsInChildren<Camera>(true))
                if (camera != null && camera.targetTexture == null) camera.enabled = false;
        }

#if GREENFIELD_PROJECT
        /// <summary>
        /// Marks a copy of player content (its root): a world's graphs and the page bridge then can't add components or objects
        /// under it (Unity.VisualScripting.ContentRootMarker). Every copy, the owner's too.
        /// The marker lives in the Visual Scripting fork, which only the app has; creator projects run stock Visual Scripting.
        /// </summary>
        internal static void MarkAsPlayerContent(GameObject root)
        {
            if (root != null && root.GetComponent<Unity.VisualScripting.ContentRootMarker>() == null)
                root.AddComponent<Unity.VisualScripting.ContentRootMarker>();
        }
#endif

        /// <summary>
        /// Whether <paramref name="go"/> is part of a copy of player content (<c>MarkAsPlayerContent</c>). Only the app makes such
        /// copies, so in a creator project nothing is.
        /// </summary>
        internal static bool IsPlayerContent(GameObject go)
        {
#if GREENFIELD_PROJECT
            return Unity.VisualScripting.ContentRootMarker.IsInside(go);
#else
            return false;
#endif
        }

        /// <summary>
        /// What no copy of player content keeps, the owner's included: BS Light (Shane, 2026-12-08), which a page could drive and
        /// which kept extra lights from being taken off. Its lights stay as plain Lights, held to each level's count.
        /// </summary>
        internal static void RemoveEverywhere(GameObject content, List<string> notes = null)
        {
            if (content == null) return;
            var lights = content.GetComponentsInChildren<BSLight>(true);
            foreach (var light in lights)
                if (light != null) UnityEngine.Object.DestroyImmediate(light);
            if (lights.Length > 0) notes?.Add($"{lights.Length} BS Light(s) taken off (their lights stay)");
        }

        // ------------------------------------------------------------------------------------------------------------ strip

        /// <summary>
        /// Takes off another player's copy (inactive, not yet woken) what <paramref name="level"/> doesn't keep: components above
        /// the level (by the content table), then lights, sounds, particle systems, jiggle rigs, trails and lines past the level's counts (in
        /// hierarchy order), and clamps particle counts. Scripts at Safe go with their components. <paramref name="notes"/> gets
        /// one line for each kind of thing taken off. Never call it on the owner's own copy.
        /// </summary>
        internal static void Strip(GameObject content, PlayerContentKind kind, SafetyLevel level, List<string> notes)
        {
            if (content == null) return;
            var profile = kind == PlayerContentKind.Avatar ? BundleAvatarRules.Profile : BundleObjectRules.Profile;
            var limits = LimitsFor(kind, level);

            // Components the level doesn't keep (Transform never goes).
            var above = new List<Component>();
            foreach (var component in content.GetComponentsInChildren<Component>(true))
            {
                if (component == null || component is Transform) continue;
                if (component is BSContentVariants) continue;
                var role = profile.RoleOf(component.GetType().FullName);
                if (!RemoteKeeps(role, level)) above.Add(component);
            }
            if (above.Count > 0)
            {
                Remove(above);
                notes?.Add($"{above.Count} part(s) {Name(level)} doesn't run taken off");
            }

            var lights = 0;
            var lightsOff = new List<Component>();
            var sounds = 0;
            var soundsOff = new List<Component>();
            var systems = 0;
            var systemsOff = new List<Component>();
            var particlesLeft = (long)limits.Particles;
            var bones = 0;
            var rigsOff = new List<Component>();
            var drawn = 0;
            var drawnOff = new List<Component>();
            foreach (var component in content.GetComponentsInChildren<Component>(true))
            {
                switch (component)
                {
                    case Light light:
                        if (++lights > limits.Lights) lightsOff.Add(light);
                        break;
                    case AudioSource sound:
                        if (++sounds > limits.AudioSources) soundsOff.Add(sound);
                        break;
                    case TrailRenderer _:
                    case LineRenderer _:
                        if (limits.TrailsAndLines >= 0 && ++drawn > limits.TrailsAndLines) drawnOff.Add(component);
                        break;
                    case ParticleSystem particles:
                        if (++systems > limits.ParticleSystems || particlesLeft <= 0)
                        {
                            systemsOff.Add(particles);
                            break;
                        }
                        var main = particles.main;
                        var most = (int)Math.Min(Math.Max(0, main.maxParticles), particlesLeft);
                        if (most != main.maxParticles) main.maxParticles = most;
                        particlesLeft -= most;
                        break;
                }
                if (component != null && component.GetType().FullName == BundleObjectRules.JiggleRigType)
                {
                    var these = JiggleBonesOf(component);
                    if (bones + these > limits.JiggleBones) rigsOff.Add(component);
                    else bones += these;
                }
            }
            Off(lightsOff, "light(s)");
            Off(soundsOff, "sound(s)");
            Off(systemsOff, "particle system(s)");
            Off(rigsOff, "jiggle rig(s)");
            Off(drawnOff, "trail(s) and line(s)");

            void Off(List<Component> extras, string what)
            {
                if (extras.Count == 0) return;
                var with = new List<Component>(extras);
                // What only goes with them: a light's URP data, a particle system's renderer.
                foreach (var extra in extras)
                {
                    if (extra == null) continue;
                    foreach (var companion in extra.GetComponents<Component>())
                    {
                        if (companion == null || companion == extra || companion is Transform) continue;
                        var name = companion.GetType().FullName;
                        if ((extra is Light && name == "UnityEngine.Rendering.Universal.UniversalAdditionalLightData")
                            || (extra is ParticleSystem && companion is ParticleSystemRenderer))
                            with.Add(companion);
                    }
                }
                Remove(with);
                notes?.Add($"{extras.Count} {what} past {Name(level)}'s count taken off");
            }
        }

        /// <summary>
        /// Destroys these components, each after the ones on its GameObject that require it (a renderer before its particle
        /// system, Variables after its machine). Whatever requires one of them goes too: nothing is left switched off for a script
        /// to switch back on. Only what Unity itself won't let go of (none of player content's) is switched off.
        /// </summary>
        static void Remove(List<Component> components)
        {
            var left = new List<Component>(components);
            // What requires a component being removed can't work without it: it goes with it.
            for (var i = 0; i < left.Count && left.Count < 4096; i++)
            {
                var component = left[i];
                if (component == null) continue;
                foreach (var requirer in RequirersOf(component))
                    if (!left.Contains(requirer)) left.Add(requirer);
            }
            for (var pass = 0; pass < 8 && left.Count > 0; pass++)
            {
                for (var i = left.Count - 1; i >= 0; i--)
                {
                    var component = left[i];
                    if (component == null)
                    {
                        left.RemoveAt(i);
                        continue;
                    }
                    if (IsRequiredByAnother(component)) continue;
                    UnityEngine.Object.DestroyImmediate(component);
                    left.RemoveAt(i);
                }
            }
            foreach (var component in left)
            {
                if (component is Behaviour behaviour) behaviour.enabled = false;
                else if (component is Renderer renderer) renderer.enabled = false;
                else if (component is Collider collider) collider.enabled = false;
            }
        }

        static IEnumerable<Component> RequirersOf(Component component)
        {
            var type = component.GetType();
            foreach (var other in component.GetComponents<Component>())
            {
                if (other == null || other == component || other is Transform) continue;
                foreach (RequireComponent require in other.GetType().GetCustomAttributes(typeof(RequireComponent), true))
                {
                    if (Requires(require.m_Type0, type) || Requires(require.m_Type1, type) || Requires(require.m_Type2, type))
                    {
                        yield return other;
                        break;
                    }
                }
            }
        }

        static bool IsRequiredByAnother(Component component)
        {
            var type = component.GetType();
            foreach (var other in component.GetComponents<Component>())
            {
                if (other == null || other == component || other is Transform) continue;
                foreach (RequireComponent require in other.GetType().GetCustomAttributes(typeof(RequireComponent), true))
                {
                    if (Requires(require.m_Type0, type) || Requires(require.m_Type1, type) || Requires(require.m_Type2, type)) return true;
                }
            }
            return false;
        }

        static bool Requires(Type required, Type type) => required != null && required.IsAssignableFrom(type);
    }
}
