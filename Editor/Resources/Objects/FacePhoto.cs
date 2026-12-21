using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BS.SDKEditor.Objects
{
    /// <summary>
    /// The face as a picture for the reduced LODs: a front photo of the full-detail avatar goes into free atlas space, and the
    /// reduced levels' face triangles show it instead of their own melted eyes and mouth. The pictured face doesn't talk or blink.
    /// </summary>
    internal static class FacePhoto
    {
        internal sealed class Photo
        {
            // One picture per map (_BaseMap, _ShadowColorTex...), each the map's own texels as the camera sees them.
            public Dictionary<string, Texture2D> Images = new Dictionary<string, Texture2D>();
            // The picture's frame in the avatar root's space: its middle, axes and side length.
            public Vector3 Center, Right, Up, Forward;
            public float Size;
        }

        /// <summary>The photo's resolution; it goes in the atlas at most this big.</summary>
        const int Pixels = 256;

        /// <summary>Atlas coverage is checked in cells this many pixels wide; one free cell is kept around the photo.</summary>
        const int Cell = 8;

        static readonly Color Backdrop = new Color(1f, 0f, 1f, 1f);

        /// <summary>The second backdrop: where the base shot changes with it is backdrop (an avatar can wear the first one's colour).</summary>
        static readonly Color OtherBackdrop = new Color(0f, 1f, 0f, 1f);

        /// <summary>The maps that get a picture, and what a material without one shows in its place.</summary>
        static readonly (string property, string fallback)[] Pictured =
        {
            ("_BaseMap", null), ("_ShadowColorTex", "_BaseMap"), ("_EmissionMap", "black"), ("_MatcapMask", "black"), ("_OutlineMask", "black"),
        };

        /// <summary>A front photo of <paramref name="version"/>'s face, or null when it has no humanoid head.</summary>
        internal static Photo Take(GameObject version)
        {
            var utility = new PreviewRenderUtility();
            GameObject copy = null;
            try
            {
                if (EditorUtility.IsPersistent(version)) copy = utility.InstantiatePrefabInScene(version);
                else
                {
                    copy = UnityEngine.Object.Instantiate(version);
                    utility.AddSingleGO(copy);
                }
                foreach (var behaviour in copy.GetComponentsInChildren<Behaviour>(true))
                    if (behaviour != null && !(behaviour is Animator)) behaviour.enabled = false;
                var animator = copy.GetComponentInChildren<Animator>(true);
                if (animator == null || animator.avatar == null || !animator.avatar.isHuman) return null;
                var head = animator.GetBoneTransform(HumanBodyBones.Head);
                var neck = animator.GetBoneTransform(HumanBodyBones.Neck);
                if (head == null) return null;
                var root = copy.transform;
                var up = root.up;
                var forward = root.forward;
                // The head as its skin has it: the vertices the head bone moves most, chin to crown.
                Vector3 center;
                float size;
                var skull = HeadPoints(copy, head);
                if (skull.Count >= 20)
                {
                    float Cut(Func<Vector3, float> axis, float at)
                    {
                        var sorted = skull.Select(axis).OrderBy(x => x).ToList();
                        return sorted[Mathf.Clamp(Mathf.RoundToInt(at * (sorted.Count - 1)), 0, sorted.Count - 1)];
                    }
                    float x0 = Cut(q => Vector3.Dot(q, root.right), 0.02f), x1 = Cut(q => Vector3.Dot(q, root.right), 0.98f);
                    float y0 = Cut(q => Vector3.Dot(q, up), 0.02f), y1 = Cut(q => Vector3.Dot(q, up), 0.98f);
                    // The chin is often the neck's or the jaw's: down to the neck at least.
                    if (neck != null) y0 = Mathf.Min(y0, Vector3.Dot(neck.position, up));
                    size = Mathf.Max(x1 - x0, y1 - y0);
                    center = root.right * (x0 + x1) * 0.5f + up * (y0 + y1) * 0.5f + forward * Vector3.Dot(head.position, forward);
                }
                else
                {
                    var headSize = neck != null ? Mathf.Max(Vector3.Distance(neck.position, head.position), 0.05f) : 0.08f;
                    size = headSize * 2.6f;
                    center = head.position + up * size * 0.3f;
                }

                var camera = utility.camera;
                camera.orthographic = true;
                camera.orthographicSize = size * 0.5f;
                camera.transform.SetPositionAndRotation(center + forward * 1f, Quaternion.LookRotation(-forward, up));
                camera.nearClipPlane = 0.01f;
                camera.farClipPlane = 1f;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Backdrop;
                var photo = new Photo { Images = Shoot(utility, copy, Pixels) };
                if (photo.Images == null) return null;
                photo.Center = root.InverseTransformPoint(center);
                photo.Right = root.InverseTransformDirection(camera.transform.right).normalized;
                photo.Up = root.InverseTransformDirection(up).normalized;
                photo.Forward = root.InverseTransformDirection(forward).normalized;
                photo.Size = size;
                return photo;
            }
            finally
            {
                if (copy != null) UnityEngine.Object.DestroyImmediate(copy);
                utility.Cleanup();
            }
        }

        /// <summary>
        /// One picture per map of <paramref name="copy"/> through <paramref name="utility"/>'s camera as set, <paramref name="pixels"/>
        /// square: unlit, so a picture is the map itself, the base one deciding where the backdrop is (filled from the avatar's
        /// edge). Null without the unlit shader.
        /// </summary>
        internal static Dictionary<string, Texture2D> Shoot(PreviewRenderUtility utility, GameObject copy, int pixels)
        {
            var unlit = Shader.Find("Universal Render Pipeline/Unlit");
            if (unlit == null) return null;
            var camera = utility.camera;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Backdrop;
            var renderers = copy.GetComponentsInChildren<Renderer>(true);
            var originals = renderers.Select(r => r.sharedMaterials).ToArray();
            var images = new Dictionary<string, Texture2D>();
            bool[] known = null;
            var made = new List<Material>();
            try
            {
                foreach (var (property, fallback) in Pictured)
                {
                    if (property != "_BaseMap" && !originals.SelectMany(m => m).Any(m => m != null && m.HasProperty(property) && m.GetTexture(property) != null)) continue;
                    for (var i = 0; i < renderers.Length; i++)
                        renderers[i].sharedMaterials = originals[i].Select(m => Unlit(m, property, fallback, unlit, made)).ToArray();
                    utility.BeginStaticPreview(new Rect(0, 0, pixels, pixels));
                    utility.Render(true);
                    var shot = utility.EndStaticPreview();
                    if (known == null)
                    {
                        camera.backgroundColor = OtherBackdrop;
                        utility.BeginStaticPreview(new Rect(0, 0, pixels, pixels));
                        utility.Render(true);
                        var other = utility.EndStaticPreview();
                        camera.backgroundColor = Backdrop;
                        known = Backdropless(shot, other, pixels);
                        UnityEngine.Object.DestroyImmediate(other);
                    }
                    images[property] = Dilated(shot, known, pixels);
                    UnityEngine.Object.DestroyImmediate(shot);
                }
            }
            finally
            {
                for (var i = 0; i < renderers.Length; i++) renderers[i].sharedMaterials = originals[i];
                foreach (var m in made) UnityEngine.Object.DestroyImmediate(m);
            }
            return images;
        }

        /// <summary>Where the vertices that the head bone moves most are, at rest (world space).</summary>
        static List<Vector3> HeadPoints(GameObject avatar, Transform head)
        {
            var points = new List<Vector3>();
            // The face mesh (the one with the most blend shapes) when it has the head's skin; hair would make the head too tall.
            var renderers = avatar.GetComponentsInChildren<SkinnedMeshRenderer>(true).Where(r => r.sharedMesh != null).ToList();
            var face = renderers.Where(r => r.sharedMesh.blendShapeCount > 0).OrderByDescending(r => r.sharedMesh.blendShapeCount).FirstOrDefault();
            if (face != null)
            {
                points = HeadPoints(new[] { face }, head);
                if (points.Count >= 20) return points;
            }
            return HeadPoints(renderers, head);
        }

        static List<Vector3> HeadPoints(IEnumerable<SkinnedMeshRenderer> renderers, Transform head)
        {
            var points = new List<Vector3>();
            foreach (var renderer in renderers)
            {
                var mesh = renderer.sharedMesh;
                if (mesh == null || !renderer.enabled) continue;
                var bones = renderer.bones;
                var index = Array.IndexOf(bones, head);
                if (index < 0) continue;
                var perVertex = mesh.GetBonesPerVertex();
                var weights = mesh.GetAllBoneWeights();
                if (perVertex.Length != mesh.vertexCount) continue;
                var baked = new Mesh();
                renderer.BakeMesh(baked);
                var at = baked.vertices;
                UnityEngine.Object.DestroyImmediate(baked);
                var w = 0;
                var place = renderer.transform;
                for (var v = 0; v < perVertex.Length; v++)
                {
                    var most = 0f;
                    var bone = -1;
                    for (var k = 0; k < perVertex[v]; k++, w++)
                        if (weights[w].weight > most) { most = weights[w].weight; bone = weights[w].boneIndex; }
                    if (bone == index && most > 0.6f && v < at.Length) points.Add(place.position + place.rotation * at[v]);
                }
            }
            return points;
        }

        /// <summary>An unlit stand-in for <paramref name="material"/> that shows its <paramref name="property"/> map, see-through as it was.</summary>
        static Material Unlit(Material material, string property, string fallback, Shader unlit, List<Material> made)
        {
            if (material == null) return null;
            var map = material.HasProperty(property) ? material.GetTexture(property) : null;
            if (map == null && fallback == "black") map = Texture2D.blackTexture;
            else if (map == null && fallback != null && material.HasProperty(fallback)) map = material.GetTexture(fallback);
            if (map == null) map = Texture2D.whiteTexture;
            // A material coloured by its vertices (vrcfox paints its colours that way): the particle shader multiplies them in.
            var shader = unlit;
            if (property == "_BaseMap" && material.HasProperty("_VertexColor") && material.GetFloat("_VertexColor") > 0.5f
                && Shader.Find("Universal Render Pipeline/Particles/Unlit") is Shader tinted)
                shader = tinted;
            var result = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            made.Add(result);
            result.SetTexture("_BaseMap", map);
            result.SetColor("_BaseColor", Color.white);
            if (material.HasProperty("_BaseMap")) result.SetVector("_BaseMap_ST", material.GetVector("_BaseMap_ST"));
            var cull = material.HasProperty("_Cull") ? material.GetFloat("_Cull") : 2f;
            result.SetFloat("_Cull", cull);
            if (material.renderQueue >= 2500)
            {
                // Its alpha still from the colour map: what shows through stays as it was.
                result.SetFloat("_Surface", 1f);
                result.SetFloat("_Blend", 0f);
                result.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                result.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                result.SetFloat("_ZWrite", 0f);
                result.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                result.renderQueue = material.renderQueue;
                if (property != "_BaseMap" && material.GetTexture("_BaseMap") != null && map != material.GetTexture("_BaseMap"))
                {
                    // The other map may have no alpha to blend by: the colour map's, showing black where the map would be black.
                    result.SetTexture("_BaseMap", material.GetTexture("_BaseMap"));
                    result.SetColor("_BaseColor", fallback == "black" ? new Color(0f, 0f, 0f, 1f) : Color.white);
                }
            }
            else if (material.IsKeywordEnabled("_ALPHATEST_ON") || (material.HasProperty("_RenderMode") && Mathf.RoundToInt(material.GetFloat("_RenderMode")) == 1))
            {
                result.SetFloat("_AlphaClip", 1f);
                result.SetFloat("_Cutoff", material.HasProperty("_Cutoff") ? material.GetFloat("_Cutoff") : 0.5f);
                result.EnableKeyword("_ALPHATEST_ON");
            }
            return result;
        }

        /// <summary>Which pixels of the shot are the avatar: the same on both backdrops.</summary>
        static bool[] Backdropless(Texture2D shot, Texture2D other, int Pixels)
        {
            var known = new bool[Pixels * Pixels];
            for (var y = 0; y < Pixels; y++)
                for (var x = 0; x < Pixels; x++)
                {
                    var c = shot.GetPixelBilinear((x + 0.5f) / Pixels, (y + 0.5f) / Pixels);
                    var d = other.GetPixelBilinear((x + 0.5f) / Pixels, (y + 0.5f) / Pixels);
                    known[y * Pixels + x] = Mathf.Abs(c.r - d.r) + Mathf.Abs(c.g - d.g) + Mathf.Abs(c.b - d.b) < 0.06f;
                }
            // The edge pixels are part backdrop: filled like it.
            var inner = (bool[])known.Clone();
            for (var y = 1; y < Pixels - 1; y++)
                for (var x = 1; x < Pixels - 1; x++)
                {
                    var i = y * Pixels + x;
                    if (known[i] && (!known[i - 1] || !known[i + 1] || !known[i - Pixels] || !known[i + Pixels])) inner[i] = false;
                }
            return inner;
        }

        /// <summary>The shot at <see cref="Pixels"/> square, what isn't <paramref name="avatar"/> filled from the nearest avatar pixels.</summary>
        static Texture2D Dilated(Texture2D shot, bool[] avatar, int Pixels)
        {
            var image = new Texture2D(Pixels, Pixels, TextureFormat.RGBA32, false);
            var pixels = new Color[Pixels * Pixels];
            for (var y = 0; y < Pixels; y++)
                for (var x = 0; x < Pixels; x++)
                {
                    var c = shot.GetPixelBilinear((x + 0.5f) / Pixels, (y + 0.5f) / Pixels);
                    pixels[y * Pixels + x] = new Color(c.r, c.g, c.b, 1f);
                }
            var known = (bool[])avatar.Clone();
            for (var pass = 0; pass < Pixels && known.Any(k => !k); pass++)
            {
                var next = (bool[])known.Clone();
                for (var y = 0; y < Pixels; y++)
                    for (var x = 0; x < Pixels; x++)
                    {
                        var i = y * Pixels + x;
                        if (known[i]) continue;
                        Color sum = Color.clear;
                        var n = 0;
                        for (var dy = -1; dy <= 1; dy++)
                            for (var dx = -1; dx <= 1; dx++)
                            {
                                int nx = x + dx, ny = y + dy;
                                if (nx < 0 || ny < 0 || nx >= Pixels || ny >= Pixels || !known[ny * Pixels + nx]) continue;
                                sum += pixels[ny * Pixels + nx];
                                n++;
                            }
                        if (n == 0) continue;
                        pixels[i] = sum / n;
                        next[i] = true;
                    }
                known = next;
            }
            image.SetPixels(pixels);
            image.Apply();
            return image;
        }

        /// <summary>
        /// Puts <paramref name="photo"/> into the merged mesh's atlas and maps the face triangles of LOD <paramref name="fromLod"/>
        /// and further onto it. A note for the Optimize report.
        /// </summary>
        internal static string Apply(GameObject version, Photo photo, int fromLod)
        {
            try
            {
                var renderer = version.GetComponentsInChildren<SkinnedMeshRenderer>(true)
                    .Where(r => r.sharedMesh != null && r.sharedMesh.lodCount > fromLod).OrderByDescending(r => r.sharedMesh.vertexCount).FirstOrDefault();
                if (renderer == null) return "face photo: no LOD " + fromLod;
                var mesh = renderer.sharedMesh;
                var levels = ShellLods.Levels(mesh);
                var main = Enumerable.Range(0, levels.Count).OrderByDescending(s => levels[s][0].Length).First();
                var material = renderer.sharedMaterials.ElementAtOrDefault(main);
                // The picture is drawn into the maps: never into ones the original still uses.
                if (LevelVersions.OwnTextures(version, material))
                {
                    renderer = version.GetComponentsInChildren<SkinnedMeshRenderer>(true).First(r => r.sharedMesh == mesh);
                    material = renderer.sharedMaterials.ElementAtOrDefault(main);
                }
                var atlas = material != null && material.HasProperty("_BaseMap") ? material.GetTexture("_BaseMap") as Texture2D : null;
                var atlasPath = atlas != null ? AssetDatabase.GetAssetPath(atlas) : null;
                if (atlasPath == null || !atlasPath.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) return "face photo: no atlas";

                var uvs = new List<Vector2>();
                mesh.GetUVs(0, uvs);
                if (uvs.Count != mesh.vertexCount) return "face photo: no UVs";
                // A full bake's atlas has the photo strip (its third square is the face's); else the biggest free square.
                var spot = BodyPhotos.HasStrip(uvs, levels[main][0])
                    ? BodyPhotos.Spot(BodyPhotos.FaceSquare, atlas.width, atlas.height)
                    : FreeSquare(uvs, levels[main][0], atlas.width, atlas.height);
                if (spot.width < 48) return "face photo: no room in the atlas";

                // The face triangles: inside the frame, facing it, in front of the head's middle.
                var toRoot = version.transform.worldToLocalMatrix * renderer.transform.localToWorldMatrix;
                var positions = mesh.vertices;
                var normals = mesh.normals;
                // Where each vertex stands as the photo saw it: skinned, as a mesh stored at another scale than its bones has it.
                var placed = Placed(renderer, version.transform, positions, toRoot);
                var framed = new Vector2[positions.Length];
                var front = new float[positions.Length];
                for (var v = 0; v < positions.Length; v++)
                {
                    var p = placed[v] - photo.Center;
                    framed[v] = new Vector2(Vector3.Dot(p, photo.Right) / photo.Size + 0.5f, Vector3.Dot(p, photo.Up) / photo.Size + 0.5f);
                    front[v] = Vector3.Dot(p, photo.Forward) / photo.Size;
                }
                bool Inside(int v) => framed[v].x > 0.01f && framed[v].x < 0.99f && framed[v].y > 0.01f && framed[v].y < 0.99f && front[v] > -0.3f;

                var added = new Dictionary<int, int>();
                var addPositions = new List<Vector3>();
                var addNormals = new List<Vector3>();
                var addUvs = new List<Vector2>();
                var addFrom = new List<int>();
                int Pictured(int v)
                {
                    if (added.TryGetValue(v, out var at)) return at;
                    at = positions.Length + addPositions.Count;
                    added[v] = at;
                    addPositions.Add(positions[v]);
                    addNormals.Add(normals.Length == positions.Length ? normals[v] : Vector3.forward);
                    addUvs.Add(new Vector2((spot.x + framed[v].x * spot.width) / atlas.width, (spot.y + framed[v].y * spot.height) / atlas.height));
                    addFrom.Add(v);
                    return at;
                }
                var changed = 0;
                for (var l = fromLod; l < levels[main].Count; l++)
                {
                    var tris = levels[main][l];
                    for (var t = 0; t < tris.Length; t += 3)
                    {
                        int a = tris[t], b = tris[t + 1], c = tris[t + 2];
                        if (!Inside(a) || !Inside(b) || !Inside(c)) continue;
                        var facing = Vector3.Cross(placed[b] - placed[a], placed[c] - placed[a]).normalized;
                        if (Vector3.Dot(facing, photo.Forward) < 0.25f) continue;
                        tris[t] = Pictured(a);
                        tris[t + 1] = Pictured(b);
                        tris[t + 2] = Pictured(c);
                        changed++;
                    }
                }
                if (changed == 0) return "face photo: no face triangles";

                WriteAtlas(material, photo, spot, uvs, levels[main][0], placed, Matrix4x4.identity);
                ShellLods.Append(mesh, addPositions, addNormals, addUvs, addFrom);
                ShellLods.SetLevels(mesh, levels);
                EditorUtility.SetDirty(mesh);
                AssetDatabase.SaveAssets();
                return $"face photo from LOD {fromLod}";
            }
            finally
            {
                foreach (var image in photo.Images.Values) UnityEngine.Object.DestroyImmediate(image);
            }
        }

        /// <summary>Each vertex in <paramref name="root"/>'s space as its bones pose it; by <paramref name="toRoot"/> when it has no skin.</summary>
        static Vector3[] Placed(SkinnedMeshRenderer renderer, Transform root, Vector3[] positions, Matrix4x4 toRoot)
        {
            var mesh = renderer.sharedMesh;
            var bones = renderer.bones;
            var bindposes = mesh.bindposes;
            var perVertex = mesh.GetBonesPerVertex();
            var weights = mesh.GetAllBoneWeights();
            var placed = new Vector3[positions.Length];
            if (bones.Length == 0 || bindposes.Length != bones.Length || perVertex.Length != positions.Length || bones.Any(b => b == null))
            {
                for (var v = 0; v < positions.Length; v++) placed[v] = toRoot.MultiplyPoint3x4(positions[v]);
                return placed;
            }
            var skin = new Matrix4x4[bones.Length];
            for (var b = 0; b < bones.Length; b++) skin[b] = root.worldToLocalMatrix * bones[b].localToWorldMatrix * bindposes[b];
            var w = 0;
            for (var v = 0; v < positions.Length; v++)
            {
                var sum = Vector3.zero;
                var total = 0f;
                for (var k = 0; k < perVertex[v]; k++, w++)
                {
                    var weight = weights[w];
                    if (weight.boneIndex < 0 || weight.boneIndex >= skin.Length) continue;
                    sum += skin[weight.boneIndex].MultiplyPoint3x4(positions[v]) * weight.weight;
                    total += weight.weight;
                }
                placed[v] = total > 0f ? sum / total : toRoot.MultiplyPoint3x4(positions[v]);
            }
            return placed;
        }

        /// <summary>The biggest empty square (pixels) in the atlas, at most <see cref="Pixels"/>, keeping a cell clear around it.</summary>
        static RectInt FreeSquare(List<Vector2> uvs, int[] triangles, int width, int height)
        {
            int columns = width / Cell, rows = height / Cell;
            var used = new bool[columns * rows];
            for (var t = 0; t < triangles.Length; t += 3)
            {
                Vector2 a = Scaled(uvs[triangles[t]]), b = Scaled(uvs[triangles[t + 1]]), c = Scaled(uvs[triangles[t + 2]]);
                int x0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.x, Mathf.Min(b.x, c.x))) - 1), x1 = Mathf.Min(columns - 1, Mathf.FloorToInt(Mathf.Max(a.x, Mathf.Max(b.x, c.x))) + 1);
                int y0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.y, Mathf.Min(b.y, c.y))) - 1), y1 = Mathf.Min(rows - 1, Mathf.FloorToInt(Mathf.Max(a.y, Mathf.Max(b.y, c.y))) + 1);
                for (var y = y0; y <= y1; y++)
                    for (var x = x0; x <= x1; x++)
                        if (!used[y * columns + x] && Touches(a, b, c, x, y)) used[y * columns + x] = true;
            }
            Vector2 Scaled(Vector2 uv) => new Vector2(Mathf.Repeat(uv.x, 1f) * columns, Mathf.Repeat(uv.y, 1f) * rows);

            // Largest square of free cells ending at each cell.
            var best = 0;
            int bestX = 0, bestY = 0;
            var run = new int[columns * rows];
            for (var y = 0; y < rows; y++)
                for (var x = 0; x < columns; x++)
                {
                    var i = y * columns + x;
                    if (used[i]) continue;
                    run[i] = x == 0 || y == 0 ? 1 : 1 + Mathf.Min(run[i - 1], Mathf.Min(run[i - columns], run[i - columns - 1]));
                    if (run[i] > best) { best = run[i]; bestX = x; bestY = y; }
                }
            var cells = Mathf.Min(best - 2, Pixels / Cell);
            if (cells <= 0) return new RectInt(0, 0, 0, 0);
            var middle = best / 2;
            var startX = bestX - best + 1 + middle - cells / 2;
            var startY = bestY - best + 1 + middle - cells / 2;
            return new RectInt(startX * Cell, startY * Cell, cells * Cell, cells * Cell);
        }

        /// <summary>Whether a UV triangle (in cells) touches cell (x, y): a corner inside it, or it covers one of the cell's points.</summary>
        static bool Touches(Vector2 a, Vector2 b, Vector2 c, int x, int y)
        {
            foreach (var p in new[] { a, b, c })
                if (p.x >= x && p.x < x + 1 && p.y >= y && p.y < y + 1) return true;
            for (var sy = 0; sy <= 2; sy++)
                for (var sx = 0; sx <= 2; sx++)
                    if (InTriangle(new Vector2(x + sx * 0.5f, y + sy * 0.5f), a, b, c)) return true;
            return false;
        }

        static bool InTriangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            float Side(Vector2 p1, Vector2 p2, Vector2 p3) => (p1.x - p3.x) * (p2.y - p3.y) - (p2.x - p3.x) * (p1.y - p3.y);
            float d1 = Side(p, a, b), d2 = Side(p, b, c), d3 = Side(p, c, a);
            return !((d1 < 0 || d2 < 0 || d3 < 0) && (d1 > 0 || d2 > 0 || d3 > 0));
        }

        /// <summary>
        /// The pictures into their atlases at <paramref name="spot"/> (scaled for the smaller ones); the normal map stays flat
        /// there, a map without a picture gets what the skin has.
        /// </summary>
        internal static void WriteAtlas(Material material, Photo photo, RectInt spot, List<Vector2> uvs, int[] triangles, Vector3[] positions, Matrix4x4 toRoot)
        {
            // The skin: the UV of the vertex nearest the cheeks, in front.
            var skin = Vector2.zero;
            var nearest = float.MaxValue;
            foreach (var v in triangles)
            {
                var p = toRoot.MultiplyPoint3x4(positions[v]) - photo.Center;
                var side = new Vector2(Vector3.Dot(p, photo.Right), Vector3.Dot(p, photo.Up) + photo.Size * 0.25f).magnitude - Vector3.Dot(p, photo.Forward) * 0.5f;
                if (Vector3.Dot(p, photo.Forward) < 0f || side >= nearest) continue;
                nearest = side;
                skin = uvs[v];
            }
            var colourWidth = material.GetTexture("_BaseMap").width;
            foreach (var property in material.GetTexturePropertyNames())
            {
                if (!(material.GetTexture(property) is Texture2D map)) continue;
                var path = AssetDatabase.GetAssetPath(map);
                if (string.IsNullOrEmpty(path) || !path.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) continue;
                var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false, property != "_BaseMap");
                if (!texture.LoadImage(File.ReadAllBytes(path))) continue;
                photo.Images.TryGetValue(property, out var picture);
                var fill = property == "_BumpMap" ? new Color(0.5f, 0.5f, 1f, 1f) : texture.GetPixelBilinear(Mathf.Repeat(skin.x, 1f), Mathf.Repeat(skin.y, 1f));
                // The same spot in this map's own size (the maps beside the colour atlas are often smaller).
                var scale = (float)texture.width / colourWidth;
                var here = new RectInt(Mathf.FloorToInt(spot.x * scale), Mathf.FloorToInt(spot.y * scale), Mathf.CeilToInt(spot.width * scale), Mathf.CeilToInt(spot.height * scale));
                for (var y = 0; y < here.height; y++)
                    for (var x = 0; x < here.width; x++)
                    {
                        var c = fill;
                        if (picture != null && property != "_BumpMap")
                        {
                            var shot = picture.GetPixelBilinear((x + 0.5f) / here.width, (y + 0.5f) / here.height);
                            c = new Color(shot.r, shot.g, shot.b, 1f);
                        }
                        if (here.x + x < texture.width && here.y + y < texture.height) texture.SetPixel(here.x + x, here.y + y, c);
                    }
                texture.Apply();
                File.WriteAllBytes(path, texture.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(texture);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            }
        }
    }
}
