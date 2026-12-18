using System.Collections;
using System.IO;
using UnityEngine;

namespace BS
{
    /// <summary>
    /// Shows a Gaussian splat (a .rigs file) at this object's position, rotation and scale, drawn by the RIGS Player. The
    /// file's bytes go into the world's bundle with it (see <see cref="BSSplatAsset"/>), so nothing has to be hosted. In
    /// the app they're written to a cache file, which RIGS reads (see <see cref="BSSplatFiles"/>), and that file goes when
    /// the last splat using it does.
    /// <para>The splat shows in Play mode (RIGS doesn't play in edit mode), on a child object made for it. Disable the
    /// component or the object to hide it.</para>
    /// <para>A plain component on purpose, with nothing on the bridge: the file must be a project asset, so a page can't
    /// make one. Visual Scripting can swap the file (<see cref="Splat"/>) or turn it off. A splat streamed from an address
    /// is <see cref="BSStreamingSplat"/>. For worlds and snippet bundles only: inventory objects and avatars may not
    /// carry it.</para>
    /// </summary>
    [AddComponentMenu("BS/BSSplat")]
    [DisallowMultipleComponent]
    public class BSSplat : MonoBehaviour
    {
        /// <summary>Draws splats. BS.SDK.Rigs provides it with the RIGS Player.</summary>
        internal interface IRenderer
        {
            /// <summary>Makes a child of <paramref name="parent"/> that draws the .rigs file at <paramref name="absolutePath"/>. The caller destroys it.</summary>
            GameObject Show(Transform parent, string absolutePath);

            /// <summary>Makes a child of <paramref name="parent"/> that streams the .rigs archive at <paramref name="url"/>. The caller destroys it.</summary>
            GameObject ShowStream(Transform parent, string url);

            /// <summary>Lets go of the file or stream behind a child from <see cref="Show"/> or <see cref="ShowStream"/>.</summary>
            void Unload(GameObject shown);

            /// <summary>True for a child <see cref="Show"/> or <see cref="ShowStream"/> made (a copied object carries one).</summary>
            bool IsShown(GameObject child);

            /// <summary>Why splats wouldn't be drawn in this project (no RIGS feature on the URP renderer), or null.</summary>
            string RenderProblem();
        }

        /// <summary>The renderer in this app or project; null without the RIGS Player.</summary>
        internal static IRenderer Renderer { get; set; }

        /// <summary>The names of the children a renderer makes, so a BSSplat and a BSStreamingSplat on one object keep each other's.</summary>
        internal const string FileChildName = "Splat (RIGS)", StreamChildName = "Streaming Splat (RIGS)";

        const string Tag = "[BSSplat]";

        [Tooltip("The splat file: a .rigs in your project. Its bytes go into your world's bundle.")]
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
            if (!Application.isPlaying)
                return;
            if (_loading != null)
            {
                StopCoroutine(_loading);
                _loading = null;
            }
            Hide();
            if (isActiveAndEnabled)
                _loading = StartCoroutine(Load());
        }

        GameObject _shown;
        Coroutine _loading;
        BSSplatFiles.Lease _lease;
        static bool s_ToldNoRenderer;

        void OnEnable()
        {
            if (_shown != null)
                _shown.SetActive(true);
            else if (_loading == null)
                _loading = StartCoroutine(Load());
        }

        void OnDisable()
        {
            // A coroutine runs on while only the component is off, so stop it here; enabling starts it again.
            if (_loading != null)
            {
                StopCoroutine(_loading);
                _loading = null;
            }
            if (_shown != null)
                _shown.SetActive(false);
        }

        void OnDestroy() => Hide();

        void Hide()
        {
            if (_shown != null)
            {
                // RIGS closes the file on its own thread soon after; BSSplatFiles retries the delete until it can.
                Renderer?.Unload(_shown);
                Destroy(_shown);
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
                    Debug.LogWarning($"{Tag} Gaussian splats need the RIGS Player (com.sidequest.creator-sdk.rigs-player, which comes with the SDK), and it isn't in this project, so '{name}' isn't shown here. It still goes into your build.", this);
                }
                _loading = null;
                yield break;
            }
            DropCopiedSplats();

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
            try
            {
                _shown = Renderer.Show(transform, path);
            }
            catch (System.Exception e)
            {
                Debug.LogError($"{Tag} '{name}': {e.Message}", this);
            }
        }

        /// <summary>
        /// A copy of this object (Instantiate) carries the original's splat child, reading the original's file: drop it, or
        /// the splat would show twice and outlive the original's file.
        /// </summary>
        void DropCopiedSplats()
        {
            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                var child = transform.GetChild(i).gameObject;
                if (child != _shown && child.name == FileChildName && Renderer.IsShown(child))
                {
                    Renderer.Unload(child);
                    Destroy(child);
                }
            }
        }

        /// <summary>In the editor, the splat file in the project (RIGS reads it there); null for one loaded from a bundle.</summary>
        static string ProjectFilePath(BSSplatAsset asset)
        {
#if UNITY_EDITOR
            string assetPath = UnityEditor.AssetDatabase.GetAssetPath(asset);
            if (!string.IsNullOrEmpty(assetPath))
                return Path.GetFullPath(UnityEditor.FileUtil.GetPhysicalPath(assetPath));
#endif
            return null;
        }
    }
}
