using System;
using System.Collections.Generic;
using UnityEngine;

namespace BS.Security
{
    /// <summary>
    /// What a custom avatar may be made of: one humanoid prefab its wearer brings into every room, which everyone there loads.
    /// Default deny, by exact name. Its components and script assets, and the safety level at which another player's copy keeps
    /// each, come from Bridge~/content-components.txt (ContentRules.g.cs); its graphs' list from
    /// Bridge~/vs-avatar-allowlist.frozen.txt. The Builder's Avatars tab, the check
    /// before a bundle loads (<see cref="BasisPreLoadCheck"/> Kind.Avatar) and the copy before it wakes all judge by it.
    /// An avatar moves with its wearer's body: no physics, colliders, joints or things to hold.
    /// </summary>
    internal static class BundleAvatarRules
    {
        /// <summary>Stamped into an avatar when it is built. Raise it when a list or limit here changes.</summary>
        /// <remarks>2: the safety levels (roles by level, cloth, timelines, Full Trust components, jiggle bones not rigs).
        /// 3: BS.BSAvatarFit (the Builder's alignment with the robot), on the version's root only.
        /// 4: BS.BSAvatarMenu (emotes: humanoid clips; toggles: parts shown and hidden), on the root only.</remarks>
        internal const int Version = 4;

        internal const int MaxGameObjects = 1500;
        /// <summary>Everyone in the room draws it, Quest included: one limit for both platforms (one prefab builds both).</summary>
        internal const int MaxTriangles = 70000;
        internal const int WarnTriangles = 32000;
        internal const int MaxMaterials = 16;
        internal const int WarnMaterials = 4;
        internal const int MaxBones = 256;
        internal const int MaxLights = 1;
        internal const int MaxAudioSources = 2;
        internal const int MaxParticleSystems = 6;
        internal const int MaxParticles = 1000;
        /// <summary>Bones its jiggle rigs move, all together (<see cref="ContentSafety.JiggleBonesOf"/>): Full Trust's count.</summary>
        internal const int MaxJiggleBones = 24;
        /// <summary>Metres, before the app scales it to its wearer.</summary>
        internal const float MaxHeight = 3f;
        internal const float MaxWidth = 4f;
        internal const float MaxLightRange = 5f;
        internal const float MaxLightIntensity = 2f;
        internal const float MaxAudioRange = 10f;
        /// <summary>What one platform's part may come to unpacked, textures and meshes mostly.</summary>
        internal const long MaxDataBytes = 64L * 1024 * 1024;
        /// <summary>Compressed sound in one platform's part.</summary>
        internal const long MaxAudioBytes = 5L * 1024 * 1024;

        /// <summary>Unity's own class ids an avatar's file may hold; scripts (114) are judged by name besides.</summary>
        internal static readonly HashSet<int> Classes = new HashSet<int>
        {
            1, 4, 224, // GameObject, Transform, RectTransform
            21, 48, 28, 89, 117, 187, 188, // Material, Shader, Texture2D, Cubemap, Texture3D, Texture2DArray, CubemapArray
            23, 33, 43, 137, 212, 213, // MeshRenderer, MeshFilter, Mesh, SkinnedMeshRenderer, SpriteRenderer, Sprite
            687078895, // SpriteAtlas
            96, 120, 198, 199, 205, 102, 128, // TrailRenderer, LineRenderer, ParticleSystem, ParticleSystemRenderer, LODGroup, TextMesh, Font
            74, 90, 91, 95, 111, 221, 319, // AnimationClip, Avatar, AnimatorController, Animator, Animation, AnimatorOverrideController, AvatarMask
            82, 83, 108, // AudioSource, AudioClip, Light
            114, 115, 142, 150, // MonoBehaviour, MonoScript, AssetBundle, PreloadData
            BundleObjectRules.ConstraintClasses.Position, BundleObjectRules.ConstraintClasses.Rotation, BundleObjectRules.ConstraintClasses.Scale,
            BundleObjectRules.ConstraintClasses.Parent, BundleObjectRules.ConstraintClasses.Aim, BundleObjectRules.ConstraintClasses.LookAt,
            // What the safety levels added, less the joints: an avatar has no physics of its own.
            BundleObjectRules.LevelClasses.SpriteMask, BundleObjectRules.LevelClasses.BillboardRenderer, BundleObjectRules.LevelClasses.BillboardAsset,
            BundleObjectRules.LevelClasses.Cloth, BundleObjectRules.LevelClasses.PlayableDirector,
            BundleObjectRules.LevelClasses.Camera, BundleObjectRules.LevelClasses.RenderTexture, BundleObjectRules.LevelClasses.ReflectionProbe,
            BundleObjectRules.LevelClasses.VideoPlayer, BundleObjectRules.LevelClasses.VideoClip,
        };

        /// <summary>What an avatar's animations may change: its parts' places and looks, and its own Animator (expressions).</summary>
        internal static readonly HashSet<int> AnimatedClasses = new HashSet<int>
        {
            1, 4, 224, 95, // GameObject, Transform, RectTransform, Animator
            23, 137, 212, 120, 96, // MeshRenderer, SkinnedMeshRenderer, SpriteRenderer, LineRenderer, TrailRenderer
        };

        static ContentProfile profile;

        internal static ContentProfile Profile => profile ??= new ContentProfile(PlayerContentKind.Avatar, "Avatar", "an avatar", Version,
            MaxGameObjects, MaxDataBytes, MaxAudioBytes, ContentRules.AvatarComponents, ContentRules.AvatarAssets, Classes, AnimatedClasses);

        internal static string ListHash => Profile.ListHash;

        internal static ContentRole RoleOf(string typeName) => Profile.RoleOf(typeName);

        /// <summary>What an avatar holds, for its limits and for showing.</summary>
        internal sealed class Summary
        {
            internal int GameObjects, Materials, Bones, Lights, AudioSources, ParticleSystems, JiggleBones;
            internal long Triangles, Particles;
            internal bool HasGraphs, Humanoid;
            internal Bounds Bounds;

            /// <summary>The same numbers in an object's summary, for what the Builder shows and sends about it.</summary>
            internal BundleObjectRules.Summary AsObjectSummary() => new BundleObjectRules.Summary
            {
                GameObjects = GameObjects, Materials = Materials, Lights = Lights, AudioSources = AudioSources,
                ParticleSystems = ParticleSystems, JiggleBones = JiggleBones, Triangles = Triangles, Particles = Particles,
                HasGraphs = HasGraphs, Bounds = Bounds,
            };
        }

        /// <summary>
        /// Everything that keeps <paramref name="root"/> (a prefab, or a copy that has not woken) from being an avatar, in plain
        /// words; empty when it may be one. <paramref name="warnings"/> gets what is allowed but worth knowing.
        /// </summary>
        internal static List<string> Problems(GameObject root, out Summary summary, List<string> warnings = null)
        {
            var problems = new List<string>();
            summary = new Summary();
            if (root == null)
            {
                problems.Add("There is no prefab.");
                return problems;
            }
            var refused = new SortedDictionary<string, string>(StringComparer.Ordinal);
            var materials = new HashSet<Material>();
            var bones = new HashSet<Transform>();
            var placed = new SortedSet<string>(StringComparer.Ordinal);
            var missing = false;
            foreach (var transform in root.GetComponentsInChildren<Transform>(true))
            {
                summary.GameObjects++;
                foreach (var component in transform.GetComponents<Component>())
                {
                    if (component == null)
                    {
                        missing = true;
                        continue;
                    }
                    var name = component.GetType().FullName ?? "";
                    if (RoleOf(name) == ContentRole.Refused)
                    {
                        refused[name] = transform.name;
                        continue;
                    }
                    var misplaced = BundleObjectRules.VariantsProblem(component, root) ?? FitProblem(component, root)
                                    ?? EmotesProblem(component, root) ?? BundleObjectRules.CameraProblem(component as Camera, transform.name);
                    if (misplaced != null) placed.Add(misplaced);
                    Count(component, summary, materials, bones);
                }
            }
            summary.Materials = materials.Count;
            summary.Bones = bones.Count;
            summary.Bounds = BundleObjectRules.BoundsOf(root);
            var animator = root.GetComponent<Animator>();
            summary.Humanoid = animator != null && animator.avatar != null && animator.avatar.isValid && animator.avatar.isHuman;

            if (!summary.Humanoid) problems.Add("It needs a humanoid rig: an Animator on the prefab's root, with a model whose Rig is set to Humanoid.");
            if (missing) problems.Add("A script on it is missing. Remove the missing script.");
            foreach (var pair in refused) problems.Add(BundleObjectRules.ShortName(pair.Key) + " can't be in an avatar (on \"" + pair.Value + "\").");
            problems.AddRange(placed);
            const string who = "avatars";
            BundleObjectRules.Limit(problems, summary.GameObjects, MaxGameObjects, "GameObjects", who);
            BundleObjectRules.Limit(problems, summary.Triangles, MaxTriangles, "triangles", who);
            BundleObjectRules.Limit(problems, summary.Materials, MaxMaterials, "materials", who);
            BundleObjectRules.Limit(problems, summary.Bones, MaxBones, "bones", who);
            BundleObjectRules.Limit(problems, summary.Lights, MaxLights, "lights", who);
            BundleObjectRules.Limit(problems, summary.AudioSources, MaxAudioSources, "audio sources", who);
            BundleObjectRules.Limit(problems, summary.ParticleSystems, MaxParticleSystems, "particle systems", who);
            BundleObjectRules.Limit(problems, summary.Particles, MaxParticles, "particles at once", who);
            BundleObjectRules.Limit(problems, summary.JiggleBones, MaxJiggleBones, "jiggle bones", who);
            var size = summary.Bounds.size;
            if (!(size.y <= MaxHeight)) problems.Add($"It is {size.y:0.#} m tall; avatars may be up to {MaxHeight:0} m before they are scaled to their wearer.");
            if (!(Mathf.Max(size.x, size.z) <= MaxWidth)) problems.Add($"It is {Mathf.Max(size.x, size.z):0.#} m across; avatars may be up to {MaxWidth:0} m.");
#if UNITY_EDITOR
            BundleObjectRules.AuthoringProblems(root, problems, MaxDataBytes, "an avatar's", "Avatars");
            EmoteProblems(root, problems);
#endif
            if (warnings != null)
            {
                if (summary.Triangles > WarnTriangles && summary.Triangles <= MaxTriangles)
                    warnings.Add($"{summary.Triangles:N0} triangles is a lot for an avatar: under {WarnTriangles:N0} runs well on Quest when a room is full.");
                if (summary.Materials > WarnMaterials && summary.Materials <= MaxMaterials)
                    warnings.Add($"{summary.Materials} materials: each is drawn on its own. Combine them into an atlas where you can.");
            }
            return problems;
        }

        internal const string FitType = "BS.BSAvatarFit";

        /// <summary>
        /// <see cref="FitType"/> anywhere but the avatar's root: the Builder puts it on the root of each version it builds, and it
        /// poses that root's own bones. Null when it may be.
        /// </summary>
        internal static string FitProblem(Component component, GameObject root) =>
            component != null && component.transform != root.transform && component.GetType().FullName == FitType
                ? "BS Avatar Fit is on \"" + component.name + "\". The Builder adds it to the root of what it builds; remove it."
                : null;

        /// <summary><see cref="BSAvatarMenu"/> anywhere but the avatar's root. Null when it may be.</summary>
        internal static string EmotesProblem(Component component, GameObject root) =>
            component is BSAvatarMenu && component.transform != root.transform
                ? "BS Avatar Menu is on \"" + component.name + "\". The emotes and toggles belong on the avatar's root."
                : null;

#if UNITY_EDITOR
        /// <summary>Each emote within its limits, and its clip only moving the humanoid body (no events, nothing else animated).</summary>
        static void EmoteProblems(GameObject root, List<string> problems)
        {
            if (!root.TryGetComponent<BSAvatarMenu>(out var list)) return;
            if (list.toggles != null)
            {
                if (list.toggles.Length > BSAvatarMenu.MaxToggles)
                    problems.Add($"It has {list.toggles.Length} toggles; an avatar may have up to {BSAvatarMenu.MaxToggles}.");
                foreach (var toggle in list.toggles)
                {
                    var problem = BSAvatarMenu.Problem(toggle, root.transform);
                    if (problem != null) problems.Add(problem);
                }
            }
            if (list.emotes == null) return;
            if (list.emotes.Length > BSAvatarMenu.MaxEmotes)
                problems.Add($"It has {list.emotes.Length} emotes; an avatar may have up to {BSAvatarMenu.MaxEmotes}.");
            foreach (var emote in list.emotes)
            {
                var problem = BSAvatarMenu.Problem(emote, root.transform);
                if (problem != null)
                {
                    problems.Add(problem);
                    continue;
                }
                var clip = emote.clip;
                if (UnityEditor.AnimationUtility.GetAnimationEvents(clip).Length > 0 || UnityEditor.AnimationUtility.GetObjectReferenceCurveBindings(clip).Length > 0)
                {
                    problems.Add("The emote \"" + emote.name + "\" has events or swaps assets; an emote only moves the body.");
                    continue;
                }
                foreach (var binding in UnityEditor.AnimationUtility.GetCurveBindings(clip))
                {
                    if (binding.type == typeof(Animator) && string.IsNullOrEmpty(binding.path)) continue;
                    problems.Add("The emote \"" + emote.name + "\" animates more than the humanoid body (" + (binding.type?.Name ?? "a missing type") + " on \"" + binding.path + "\"); an emote only moves the body.");
                    break;
                }
            }
        }
#endif

        static void Count(Component component, Summary summary, HashSet<Material> materials, HashSet<Transform> bones)
        {
            switch (component)
            {
                case Renderer renderer:
                    foreach (var material in renderer.sharedMaterials)
                    {
                        if (material != null) materials.Add(material);
                    }
                    if (renderer is SkinnedMeshRenderer skinned)
                    {
                        summary.Triangles += BundleObjectRules.TrianglesOf(skinned.sharedMesh);
                        foreach (var bone in skinned.bones)
                        {
                            if (bone != null) bones.Add(bone);
                        }
                    }
                    if (renderer is ParticleSystemRenderer drawn && drawn.renderMode == ParticleSystemRenderMode.Mesh && drawn.TryGetComponent<ParticleSystem>(out var drawnBy))
                    {
                        var most = 0L;
                        var meshes = new Mesh[drawn.meshCount];
                        for (var i = drawn.GetMeshes(meshes) - 1; i >= 0; i--) most = Math.Max(most, BundleObjectRules.TrianglesOf(meshes[i]));
                        summary.Triangles += most * Math.Min(drawnBy.main.maxParticles, MaxParticles + 1);
                    }
                    break;
                case MeshFilter filter:
                    summary.Triangles += BundleObjectRules.TrianglesOf(filter.sharedMesh);
                    break;
                case Light _:
                    summary.Lights++;
                    break;
                case AudioSource _:
                    summary.AudioSources++;
                    break;
                case ParticleSystem particles:
                    summary.ParticleSystems++;
                    summary.Particles += Math.Max(0, particles.main.maxParticles);
                    break;
            }
            var type = component.GetType();
            if (type.FullName == BundleObjectRules.JiggleRigType) summary.JiggleBones += ContentSafety.JiggleBonesOf(component);
            if (Array.IndexOf(BundleObjectRules.GraphComponents, type.FullName) >= 0 && type.Name != "Variables") summary.HasGraphs = true;
        }
    }
}
