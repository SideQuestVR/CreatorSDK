using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using SideQuest.FlexaBody;
using UnityEngine;

namespace BS.AvatarCreator
{
    /// <summary>
    /// Finds where a model's eyes are from its mesh, for models without an eye point: the eyelids a blink shape key moves, else
    /// the eye material's faces, else the front of the head. Editor only (it reads mesh data); the Creator saves the result as
    /// the eye point.
    /// </summary>
    internal static class EyeFinder
    {
        internal enum Source { None, Authored, Blink, EyeMaterial, HeadMesh }

        static readonly Regex BlinkName = new Regex(@"blink|eyes?[ _.-]?clos|close[ _.-]?eyes?|まばたき|目閉じ|eye_?close", RegexOptions.IgnoreCase);
        static readonly Regex SideOnly = new Regex(@"(^|[ _.-])(l|r|left|right)($|[ _.-])|左|右", RegexOptions.IgnoreCase);
        static readonly Regex EyeMaterial = new Regex(@"(^|[ _.-])(eye|eyes|iris|pupil|eyeball|hitomi)($|[ _.-]|_?white|_?ball)|瞳|目", RegexOptions.IgnoreCase);
        static readonly Regex NotEye = new Regex(@"brow|lash|liner|shadow|patch|glass", RegexOptions.IgnoreCase);

        /// <summary>
        /// The point between the eyes at the front of the face, in world space, on the model as it stands now (rest pose).
        /// <paramref name="head"/> is its head bone; the point is put on the head's centre line.
        /// </summary>
        internal static Source Find(GameObject model, Transform head, out Vector3 eye)
        {
            eye = default;
            if (model == null || head == null) return Source.None;
            var root = model.transform;
            if (Blink(model, out var lids))
            {
                eye = Centred(lids, head, root);
                return Source.Blink;
            }
            if (EyeFaces(model, head, out var eyes))
            {
                eye = Centred(eyes, head, root);
                return Source.EyeMaterial;
            }
            if (HeadFront(model, head, out var front))
            {
                eye = front;
                return Source.HeadMesh;
            }
            return Source.None;
        }

        /// <summary>
        /// On Save: when the model has neither an eye point nor eye bones, the found point (or <paramref name="authored"/>, a
        /// root-relative point the model's source gives, like a VRChat view position) becomes its eye point transform.
        /// </summary>
        internal static Source Write(GameObject instance, Vector3? authored = null)
        {
            var transforms = instance.GetComponentsInChildren<Transform>(true);
            if (transforms.Any(t => t.name == HumanoidAvatarBinder.EyePointName)) return Source.None;
            var bones = AvatarRigCheck.HumanBones(instance);
            if (!bones.TryGetValue("Head", out var head)) return Source.None;
            Vector3 eye;
            Source source;
            if (authored is Vector3 offset)
            {
                // VRChat's view position is a world offset from the avatar's root, not turned with it.
                eye = instance.transform.position + offset;
                source = Source.Authored;
            }
            else
            {
                if (bones.ContainsKey("LeftEye") || bones.ContainsKey("RightEye")) return Source.None;
                source = Find(instance, head, out eye);
                if (source == Source.None) return source;
            }
            var marker = new GameObject(HumanoidAvatarBinder.EyePointName).transform;
            marker.SetParent(head, false);
            marker.position = eye;
            marker.localRotation = Quaternion.identity;
            return source;
        }

        /// <summary>What the found point comes from, for the Eye step.</summary>
        internal static string Describe(Source source) => source switch
        {
            Source.Authored => "Set by the avatar's source (its VRChat view position).",
            Source.Blink => "Found from the eyelids its blink shape key closes.",
            Source.EyeMaterial => "Found from its eye material's faces.",
            Source.HeadMesh => "Found from the shape of its head (it has no eye bones, blink shape or eye material).",
            _ => "Guessed from the head bone.",
        };

        /// <summary>Middle of the eyelids: halfway between their open and closed places, over every both-eyes blink shape.</summary>
        static bool Blink(GameObject model, out Vector3 point)
        {
            point = default;
            var sum = Vector3.zero;
            var weight = 0f;
            foreach (var skin in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var mesh = skin.sharedMesh;
                if (mesh == null || mesh.blendShapeCount == 0) continue;
                var shapes = Enumerable.Range(0, mesh.blendShapeCount).Where(i => BlinkName.IsMatch(mesh.GetBlendShapeName(i))).ToList();
                // Prefer shapes for both eyes; a left and a right one together do as well.
                var both = shapes.Where(i => !SideOnly.IsMatch(mesh.GetBlendShapeName(i))).ToList();
                if (both.Count > 0) shapes = both.Take(1).ToList();
                if (shapes.Count == 0) continue;
                var baked = Baked(skin);
                if (baked == null) continue;
                var deltas = new Vector3[mesh.vertexCount];
                foreach (var shape in shapes)
                {
                    var frame = mesh.GetBlendShapeFrameCount(shape) - 1;
                    if (frame < 0) continue;
                    mesh.GetBlendShapeFrameVertices(shape, frame, deltas, null, null);
                    var most = deltas.Max(d => d.sqrMagnitude);
                    if (most < 1e-10f) continue;
                    for (var v = 0; v < deltas.Length; v++)
                    {
                        if (deltas[v].sqrMagnitude < most * 0.04f) continue;
                        var w = deltas[v].magnitude;
                        // The lid's open and closed places, in world space (the delta is in the mesh's bind space).
                        var open = skin.transform.TransformPoint(baked[v]);
                        var shut = skin.transform.TransformPoint(baked[v] + deltas[v]);
                        sum += (open + shut) * 0.5f * w;
                        weight += w;
                    }
                }
            }
            if (weight <= 0f) return false;
            point = sum / weight;
            return true;
        }

        /// <summary>Middle of the faces drawn with an eye material, near the head.</summary>
        static bool EyeFaces(GameObject model, Transform head, out Vector3 point)
        {
            point = default;
            var found = new List<Vector3>();
            foreach (var renderer in model.GetComponentsInChildren<Renderer>(true))
            {
                var materials = renderer.sharedMaterials;
                Mesh mesh = renderer is SkinnedMeshRenderer s ? s.sharedMesh : renderer.GetComponent<MeshFilter>()?.sharedMesh;
                if (mesh == null) continue;
                for (var sub = 0; sub < Mathf.Min(materials.Length, mesh.subMeshCount); sub++)
                {
                    var name = materials[sub] != null ? materials[sub].name : "";
                    if (!EyeMaterial.IsMatch(name) || NotEye.IsMatch(name)) continue;
                    var baked = renderer is SkinnedMeshRenderer skin ? Baked(skin) : mesh.vertices;
                    if (baked == null) continue;
                    foreach (var index in mesh.GetTriangles(sub).Distinct())
                        found.Add(renderer.transform.TransformPoint(baked[index]));
                }
            }
            // Only what's around the head: an "eye" material elsewhere (a badge) doesn't count.
            var near = found.Where(p => Vector3.Distance(p, head.position) < 0.35f * Height(model)).ToList();
            if (near.Count < 8) return false;
            var middle = near.Aggregate(Vector3.zero, (a, b) => a + b) / near.Count;
            // The eyes' front surface, not the eyeballs' middle.
            var forward = model.transform.forward;
            point = middle + forward * near.Max(p => Vector3.Dot(p - middle, forward));
            return true;
        }

        /// <summary>
        /// From the head's own skin: eye height a little under the middle of the head mesh, depth at the front of the face.
        /// Head-weighted vertices only, so hats, ears and long hair weighted to other bones don't pull it.
        /// </summary>
        static bool HeadFront(GameObject model, Transform head, out Vector3 point)
        {
            point = default;
            var points = new List<Vector3>();
            var under = new HashSet<Transform>(head.GetComponentsInChildren<Transform>(true));
            foreach (var skin in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var mesh = skin.sharedMesh;
                if (mesh == null || skin.bones == null) continue;
                var baked = Baked(skin);
                if (baked == null) continue;
                var weights = mesh.boneWeights;
                if (weights.Length != baked.Length) continue;
                for (var v = 0; v < baked.Length; v++)
                {
                    var b = weights[v].boneIndex0;
                    if (weights[v].weight0 < 0.5f || b < 0 || b >= skin.bones.Length || skin.bones[b] != head) continue;
                    points.Add(skin.transform.TransformPoint(baked[v]));
                }
            }
            if (points.Count < 30) return false;
            var root = model.transform;
            var ys = points.Select(p => Vector3.Dot(p - head.position, root.up)).OrderBy(y => y).ToList();
            var chin = ys[(int)(ys.Count * 0.02f)];
            var crown = ys[(int)(ys.Count * 0.98f)];
            var height = chin + (crown - chin) * 0.45f;
            // The face's front around that height, on the centre line.
            var band = Mathf.Max(0.01f, (crown - chin) * 0.15f);
            var across = Mathf.Max(0.01f, (crown - chin) * 0.25f);
            var centre = head.position;
            var face = points.Where(p => Mathf.Abs(Vector3.Dot(p - head.position, root.up) - height) < band
                                         && Mathf.Abs(Vector3.Dot(p - centre, root.right)) < across).ToList();
            if (face.Count < 5) return false;
            var depth = face.Max(p => Vector3.Dot(p - head.position, root.forward));
            point = head.position + root.up * height + root.forward * depth;
            point = Centred(point, head, root);
            return true;
        }

        /// <summary>The point moved sideways onto the head's centre line.</summary>
        static Vector3 Centred(Vector3 point, Transform head, Transform root)
        {
            var side = Vector3.Dot(point - head.position, root.right);
            return point - root.right * side;
        }

        static Vector3[] Baked(SkinnedMeshRenderer skin)
        {
            var mesh = new Mesh();
            try
            {
                skin.BakeMesh(mesh, true);
                return mesh.vertices;
            }
            catch (System.Exception) { return null; }
            finally { Object.DestroyImmediate(mesh); }
        }

        static float Height(GameObject model)
        {
            var bounds = AvatarRigCheck.MeshBounds(model);
            return Mathf.Max(0.1f, bounds.size.y);
        }
    }
}
