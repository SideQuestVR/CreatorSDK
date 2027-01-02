using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

namespace BS.Security
{
    /// <summary>
    /// What an inventory object may be made of: one prefab that players bring into other people's worlds. Default deny, by
    /// exact name, stricter than worlds. The same lists are used by the Builder's Inventory tab (what a creator is told), the
    /// check before a bundle loads, and the instance before it wakes. Its components and script assets, and on whose copy
    /// each may be (the safety level at which another player's copy keeps it), come from Bridge~/content-components.txt
    /// (ContentRules.g.cs); its graphs' list from Bridge~/vs-object-allowlist.frozen.txt.
    /// </summary>
    internal static class BundleObjectRules
    {
        /// <summary>Stamped into an object when it is built. Raise it when a list or limit here changes.</summary>
        /// <remarks>3: the safety levels (roles by level, joints, seats, Full Trust components, jiggle bones not rigs).
        /// 4: BS.BSBakedLighting (Balanced on objects). 5: one Script Machine and one Animator at most, each on the root.
        /// 6: <see cref="MaxAttachments"/>.</remarks>
        internal const int Version = 6;

        internal const int MaxGameObjects = 1000;
        internal const int MaxTriangles = 500000;
        internal const int WarnTriangles = 100000;
        internal const int MaxMaterials = 64;
        internal const int MaxLights = 4;
        internal const int MaxAudioSources = 4;
        internal const int MaxParticleSystems = 10;
        internal const int MaxParticles = 2000;
        /// <summary>The whole object moves as one.</summary>
        internal const int MaxRigidbodies = 1;
        internal const int MaxColliders = 64;
        /// <summary>
        /// Parts an object may attach to its owner, and parts one player has attached at once over all their objects. Not one of
        /// <see cref="Problems"/>, which the app runs too: an object made with more still loads, and attaches
        /// none. The Builder refuses it (ObjectUploadLogic.AttachmentProblems).
        /// </summary>
        internal const int MaxAttachments = 3;
        /// <summary>Metres along the longest side.</summary>
        internal const float MaxSize = 30f;
        internal const float MaxLightRange = 15f;
        internal const float MaxAudioRange = 20f;
        internal const float MaxLightIntensity = 5f;
        /// <summary>What one platform's part may come to unpacked, textures and meshes mostly.</summary>
        internal const long MaxDataBytes = 256L * 1024 * 1024;
        /// <summary>Compressed sound in one platform's part.</summary>
        internal const long MaxAudioBytes = 10L * 1024 * 1024;

        /// <summary>Scripts that run graphs: allowed in the file, and removed from the instance while scripts are off.</summary>
        internal static readonly string[] GraphComponents =
        {
            "Unity.VisualScripting.ScriptMachine", "Unity.VisualScripting.StateMachine", "Unity.VisualScripting.Variables",
        };

        /// <summary>Every component an object may carry, by full type name (others' copies keep some only at a level: <see cref="RoleOf"/>).</summary>
        internal static IEnumerable<string> Components => ContentRules.ObjectComponents.Keys;

        /// <summary>Script assets (ScriptableObjects) an object may carry, by full type name.</summary>
        internal static HashSet<string> ScriptAssets => ContentRules.ObjectAssets;

        /// <summary>Where a component of this full type name may be in an object.</summary>
        internal static ContentRole RoleOf(string typeName) => Profile.RoleOf(typeName);

        /// <summary>Bones its jiggle rigs move, all together (<see cref="ContentSafety.JiggleBonesOf"/>): Full Trust's count.</summary>
        internal const int MaxJiggleBones = 24;

        /// <summary>Named here: the Builder adds it to the root of what it builds, and nowhere else.</summary>
        internal const string VariantsType = "BS.BSContentVariants";

        /// <summary>Named, not referenced: the SDK doesn't depend on the jiggle physics package.</summary>
        internal const string JiggleRigType = "GatorDragonGames.JigglePhysics.JiggleRig";

        /// <summary>A BSGeometry's segment counts, and its knot's p and q, before it wakes: past these a shape is a lot of triangles.</summary>
        internal const int MaxGeometrySegments = 64;
        internal const int MaxGeometryKnotTurns = 8;
        /// <summary>Characters of a BSGeometry's point list (shape, curve, parametric points): a few hundred points.</summary>
        internal const int MaxGeometryPointsText = 4096;

        /// <summary>
        /// A BSGeometry's shape is made when it wakes, after its size and triangles were judged: everything that sizes it is
        /// bounded here, before then. Segments and turns are capped, a point list past <see cref="MaxGeometryPointsText"/> is
        /// dropped, and every length is kept to <paramref name="maxLength"/> metres.
        /// </summary>
        internal static void BoundGeometry(BSGeometry shape, float maxLength)
        {
            int Cap(int value, int most) => Mathf.Clamp(value, 1, most);
            float Length(float value) => float.IsNaN(value) ? 0f : Mathf.Clamp(value, 0f, maxLength);
            string Points(string text) => text != null && text.Length > MaxGeometryPointsText ? "" : text;
            var most = MaxGeometrySegments;
            shape.widthSegments = Cap(shape.widthSegments, most);
            shape.heightSegments = Cap(shape.heightSegments, most);
            shape.depthSegments = Cap(shape.depthSegments, most);
            shape.segments = Cap(shape.segments, most);
            shape.radialSegments = Cap(shape.radialSegments, most);
            shape.thetaSegments = Cap(shape.thetaSegments, most);
            shape.phiSegments = Cap(shape.phiSegments, most);
            shape.tubularSegments = Cap(shape.tubularSegments, most);
            shape.stacks = Cap(shape.stacks, most);
            shape.slices = Cap(shape.slices, most);
            shape.p = Cap(shape.p, MaxGeometryKnotTurns);
            shape.q = Cap(shape.q, MaxGeometryKnotTurns);
            shape.detail = float.IsNaN(shape.detail) ? 0f : Mathf.Clamp(shape.detail, 0f, 4f);
            shape.width = Length(shape.width);
            shape.height = Length(shape.height);
            shape.depth = Length(shape.depth);
            shape.radius = Length(shape.radius);
            shape.radiusTop = Length(shape.radiusTop);
            shape.radiusBottom = Length(shape.radiusBottom);
            shape.innerRadius = Length(shape.innerRadius);
            shape.outerRadius = Length(shape.outerRadius);
            shape.tube = Length(shape.tube);
            shape.shapePoints = Points(shape.shapePoints);
            shape.curvePoints = Points(shape.curvePoints);
            shape.parametricPoints = Points(shape.parametricPoints);
        }

        /// <summary>Unity's own class ids an object's file may hold; scripts (114) are judged by name besides.</summary>
        internal static readonly HashSet<int> Classes = new HashSet<int>
        {
            1, 4, 224, // GameObject, Transform, RectTransform
            21, 48, 28, 89, 117, 187, 188, // Material, Shader, Texture2D, Cubemap, Texture3D, Texture2DArray, CubemapArray
            23, 33, 43, 137, 212, 213, // MeshRenderer, MeshFilter, Mesh, SkinnedMeshRenderer, SpriteRenderer, Sprite
            687078895, // SpriteAtlas
            96, 120, 198, 199, 205, 102, 128, // TrailRenderer, LineRenderer, ParticleSystem, ParticleSystemRenderer, LODGroup, TextMesh, Font
            54, 64, 65, 135, 136, 134, // Rigidbody, MeshCollider, BoxCollider, SphereCollider, CapsuleCollider, PhysicsMaterial
            74, 90, 91, 95, 111, 221, 319, // AnimationClip, Avatar, AnimatorController, Animator, Animation, AnimatorOverrideController, AvatarMask
            82, 83, 108, // AudioSource, AudioClip, Light
            114, 115, 142, 150, // MonoBehaviour, MonoScript, AssetBundle, PreloadData
            ConstraintClasses.Position, ConstraintClasses.Rotation, ConstraintClasses.Scale,
            ConstraintClasses.Parent, ConstraintClasses.Aim, ConstraintClasses.LookAt,
            LevelClasses.SpriteMask, LevelClasses.BillboardRenderer, LevelClasses.BillboardAsset, LevelClasses.Cloth, LevelClasses.PlayableDirector,
            LevelClasses.HingeJoint, LevelClasses.FixedJoint, LevelClasses.SpringJoint, LevelClasses.ConfigurableJoint, LevelClasses.CharacterJoint,
            LevelClasses.Camera, LevelClasses.RenderTexture, LevelClasses.ReflectionProbe, LevelClasses.VideoPlayer, LevelClasses.VideoClip,
        };

        /// <summary>Unity's class ids of the animation constraints (ConstraintClassIdTests checks them against Unity's own).</summary>
        internal static class ConstraintClasses
        {
            internal const int Aim = 895512359, LookAt = 1183024399, Parent = 1773428102, Position = 1818360608, Rotation = 1818360609, Scale = 1818360610;
        }

        /// <summary>
        /// Unity's class ids of what the safety levels added (ContentRulesTests checks them against Unity's own). Which copies keep
        /// each component is the table's business; joints are objects' only. The camera, video and reflection probe are Full
        /// Trust's: a camera draws only into a texture of its own (<see cref="CameraProblem"/>).
        /// </summary>
        internal static class LevelClasses
        {
            internal const int Camera = 20, HingeJoint = 59, RenderTexture = 84, FixedJoint = 138, CharacterJoint = 144, SpringJoint = 145,
                ConfigurableJoint = 153, Cloth = 183, ReflectionProbe = 215, BillboardAsset = 226, BillboardRenderer = 227, PlayableDirector = 320,
                VideoPlayer = 328, VideoClip = 329, SpriteMask = 331;
        }

        /// <summary>
        /// A camera in player content draws into a texture of its own and nowhere else: one drawing to the screen would take over
        /// the view of every player whose copy keeps it. Null when it may be.
        /// </summary>
        internal static string CameraProblem(Camera camera, string where) =>
            camera != null && camera.targetTexture == null
                ? "The camera on \"" + where + "\" draws to the screen. In an object or avatar a camera draws only into a Render Texture: set its Output Texture."
                : null;

        /// <summary>
        /// <see cref="VariantsType"/> anywhere but the root: the Builder puts it on the root of what it builds, and a creator's
        /// prefab doesn't carry one. Null when it may be.
        /// </summary>
        internal static string VariantsProblem(Component component, GameObject root) =>
            component != null && component.transform != root.transform && component.GetType().FullName == VariantsType
                ? "BS Content Variants is on \"" + component.name + "\". The Builder adds it to the root of what it builds; remove it."
                : null;

        internal static bool IsAllowedClass(int classId) => Classes.Contains(classId);

        /// <summary>
        /// What an object's animations may change, by class id: its parts' places and looks. Lights, sounds, physics and
        /// scripts are settled when it is spawned.
        /// </summary>
        internal static readonly HashSet<int> AnimatedClasses = new HashSet<int>
        {
            1, 4, 224, 95, // GameObject, Transform, RectTransform, Animator (its parameters and muscles)
            23, 137, 212, 120, 96, // MeshRenderer, SkinnedMeshRenderer, SpriteRenderer, LineRenderer, TrailRenderer
        };

        internal static bool IsAnimatedClass(int classId) => AnimatedClasses.Contains(classId);

        static ContentProfile profile;

        /// <summary>All of the above as one profile, which the check before loading judges by.</summary>
        internal static ContentProfile Profile => profile ??= new ContentProfile(PlayerContentKind.Object, "Object", "an object", Version,
            MaxGameObjects, MaxDataBytes, MaxAudioBytes, ContentRules.ObjectComponents, ContentRules.ObjectAssets, Classes, AnimatedClasses);

        /// <summary>Changes with every list and limit a verdict depends on: a kept verdict made under others is judged again.</summary>
        internal static string ListHash => Profile.ListHash;

        /// <summary>Every type Unity could bind must be on a list by its own name; a missing script never is.</summary>
        internal static bool IsAllowedScript(Type[] candidates) => Profile.IsAllowedScript(candidates);

        /// <summary>A "$type" in a graph: every node type it could name must be listed, and it must name something.</summary>
        internal static bool IsAllowedNode(string typeName) => Profile.IsAllowedNode(typeName);

        /// <summary>A type a graph holds as a value.</summary>
        internal static bool IsAllowedTypeValue(string typeName) => Profile.IsAllowedTypeValue(typeName);

        /// <summary>A member a graph uses: listed, in some use, on every type its target could name.</summary>
        internal static bool IsAllowedMember(string targetType, string name) => Profile.IsAllowedMember(targetType, name);

        /// <summary>What an object holds, for its limits and for showing.</summary>
        internal sealed class Summary
        {
            internal int GameObjects, Materials, Lights, AudioSources, ParticleSystems, Rigidbodies, Colliders, JiggleBones;
            internal long Triangles, Particles;
            internal bool HasGraphs;
            internal Bounds Bounds;
        }

        /// <summary>
        /// Everything that keeps <paramref name="root"/> (a prefab, or an instance that has not woken) from being an object, in
        /// plain words; empty when it may be one. <paramref name="warnings"/> gets what is allowed but worth knowing.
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
            var placed = new SortedSet<string>(StringComparer.Ordinal);
            var missing = false;
            var scriptMachines = new List<Component>();
            var animators = new List<Component>();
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
                    var misplaced = VariantsProblem(component, root) ?? CameraProblem(component as Camera, transform.name);
                    if (misplaced != null) placed.Add(misplaced);
                    if (name == ScriptMachineType) scriptMachines.Add(component);
                    else if (component is Animator) animators.Add(component);
                    Count(component, summary, materials);
                }
            }
            summary.Materials = materials.Count;
            summary.Bounds = BoundsOf(root);

            if (missing) problems.Add("A script on it is missing. Remove the missing script.");
            foreach (var pair in refused) problems.Add(ShortName(pair.Key) + " can't be in an object (on \"" + pair.Value + "\").");
            problems.AddRange(placed);
            OneOnTheRoot(problems, scriptMachines, root, "Script Machine", "Script Machines");
            OneOnTheRoot(problems, animators, root, "Animator", "Animators");
            Limit(problems, summary.GameObjects, MaxGameObjects, "GameObjects");
            Limit(problems, summary.Triangles, MaxTriangles, "triangles");
            Limit(problems, summary.Materials, MaxMaterials, "materials");
            Limit(problems, summary.Lights, MaxLights, "lights");
            Limit(problems, summary.AudioSources, MaxAudioSources, "audio sources");
            Limit(problems, summary.ParticleSystems, MaxParticleSystems, "particle systems");
            Limit(problems, summary.Particles, MaxParticles, "particles at once");
            Limit(problems, summary.Rigidbodies, MaxRigidbodies, "rigidbodies");
            Limit(problems, summary.Colliders, MaxColliders, "colliders");
            Limit(problems, summary.JiggleBones, MaxJiggleBones, "jiggle bones");
            var size = summary.Bounds.size;
            var longest = Mathf.Max(size.x, size.y, size.z);
            if (longest > MaxSize || float.IsNaN(longest)) problems.Add($"It is {longest:0.#} m long; objects may be up to {MaxSize:0} m.");
#if UNITY_EDITOR
            AuthoringProblems(root, problems, MaxDataBytes, "an object's", "Objects");
#endif
            if (warnings != null && summary.Triangles > WarnTriangles && summary.Triangles <= MaxTriangles)
                warnings.Add($"{summary.Triangles:N0} triangles is a lot for an object: under {WarnTriangles:N0} runs well on Quest.");
            return problems;
        }

        /// <summary>Named, not referenced: the runtime has no Visual Scripting assembly reference here.</summary>
        internal const string ScriptMachineType = "Unity.VisualScripting.ScriptMachine";

        /// <summary>
        /// An object or avatar (<paramref name="what"/>) has at most one of <paramref name="found"/> (Script Machines or Animators), and it is on its root:
        /// at every safety level, the owner's copy too. The Builder won't upload one that breaks this, and the app won't show it.
        /// </summary>
        internal static void OneOnTheRoot(List<string> problems, List<Component> found, GameObject root, string one, string many, string what = "object")
        {
            var article = what.Length > 0 && "aeiou".IndexOf(what[0]) >= 0 ? "an " : "a ";
            if (found.Count > 1) problems.Add($"It has {found.Count} {many}; {article}{what} may have one, on its root (\"{root.name}\").");
            else if (found.Count == 1 && found[0].transform != root.transform)
                problems.Add($"Its {one} is on \"{found[0].name}\"; put it on the {what}'s root (\"{root.name}\").");
        }

        static void Limit(List<string> problems, long count, long max, string what) => Limit(problems, count, max, what, "objects");

        internal static void Limit(List<string> problems, long count, long max, string what, string who)
        {
            if (count > max) problems.Add($"It has {count:N0} {what}; {who} may have up to {max:N0}.");
        }

        internal static string ShortName(string typeName)
        {
            var dot = typeName.LastIndexOf('.');
            return dot < 0 ? typeName : typeName.Substring(dot + 1);
        }

        static void Count(Component component, Summary summary, HashSet<Material> materials)
        {
            switch (component)
            {
                case Renderer renderer:
                    foreach (var material in renderer.sharedMaterials)
                    {
                        if (material != null) materials.Add(material);
                    }
                    if (renderer is SkinnedMeshRenderer skinned) summary.Triangles += TrianglesOf(skinned.sharedMesh);
                    if (renderer is ParticleSystemRenderer drawn && drawn.TryGetComponent<ParticleSystem>(out var drawnBy))
                        summary.Triangles += MeshParticleTrianglesOf(drawn) * Math.Min(drawnBy.main.maxParticles, MaxParticles + 1);
                    break;
                case MeshFilter filter:
                    summary.Triangles += TrianglesOf(filter.sharedMesh);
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
                case Rigidbody _:
                    summary.Rigidbodies++;
                    break;
                case Collider _:
                    summary.Colliders++;
                    break;
            }
            if (component.GetType().FullName == JiggleRigType) summary.JiggleBones += ContentSafety.JiggleBonesOf(component);
            if (Array.IndexOf(GraphComponents, component.GetType().FullName) >= 0 && component.GetType().Name != "Variables") summary.HasGraphs = true;
        }

        /// <summary>The triangles one particle of a system drawn as meshes has (its largest mesh); 0 when it isn't drawn as meshes.</summary>
        internal static long MeshParticleTrianglesOf(ParticleSystemRenderer drawn)
        {
            if (drawn == null || drawn.renderMode != ParticleSystemRenderMode.Mesh) return 0;
            var most = 0L;
            var meshes = new Mesh[drawn.meshCount];
            for (var i = drawn.GetMeshes(meshes) - 1; i >= 0; i--) most = Math.Max(most, TrianglesOf(meshes[i]));
            return most;
        }

        internal static long TrianglesOf(Mesh mesh)
        {
            if (mesh == null) return 0;
            long indices = 0;
            for (var i = 0; i < mesh.subMeshCount; i++) indices += mesh.GetIndexCount(i);
            return indices / 3;
        }

#if UNITY_EDITOR
        static readonly Type[] animatedTypes =
        {
            typeof(GameObject), typeof(Transform), typeof(RectTransform), typeof(Animator), typeof(MeshRenderer), typeof(SkinnedMeshRenderer),
            typeof(SpriteRenderer), typeof(LineRenderer), typeof(TrailRenderer),
        };

        /// <summary>What the check of the built bundle refuses and a component list doesn't show.</summary>
        internal static void AuthoringProblems(GameObject root, List<string> problems, long maxDataBytes, string whose, string kindPlural)
        {
            var clips = new HashSet<AnimationClip>();
            foreach (var animator in root.GetComponentsInChildren<Animator>(true))
            {
                if (animator.runtimeAnimatorController != null) clips.UnionWith(animator.runtimeAnimatorController.animationClips);
            }
            foreach (var animation in root.GetComponentsInChildren<Animation>(true)) clips.UnionWith(UnityEditor.AnimationUtility.GetAnimationClips(animation.gameObject));
            foreach (var clip in clips)
            {
                if (clip == null) continue;
                if (UnityEditor.AnimationUtility.GetAnimationEvents(clip).Length > 0) problems.Add("The animation \"" + clip.name + "\" has events, which " + kindPlural.ToLowerInvariant() + " can't use.");
                // A material (or any asset) swapped in by an animation would come back with its own shader after the app swapped it out.
                if (UnityEditor.AnimationUtility.GetObjectReferenceCurveBindings(clip).Length > 0)
                    problems.Add("The animation \"" + clip.name + "\" swaps materials or sprites. Animations in " + kindPlural.ToLowerInvariant() + " can't swap assets: change colours and blend shapes instead.");
                var refused = new SortedSet<string>(StringComparer.Ordinal);
                foreach (var bindings in new[] { UnityEditor.AnimationUtility.GetCurveBindings(clip), UnityEditor.AnimationUtility.GetObjectReferenceCurveBindings(clip) })
                {
                    foreach (var binding in bindings)
                    {
                        if (Array.IndexOf(animatedTypes, binding.type) < 0) refused.Add(binding.type?.Name ?? "a missing type");
                    }
                }
                foreach (var name in refused) problems.Add("The animation \"" + clip.name + "\" changes " + name + ". Animations in " + kindPlural.ToLowerInvariant() + " move and show parts; they can't change that.");
            }

            foreach (var behaviour in root.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (behaviour == null) continue;
                using (var serialized = new UnityEditor.SerializedObject(behaviour))
                {
                    var property = serialized.GetIterator();
                    var enter = true;
                    while (property.Next(enter))
                    {
                        enter = property.propertyType == UnityEditor.SerializedPropertyType.Generic;
                        if (!property.isArray || property.name != "m_Calls" || !property.propertyPath.EndsWith("m_PersistentCalls.m_Calls", StringComparison.Ordinal)) continue;
                        if (property.arraySize == 0) continue;
                        problems.Add(behaviour.GetType().Name + " on \"" + behaviour.name + "\" calls something from an event. " + kindPlural + " can't use events.");
                        break;
                    }
                }
            }

            var bytes = 0L;
            foreach (var asset in UnityEditor.EditorUtility.CollectDependencies(new UnityEngine.Object[] { root }))
            {
                if (asset is Texture texture) bytes += BytesOf(texture);
                else if (asset is Mesh mesh) bytes += BytesOf(mesh);
            }
            if (bytes > maxDataBytes)
                problems.Add($"Its textures and meshes come to {bytes / 1048576} MB in memory; {whose} may come to {maxDataBytes / 1048576} MB. Lower their Max Size, and compress them.");
        }
#endif

        /// <summary>About what a texture takes up on the graphics card.</summary>
        internal static long BytesOf(Texture texture)
        {
            if (texture == null) return 0;
            var format = texture.graphicsFormat;
            var block = Math.Max(1u, UnityEngine.Experimental.Rendering.GraphicsFormatUtility.GetBlockWidth(format) * UnityEngine.Experimental.Rendering.GraphicsFormatUtility.GetBlockHeight(format));
            return (long)(PixelsOf(texture) * UnityEngine.Experimental.Rendering.GraphicsFormatUtility.GetBlockSize(format) / block);
        }

        /// <summary>Its pixels, every face, slice and mip level included.</summary>
        static double PixelsOf(Texture texture)
        {
            var pixels = (double)texture.width * texture.height;
            if (texture is Cubemap || texture is CubemapArray) pixels *= 6;
            if (texture is Texture2DArray array) pixels *= array.depth;
            if (texture is CubemapArray cubemaps) pixels *= cubemaps.cubemapCount;
            if (texture is Texture3D volume) pixels *= volume.depth;
            if (texture.mipmapCount > 1) pixels *= 4.0 / 3.0;
            return pixels;
        }

        /// <summary>Bytes a pixel of a compressed texture counts for the safety levels: 4 bits, about Quest's ASTC 6x6.</summary>
        internal const double LevelCompressedBytesPerPixel = 0.5;

        /// <summary>
        /// A texture counted the same on every platform, for the safety levels' data limit, which a PC, a Quest and the creator's
        /// Builder must agree on though each holds the texture in its own format. A compressed one counts 4 bits a pixel
        /// (<see cref="LevelCompressedBytesPerPixel"/>) whatever it was compressed to here (DXT, BC7, ASTC); an uncompressed one
        /// its own size, which is the same everywhere. A size set for one platform only still counts as that platform has it.
        /// </summary>
        internal static long LevelBytesOf(Texture texture)
        {
            if (texture == null) return 0;
            if (!UnityEngine.Experimental.Rendering.GraphicsFormatUtility.IsCompressedFormat(texture.graphicsFormat)) return BytesOf(texture);
            return (long)(PixelsOf(texture) * LevelCompressedBytesPerPixel);
        }

        internal static long BytesOf(Mesh mesh)
        {
            if (mesh == null) return 0;
            var bytes = 0L;
            for (var i = 0; i < mesh.vertexBufferCount; i++) bytes += (long)mesh.vertexCount * mesh.GetVertexBufferStride(i);
            return bytes + IndexBytesOf(mesh);
        }

        /// <summary>
        /// A mesh counted the same on every platform, for the safety levels: every vertex attribute as 32-bit numbers (a
        /// platform's vertex compression packs some smaller), and its indices.
        /// </summary>
        internal static long LevelBytesOf(Mesh mesh)
        {
            if (mesh == null) return 0;
            var perVertex = 0L;
            for (var i = 0; i < mesh.vertexAttributeCount; i++) perVertex += 4L * mesh.GetVertexAttribute(i).dimension;
            return mesh.vertexCount * perVertex + IndexBytesOf(mesh);
        }

        static long IndexBytesOf(Mesh mesh) => TrianglesOf(mesh) * 3 * (mesh.indexFormat == UnityEngine.Rendering.IndexFormat.UInt32 ? 4 : 2);

        /// <summary>About what the textures and meshes of a prefab take up.</summary>
        internal static long BytesOf(GameObject root) => BytesOf(root, false);

        /// <summary>
        /// The same, counted alike on every platform (<see cref="LevelBytesOf(Texture)"/>): the safety levels' data limit.
        /// Baked lightmaps (BS Baked Lighting) aren't counted: baking a prefab's light is rewarded (Shane, 2026-12-10).
        /// </summary>
        internal static long LevelBytesOf(GameObject root) => BytesOf(root, true);

        static long BytesOf(GameObject root, bool alike)
        {
            if (root == null) return 0;
            var seen = new HashSet<UnityEngine.Object>();
            var bytes = 0L;
            void AddTexture(Texture texture)
            {
                if (texture != null && seen.Add(texture)) bytes += alike ? LevelBytesOf(texture) : BytesOf(texture);
            }
            void AddMesh(Mesh mesh)
            {
                if (mesh != null && seen.Add(mesh)) bytes += alike ? LevelBytesOf(mesh) : BytesOf(mesh);
            }
            foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                if (renderer is SkinnedMeshRenderer skinned) AddMesh(skinned.sharedMesh);
                if (renderer is SpriteRenderer sprite && sprite.sprite != null) AddTexture(sprite.sprite.texture);
                foreach (var material in renderer.sharedMaterials)
                {
                    if (material == null || !seen.Add(material)) continue;
                    foreach (var name in material.GetTexturePropertyNameIDs()) AddTexture(material.GetTexture(name));
                }
            }
            foreach (var filter in root.GetComponentsInChildren<MeshFilter>(true)) AddMesh(filter.sharedMesh);
            foreach (var collider in root.GetComponentsInChildren<MeshCollider>(true)) AddMesh(collider.sharedMesh);
            return bytes;
        }

        /// <summary>
        /// The bounds of its renderers and colliders around the root's position, with the root's own rotation and scale. From
        /// their own local bounds, because an instance that has not woken has no world bounds yet.
        /// </summary>
        internal static Bounds BoundsOf(GameObject root)
        {
            var toRoot = Matrix4x4.Translate(-root.transform.position);
            var has = false;
            var bounds = new Bounds(Vector3.zero, Vector3.zero);
            void Add(Matrix4x4 matrix, Bounds local)
            {
                for (var i = 0; i < 8; i++)
                {
                    var corner = local.center + Vector3.Scale(local.extents, new Vector3((i & 1) * 2 - 1, (i & 2) - 1, (i & 4) / 2 - 1));
                    var point = matrix.MultiplyPoint3x4(corner);
                    if (!has) bounds = new Bounds(point, Vector3.zero);
                    else bounds.Encapsulate(point);
                    has = true;
                }
            }
            foreach (var filter in root.GetComponentsInChildren<MeshFilter>(true))
            {
                if (filter.sharedMesh != null) Add(toRoot * filter.transform.localToWorldMatrix, filter.sharedMesh.bounds);
            }
            foreach (var skinned in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var space = skinned.rootBone != null ? skinned.rootBone : skinned.transform;
                Add(toRoot * space.localToWorldMatrix, skinned.localBounds);
            }
            foreach (var sprite in root.GetComponentsInChildren<SpriteRenderer>(true))
            {
                if (sprite.sprite != null) Add(toRoot * sprite.transform.localToWorldMatrix, sprite.sprite.bounds);
            }
            foreach (var collider in root.GetComponentsInChildren<Collider>(true))
            {
                var matrix = toRoot * collider.transform.localToWorldMatrix;
                switch (collider)
                {
                    case BoxCollider box:
                        Add(matrix, new Bounds(box.center, box.size));
                        break;
                    case SphereCollider sphere:
                        Add(matrix, new Bounds(sphere.center, Vector3.one * sphere.radius * 2f));
                        break;
                    case CapsuleCollider capsule:
                        var size = Vector3.one * capsule.radius * 2f;
                        size[Mathf.Clamp(capsule.direction, 0, 2)] = Mathf.Max(capsule.height, capsule.radius * 2f);
                        Add(matrix, new Bounds(capsule.center, size));
                        break;
                    case MeshCollider mesh when mesh.sharedMesh != null:
                        Add(matrix, mesh.sharedMesh.bounds);
                        break;
                }
            }
            return bounds;
        }
    }
}
