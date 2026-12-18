using System;
using System.Collections.Generic;
using UnityEngine;

namespace BS
{
    /*
    #### BS Streaming Splat
    Streams a Gaussian splat (a .rigs archive) from `url` and shows it at this GameObject's position, rotation and scale,
    drawn by the RIGS Player: a still scan, a large spatial scan or a moving clip (which plays and loops). Move, rotate and
    scale the GameObject to place it. For a splat file in your project, which goes into your world's bundle, use BSSplat.

    The server must answer byte-range requests with exact `206` responses, without compression or redirects: the player
    reads the header first, then only the parts it needs. The space's load doesn't wait for a stream: it fills in after the
    world opens. It draws in the app and in your own Play mode; nothing shows in the Scene view while editing.

    **Properties**
    - `url` - The archive's https address. Set another to show another stream; empty ends the stream (disabling only hides it).

    **Code Example**
    ```js
        const gameObject = new BS.GameObject("MySplat");
        const splat = await gameObject.AddComponent(new BS.StreamingSplat({ url: "https://example.com/my-scan.rigs" }));
    ```
    */
    [RequireComponent(typeof(BSObjectId))]
    [WatchComponent]
    [DisallowMultipleComponent]
    [AddComponentMenu("BS/BSStreamingSplat")]
    public partial class BSStreamingSplat : BSComponentBase
    {
        const string Tag = "[BSStreamingSplat]";

        [Tooltip("The .rigs archive's https address. Set another to show another stream; empty ends the stream (disabling only hides it).")]
        [See(initial = "")][SerializeField] internal string url = "";

        GameObject _shown;
        string _shownUrl;
        static bool s_ToldNoRenderer;

        internal override void StartStuff()
        {
            // The space never waits for a stream.
            SetLoadedIfNot();
            DropCopiedStreams();
            Apply();
        }

        /// <summary>
        /// A copy of this object (a spawner's, or a page's Instantiate) carries the original's stream child, and that child
        /// streams by itself: two streams, one of them deaf to url changes. Drop it; Apply makes this component's own.
        /// </summary>
        void DropCopiedStreams()
        {
            var renderer = BSSplat.Renderer;
            if (renderer == null)
                return;
            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                var child = transform.GetChild(i).gameObject;
                if (child == _shown || child.name != BSSplat.StreamChildName || !renderer.IsShown(child))
                    continue;
                renderer.Unload(child);
                Destroy(child);
            }
        }

        internal override void UpdateStuff() { }

        internal override void DestroyStuff() => Hide();

        void OnEnable()
        {
            if (alreadyStarted)
                Apply();
        }

        void OnDisable()
        {
            if (_shown != null)
                _shown.SetActive(false);
        }

        internal void UpdateCallback(List<PropertyName> changedProperties)
        {
            if (alreadyStarted && changedProperties.Contains(PropertyName.url))
                Apply();
        }

        /// <summary>Shows the stream at <see cref="url"/>, keeping the one shown when nothing changed.</summary>
        void Apply()
        {
            string u = (url ?? "").Trim();
            bool unchanged = _shown != null && u == _shownUrl;
            // A changed or cleared url ends the old stream even while disabled.
            if (!unchanged)
                Hide();
            if (!isActiveAndEnabled)
                return; // OnEnable comes back here.
            if (unchanged)
            {
                _shown.SetActive(true);
                return;
            }
            if (u.Length == 0)
                return;
            string problem = PageUrl.Problem(u) ?? SchemeProblem(u);
            if (problem != null)
            {
                Debug.LogWarning($"{Tag} {problem}: {u}", this);
                return;
            }
            var renderer = BSSplat.Renderer;
            if (renderer == null)
            {
                if (!s_ToldNoRenderer)
                {
                    s_ToldNoRenderer = true;
                    Debug.LogWarning($"{Tag} Gaussian splats need the RIGS Player (com.sidequest.creator-sdk.rigs-player, which comes with the SDK), and it isn't in this project, so '{name}' isn't shown here. It still works in the app.", this);
                }
                return;
            }
            try
            {
                _shown = renderer.ShowStream(transform, u);
                _shownUrl = u;
            }
            catch (Exception e)
            {
                Debug.LogError($"{Tag} {e.Message}", this);
            }
        }

        /// <summary>RIGS streams over https only (plain http just to this device), so say so here rather than fail later.</summary>
        internal static string SchemeProblem(string address) =>
            Uri.TryCreate(address, UriKind.Absolute, out var uri)
            && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback)
                ? null
                : "Splats stream from https addresses only";

        void Hide()
        {
            if (_shown != null)
            {
                BSSplat.Renderer?.Unload(_shown);
                Destroy(_shown);
            }
            _shown = null;
            _shownUrl = null;
        }
    }
}
