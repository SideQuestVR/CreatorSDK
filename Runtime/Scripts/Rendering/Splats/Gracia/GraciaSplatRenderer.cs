using UnityEngine;

namespace BS
{
    /// <summary>
    /// Draws <see cref="BSSplat"/>s with the Gracia SDK (ai.gracia.sdk): a child with a <c>GraciaSplatsModel</c> reading the
    /// splat file. This assembly (BS.SDK.Gracia) is only compiled when Gracia is in the project (BS_HAS_GRACIA), so the SDK
    /// works without it. Nothing here may be a component: the BS.SDK. prefix makes this assembly world content.
    /// </summary>
    internal sealed class GraciaSplatRenderer : BSSplat.IRenderer
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Register() => BSSplat.Renderer = new GraciaSplatRenderer();

#if UNITY_EDITOR
        [UnityEditor.InitializeOnLoadMethod]
        static void RegisterInEditor() => Register();
#endif

        public GameObject Show(Transform parent, string absolutePath, HideFlags hideFlags)
        {
            const string name = "Gaussian Splat (Gracia)";
#if UNITY_EDITOR
            // Hidden from the first moment, so making it doesn't touch the scene.
            var child = hideFlags != HideFlags.None
                ? UnityEditor.EditorUtility.CreateGameObjectWithHideFlags(name, hideFlags)
                : new GameObject(name);
#else
            var child = new GameObject(name);
#endif
            try
            {
                child.layer = parent.gameObject.layer;
                child.transform.SetParent(parent, false);
                var model = child.AddComponent<GraciaSplatsModel>();
                model.hideFlags = hideFlags;
                model.SetSourceFile(absolutePath);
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

        /// <summary>
        /// The model's stream fields, by their serialized names. Gracia has no setter for a stream source, so they are
        /// written through Unity's serializer (no reflection, nothing for IL2CPP to strip).
        /// </summary>
        [System.Serializable]
        struct StreamSource
        {
            public GraciaSplatsSourceType sourceType;
            public string streamUrl;
            public string streamKey;
        }

        public GameObject ShowStream(Transform parent, string url, string key)
        {
            var child = new GameObject("Streaming Splat (Gracia)");
            try
            {
                child.layer = parent.gameObject.layer;
                child.transform.SetParent(parent, false);
                var model = child.AddComponent<GraciaSplatsModel>();
                var source = new StreamSource
                {
                    sourceType = GraciaSplatsSourceType.Streaming,
                    streamUrl = url,
                    streamKey = key ?? "",
                };
                JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(source), model);
                // IsVideoStream is true only with the streaming source and a url: proof the fields were found.
                if (!model.IsVideoStream)
                    throw new System.InvalidOperationException("Gracia's splat model no longer takes a stream this way (check GraciaSplatsModel's streamUrl field).");
                model.Reload();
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

        public bool IsShown(GameObject child) => child != null && child.GetComponent<GraciaSplatsModel>() != null;

        public void Unload(GameObject shown)
        {
            var model = shown != null ? shown.GetComponent<GraciaSplatsModel>() : null;
            if (model != null)
                model.Unload();
        }
    }
}
