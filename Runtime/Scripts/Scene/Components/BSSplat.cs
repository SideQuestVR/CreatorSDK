using System.Collections;
using System.IO;
using UnityEngine;

namespace BS
{
    /// <summary>
    /// Shows a Gaussian splat (a .ply, .sog, .mint or .guf file) at this object's position, rotation and scale, drawn by
    /// the Gracia SDK. The file's bytes go into the world's bundle with it (see <see cref="BSSplatAsset"/>), so nothing
    /// has to be hosted. In the app they're written to a cache file, because Gracia reads only files (see
    /// <see cref="BSSplatFiles"/>), and that file goes when the last splat using it does.
    /// <para>
    /// In the editor the splat shows in the Scene view when the Gracia SDK is in the project: a hidden child that is never
    /// saved or built. Disable the component or the object to hide the splat.
    /// </para>
    /// <para>A plain component on purpose, with nothing on the bridge: the file must be a project asset, so a page can't
    /// make one. Visual Scripting can swap the file (<see cref="Splat"/>) or turn it off. A splat streamed from an address
    /// is <see cref="BSStreamingSplat"/>. For worlds and snippet bundles only: inventory objects and avatars may not
    /// carry it.</para>
    /// </summary>
    [AddComponentMenu("BS/BSSplat")]
    [ExecuteAlways]
    [DisallowMultipleComponent]
    public class BSSplat : MonoBehaviour
    {
        /// <summary>Draws splat files. BS.SDK.Gracia provides it when the Gracia SDK is in the project.</summary>
        internal interface IRenderer
        {
            /// <summary>
            /// Makes a child of <paramref name="parent"/>, with <paramref name="hideFlags"/>, that draws the splat file at
            /// <paramref name="absolutePath"/>. The caller destroys it.
            /// </summary>
            GameObject Show(Transform parent, string absolutePath, HideFlags hideFlags);

            /// <summary>
            /// Makes a child of <paramref name="parent"/> that streams the splat at <paramref name="url"/> (sending
            /// <paramref name="key"/> when it isn't empty). The caller destroys it.
            /// </summary>
            GameObject ShowStream(Transform parent, string url, string key);

            /// <summary>Lets go of the file or stream behind a child from <see cref="Show"/> or <see cref="ShowStream"/>.</summary>
            void Unload(GameObject shown);

            /// <summary>True for a child <see cref="Show"/> or <see cref="ShowStream"/> made (a copied object carries one).</summary>
            bool IsShown(GameObject child);
        }

        /// <summary>The renderer in this app or project; null without the Gracia SDK.</summary>
        internal static IRenderer Renderer { get; set; }

        const string Tag = "[BSSplat]";

        [Tooltip("The splat file: a .ply, .sog, .mint or .guf in your project. Its bytes go into your world's bundle.")]
        [SerializeField] internal BSSplatAsset splat;

        /// <summary>The splat this component shows. Setting another one (or none) swaps it.</summary>
        public BSSplatAsset Splat
        {
            get => splat;
            set
            {
                if (splat == value)
                    return;
                splat = value;
                Swap();
            }
        }

        /// <summary>Lets go of the splat shown now and, while enabled, shows <see cref="splat"/> instead.</summary>
        void Swap()
        {
#if UNITY_EDITOR
            if (!Application.isPlaying)
            {
                if (isActiveAndEnabled)
                    QueuePreview();
                return;
            }
#endif
            if (_loading != null)
            {
                StopCoroutine(_loading);
                _loading = null;
            }
            if (_shown != null)
            {
                Renderer?.Unload(_shown);
                Destroy(_shown);
                _shown = null;
            }
            BSSplatFiles.Release(_lease);
            _lease = null;
            if (isActiveAndEnabled)
                _loading = StartCoroutine(Load());
        }

        GameObject _shown;
        Coroutine _loading;
        BSSplatFiles.Lease _lease;
        static bool s_ToldNoRenderer;

        void OnEnable()
        {
#if UNITY_EDITOR
            if (!Application.isPlaying)
            {
                QueuePreview();
                return;
            }
#endif
            if (_shown != null)
                _shown.SetActive(true);
            else if (_loading == null)
                _loading = StartCoroutine(Load());
        }

        void OnDisable()
        {
#if UNITY_EDITOR
            if (!Application.isPlaying)
            {
                ClearPreview();
                return;
            }
#endif
            // A coroutine runs on while only the component is off, so stop it here; enabling starts it again.
            if (_loading != null)
            {
                StopCoroutine(_loading);
                _loading = null;
            }
            if (_shown != null)
                _shown.SetActive(false);
        }

        void OnDestroy()
        {
            if (_shown != null)
            {
                // Destroy waits for the frame's end, and Windows can't delete a file that is still open.
                Renderer?.Unload(_shown);
                if (Application.isPlaying)
                    Destroy(_shown);
                else
                    DestroyImmediate(_shown);
            }
            _shown = null;
            BSSplatFiles.Release(_lease);
            _lease = null;
        }

        IEnumerator Load()
        {
            if (splat == null)
            {
                _loading = null;
                yield break;
            }
            if (Renderer == null)
            {
                if (!s_ToldNoRenderer)
                {
                    s_ToldNoRenderer = true;
                    Debug.LogWarning($"{Tag} Gaussian splats need the Gracia SDK (ai.gracia.sdk), which isn't in this project, so '{name}' isn't shown here. It still goes into your build.", this);
                }
                _loading = null;
                yield break;
            }

            string path = ProjectFilePath(splat);
            if (path == null)
            {
                if (_lease == null)
                    _lease = BSSplatFiles.Acquire(splat);
                while (!_lease.IsDone)
                    yield return null;
                path = _lease.Path;
            }
            _loading = null;
            if (path == null)
                yield break;
            _shown = Renderer.Show(transform, path, HideFlags.None);
        }

        /// <summary>In the editor, the splat file in the project (Gracia reads it there); null for one loaded from a bundle.</summary>
        static string ProjectFilePath(BSSplatAsset asset)
        {
#if UNITY_EDITOR
            string assetPath = UnityEditor.AssetDatabase.GetAssetPath(asset);
            if (!string.IsNullOrEmpty(assetPath))
                return Path.GetFullPath(UnityEditor.FileUtil.GetPhysicalPath(assetPath));
#endif
            return null;
        }

#if UNITY_EDITOR
        // Not kept through a domain reload, which drops the queued callback.
        [System.NonSerialized] bool _previewQueued;

        void OnValidate()
        {
            // A new file: show it. Objects can't be made or destroyed in OnValidate, so it waits a tick.
            if (!Application.isPlaying && isActiveAndEnabled)
                QueuePreview();
        }

        // Waits a tick: after a domain reload OnEnable can come before BS.SDK.Gracia has registered its renderer. The
        // next editor update rather than delayCall, which doesn't run on every tick (in batch mode, at least).
        void QueuePreview()
        {
            if (_previewQueued)
                return;
            _previewQueued = true;
            UnityEditor.EditorApplication.update += ShowPreview;
        }

        void ShowPreview()
        {
            UnityEditor.EditorApplication.update -= ShowPreview;
            _previewQueued = false;
            if (this == null || Application.isPlaying || !isActiveAndEnabled)
                return;
            ClearPreview();
            // Not in a prefab asset (no scene to draw in); prefab mode and scenes are fine.
            if (splat == null || Renderer == null || !gameObject.scene.IsValid())
                return;
            string path = ProjectFilePath(splat);
            if (path != null)
                _shown = Renderer.Show(transform, path, HideFlags.HideAndDontSave);
        }

        void ClearPreview()
        {
            if (_shown != null)
                DestroyImmediate(_shown);
            _shown = null;
            // A copy made with Duplicate or copy-paste carries the original's preview as a stray child: hidden and never
            // saved, so nothing a creator made.
            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                var child = transform.GetChild(i).gameObject;
                if ((child.hideFlags & HideFlags.HideAndDontSave) == HideFlags.HideAndDontSave)
                    DestroyImmediate(child);
            }
        }
#endif
    }
}
