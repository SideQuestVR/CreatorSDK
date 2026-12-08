using System;
using UnityEngine;

namespace BS
{
    /// <summary>
    /// Carries a prefab's baked lighting into a snippet or inventory bundle. The bundle build fills the captured data on its
    /// own copy of the prefab; on the client every enabled copy takes lightmap slots from <see cref="BakedLightingRegistry"/>.
    /// </summary>
    [AddComponentMenu("BS/Baked Lighting")]
    [DisallowMultipleComponent]
    public class BSBakedLighting : MonoBehaviour
    {
        [Serializable]
        internal struct RendererLightmap
        {
            public Renderer renderer;
            public int lightmap;
            public Vector4 scaleOffset;
        }

        [Serializable]
        internal struct LightBake
        {
            public Light light;
            public LightmapBakeType bakeType;
            public MixedLightingMode mixedMode;
            public int occlusionMaskChannel;
            public int probeOcclusionLightIndex;
        }

        internal const int NoLightmap = 0xFFFF;

        [Tooltip("Carry this prefab's baked lightmaps into its bundle. Bake the prefab in a scene and keep that scene open while you build.")]
        [SerializeField] internal bool includeLightmaps = true;

        [SerializeField, HideInInspector] internal LightmapsMode lightmapsMode = LightmapsMode.NonDirectional;
        [SerializeField, HideInInspector] internal Texture2D[] lightmapColor = Array.Empty<Texture2D>();
        [SerializeField, HideInInspector] internal Texture2D[] lightmapDir = Array.Empty<Texture2D>();
        [SerializeField, HideInInspector] internal Texture2D[] shadowMask = Array.Empty<Texture2D>();
        [SerializeField, HideInInspector] internal RendererLightmap[] renderers = Array.Empty<RendererLightmap>();
        [SerializeField, HideInInspector] internal LightBake[] lights = Array.Empty<LightBake>();

        internal bool HasLightmaps => lightmapColor != null && lightmapColor.Length > 0 && lightmapColor[0] != null && renderers != null && renderers.Length > 0;

        void OnEnable()
        {
            ApplyLights();
            if (HasLightmaps) BakedLightingRegistry.Add(this);
        }

        void OnDisable()
        {
            if (HasLightmaps) BakedLightingRegistry.Remove(this);
        }

        /// <summary>Points the renderers at the lightmaps placed from <paramref name="first"/>; a negative index clears them.</summary>
        internal void ApplyLightmaps(int first)
        {
            foreach (var entry in renderers)
            {
                if (entry.renderer == null) continue;
                var placed = first >= 0 && entry.lightmap >= 0 && entry.lightmap < lightmapColor.Length;
                entry.renderer.lightmapIndex = placed ? first + entry.lightmap : NoLightmap;
                entry.renderer.lightmapScaleOffset = placed ? entry.scaleOffset : new Vector4(1, 1, 0, 0);
            }
        }

        // A baked light's output lives in its scene's lighting data, so a copy from a bundle would light everything again in real time.
        void ApplyLights()
        {
            if (lights == null) return;
            foreach (var entry in lights)
            {
                if (entry.light == null) continue;
                entry.light.bakingOutput = new LightBakingOutput
                {
                    isBaked = true,
                    lightmapBakeType = entry.bakeType,
                    mixedLightingMode = entry.mixedMode,
                    occlusionMaskChannel = entry.occlusionMaskChannel,
                    probeOcclusionLightIndex = entry.probeOcclusionLightIndex,
                };
            }
        }
    }
}
