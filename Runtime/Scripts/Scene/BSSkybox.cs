using System;
using UnityEngine;
using UnityEngine.Networking;

namespace BS
{
    /// <summary>
    /// The world's sky from an image: the Skybox setting (<see cref="SettingsMap.Skybox"/>) a page sends
    /// with the address of an equirectangular (360 x 180) picture. An empty address takes it off again.
    /// </summary>
    /// <remarks>
    /// Sets <c>RenderSettings.skybox</c> and nothing else. The client puts its own sky back when the
    /// world changes (Greenfield's WorldRenderSettingsSnapshot), so a world's sky never outlives it.
    /// Only the latest request counts: a slow download that finishes after a newer one is dropped.
    /// </remarks>
    public static class BSSkybox
    {
        const string ShaderName = "Banter/SkyboxPanoramic";

        static Material material;
        static Texture2D texture;
        /// <summary>The sky in force before this one was put up, for when it is taken down again.</summary>
        static Material previous;
        static int generation;

        public static async void Set(string url)
        {
            var mine = ++generation;
            try
            {
                if (string.IsNullOrEmpty(url))
                {
                    Clear();
                    return;
                }
                if (!url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
                    && !url.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
                {
                    Debug.LogWarning("[Banter] Skybox: the image address must be http or https.");
                    return;
                }

                var shader = Shader.Find(ShaderName);
                if (shader == null)
                {
                    Debug.LogWarning($"[Banter] Skybox: shader {ShaderName} is not in this build.");
                    return;
                }

                using (var request = UnityWebRequestTexture.GetTexture(url, true))
                {
                    await request.SendWebRequest();
                    if (mine != generation) return;
                    if (request.result != UnityWebRequest.Result.Success)
                    {
                        Debug.LogWarning($"[Banter] Skybox: could not load the image ({request.error}).");
                        return;
                    }

                    var loaded = DownloadHandlerTexture.GetContent(request);
                    if (loaded == null) return;
                    loaded.wrapModeU = TextureWrapMode.Repeat;
                    loaded.wrapModeV = TextureWrapMode.Clamp;

                    if (material == null) material = new Material(shader) { name = "BSSkybox" };
                    material.SetTexture("_MainTex", loaded);
                    if (texture != null) UnityEngine.Object.Destroy(texture);
                    texture = loaded;

                    if (RenderSettings.skybox != material) previous = RenderSettings.skybox;
                    RenderSettings.skybox = material;
                    DynamicGI.UpdateEnvironment();
                }
            }
            catch (Exception error)
            {
                Debug.LogException(error);
            }
        }

        static void Clear()
        {
            if (RenderSettings.skybox == material && material != null)
            {
                RenderSettings.skybox = previous;
                DynamicGI.UpdateEnvironment();
            }
            previous = null;
            if (texture != null) UnityEngine.Object.Destroy(texture);
            texture = null;
            if (material != null) material.SetTexture("_MainTex", null);
        }
    }
}
