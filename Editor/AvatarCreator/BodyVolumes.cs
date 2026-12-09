using System.Collections.Generic;
using System.Linq;
using SideQuest.FlexaBody;
using UnityEditor;
using UnityEngine;

namespace BS.AvatarCreator
{
    /// <summary>
    /// The avatar's body shape for FlexaBody to keep the arms out of it: a stack of ellipsoids fitted to the torso's skin,
    /// stored as empty transforms on the hips and spine bones (their scale is the half-axes).
    /// </summary>
    internal static class BodyVolumes
    {
        const int Slices = 6;
        const float Below = -0.25f, Above = 0.9f;   // along hips → neck: from under the hips to below the neck

        static readonly string[] TorsoBones = { "Hips", "Spine", "Chest", "UpperChest" };

        static bool Ours(Transform t) => t.name.StartsWith(AvatarSystem.BodyVolumePrefix) || t.name == AvatarSystem.BodySpaceName;

        /// <summary>The prefab's arm and leg space (0-10 each; 0 when it has none).</summary>
        internal static (int arm, int leg) SpaceOf(GameObject prefab)
        {
            var space = prefab != null ? prefab.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == AvatarSystem.BodySpaceName) : null;
            return space == null ? (0, 0) : (Mathf.RoundToInt(Mathf.Clamp(space.localScale.x - 1f, 0f, 10f)), Mathf.RoundToInt(Mathf.Clamp(space.localScale.y - 1f, 0f, 10f)));
        }

        internal static bool HasShape(GameObject prefab) =>
            prefab != null && prefab.GetComponentsInChildren<Transform>(true).Any(t => t.name.StartsWith(AvatarSystem.BodyVolumePrefix));

        /// <summary>
        /// Stores arm and leg space (0-10) in the prefab. Arm space 1 and up fits the body shape the arms are kept out of
        /// (again when <paramref name="refit"/>); 0 and 0 take everything off.
        /// </summary>
        internal static void Set(GameObject prefab, int arm, int leg, bool refit = false) =>
            JiggleSetup.EditPrefab(prefab, root =>
            {
                var hips = AvatarRigCheck.HumanBones(root).TryGetValue("Hips", out var h) ? h : null;
                if (hips == null) throw new System.InvalidOperationException("It needs a Hips bone.");
                var shape = root.GetComponentsInChildren<Transform>(true).Where(t => t.name.StartsWith(AvatarSystem.BodyVolumePrefix)).ToList();
                if (arm <= 0 || refit || shape.Count == 0)
                {
                    foreach (var old in shape) Remove(old);
                    if (arm > 0) Fit(root);
                }
                var space = root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == AvatarSystem.BodySpaceName);
                if (arm <= 0 && leg <= 0)
                {
                    if (space != null) Remove(space);
                    return;
                }
                if (space == null)
                {
                    space = new GameObject(AvatarSystem.BodySpaceName).transform;
                    space.SetParent(hips, false);
                }
                space.localScale = new Vector3(1f + arm, 1f + leg, 1f);
            });

        /// <summary>
        /// Sets arm and leg space on a preview copy right away (nothing saved): adds the space marker, and fits the body
        /// shape when arm space needs one it lacks. FlexaBody reads arm space 0 as off.
        /// </summary>
        internal static void Live(GameObject copy, int arm, int leg)
        {
            var space = copy.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == AvatarSystem.BodySpaceName);
            if (space == null)
            {
                if (arm <= 0 && leg <= 0) return;
                if (!AvatarRigCheck.HumanBones(copy).TryGetValue("Hips", out var hips)) return;
                space = new GameObject(AvatarSystem.BodySpaceName).transform;
                space.SetParent(hips, false);
            }
            space.localScale = new Vector3(1f + arm, 1f + leg, 1f);
            if (arm > 0 && !copy.GetComponentsInChildren<Transform>(true).Any(t => t.name.StartsWith(AvatarSystem.BodyVolumePrefix))) Fit(copy);
        }

        static void Remove(Transform t)
        {
            if (PrefabUtility.IsPartOfPrefabInstance(t.gameObject) && !PrefabUtility.IsAddedGameObjectOverride(t.gameObject))
                throw new System.InvalidOperationException("The body space comes from the base prefab; change it there.");
            Object.DestroyImmediate(t.gameObject);
        }

        /// <summary>Fits the ellipsoids to <paramref name="root"/>'s skin in its rest pose and adds them; throws when it can't.</summary>
        static void Fit(GameObject root)
        {
            var human = AvatarRigCheck.HumanBones(root);
            if (!human.TryGetValue("Hips", out var hips) || !human.TryGetValue("Neck", out var neck))
                throw new System.InvalidOperationException("It needs Hips and Neck bones.");
            var torso = TorsoBones.Where(human.ContainsKey).Select(n => human[n]).ToList();
            var humanSet = new HashSet<Transform>(human.Values);

            var up = neck.position - hips.position;
            var length = up.magnitude;
            if (length < 1e-3f) throw new System.InvalidOperationException("Its hips and neck sit at one spot.");
            up /= length;
            var right = Vector3.ProjectOnPlane(root.transform.right, up).normalized;
            var forward = Vector3.Cross(right, up);
            // Skin further out than the shoulder joints (or that far behind or ahead) is wings, a backpack or a tail.
            var reach = new[] { "LeftUpperArm", "RightUpperArm" }.Where(human.ContainsKey)
                .Select(n => Mathf.Abs(Vector3.Dot(human[n].position - hips.position, right))).DefaultIfEmpty(length * 0.4f).Max();

            // Skin on the torso: vertices that follow a torso bone most (or a bone under one, like a belly or breast bone).
            var points = new List<Vector3>();
            foreach (var skinned in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var mesh = skinned.sharedMesh;
                var bones = skinned.bones;
                if (mesh == null || bones == null) continue;
                var onTorso = bones.Select(b => b != null && torso.Contains(Owner(b, humanSet))).ToArray();
                var baked = new Mesh();
                skinned.BakeMesh(baked, true);
                var vertices = baked.vertices;
                Object.DestroyImmediate(baked);
                var perVertex = mesh.GetBonesPerVertex();
                var weights = mesh.GetAllBoneWeights();
                int w = 0;
                for (int v = 0; v < perVertex.Length && v < vertices.Length; v++)
                {
                    int count = perVertex[v];
                    // Unity keeps each vertex's weights heaviest first.
                    if (count > 0 && weights[w].boneIndex < onTorso.Length && onTorso[weights[w].boneIndex])
                        points.Add(skinned.transform.position + skinned.transform.rotation * vertices[v]);
                    w += count;
                }
            }
            if (points.Count < 50) throw new System.InvalidOperationException("Too little skin follows its hips and spine.");

            var step = (Above - Below) / Slices;
            for (int s = 0; s < Slices; s++)
            {
                float from = Below + s * step, to = from + step;
                var xs = new List<float>();
                var zs = new List<float>();
                foreach (var p in points)
                {
                    var d = p - hips.position;
                    var t = Vector3.Dot(d, up) / length;
                    if (t < from || t >= to) continue;
                    float x = Vector3.Dot(d, right), z = Vector3.Dot(d, forward);
                    if (Mathf.Abs(x) > reach * 1.1f || Mathf.Abs(z) > reach * 0.9f) continue;
                    xs.Add(x);
                    zs.Add(z);
                }
                if (xs.Count < 20) continue;
                xs.Sort();
                zs.Sort();
                // 5th to 95th percentile: a pouch or a stray vertex doesn't blow the shape up.
                float x0 = At(xs, 0.05f), x1 = At(xs, 0.95f), z0 = At(zs, 0.05f), z1 = At(zs, 0.95f);
                var mid = (from + to) * 0.5f;
                var center = hips.position + up * (mid * length) + right * ((x0 + x1) * 0.5f) + forward * ((z0 + z1) * 0.5f);
                var half = new Vector3((x1 - x0) * 0.5f, step * length, (z1 - z0) * 0.5f);

                // On the highest torso bone at or below it, so it bends with the spine.
                var bone = torso.Where(b => Vector3.Dot(b.position - hips.position, up) / length <= mid)
                    .OrderByDescending(b => Vector3.Dot(b.position - hips.position, up)).FirstOrDefault() ?? hips;
                var volume = new GameObject($"{AvatarSystem.BodyVolumePrefix}{s}").transform;
                volume.SetParent(bone, false);
                volume.SetPositionAndRotation(center, Quaternion.LookRotation(forward, up));
                var parentScale = bone.lossyScale;
                volume.localScale = new Vector3(half.x / parentScale.x, half.y / parentScale.y, half.z / parentScale.z);
            }
        }

        static float At(List<float> sorted, float share) => sorted[Mathf.Clamp(Mathf.RoundToInt(share * (sorted.Count - 1)), 0, sorted.Count - 1)];

        /// <summary>The humanoid bone <paramref name="bone"/> belongs to: itself or its nearest humanoid ancestor.</summary>
        static Transform Owner(Transform bone, HashSet<Transform> humanoid)
        {
            for (var t = bone; t != null; t = t.parent)
                if (humanoid.Contains(t)) return t;
            return null;
        }
    }
}
