using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

namespace BS.Security
{
    /// <summary>
    /// What an inventory object may be made of: one prefab that players bring into other people's worlds. Default deny, by
    /// exact name, stricter than worlds. The same lists are used by the Inventory Builder (what a creator is told), the
    /// check before a bundle loads, and the instance before it wakes.
    /// </summary>
    internal static class BundleObjectRules
    {
        /// <summary>Stamped into an object when it is built. Raise it when a list or limit here changes.</summary>
        internal const int Version = 1;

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

        /// <summary>Every component an object may carry, by full type name.</summary>
        internal static readonly HashSet<string> Components = new HashSet<string>(StringComparer.Ordinal)
        {
            "UnityEngine.Transform", "UnityEngine.RectTransform",
            "UnityEngine.MeshFilter", "UnityEngine.MeshRenderer", "UnityEngine.SkinnedMeshRenderer", "UnityEngine.SpriteRenderer",
            "UnityEngine.LineRenderer", "UnityEngine.TrailRenderer", "UnityEngine.ParticleSystem", "UnityEngine.ParticleSystemRenderer",
            "UnityEngine.LODGroup", "UnityEngine.TextMesh",
            "UnityEngine.Animator", "UnityEngine.Animation", "UnityEngine.AudioSource", "UnityEngine.Light",
            "UnityEngine.Rigidbody", "UnityEngine.BoxCollider", "UnityEngine.SphereCollider", "UnityEngine.CapsuleCollider", "UnityEngine.MeshCollider",
            "UnityEngine.Rendering.Universal.UniversalAdditionalLightData",
            "TMPro.TextMeshPro", "TMPro.TMP_SubMesh",
            "BS.BSObjectId", "BS.BSText", "BS.BSBillboard", "BS.BSLight", "BS.BSRigidbody", "BS.BSPhysicMaterial",
            "BS.BSPhysicsMaterial", "BS.BSBoxCollider", "BS.BSSphereCollider", "BS.BSCapsuleCollider", "BS.BSMeshCollider",
            "BS.BSGrababble", "BS.BSGrabHandle",
            "Unity.VisualScripting.ScriptMachine", "Unity.VisualScripting.StateMachine", "Unity.VisualScripting.Variables",
        };

        /// <summary>Script assets (ScriptableObjects) an object may carry, by full type name.</summary>
        internal static readonly HashSet<string> ScriptAssets = new HashSet<string>(StringComparer.Ordinal)
        {
            "TMPro.TMP_FontAsset", "TMPro.TMP_SpriteAsset", "TMPro.TMP_ColorGradient",
            "Unity.VisualScripting.ScriptGraphAsset", "Unity.VisualScripting.StateGraphAsset",
        };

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
        };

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

        static string listHash;

        /// <summary>Changes with every list and limit a verdict depends on: a kept verdict made under others is judged again.</summary>
        internal static string ListHash
        {
            get
            {
                if (listHash != null) return listHash;
                var text = new StringBuilder().Append(Version).Append('/').Append(MaxGameObjects).Append('/').Append(MaxDataBytes).Append('/').Append(MaxAudioBytes);
                foreach (var list in new[] { Components, ScriptAssets })
                {
                    var sorted = new List<string>(list);
                    sorted.Sort(StringComparer.Ordinal);
                    text.Append('\n').Append(string.Join("\n", sorted));
                }
                var classes = new List<int>(Classes);
                classes.Sort();
                text.Append('\n').Append(string.Join(",", classes));
                classes = new List<int>(AnimatedClasses);
                classes.Sort();
                text.Append('\n').Append(string.Join(",", classes));
#if GREENFIELD_PROJECT
                text.Append('\n').Append(Unity.VisualScripting.BanterStubsAllowed.ObjectListHash);
#endif
                using (var sha = SHA256.Create())
                {
                    var hash = sha.ComputeHash(Encoding.UTF8.GetBytes(text.ToString()));
                    return listHash = BitConverter.ToString(hash, 0, 4).Replace("-", "").ToLowerInvariant();
                }
            }
        }

        /// <summary>Every type Unity could bind must be on a list by its own name; a missing script never is.</summary>
        internal static bool IsAllowedScript(Type[] candidates)
        {
            if (candidates == null || candidates.Length == 0) return false;
            foreach (var type in candidates)
            {
                var name = type.FullName ?? "";
                if (!Components.Contains(name) && !ScriptAssets.Contains(name)) return false;
            }
            return true;
        }

        // What an object's graphs may be made of. The client has the list; elsewhere the Inventory Builder's panel reads it
        // (VsObjectAllowed), and a name nothing has is refused everywhere.

        /// <summary>A "$type" in a graph: every node type it could name must be listed, and it must name something.</summary>
        internal static bool IsAllowedNode(string typeName)
        {
            var candidates = BundleTypeResolver.ResolveSerializedType(typeName);
            if (candidates == null || candidates.Length == 0) return false;
#if GREENFIELD_PROJECT
            foreach (var type in candidates)
            {
                if (typeof(Unity.VisualScripting.IGraphElement).IsAssignableFrom(type) && !Unity.VisualScripting.BanterStubsAllowed.IsNodeTypeInObject(type)) return false;
            }
#endif
            return true;
        }

        /// <summary>A type a graph holds as a value.</summary>
        internal static bool IsAllowedTypeValue(string typeName)
        {
            var candidates = BundleTypeResolver.ResolveSerializedType(typeName);
            if (candidates == null || candidates.Length == 0) return false;
#if GREENFIELD_PROJECT
            foreach (var type in candidates)
            {
                if (!Unity.VisualScripting.BanterStubsAllowed.IsAllowedTypeValueInObject(type)) return false;
            }
#endif
            return true;
        }

        /// <summary>A member a graph uses: listed, in some use, on every type its target could name.</summary>
        internal static bool IsAllowedMember(string targetType, string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            var candidates = BundleTypeResolver.ResolveSerializedType(targetType);
            if (candidates == null || candidates.Length == 0) return false;
#if GREENFIELD_PROJECT
            foreach (var type in candidates)
            {
                if (!Unity.VisualScripting.BanterStubsAllowed.IsMemberListedInObjects(type.FullName + "." + name)) return false;
            }
#endif
            return true;
        }

        /// <summary>What an object holds, for its limits and for showing.</summary>
        internal sealed class Summary
        {
            internal int GameObjects, Materials, Lights, AudioSources, ParticleSystems, Rigidbodies, Colliders;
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
                    if (!Components.Contains(name))
                    {
                        refused[name] = transform.name;
                        continue;
                    }
                    Count(component, summary, materials);
                }
            }
            summary.Materials = materials.Count;
            summary.Bounds = BoundsOf(root);

            if (missing) problems.Add("A script on it is missing. Remove the missing script.");
            foreach (var pair in refused) problems.Add(ShortName(pair.Key) + " can't be in an object (on \"" + pair.Value + "\").");
            Limit(problems, summary.GameObjects, MaxGameObjects, "GameObjects");
            Limit(problems, summary.Triangles, MaxTriangles, "triangles");
            Limit(problems, summary.Materials, MaxMaterials, "materials");
            Limit(problems, summary.Lights, MaxLights, "lights");
            Limit(problems, summary.AudioSources, MaxAudioSources, "audio sources");
            Limit(problems, summary.ParticleSystems, MaxParticleSystems, "particle systems");
            Limit(problems, summary.Particles, MaxParticles, "particles at once");
            Limit(problems, summary.Rigidbodies, MaxRigidbodies, "rigidbodies");
            Limit(problems, summary.Colliders, MaxColliders, "colliders");
            var size = summary.Bounds.size;
            var longest = Mathf.Max(size.x, size.y, size.z);
            if (longest > MaxSize || float.IsNaN(longest)) problems.Add($"It is {longest:0.#} m long; objects may be up to {MaxSize:0} m.");
#if UNITY_EDITOR
            AuthoringProblems(root, problems);
#endif
            if (warnings != null && summary.Triangles > WarnTriangles && summary.Triangles <= MaxTriangles)
                warnings.Add($"{summary.Triangles:N0} triangles is a lot for an object: under {WarnTriangles:N0} runs well on Quest.");
            return problems;
        }

        static void Limit(List<string> problems, long count, long max, string what)
        {
            if (count > max) problems.Add($"It has {count:N0} {what}; objects may have up to {max:N0}.");
        }

        static string ShortName(string typeName)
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
                    if (renderer is ParticleSystemRenderer drawn && drawn.renderMode == ParticleSystemRenderMode.Mesh && drawn.TryGetComponent<ParticleSystem>(out var drawnBy))
                    {
                        var most = 0L;
                        var meshes = new Mesh[drawn.meshCount];
                        for (var i = drawn.GetMeshes(meshes) - 1; i >= 0; i--) most = Math.Max(most, TrianglesOf(meshes[i]));
                        summary.Triangles += most * Math.Min(drawnBy.main.maxParticles, MaxParticles + 1);
                    }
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
            if (Array.IndexOf(GraphComponents, component.GetType().FullName) >= 0 && component.GetType().Name != "Variables") summary.HasGraphs = true;
        }

        static long TrianglesOf(Mesh mesh)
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
        static void AuthoringProblems(GameObject root, List<string> problems)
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
                if (UnityEditor.AnimationUtility.GetAnimationEvents(clip).Length > 0) problems.Add("The animation \"" + clip.name + "\" has events, which objects can't use.");
                var refused = new SortedSet<string>(StringComparer.Ordinal);
                foreach (var bindings in new[] { UnityEditor.AnimationUtility.GetCurveBindings(clip), UnityEditor.AnimationUtility.GetObjectReferenceCurveBindings(clip) })
                {
                    foreach (var binding in bindings)
                    {
                        if (Array.IndexOf(animatedTypes, binding.type) < 0) refused.Add(binding.type?.Name ?? "a missing type");
                    }
                }
                foreach (var name in refused) problems.Add("The animation \"" + clip.name + "\" changes " + name + ". Animations in objects move and show parts; they can't change that.");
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
                        problems.Add(behaviour.GetType().Name + " on \"" + behaviour.name + "\" calls something from an event. Objects can't use events.");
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
            if (bytes > MaxDataBytes)
                problems.Add($"Its textures and meshes come to {bytes / 1048576} MB in memory; an object's may come to {MaxDataBytes / 1048576} MB. Lower their Max Size, and compress them.");
        }
#endif

        /// <summary>About what a texture takes up on the graphics card.</summary>
        internal static long BytesOf(Texture texture)
        {
            if (texture == null) return 0;
            var pixels = (double)texture.width * texture.height;
            if (texture is Cubemap || texture is CubemapArray) pixels *= 6;
            if (texture is Texture2DArray array) pixels *= array.depth;
            if (texture is CubemapArray cubemaps) pixels *= cubemaps.cubemapCount;
            if (texture is Texture3D volume) pixels *= volume.depth;
            if (texture.mipmapCount > 1) pixels *= 4.0 / 3.0;
            var format = texture.graphicsFormat;
            var block = Math.Max(1u, UnityEngine.Experimental.Rendering.GraphicsFormatUtility.GetBlockWidth(format) * UnityEngine.Experimental.Rendering.GraphicsFormatUtility.GetBlockHeight(format));
            return (long)(pixels * UnityEngine.Experimental.Rendering.GraphicsFormatUtility.GetBlockSize(format) / block);
        }

        internal static long BytesOf(Mesh mesh)
        {
            if (mesh == null) return 0;
            var bytes = 0L;
            for (var i = 0; i < mesh.vertexBufferCount; i++) bytes += (long)mesh.vertexCount * mesh.GetVertexBufferStride(i);
            return bytes + TrianglesOf(mesh) * 3 * (mesh.indexFormat == UnityEngine.Rendering.IndexFormat.UInt32 ? 4 : 2);
        }

        /// <summary>About what the textures and meshes of a prefab take up.</summary>
        internal static long BytesOf(GameObject root)
        {
            if (root == null) return 0;
            var seen = new HashSet<UnityEngine.Object>();
            var bytes = 0L;
            void AddTexture(Texture texture)
            {
                if (texture != null && seen.Add(texture)) bytes += BytesOf(texture);
            }
            void AddMesh(Mesh mesh)
            {
                if (mesh != null && seen.Add(mesh)) bytes += BytesOf(mesh);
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
