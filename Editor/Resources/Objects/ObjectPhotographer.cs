using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace BS.SDKEditor.Objects
{
    /// <summary>Where a picture is taken from. At yaw 180 the camera looks at the side that faces along the blue axis.</summary>
    internal readonly struct ObjectView
    {
        internal readonly string Name;
        internal readonly float Yaw;
        internal readonly float Pitch;

        internal ObjectView(string name, float yaw, float pitch)
        {
            Name = name;
            Yaw = yaw;
            Pitch = pitch;
        }

        internal const float HeroYaw = 215f;

        internal static ObjectView Hero(float yaw) => new ObjectView("Main", yaw, 20f);
        internal static readonly ObjectView Front = new ObjectView("Front", 180f, 8f);
        internal static readonly ObjectView Side = new ObjectView("Side", 270f, 8f);
        internal static readonly ObjectView Back = new ObjectView("Back", 0f, 8f);
    }

    internal sealed class ObjectPicture : IDisposable
    {
        internal string Name;
        internal Texture2D Texture;
        internal byte[] Png;
        /// <summary>The object doesn't show in it.</summary>
        internal bool Blank;

        public void Dispose()
        {
            if (Texture != null) Object.DestroyImmediate(Texture);
            Texture = null;
        }
    }

    /// <summary>
    /// Photographs a prefab in a small studio of its own: lights and a soft backdrop in a preview scene, so nothing in the
    /// open scenes shows or changes. The lights follow the camera, so every side is lit the same.
    /// </summary>
    internal sealed class ObjectPhotographer : IDisposable
    {
        internal const int PictureSize = 512;
        // Drawn at twice the size and scaled down, on top of MSAA, for clean edges.
        const int RenderSize = PictureSize * 2;
        const float FieldOfView = 24f;
        const float FramePadding = 1.08f;
        /// <summary>The share of the picture that has to differ from the empty studio.</summary>
        const float LeastDrawn = 0.0005f;

        static readonly Color BackdropCentre = new Color(0.91f, 0.918f, 0.932f);
        static readonly Color BackdropEdge = new Color(0.67f, 0.695f, 0.745f);

        readonly List<Object> _owned = new List<Object>();
        readonly bool _asyncCompilation;
        Scene _scene;
        Transform _lights;
        Camera _camera;
        Transform _backdrop;
        Transform _shadow;
        RenderTexture _target;
        bool _lightingOverridden;
        bool _flip;

        /// <summary>The pictures, in the order of <paramref name="views"/>.</summary>
        internal static List<ObjectPicture> Take(GameObject prefab, params ObjectView[] views)
        {
            using (var photographer = new ObjectPhotographer()) return photographer.TakeAll(prefab, views);
        }

        ObjectPhotographer()
        {
            _asyncCompilation = ShaderUtil.allowAsyncCompilation;
            try
            {
                // While a shader variant compiles in the background Unity draws nothing with it, and one shot has no next frame.
                ShaderUtil.allowAsyncCompilation = false;
                _scene = EditorSceneManager.NewPreviewScene();
                BuildCamera();
                BuildLights();
                BuildBackdrop();
                BuildTarget();
                OverrideLighting();
                ProbeFlip();
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        public void Dispose()
        {
            if (_lightingOverridden) Unsupported.RestoreOverrideLightingSettings();
            _lightingOverridden = false;
            if (_target != null) _target.Release();
            foreach (var item in _owned)
            {
                if (item != null) Object.DestroyImmediate(item);
            }
            _owned.Clear();
            if (_scene.IsValid()) EditorSceneManager.ClosePreviewScene(_scene);
            ShaderUtil.allowAsyncCompilation = _asyncCompilation;
        }

        List<ObjectPicture> TakeAll(GameObject prefab, ObjectView[] views)
        {
            var pictures = new List<ObjectPicture>();
            var subject = Place(prefab, out var bounds);
            // The first time a material is ever drawn it can come out in the wrong colours, so that one is thrown away.
            Frame(bounds, views[0]);
            Object.DestroyImmediate(Render());
            foreach (var view in views) pictures.Add(Shoot(subject, bounds, view));
            return pictures;
        }

        // ---------------------------------------------------------------- studio

        GameObject Add(string name)
        {
            var item = new GameObject(name);
            SceneManager.MoveGameObjectToScene(item, _scene);
            return item;
        }

        T Own<T>(T item) where T : Object
        {
            item.hideFlags = HideFlags.HideAndDontSave;
            _owned.Add(item);
            return item;
        }

        void BuildCamera()
        {
            _camera = Add("Camera").AddComponent<Camera>();
            // Not Preview: URP draws those in a way of its own.
            _camera.cameraType = CameraType.Game;
            _camera.scene = _scene;
            _camera.enabled = false;
            _camera.clearFlags = CameraClearFlags.SolidColor;
            _camera.backgroundColor = BackdropEdge;
            _camera.fieldOfView = FieldOfView;
            _camera.allowMSAA = true;
            _camera.allowHDR = true;
            _camera.useOcclusionCulling = false;

            if (!_camera.TryGetComponent(out UniversalAdditionalCameraData data)) data = _camera.gameObject.AddComponent<UniversalAdditionalCameraData>();
            data.renderType = CameraRenderType.Base;
            // Off, or the project's own effects (grain, vignette, motion blur) are in every picture.
            data.renderPostProcessing = false;
            data.renderShadows = true;
            data.requiresColorOption = CameraOverrideOption.Off;
            data.requiresDepthOption = CameraOverrideOption.Off;
            data.volumeLayerMask = 0;
            data.antialiasing = AntialiasingMode.None;
            data.dithering = false;
            data.allowXRRendering = false;
        }

        void BuildLights()
        {
            _lights = Add("Lights").transform;
            AddLight("Key", new Vector3(42f, 40f, 0f), new Color(1f, 0.965f, 0.92f), 0.95f, true);
            AddLight("Fill", new Vector3(12f, -55f, 0f), new Color(0.87f, 0.92f, 1f), 0.45f, false);
            AddLight("Rim", new Vector3(25f, 160f, 0f), Color.white, 0.6f, false);
        }

        void AddLight(string name, Vector3 angles, Color color, float intensity, bool shadows)
        {
            var light = new GameObject(name).AddComponent<Light>();
            light.transform.SetParent(_lights, false);
            light.transform.localRotation = Quaternion.Euler(angles);
            light.type = LightType.Directional;
            light.color = color;
            light.intensity = intensity;
            light.shadows = shadows ? LightShadows.Soft : LightShadows.None;
            light.shadowStrength = 0.6f;
            light.shadowBias = 0.02f;
            light.shadowNormalBias = 0.1f;
        }

        void BuildBackdrop()
        {
            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) return;

            var backdrop = Own(new Material(shader));
            backdrop.SetTexture("_BaseMap", Own(RadialTexture(distance => Color.Lerp(BackdropCentre, BackdropEdge, Mathf.SmoothStep(0f, 1f, distance)))));
            _backdrop = AddQuad("Backdrop", backdrop, _camera.transform);

            var shadow = Own(new Material(shader));
            shadow.SetTexture("_BaseMap", Own(RadialTexture(distance => new Color(0f, 0f, 0f, 0.34f * Mathf.SmoothStep(1f, 0f, distance)))));
            shadow.SetFloat("_Surface", 1f);
            shadow.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            shadow.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            shadow.SetFloat("_ZWrite", 0f);
            shadow.SetFloat("_Cull", (float)CullMode.Off);
            shadow.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            shadow.renderQueue = (int)RenderQueue.Transparent - 100;
            _shadow = AddQuad("Shadow", shadow, Add("ShadowPlace").transform);
            _shadow.localRotation = Quaternion.Euler(90f, 0f, 0f);
        }

        Transform AddQuad(string name, Material material, Transform parent)
        {
            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = name;
            Object.DestroyImmediate(quad.GetComponent<Collider>());
            quad.transform.SetParent(parent, false);
            var renderer = quad.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return quad.transform;
        }

        static Texture2D RadialTexture(Func<float, Color> colorAt)
        {
            const int size = 256;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color[size * size];
            for (var y = 0; y < size; y++)
            {
                for (var x = 0; x < size; x++)
                {
                    var from = new Vector2(x + 0.5f, y + 0.5f) / size * 2f - Vector2.one;
                    pixels[y * size + x] = colorAt(Mathf.Clamp01(from.magnitude));
                }
            }
            texture.SetPixels(pixels);
            texture.Apply(false);
            return texture;
        }

        void BuildTarget()
        {
            // Half floats and linear: scaled down before it becomes sRGB.
            _target = Own(new RenderTexture(new RenderTextureDescriptor(RenderSize, RenderSize, RenderTextureFormat.ARGBHalf, 24) { msaaSamples = 4, sRGB = false }));
            _target.Create();
        }

        void OverrideLighting()
        {
            // Otherwise the sky, ambient light and fog are whatever scene happens to be open.
            Unsupported.SetOverrideLightingSettings(_scene);
            _lightingOverridden = true;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.42f, 0.44f, 0.48f);
            RenderSettings.ambientEquatorColor = new Color(0.34f, 0.34f, 0.35f);
            RenderSettings.ambientGroundColor = new Color(0.25f, 0.24f, 0.23f);
            RenderSettings.fog = false;
            RenderSettings.skybox = null;
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
            RenderSettings.customReflectionTexture = Own(StudioReflection());
            RenderSettings.reflectionIntensity = 1f;
        }

        /// <summary>Metals need something to reflect: a bright ceiling, a soft horizon and a darker floor.</summary>
        static Cubemap StudioReflection()
        {
            const int size = 64;
            var cube = new Cubemap(size, TextureFormat.RGBA32, true);
            foreach (var face in new[] { CubemapFace.PositiveX, CubemapFace.NegativeX, CubemapFace.PositiveY, CubemapFace.NegativeY, CubemapFace.PositiveZ, CubemapFace.NegativeZ })
            {
                var pixels = new Color[size * size];
                for (var y = 0; y < size; y++)
                {
                    for (var x = 0; x < size; x++)
                    {
                        var height = face == CubemapFace.PositiveY ? 1f : face == CubemapFace.NegativeY ? -1f : 1f - 2f * (y + 0.5f) / size;
                        var light = height > 0f ? Mathf.Lerp(0.6f, 1f, Mathf.SmoothStep(0f, 1f, height)) : Mathf.Lerp(0.6f, 0.22f, Mathf.SmoothStep(0f, 1f, -height));
                        pixels[y * size + x] = new Color(light, light, light * 1.02f);
                    }
                }
                cube.SetPixels(pixels, face);
            }
            cube.Apply(true);
            return cube;
        }

        // --------------------------------------------------------------- subject

        /// <summary>A copy of the prefab, stood at the origin and scaled to a radius of one so the studio fits anything.</summary>
        GameObject Place(GameObject prefab, out Bounds bounds)
        {
            var holder = Add("Subject");
            holder.SetActive(false);
            var copy = Object.Instantiate(prefab, holder.transform);
            copy.transform.localPosition = Vector3.zero;
            copy.SetActive(true);
            Quieten(copy);
            holder.SetActive(true);
            foreach (var text in copy.GetComponentsInChildren<TMPro.TMP_Text>()) text.ForceMeshUpdate();
            foreach (var particles in copy.GetComponentsInChildren<ParticleSystem>()) particles.Simulate(1.5f, false, true);

            bounds = BoundsOf(copy);
            var radius = bounds.extents.magnitude;
            if (!(radius > 1e-5f) || float.IsInfinity(radius))
            {
                bounds = new Bounds(Vector3.zero, Vector3.one);
                radius = bounds.extents.magnitude;
            }
            var scale = 1f / radius;
            // Centred, standing on the ground.
            holder.transform.localScale = Vector3.one * scale;
            holder.transform.position = new Vector3(-bounds.center.x, -bounds.min.y, -bounds.center.z) * scale;
            bounds = new Bounds(new Vector3(0f, bounds.extents.y * scale, 0f), bounds.size * scale);
            return holder;
        }

        /// <summary>Nothing on the copy may run, light the studio or draw through a camera of its own; only its nearest level of detail shows.</summary>
        static void Quieten(GameObject copy)
        {
            foreach (var behaviour in copy.GetComponentsInChildren<Behaviour>(true))
            {
                // Null where a script is missing. Text draws itself through a script.
                if (behaviour != null && behaviour.GetType().Namespace != "TMPro") behaviour.enabled = false;
            }
            foreach (var collider in copy.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
            foreach (var group in copy.GetComponentsInChildren<LODGroup>(true))
            {
                var levels = group.GetLODs();
                group.enabled = false;
                var nearest = new HashSet<Renderer>(levels.Length > 0 ? levels[0].renderers : new Renderer[0]);
                for (var i = 1; i < levels.Length; i++)
                {
                    foreach (var renderer in levels[i].renderers)
                    {
                        if (renderer != null && !nearest.Contains(renderer)) renderer.enabled = false;
                    }
                }
            }
        }

        static Bounds BoundsOf(GameObject copy)
        {
            Bounds? solid = null, loose = null;
            foreach (var renderer in copy.GetComponentsInChildren<Renderer>())
            {
                if (!renderer.enabled || renderer.bounds.size.sqrMagnitude <= 0f) continue;
                // Particles and trails reach far past the object they come from: they only count when there is nothing else.
                if (renderer is ParticleSystemRenderer || renderer is TrailRenderer) loose = Join(loose, renderer.bounds);
                else solid = Join(solid, renderer.bounds);
            }
            return solid ?? loose ?? new Bounds(Vector3.zero, Vector3.zero);
        }

        static Bounds Join(Bounds? a, Bounds b)
        {
            if (!(a is Bounds joined)) return b;
            joined.Encapsulate(b);
            return joined;
        }

        // -------------------------------------------------------------- shooting

        ObjectPicture Shoot(GameObject subject, Bounds bounds, ObjectView view)
        {
            Frame(bounds, view);
            // Not by switching it off, which would clear its particles.
            foreach (var renderer in subject.GetComponentsInChildren<Renderer>()) renderer.forceRenderingOff = true;
            var empty = Render();
            foreach (var renderer in subject.GetComponentsInChildren<Renderer>()) renderer.forceRenderingOff = false;
            var texture = Render();
            var blank = LooksEmpty(texture, empty);
            if (blank)
            {
                // Once more: what it draws with may only just have become ready.
                Object.DestroyImmediate(texture);
                texture = Render();
                blank = LooksEmpty(texture, empty);
            }
            Object.DestroyImmediate(empty);
            return new ObjectPicture { Name = view.Name, Texture = texture, Png = texture.EncodeToPNG(), Blank = blank };
        }

        void Frame(Bounds bounds, ObjectView view)
        {
            var rotation = Quaternion.Euler(view.Pitch, view.Yaw, 0f);
            var inverse = Quaternion.Inverse(rotation);
            float halfWidth = 0f, halfHeight = 0f, halfDepth = 0f;
            for (var i = 0; i < 8; i++)
            {
                var corner = inverse * Vector3.Scale(bounds.extents, new Vector3((i & 1) * 2 - 1, (i & 2) - 1, (i & 4) / 2 - 1));
                halfWidth = Mathf.Max(halfWidth, Mathf.Abs(corner.x));
                halfHeight = Mathf.Max(halfHeight, Mathf.Abs(corner.y));
                halfDepth = Mathf.Max(halfDepth, Mathf.Abs(corner.z));
            }
            var tan = Mathf.Tan(FieldOfView * 0.5f * Mathf.Deg2Rad);
            // Past the nearest corner, or it is cut off.
            var distance = (Mathf.Max(halfWidth, halfHeight, 0.01f) / tan + halfDepth) * FramePadding;
            var far = distance + 6f;
            _camera.transform.SetPositionAndRotation(bounds.center - rotation * Vector3.forward * distance, rotation);
            _camera.nearClipPlane = Mathf.Max(0.02f, distance - halfDepth - 1f);
            _camera.farClipPlane = far + 1f;
            _lights.rotation = Quaternion.Euler(0f, view.Yaw, 0f);
            if (_backdrop == null) return;
            _backdrop.localPosition = new Vector3(0f, 0f, far);
            _backdrop.localScale = Vector3.one * (far * tan * 2f * 1.05f);
            _shadow.position = new Vector3(bounds.center.x, bounds.min.y - 0.004f, bounds.center.z);
            _shadow.localScale = new Vector3(Mathf.Max(0.1f, bounds.size.x * 1.5f), Mathf.Max(0.1f, bounds.size.z * 1.5f), 1f);
        }

        Texture2D Render()
        {
            var request = new RenderPipeline.StandardRequest { destination = _target };
            if (RenderPipeline.SupportsRenderRequest(_camera, request))
            {
                RenderPipeline.SubmitRenderRequest(_camera, request);
            }
            else
            {
                _camera.targetTexture = _target;
                _camera.Render();
                _camera.targetTexture = null;
            }

            // Halved in linear light, then made sRGB once.
            var half = RenderTexture.GetTemporary(PictureSize, PictureSize, 0, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
            Graphics.Blit(_target, half);
            var srgb = RenderTexture.GetTemporary(PictureSize, PictureSize, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            Graphics.Blit(half, srgb);
            RenderTexture.ReleaseTemporary(half);

            var texture = new Texture2D(PictureSize, PictureSize, TextureFormat.RGB24, false) { hideFlags = HideFlags.HideAndDontSave };
            var previous = RenderTexture.active;
            RenderTexture.active = srgb;
            texture.ReadPixels(new Rect(0, 0, PictureSize, PictureSize), 0, 0, false);
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(srgb);
            if (_flip) Flip(texture);
            texture.Apply(false);
            return texture;
        }

        /// <summary>Whether a picture comes out upside down depends on the URP version, so one is looked at.</summary>
        void ProbeFlip()
        {
            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) return;
            var material = Own(new Material(shader));
            material.SetColor("_BaseColor", Color.black);
            var bounds = new Bounds(new Vector3(0f, 500f, 0f), Vector3.one);
            var quad = AddQuad("Probe", material, _lights);
            Frame(bounds, new ObjectView("Probe", 0f, 0f));
            // Only in the upper half of what the camera sees.
            quad.SetPositionAndRotation(bounds.center + Vector3.up, Quaternion.identity);
            quad.localScale = Vector3.one * 2f;
            var image = Render();
            _flip = image.GetPixel(PictureSize / 2, PictureSize - 8).grayscale > image.GetPixel(PictureSize / 2, 8).grayscale;
            Object.DestroyImmediate(image);
            Object.DestroyImmediate(quad.gameObject);
        }

        static void Flip(Texture2D texture)
        {
            var pixels = texture.GetPixels32();
            var row = new Color32[PictureSize];
            for (var y = 0; y < PictureSize / 2; y++)
            {
                var low = y * PictureSize;
                var high = (PictureSize - 1 - y) * PictureSize;
                Array.Copy(pixels, low, row, 0, PictureSize);
                Array.Copy(pixels, high, pixels, low, PictureSize);
                Array.Copy(row, 0, pixels, high, PictureSize);
            }
            texture.SetPixels32(pixels);
        }

        static bool LooksEmpty(Texture2D picture, Texture2D empty)
        {
            var a = picture.GetPixels32();
            var b = empty.GetPixels32();
            var different = 0;
            for (var i = 0; i < a.Length; i++)
            {
                if (Math.Abs(a[i].r - b[i].r) + Math.Abs(a[i].g - b[i].g) + Math.Abs(a[i].b - b[i].b) > 12) different++;
            }
            return different < a.Length * LeastDrawn;
        }
    }
}
