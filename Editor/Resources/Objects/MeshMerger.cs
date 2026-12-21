using System.Collections.Generic;
using System.IO;
using System.Linq;
using BS.MeshShell;
using Unity.Collections;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace BS.SDKEditor.Objects
{
    /// <summary>
    /// Draws a version's meshes as one: every skinned and solid mesh goes into the face's skinned mesh (else the one with the
    /// most blend shapes, else the largest),
    /// one draw per material. A mesh attached to a bone rides that bone. Left as they are: parts a toggle or an animation
    /// switches, parts switched off, and a sprite face. Blend shapes keep their names (another mesh's get its name in front
    /// when they clash). The merged mesh is a new asset in "&lt;version&gt; Textures".
    /// </summary>
    internal static class MeshMerger
    {
        internal static string Merge(GameObject version)
        {
            var path = AssetDatabase.GetAssetPath(version);
            var folder = $"{Path.GetDirectoryName(path).Replace('\\', '/')}/{version.name} Textures";
            var root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                var renderers = Mergeable(root);
                if (renderers.Count < 2)
                {
                    // One mesh: the version still gets its own copy, so its LODs never touch the original's model.
                    if (renderers.Count == 0) return "meshes: nothing to merge";
                    var only = renderers[0];
                    var filter = only.GetComponent<MeshFilter>();
                    var source = only is SkinnedMeshRenderer s ? s.sharedMesh : filter.sharedMesh;
                    if (AssetDatabase.GetAssetPath(source).StartsWith(folder + "/")) return "meshes: nothing to merge";
                    var copy = Object.Instantiate(source);
                    copy.name = source.name;
                    if (!AssetDatabase.IsValidFolder(folder))
                        AssetDatabase.CreateFolder(Path.GetDirectoryName(folder).Replace('\\', '/'), Path.GetFileName(folder));
                    AssetDatabase.CreateAsset(copy, AssetDatabase.GenerateUniqueAssetPath($"{folder}/{version.name} Mesh.asset"));
                    if (only is SkinnedMeshRenderer skinned) skinned.sharedMesh = copy;
                    else filter.sharedMesh = copy;
                    PrefabUtility.SaveAsPrefabAsset(root, path);
                    AssetDatabase.SaveAssets();
                    return "meshes: one, copied for its LODs";
                }
                var face = root.GetComponentInChildren<BSAvatarFace>(true);
                // The face's mesh keeps its name and place, so what finds it by path (blinks, visemes) still does.
                var target = renderers.OfType<SkinnedMeshRenderer>().FirstOrDefault(r => face != null && r == face.mouth)
                             ?? renderers.OfType<SkinnedMeshRenderer>().OrderByDescending(r => r.sharedMesh.blendShapeCount)
                                 .ThenByDescending(r => r.sharedMesh.vertexCount).FirstOrDefault();
                if (target == null) return "meshes: no skinned mesh to merge into";
                var before = renderers.Count;
                var mesh = Build(target, renderers, out var bones, out var materials);
                if (!AssetDatabase.IsValidFolder(folder))
                    AssetDatabase.CreateFolder(Path.GetDirectoryName(folder).Replace('\\', '/'), Path.GetFileName(folder));
                AssetDatabase.CreateAsset(mesh, AssetDatabase.GenerateUniqueAssetPath($"{folder}/{version.name} Merged.asset"));

                var world = renderers.Select(r => r.bounds).Aggregate((a, b) => { a.Encapsulate(b); return a; });
                target.sharedMesh = mesh;
                target.bones = bones;
                target.sharedMaterials = materials;
                target.localBounds = LocalBounds(world, target.rootBone != null ? target.rootBone : target.transform);
                foreach (var renderer in renderers)
                {
                    if (renderer == target) continue;
                    var filter = renderer.GetComponent<MeshFilter>();
                    Object.DestroyImmediate(renderer);
                    if (filter != null) Object.DestroyImmediate(filter);
                }
                PrefabUtility.SaveAsPrefabAsset(root, path);
                AssetDatabase.SaveAssets();
                return $"meshes {before} → 1";
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        /// <summary>
        /// Gives the version's own meshes (those in "&lt;version&gt; Textures") a chain of LODs, so far-away copies draw fewer
        /// triangles. When the version is over <paramref name="maxTriangles"/>, the first LOD that fits becomes its full detail.
        /// </summary>
        internal static string AddLods(GameObject version, int maxTriangles, int lodCount = ShellLevels.Levels, BodyPhotos.Pair body = null)
        {
            var path = AssetDatabase.GetAssetPath(version);
            var folder = $"{Path.GetDirectoryName(path).Replace('\\', '/')}/{version.name} Textures/";
            var renderers = version.GetComponentsInChildren<Renderer>(true);
            var meshes = renderers.Select(r => r is SkinnedMeshRenderer s ? s.sharedMesh : r.GetComponent<MeshFilter>()?.sharedMesh)
                .Where(m => m != null && AssetDatabase.GetAssetPath(m).StartsWith(folder)).Distinct().ToList();
            if (meshes.Count == 0) return "LODs: no merged mesh";
            long Triangles(Mesh m, int lod) => Enumerable.Range(0, m.subMeshCount).Sum(s => (long)m.GetLod(s, Mathf.Min(lod, m.lodCount - 1)).indexCount / 3);
            var others = renderers.Select(r => r is SkinnedMeshRenderer s ? s.sharedMesh : r.GetComponent<MeshFilter>()?.sharedMesh)
                .Where(m => m != null && !meshes.Contains(m)).Distinct().Sum(m => (long)m.triangles.Length / 3);

            var heads = meshes.ToDictionary(m => m, m => HeadVertices(version, renderers, m));
            foreach (var mesh in meshes) Lods(mesh, lodCount, heads[mesh]);
            var start = 0;
            while (others + meshes.Sum(m => Triangles(m, start)) > maxTriangles && start < meshes.Max(m => m.lodCount) - 1) start++;
            if (start > 0)
            {
                // One mesh with a head: the body takes the cut, the head stays whole as long as that fits.
                if (meshes.Count == 1 && heads[meshes[0]] != null && FitWithHead(meshes[0], lodCount, heads[meshes[0]], maxTriangles - others)) { }
                else foreach (var mesh in meshes) Rebase(mesh, Mathf.Min(start, mesh.lodCount - 1));
                foreach (var mesh in meshes) Lods(mesh, lodCount, heads[mesh]);
            }
            // Last, as it adds vertices (the head mask above is per vertex): reduced levels keep their surfaces' normals.
            foreach (var mesh in meshes) ShellLods.KeepNormals(mesh);
            // The far levels: one closed shell instead of shards of every part.
            // Built with the arms in the T-pose: arms held down by its sides would melt into the body at a shell's few voxels.
            var poses = TPose(version, renderers, meshes);
            // Its front and back facing the photos (when there are some) in the avatar root's space.
            Matrix4x4 ToRoot(Mesh m) => renderers.Where(r => (r is SkinnedMeshRenderer s ? s.sharedMesh : null) == m)
                .Select(r => version.transform.worldToLocalMatrix * r.transform.localToWorldMatrix).DefaultIfEmpty(Matrix4x4.identity).First();
            var shells = meshes.Max(m => ShellLods.Apply(m, poses.TryGetValue(m, out var pose) ? pose : null, body, ToRoot(m)));
            foreach (var mesh in meshes) EditorUtility.SetDirty(mesh);
            AssetDatabase.SaveAssets();
            var total = others + meshes.Sum(m => Triangles(m, 0));
            var steps = meshes.Max(m => m.lodCount);
            var shellNote = shells > 0 ? $" ({shells} from a shell)" : "";
            return start > 0 ? $"{steps} LODs{shellNote} · reduced to {total:N0} triangles" : $"{steps} LODs{shellNote}";
        }

        /// <summary>
        /// <paramref name="lodCount"/> levels at most, where the head (its Head, Eye and Jaw bones' vertices) is whole on LOD 1 and reduced like the
        /// rest further off (<see cref="ShellLevels.FaceLevel"/>): the reduced levels, and the one made to fit a limit, take their triangles
        /// from the body, not from the eyes and mouth.
        /// </summary>
        static void Lods(Mesh mesh, int lodCount, bool[] head)
        {
            var split = Split(mesh, lodCount, head, out var curve);
            if (split == null)
            {
                // The limit counts the levels after LOD 0.
                MeshLodUtility.GenerateMeshLods(mesh, lodCount - 1);
                return;
            }
            var parts = new List<List<int[]>>();
            for (var s = 0; s < split.Count / 2; s++)
                parts.Add(Enumerable.Range(0, split[0].Count).Select(l => split[s * 2 + 1][l].Concat(split[s * 2][ShellLevels.FaceLevel(l)]).ToArray()).ToList());
            mesh.lodSelectionCurve = curve;
            ShellLods.SetLevels(mesh, parts);
        }

        /// <summary>
        /// Makes the mesh's full detail fit <paramref name="budget"/> triangles: the whole head with the most detailed body level
        /// that fits, else less of the head too. False when nothing fits.
        /// </summary>
        static bool FitWithHead(Mesh mesh, int lodCount, bool[] head, long budget)
        {
            var whole = ShellLods.Levels(mesh);
            SetFull(mesh, whole.Select(p => p[0]).ToList());
            var split = Split(mesh, lodCount, head, out _);
            if (split == null) return false;
            var levels = split[0].Count;
            long Count(int headLevel, int bodyLevel) => Enumerable.Range(0, split.Count / 2).Sum(s => (long)(split[s * 2][headLevel].Length + split[s * 2 + 1][bodyLevel].Length) / 3);
            for (var h = 0; h < levels; h++)
                for (var b = 0; b < levels; b++)
                {
                    if (Count(h, b) > budget) continue;
                    SetFull(mesh, Enumerable.Range(0, split.Count / 2).Select(s => split[s * 2 + 1][b].Concat(split[s * 2][h]).ToArray()).ToList());
                    return true;
                }
            return false;
        }

        /// <summary>Each part's triangles, with no LOD levels.</summary>
        static void SetFull(Mesh mesh, List<int[]> parts)
        {
            var bounds = mesh.bounds;
            mesh.SetLods(new MeshLodRange[0], 0, MeshUpdateFlags.Default);
            for (var s = 0; s < parts.Count; s++) mesh.SetTriangles(parts[s], s, false);
            mesh.bounds = bounds;
        }

        /// <summary>
        /// The mesh's full-detail triangles as two parts per part (head, rest), each reduced into LOD levels: [part * 2 + 0 head
        /// / 1 rest][level]. Null when there is no head.
        /// </summary>
        static List<List<int[]>> Split(Mesh mesh, int lodCount, bool[] head, out Mesh.LodSelectionCurve curve)
        {
            curve = default;
            if (head == null || head.Length != mesh.vertexCount || !head.Any(h => h)) return null;
            var whole = ShellLods.Levels(mesh);
            // A plain mesh to reduce (where it is, its normals and UVs): no skin, shapes or old levels for the reducer to trip on.
            var temp = new Mesh { indexFormat = IndexFormat.UInt32 };
            temp.SetVertices(mesh.vertices);
            if (mesh.HasVertexAttribute(VertexAttribute.Normal)) temp.SetNormals(mesh.normals);
            if (mesh.HasVertexAttribute(VertexAttribute.TexCoord0)) temp.SetUVs(0, mesh.uv);
            // Only parts with triangles go in (an empty one crashes the reducer); the others stay empty at every level.
            var lists = new List<int[]>();
            var slots = new int[whole.Count * 2];
            for (var s = 0; s < whole.Count; s++)
            {
                var tris = whole[s][0];
                var inHead = new List<int>();
                var rest = new List<int>();
                for (var t = 0; t < tris.Length; t += 3)
                    (head[tris[t]] && head[tris[t + 1]] && head[tris[t + 2]] ? inHead : rest).AddRange(new[] { tris[t], tris[t + 1], tris[t + 2] });
                slots[s * 2] = inHead.Count > 0 ? lists.Count : -1;
                if (inHead.Count > 0) lists.Add(inHead.ToArray());
                slots[s * 2 + 1] = rest.Count > 0 ? lists.Count : -1;
                if (rest.Count > 0) lists.Add(rest.ToArray());
            }
            if (lists.Count == 0)
            {
                UnityEngine.Object.DestroyImmediate(temp);
                return null;
            }
            temp.subMeshCount = lists.Count;
            for (var i = 0; i < lists.Count; i++) temp.SetTriangles(lists[i], i, false);
            temp.RecalculateBounds();
            MeshLodUtility.GenerateMeshLods(temp, lodCount - 1);
            var reduced = ShellLods.Levels(temp);
            var levels = reduced[0].Count;
            curve = temp.lodSelectionCurve;
            UnityEngine.Object.DestroyImmediate(temp);
            var split = slots.Select(i => i >= 0 ? reduced[i] : Enumerable.Repeat(new int[0], levels).ToList()).ToList();
            return split;
        }

        /// <summary>
        /// Per skinned mesh, per bone: bind space to the avatar with its arms in its T-pose (the arm rotations its humanoid
        /// setup stored), in the renderer's space. Empty when it isn't humanoid.
        /// </summary>
        /// <summary>
        /// Per arm bone name, its local rotation in the avatar's T-pose (as its humanoid setup stored it). Only the arms: the legs
        /// keep the stance they were made in, as a T-pose with the feet together welds them. Empty when it isn't humanoid.
        /// </summary>
        internal static Dictionary<string, Quaternion> ArmTPose(GameObject version)
        {
            var stored = new Dictionary<string, Quaternion>();
            var animator = version.GetComponentInChildren<Animator>(true);
            if (animator == null || animator.avatar == null || !animator.avatar.isHuman) return stored;
            var description = animator.avatar.humanDescription;
            if (description.skeleton == null || description.skeleton.Length == 0) return stored;
            var arms = new[] { "Shoulder", "UpperArm", "LowerArm", "Hand" }.SelectMany(b => new[] { "Left" + b, "Right" + b }).ToArray();
            var human = new HashSet<string>(description.human.Where(h => arms.Contains(h.humanName)).Select(h => h.boneName));
            foreach (var bone in description.skeleton)
                if (human.Contains(bone.name) && !stored.ContainsKey(bone.name)) stored[bone.name] = bone.rotation;
            return stored;
        }

        static Dictionary<Mesh, Matrix4x4[]> TPose(GameObject version, Renderer[] renderers, List<Mesh> meshes)
        {
            var result = new Dictionary<Mesh, Matrix4x4[]>();
            var stored = ArmTPose(version);
            if (stored.Count == 0) return result;

            var copy = UnityEngine.Object.Instantiate(version);
            copy.hideFlags = HideFlags.HideAndDontSave;
            try
            {
                var paths = new Dictionary<Renderer, string>();
                foreach (var r in renderers) paths[r] = AnimationUtility.CalculateTransformPath(r.transform, version.transform);
                foreach (var t in copy.GetComponentsInChildren<Transform>(true))
                    if (t != copy.transform && stored.TryGetValue(t.name, out var rotation)) t.localRotation = rotation;
                foreach (var source in renderers.OfType<SkinnedMeshRenderer>())
                {
                    if (!meshes.Contains(source.sharedMesh) || result.ContainsKey(source.sharedMesh)) continue;
                    var at = copy.transform.Find(paths[source]);
                    var skinned = at != null ? at.GetComponent<SkinnedMeshRenderer>() : null;
                    if (skinned == null) continue;
                    var bones = skinned.bones;
                    var bindposes = source.sharedMesh.bindposes;
                    if (bones.Length != bindposes.Length || bones.Any(b => b == null)) continue;
                    var toLocal = skinned.transform.worldToLocalMatrix;
                    result[source.sharedMesh] = Enumerable.Range(0, bones.Length).Select(i => toLocal * bones[i].localToWorldMatrix * bindposes[i]).ToArray();
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(copy);
            }
            return result;
        }

        /// <summary>Which of <paramref name="mesh"/>'s vertices the humanoid Head, Eye or Jaw bones move most; null when none.</summary>
        static bool[] HeadVertices(GameObject version, Renderer[] renderers, Mesh mesh)
        {
            var renderer = renderers.OfType<SkinnedMeshRenderer>().FirstOrDefault(r => r.sharedMesh == mesh);
            var animator = version.GetComponentInChildren<Animator>(true);
            if (renderer == null || animator == null || animator.avatar == null || !animator.avatar.isHuman) return null;
            var names = new HashSet<string>(animator.avatar.humanDescription.human
                .Where(h => h.humanName == "Head" || h.humanName == "LeftEye" || h.humanName == "RightEye" || h.humanName == "Jaw").Select(h => h.boneName));
            var bones = renderer.bones;
            var headBones = new HashSet<int>(Enumerable.Range(0, bones.Length).Where(i => bones[i] != null && names.Contains(bones[i].name)));
            if (headBones.Count == 0) return null;
            var perVertex = mesh.GetBonesPerVertex();
            var weights = mesh.GetAllBoneWeights();
            if (perVertex.Length != mesh.vertexCount) return null;
            var result = new bool[mesh.vertexCount];
            var w = 0;
            for (var v = 0; v < perVertex.Length; v++)
            {
                var onHead = 0f;
                for (var k = 0; k < perVertex[v]; k++, w++)
                    if (headBones.Contains(weights[w].boneIndex)) onHead += weights[w].weight;
                result[v] = onHead > 0.5f;
            }
            return result;
        }

        /// <summary>Makes <paramref name="lod"/> the mesh's full detail: its triangles replace each part's.</summary>
        static void Rebase(Mesh mesh, int lod)
        {
            var parts = new List<int[]>();
            using (var data = Mesh.AcquireReadOnlyMeshData(mesh))
            {
                var wide = mesh.indexFormat == IndexFormat.UInt32;
                var all = wide ? data[0].GetIndexData<int>().ToArray() : data[0].GetIndexData<ushort>().Select(i => (int)i).ToArray();
                for (var s = 0; s < mesh.subMeshCount; s++)
                {
                    var range = mesh.GetLod(s, lod);
                    var first = (int)mesh.GetIndexStart(s) + (int)range.indexStart;
                    var baseVertex = (int)mesh.GetBaseVertex(s);
                    parts.Add(all.Skip(first).Take((int)range.indexCount).Select(i => i + baseVertex).ToArray());
                }
            }
            var bounds = mesh.bounds;
            mesh.SetLods(new MeshLodRange[0], 0, MeshUpdateFlags.Default);
            for (var s = 0; s < parts.Count; s++) mesh.SetTriangles(parts[s], s, false);
            mesh.bounds = bounds;
        }

        /// <summary>The renderers that can be drawn as one: on, triangles only, and never switched by the avatar.</summary>
        static List<Renderer> Mergeable(GameObject root)
        {
            var switched = Switched(root);
            var face = root.GetComponentInChildren<BSAvatarFace>(true);
            var list = new List<Renderer>();
            foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                if (!renderer.enabled || !renderer.gameObject.activeInHierarchy) continue;
                if (face != null && renderer == face.sprite) continue;
                var mesh = renderer is SkinnedMeshRenderer skinned ? skinned.sharedMesh
                    : renderer is MeshRenderer ? renderer.GetComponent<MeshFilter>()?.sharedMesh : null;
                if (mesh == null) continue;
                if (Enumerable.Range(0, mesh.subMeshCount).Any(i => mesh.GetTopology(i) != MeshTopology.Triangles)) continue;
                if (renderer.sharedMaterials.Length != mesh.subMeshCount) continue;
                if (renderer is SkinnedMeshRenderer s && (s.bones.Length == 0 || s.bones.Any(b => b == null))) continue;
                var t = renderer.transform;
                var isSwitched = false;
                for (var at = t; at != null && at != root.transform.parent; at = at.parent)
                    if (switched.Contains(at)) { isSwitched = true; break; }
                if (!isSwitched) list.Add(renderer);
            }
            return list;
        }

        /// <summary>Objects the avatar switches or animates: its menu's toggle parts, and anything its clips touch other than bones moving.</summary>
        static HashSet<Transform> Switched(GameObject root)
        {
            var switched = new HashSet<Transform>();
            var menu = root.GetComponentInChildren<BSAvatarMenu>(true);
            var clips = new List<AnimationClip>();
            if (menu != null)
            {
                foreach (var toggle in menu.toggles)
                    foreach (var part in (toggle.show ?? new GameObject[0]).Concat(toggle.hide ?? new GameObject[0]))
                        if (part != null) switched.Add(part.transform);
                clips.AddRange(menu.emotes.Select(e => e.clip).Where(c => c != null));
            }
            foreach (var animator in root.GetComponentsInChildren<Animator>(true))
                if (animator.runtimeAnimatorController != null) clips.AddRange(animator.runtimeAnimatorController.animationClips);
            foreach (var clip in clips.Distinct())
            {
                foreach (var binding in AnimationUtility.GetCurveBindings(clip).Concat(AnimationUtility.GetObjectReferenceCurveBindings(clip)))
                {
                    if (binding.type == typeof(Transform) || binding.type == typeof(Animator)) continue;
                    var t = root.transform.Find(binding.path);
                    if (binding.path.Length == 0) t = root.transform;
                    // The root's own switch would take everything: only parts count.
                    if (t != null && t != root.transform) switched.Add(t);
                }
            }
            return switched;
        }

        static Bounds LocalBounds(Bounds world, Transform space)
        {
            var local = new Bounds(space.InverseTransformPoint(world.center), Vector3.zero);
            var e = world.extents;
            for (var i = 0; i < 8; i++)
                local.Encapsulate(space.InverseTransformPoint(world.center + Vector3.Scale(e, new Vector3((i & 1) * 2 - 1, (i >> 1 & 1) * 2 - 1, (i >> 2 & 1) * 2 - 1))));
            return local;
        }

        /// <summary>
        /// One mesh from all of them, in <paramref name="target"/>'s mesh space. Each mesh keeps its own vertices and binds
        /// (a bone can be listed twice with different binds), so nothing moves.
        /// </summary>
        static Mesh Build(SkinnedMeshRenderer target, List<Renderer> renderers, out Transform[] bones, out Material[] materials)
        {
            var ordered = new List<Renderer> { target };
            ordered.AddRange(renderers.Where(r => r != target));

            var positions = new List<Vector3>();
            var normals = new List<Vector3>();
            var tangents = new List<Vector4>();
            var colors = new List<Color32>();
            var uvs = Enumerable.Range(0, 4).Select(_ => new List<Vector4>()).ToArray();
            var perVertex = new List<byte>();
            var weights = new List<BoneWeight1>();
            var boneList = new List<Transform>();
            var binds = new List<Matrix4x4>();
            var subs = new List<(Material material, List<int> indices)>();
            var shapes = new List<(string name, int start, Mesh mesh, int index)>();
            var names = new HashSet<string>();
            var hasColors = ordered.Any(r => MeshOf(r).HasVertexAttribute(VertexAttribute.Color));

            foreach (var renderer in ordered)
            {
                var mesh = MeshOf(renderer);
                var start = positions.Count;
                var count = mesh.vertexCount;
                positions.AddRange(mesh.vertices);
                var n = mesh.normals;
                normals.AddRange(n.Length == count ? n : Enumerable.Repeat(Vector3.up, count));
                var t = mesh.tangents;
                tangents.AddRange(t.Length == count ? t : Enumerable.Repeat(new Vector4(1, 0, 0, 1), count));
                if (hasColors)
                {
                    var c = mesh.colors32;
                    colors.AddRange(c.Length == count ? c : Enumerable.Repeat(new Color32(255, 255, 255, 255), count));
                }
                for (var channel = 0; channel < 4; channel++)
                {
                    var list = new List<Vector4>();
                    mesh.GetUVs(channel, list);
                    uvs[channel].AddRange(list.Count == count ? list : Enumerable.Repeat(Vector4.zero, count));
                }

                var offset = boneList.Count;
                if (renderer is SkinnedMeshRenderer skinned)
                {
                    boneList.AddRange(skinned.bones);
                    binds.AddRange(mesh.bindposes);
                    var counts = mesh.GetBonesPerVertex();
                    var all = mesh.GetAllBoneWeights();
                    if (counts.Length == count)
                    {
                        for (var i = 0; i < counts.Length; i++) perVertex.Add(counts[i]);
                        foreach (var w in all) weights.Add(new BoneWeight1 { boneIndex = w.boneIndex + offset, weight = w.weight });
                    }
                    else
                    {
                        // Skinned without weights: it follows its own transform.
                        boneList.Add(renderer.transform);
                        binds.Add(Matrix4x4.identity);
                        for (var i = 0; i < count; i++) { perVertex.Add(1); weights.Add(new BoneWeight1 { boneIndex = boneList.Count - 1, weight = 1f }); }
                    }
                }
                else
                {
                    // A solid mesh rides its own transform: a bone with no bind, so its vertices stay in their own space.
                    boneList.Add(renderer.transform);
                    binds.Add(Matrix4x4.identity);
                    for (var i = 0; i < count; i++) { perVertex.Add(1); weights.Add(new BoneWeight1 { boneIndex = offset, weight = 1f }); }
                }

                var mats = renderer.sharedMaterials;
                for (var s = 0; s < mesh.subMeshCount; s++)
                {
                    var material = mats[s];
                    var at = subs.FindIndex(x => x.material == material);
                    if (at < 0) { subs.Add((material, new List<int>())); at = subs.Count - 1; }
                    foreach (var index in mesh.GetIndices(s)) subs[at].indices.Add(index + start);
                }

                for (var b = 0; b < mesh.blendShapeCount; b++)
                {
                    var name = mesh.GetBlendShapeName(b);
                    if (!names.Add(name)) { name = renderer.name + " / " + name; names.Add(name); }
                    shapes.Add((name, start, mesh, b));
                }
            }

            var merged = new Mesh { name = target.sharedMesh.name, indexFormat = positions.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            merged.SetVertices(positions);
            merged.SetNormals(normals);
            merged.SetTangents(tangents);
            if (hasColors) merged.SetColors(colors);
            for (var channel = 0; channel < 4; channel++)
                if (ordered.Any(r => MeshOf(r).HasVertexAttribute(VertexAttribute.TexCoord0 + channel)))
                    merged.SetUVs(channel, uvs[channel]);
            var perVertexArray = new NativeArray<byte>(perVertex.ToArray(), Allocator.Temp);
            var weightArray = new NativeArray<BoneWeight1>(weights.ToArray(), Allocator.Temp);
            merged.SetBoneWeights(perVertexArray, weightArray);
            perVertexArray.Dispose();
            weightArray.Dispose();
            merged.bindposes = binds.ToArray();

            var total = positions.Count;
            foreach (var (name, start, mesh, index) in shapes)
            {
                var count = mesh.vertexCount;
                var dv = new Vector3[count];
                var dn = new Vector3[count];
                var dt = new Vector3[count];
                for (var f = 0; f < mesh.GetBlendShapeFrameCount(index); f++)
                {
                    mesh.GetBlendShapeFrameVertices(index, f, dv, dn, dt);
                    var v = new Vector3[total];
                    var nn = new Vector3[total];
                    var tt = new Vector3[total];
                    System.Array.Copy(dv, 0, v, start, count);
                    System.Array.Copy(dn, 0, nn, start, count);
                    System.Array.Copy(dt, 0, tt, start, count);
                    merged.AddBlendShapeFrame(name, mesh.GetBlendShapeFrameWeight(index, f), v, nn, tt);
                }
            }

            merged.subMeshCount = subs.Count;
            for (var i = 0; i < subs.Count; i++) merged.SetTriangles(subs[i].indices, i, false);
            merged.RecalculateBounds();
            bones = boneList.ToArray();
            materials = subs.Select(x => x.material).ToArray();
            return merged;
        }

        static Mesh MeshOf(Renderer renderer) =>
            renderer is SkinnedMeshRenderer skinned ? skinned.sharedMesh : renderer.GetComponent<MeshFilter>().sharedMesh;
    }
}
