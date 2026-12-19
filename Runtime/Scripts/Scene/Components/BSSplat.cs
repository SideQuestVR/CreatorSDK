using System.Collections;
using System.IO;
using UnityEngine;

namespace BS
{
    /// <summary>How many blobs a <see cref="BSSplat"/> may draw.</summary>
    public enum BSSplatQuality
    {
        /// <summary>Chosen from the splat, the device and the measured frame rate.</summary>
        Auto,
        /// <summary>Up to <see cref="BSSplat.VisibleBudget"/>.</summary>
        Fixed,
    }

    /// <summary>Where a large scan (one that loads detail as you move through it) spends its detail.</summary>
    public enum BSSplatDetail
    {
        /// <summary>Near surfaces and the middle of the view first.</summary>
        Balanced,
        /// <summary>Sharper further away; close surfaces may be softer.</summary>
        Range,
        /// <summary>Sharper towards the edges of the view; the middle may be softer.</summary>
        Fov,
    }

    /// <summary>
    /// Shows a Gaussian splat (a .rigs file) at this object's position, rotation and scale, drawn by the RIGS Player. The
    /// file's bytes go into the world's bundle with it (see <see cref="BSSplatAsset"/>), so nothing has to be hosted. In
    /// the app they're written to a cache file, which RIGS reads (see <see cref="BSSplatFiles"/>), and that file goes when
    /// the last splat using it does.
    /// <para>The splat shows on a child object made for it. While you edit, that child is a preview in the Scene view:
    /// hidden in the Hierarchy and never saved or built. Disable the component or the object to hide the splat.</para>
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
        /// <summary>Draws splats. BS.SDK.Rigs provides it with the RIGS Player.</summary>
        internal interface IRenderer
        {
            /// <summary>
            /// Makes a child of <paramref name="splat"/>, with <paramref name="hideFlags"/> and the splat's options, that
            /// draws the .rigs file at <paramref name="absolutePath"/>. The caller destroys it.
            /// </summary>
            GameObject Show(BSSplat splat, string absolutePath, HideFlags hideFlags);

            /// <summary>Puts the options of <paramref name="splat"/> on a child from <see cref="Show"/>, all but whether it plays.</summary>
            void Apply(GameObject shown, BSSplat splat);

            /// <summary>Starts or pauses a movie. Starting one that stopped at its end starts it over.</summary>
            void SetPlaying(GameObject shown, bool playing);

            /// <summary>Whether a movie is running: false once one without Loop has ended.</summary>
            bool IsPlaying(GameObject shown);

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

        // The ranges are the RIGS Player's own.
        internal const int MinBudget = 25000, MaxBudget = 400000, MaxDetailSlots = 160;
        internal const float MinImportance = 0.1f, MaxImportance = 10f, MaxSpeed = 3f;

        [Tooltip("Show the splat in the Scene view while you edit. A movie shows its first frame. Turn it off if a large scan slows the editor down.")]
        [SerializeField] internal bool showInSceneView = true;
        [Tooltip("Movies: play as soon as the splat shows.")]
        [SerializeField] internal bool playing = true;
        [Tooltip("Movies: start over at the end.")]
        [SerializeField] internal bool loop = true;
        [Tooltip("Movies: playback speed. 1 is the speed it was made at.")]
        [Range(0, MaxSpeed)][SerializeField] internal float speed = 1;
        [Tooltip("Auto picks how many blobs to draw from the splat, the device and the frame rate. Fixed draws up to Visible Budget.")]
        [SerializeField] internal BSSplatQuality quality;
        [Tooltip("Blobs to draw with Fixed quality, on every device. Test it on a Quest: a high number is slow there.")]
        [Range(MinBudget, MaxBudget)][SerializeField] internal int visibleBudget = 50000;
        [Tooltip("With several splats on at once, how much of the shared number of blobs this one gets, compared with others of the same size on screen.")]
        [Range(MinImportance, MaxImportance)][SerializeField] internal float importance = 1;
        [Tooltip("Large scans: where the detail goes. Range is sharper further away, Fov towards the edges of the view.")]
        [SerializeField] internal BSSplatDetail detailPriority;
        [Tooltip("Add the collision mesh stored in the .rigs file, if it has one, so players can stand on the splat.")]
        [SerializeField] internal bool createCollider = true;
        [Tooltip("PC only: load the finest detail of animated surfaces and small scans. Quest never loads it.")]
        [SerializeField] internal bool loadFineDetail = true;
        [Tooltip("Animated surfaces: detail pages kept on the graphics card. Fewer use less of its memory.")]
        [Range(1, MaxDetailSlots)][SerializeField] internal int detailSlots = MaxDetailSlots;

        /// <summary>Movies: whether it plays. Setting it starts or pauses; starting one that ended starts it over.</summary>
        public bool Playing
        {
            get => Application.isPlaying && _shown != null && Renderer != null ? Renderer.IsPlaying(_shown) : playing;
            set
            {
                playing = value;
                ApplyPlaying();
            }
        }

        /// <summary>Movies: whether it starts over at the end.</summary>
        public bool Loop { get => loop; set { loop = value; ApplyOptions(); } }

        /// <summary>Movies: playback speed, 0 to 3.</summary>
        public float Speed { get => speed; set { speed = Mathf.Clamp(value, 0, MaxSpeed); ApplyOptions(); } }

        /// <summary>How many blobs to draw: chosen for the device, or up to <see cref="VisibleBudget"/>.</summary>
        public BSSplatQuality Quality { get => quality; set { quality = value; ApplyOptions(); } }

        /// <summary>Blobs to draw with <see cref="BSSplatQuality.Fixed"/>, 25,000 to 400,000.</summary>
        public int VisibleBudget { get => visibleBudget; set { visibleBudget = Mathf.Clamp(value, MinBudget, MaxBudget); ApplyOptions(); } }

        /// <summary>This splat's weight when several share the number of blobs drawn, 0.1 to 10.</summary>
        public float Importance { get => importance; set { importance = Mathf.Clamp(value, MinImportance, MaxImportance); ApplyOptions(); } }

        /// <summary>Large scans: where the detail goes.</summary>
        public BSSplatDetail DetailPriority { get => detailPriority; set { detailPriority = value; ApplyOptions(); } }

        /// <summary>Whether the collision mesh stored in the file, if any, is added.</summary>
        public bool CreateCollider { get => createCollider; set { createCollider = value; ApplyOptions(); } }

        /// <summary>PC only: the finest detail of animated surfaces and small scans. Changing it opens those again.</summary>
        public bool LoadFineDetail { get => loadFineDetail; set { loadFineDetail = value; ApplyOptions(); } }

        /// <summary>Animated surfaces: detail pages kept on the graphics card, 1 to 160. Changing it opens those again.</summary>
        public int DetailSlots { get => detailSlots; set { detailSlots = Mathf.Clamp(value, 1, MaxDetailSlots); ApplyOptions(); } }

        void ApplyOptions()
        {
            if (_shown != null)
                Renderer?.Apply(_shown, this);
        }

        // Apart from the other options: putting "playing" on again would start a movie over that has ended.
        void ApplyPlaying()
        {
            _appliedPlaying = playing;
            if (_shown != null)
                Renderer?.SetPlaying(_shown, playing);
        }

        [System.NonSerialized] bool _appliedPlaying;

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
            {
#if UNITY_EDITOR
                if (isActiveAndEnabled)
                    QueuePreview();
#endif
                return;
            }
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

        void OnDestroy() => Hide();

        void Hide()
        {
            if (_shown != null)
            {
                // RIGS closes the file on its own thread soon after; BSSplatFiles retries the delete until it can.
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
                _shown = Renderer.Show(this, path, HideFlags.None);
                _appliedPlaying = playing;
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

#if UNITY_EDITOR
        // Not kept through a domain reload, which drops the queued callback.
        [System.NonSerialized] bool _previewQueued;

        void OnValidate()
        {
            if (Application.isPlaying)
            {
                // Options changed in the inspector while playing.
                ApplyOptions();
                if (_shown != null && _appliedPlaying != playing)
                    ApplyPlaying();
                return;
            }
            // A new file or option: show it. Objects can't be made or destroyed in OnValidate, so it waits a tick.
            if (isActiveAndEnabled)
                QueuePreview();
        }

        // Waits a tick: after a domain reload OnEnable can come before BS.SDK.Rigs has registered its renderer.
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
            // Not in a prefab asset (no scene to draw in); prefab mode and scenes are fine.
            string path = showInSceneView && splat != null && Renderer != null && gameObject.scene.IsValid() ? ProjectFilePath(splat) : null;
            // Any other change to this component (an undo, say) keeps the preview: opening a large scan again takes a while.
            if (_shown != null && _shownPath == path)
            {
                ApplyOptions();
                return;
            }
            ClearPreview();
            UnityEditor.SceneView.RepaintAll();
            if (path == null)
                return;
            _shown = Renderer.Show(this, path, HideFlags.HideAndDontSave);
            _shownPath = path;
        }

        [System.NonSerialized] string _shownPath;

        void ClearPreview()
        {
            if (_shown != null)
                DestroyImmediate(_shown);
            _shown = null;
            _shownPath = null;
            // A copy made with Duplicate or copy-paste carries the original's preview as a stray child: hidden and never
            // saved, so nothing a creator made.
            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                var child = transform.GetChild(i).gameObject;
                if (child.name == FileChildName && (child.hideFlags & HideFlags.HideAndDontSave) == HideFlags.HideAndDontSave)
                    DestroyImmediate(child);
            }
        }
#endif
    }
}
