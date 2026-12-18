using RigsV6;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace BS
{
    /// <summary>
    /// Draws <see cref="BSSplat"/>s and <see cref="BSStreamingSplat"/>s with the RIGS Player
    /// (com.sidequest.creator-sdk.rigs-player): a child with a <c>RigsPlayer</c> that opens the .rigs file or stream. RIGS
    /// draws through its renderer feature, which must be on the URP renderer. Nothing here may be a component: the BS.SDK.
    /// prefix makes this assembly world content.
    /// </summary>
    internal sealed class RigsSplatRenderer : BSSplat.IRenderer
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Register() => BSSplat.Renderer = new RigsSplatRenderer();

#if UNITY_EDITOR
        [UnityEditor.InitializeOnLoadMethod]
        static void RegisterInEditor() => Register();

        static bool s_ToldProblem;
#endif

        public GameObject Show(Transform parent, string absolutePath) => Open(parent, BSSplat.FileChildName, absolutePath);

        public GameObject ShowStream(Transform parent, string url) => Open(parent, BSSplat.StreamChildName, url);

        static GameObject Open(Transform parent, string name, string source)
        {
#if UNITY_EDITOR
            // In the app the renderers carry the feature; a creator's project may not, and then nothing draws.
            var problem = Problem();
            if (problem != null && !s_ToldProblem)
            {
                s_ToldProblem = true;
                Debug.LogWarning($"[BSSplat] {problem}", parent);
            }
#endif
            var child = new GameObject(name);
            // Inactive while it's set up, so the player opens the clip once, with these settings.
            child.SetActive(false);
            try
            {
                child.layer = parent.gameObject.layer;
                child.transform.SetParent(parent, false);
                var player = child.AddComponent<RigsPlayer>();
                // The app sets the render scale and foveation itself (its graphics settings and crowd savers): RIGS mustn't
                // lower the whole view's resolution behind their backs.
                player.AdaptiveResolution = false;
                player.Load(source);
                child.SetActive(true);
                return child;
            }
            catch
            {
                if (Application.isPlaying)
                    Object.Destroy(child);
                else
                    Object.DestroyImmediate(child);
                throw;
            }
        }

        public void Unload(GameObject shown)
        {
            var player = shown != null ? shown.GetComponent<RigsPlayer>() : null;
            if (player != null)
                player.Unload();
        }

        public bool IsShown(GameObject child) => child != null && child.GetComponent<RigsPlayer>() != null;

        public string RenderProblem() => Problem();

        static string Problem()
        {
            if (!(GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp))
                return "Gaussian splats draw in the Universal Render Pipeline only, and this project has no URP asset in its Graphics settings.";
            foreach (var data in urp.rendererDataList)
            {
                if (data != null && data.rendererFeatures.Exists(feature => feature is RigsFeature && feature.isActive))
                    return null;
            }
            return "The project's URP renderer has no RIGS feature, so Gaussian splats aren't drawn. Choose RIGS > Add to URP renderer.";
        }
    }
}
