using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BS.SDKEditor.Objects
{
    /// <summary>
    /// The far LODs' (shell) colours: a front and a back photo of the whole avatar in its T-pose, in a strip a full bake keeps
    /// free at the bottom of the solid atlas. The shell's front- and back-facing triangles are mapped onto them, its sides take
    /// the flat colour under them.
    /// </summary>
    internal static class BodyPhotos
    {
        /// <summary>The strip's height (UV): four squares side by side, front, back, face and one spare.</summary>
        internal const float Strip = 0.25f;

        /// <summary>The smallest atlas side that keeps a strip: its photos at least 256 pixels.</summary>
        internal const int MinAtlas = 1024;

        internal const int FrontSquare = 0, BackSquare = 1, FaceSquare = 2;

        /// <summary>The photos' resolution before they go into their squares.</summary>
        const int Pixels = 512;

        internal sealed class Pair
        {
            public FacePhoto.Photo Front, Back;
        }

        /// <summary>Square <paramref name="index"/> of the strip, in UV.</summary>
        internal static Rect Square(int index) => new Rect(index * Strip, 0f, Strip, Strip);

        /// <summary>Square <paramref name="index"/> in pixels of an atlas, one pixel in from its edges.</summary>
        internal static RectInt Spot(int index, int width, int height)
        {
            var square = Square(index);
            int x0 = Mathf.RoundToInt(square.xMin * width) + 1, x1 = Mathf.RoundToInt(square.xMax * width) - 1;
            int y0 = Mathf.RoundToInt(square.yMin * height) + 1, y1 = Mathf.RoundToInt(square.yMax * height) - 1;
            return new RectInt(x0, y0, x1 - x0, y1 - y0);
        }

        /// <summary>Whether the atlas these UVs map onto keeps the strip: none of the triangles reach into it.</summary>
        internal static bool HasStrip(List<Vector2> uvs, int[] triangles) =>
            triangles.Length > 0 && triangles.All(i => uvs[i].y >= Strip - 1e-4f && uvs[i].y <= 1.0001f && uvs[i].x >= -1e-4f && uvs[i].x <= 1.0001f);

        /// <summary>Front and back photos of <paramref name="version"/> with its arms in the T-pose; null when it isn't humanoid.</summary>
        internal static Pair Take(GameObject version)
        {
            var tpose = MeshMerger.ArmTPose(version);
            if (tpose.Count == 0) return null;
            var utility = new PreviewRenderUtility();
            GameObject copy = null;
            try
            {
                if (EditorUtility.IsPersistent(version)) copy = utility.InstantiatePrefabInScene(version);
                else
                {
                    copy = Object.Instantiate(version);
                    utility.AddSingleGO(copy);
                }
                foreach (var behaviour in copy.GetComponentsInChildren<Behaviour>(true))
                    if (behaviour != null && !(behaviour is Animator)) behaviour.enabled = false;
                foreach (var t in copy.GetComponentsInChildren<Transform>(true))
                    if (t != copy.transform && tpose.TryGetValue(t.name, out var rotation)) t.localRotation = rotation;
                var root = copy.transform;

                // The frame round the posed skin, in the root's axes.
                var points = new List<Vector3>();
                foreach (var renderer in copy.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    if (renderer.sharedMesh == null || !renderer.enabled || !renderer.gameObject.activeInHierarchy) continue;
                    var baked = new Mesh();
                    renderer.BakeMesh(baked, true);
                    var place = renderer.transform.localToWorldMatrix;
                    points.AddRange(baked.vertices.Select(v => root.InverseTransformPoint(place.MultiplyPoint3x4(v))));
                    Object.DestroyImmediate(baked);
                }
                if (points.Count == 0) return null;
                var bounds = new Bounds(points[0], Vector3.zero);
                foreach (var p in points) bounds.Encapsulate(p);
                var size = Mathf.Max(bounds.size.x, bounds.size.y) * 1.04f;
                var away = bounds.size.z + 1f;

                FacePhoto.Photo Shot(bool front)
                {
                    var forward = front ? Vector3.forward : Vector3.back;
                    var camera = utility.camera;
                    camera.orthographic = true;
                    camera.orthographicSize = size * 0.5f;
                    camera.transform.SetPositionAndRotation(root.TransformPoint(bounds.center + forward * away), root.rotation * Quaternion.LookRotation(-forward, Vector3.up));
                    camera.nearClipPlane = 0.01f;
                    camera.farClipPlane = away * 2f;
                    var images = FacePhoto.Shoot(utility, copy, Pixels);
                    if (images == null) return null;
                    return new FacePhoto.Photo
                    {
                        Images = images,
                        Center = bounds.center,
                        Right = root.InverseTransformDirection(camera.transform.right).normalized,
                        Up = Vector3.up,
                        Forward = forward,
                        Size = size,
                    };
                }
                var pair = new Pair { Front = Shot(true), Back = Shot(false) };
                return pair.Front != null && pair.Back != null ? pair : null;
            }
            finally
            {
                if (copy != null) Object.DestroyImmediate(copy);
                utility.Cleanup();
            }
        }

        /// <summary>
        /// The shell's UVs for a triangle (corners in the avatar root's space, T-posed): on the photo it faces, or null for a side
        /// (it keeps its flat colour).
        /// </summary>
        internal static Vector2[] Project(Pair pair, Vector3 a, Vector3 b, Vector3 c)
        {
            var facing = Vector3.Cross(b - a, c - a).normalized;
            FacePhoto.Photo photo;
            int square;
            if (Vector3.Dot(facing, pair.Front.Forward) >= Facing) { photo = pair.Front; square = FrontSquare; }
            else if (Vector3.Dot(facing, pair.Back.Forward) >= Facing) { photo = pair.Back; square = BackSquare; }
            else return null;
            var rect = Square(square);
            Vector2 On(Vector3 p)
            {
                var d = p - photo.Center;
                var x = Mathf.Clamp(Vector3.Dot(d, photo.Right) / photo.Size + 0.5f, 0.004f, 0.996f);
                var y = Mathf.Clamp(Vector3.Dot(d, photo.Up) / photo.Size + 0.5f, 0.004f, 0.996f);
                return new Vector2(rect.x + x * rect.width, rect.y + y * rect.height);
            }
            return new[] { On(a), On(b), On(c) };
        }

        /// <summary>How squarely a triangle must face a photo to take it (the cosine).</summary>
        const float Facing = 0.35f;

        /// <summary>Draws the pair into <paramref name="version"/>'s main atlas (its own copy). A note for the Optimize report.</summary>
        internal static string Write(GameObject version, Pair pair)
        {
            try
            {
                var renderer = version.GetComponentsInChildren<SkinnedMeshRenderer>(true)
                    .Where(r => r.sharedMesh != null && r.sharedMesh.lodCount > ShellLevels_First).OrderByDescending(r => r.sharedMesh.vertexCount).FirstOrDefault();
                if (renderer == null) return null;
                var mesh = renderer.sharedMesh;
                var levels = ShellLods.Levels(mesh);
                var main = Enumerable.Range(0, levels.Count).OrderByDescending(s => levels[s][0].Length).First();
                var uvs = new List<Vector2>();
                mesh.GetUVs(0, uvs);
                if (uvs.Count != mesh.vertexCount || !HasStrip(uvs, levels[main][0])) return "far LODs: flat colours (no photo strip)";
                var material = renderer.sharedMaterials.ElementAtOrDefault(main);
                if (LevelVersions.OwnTextures(version, material))
                {
                    renderer = version.GetComponentsInChildren<SkinnedMeshRenderer>(true).First(r => r.sharedMesh == mesh);
                    material = renderer.sharedMaterials.ElementAtOrDefault(main);
                }
                var atlas = material != null && material.HasProperty("_BaseMap") ? material.GetTexture("_BaseMap") as Texture2D : null;
                if (atlas == null) return "far LODs: no atlas";
                var positions = mesh.vertices;
                var toRoot = version.transform.worldToLocalMatrix * renderer.transform.localToWorldMatrix;
                FacePhoto.WriteAtlas(material, pair.Front, Spot(FrontSquare, atlas.width, atlas.height), uvs, levels[main][0], positions, toRoot);
                FacePhoto.WriteAtlas(material, pair.Back, Spot(BackSquare, atlas.width, atlas.height), uvs, levels[main][0], positions, toRoot);
                return "far LODs from front and back photos";
            }
            finally
            {
                foreach (var image in pair.Front.Images.Values.Concat(pair.Back.Images.Values)) Object.DestroyImmediate(image);
            }
        }

        const int ShellLevels_First = BS.MeshShell.ShellLevels.StandardLevels;
    }
}
