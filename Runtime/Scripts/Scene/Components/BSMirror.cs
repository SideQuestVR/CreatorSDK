using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
namespace BS
{
    /// <summary>What a mirror shows.</summary>
    public enum MirrorDisplay
    {
        /// <summary>Everything on its culling layers (all but UI unless a script changes them).</summary>
        Everything = 0,
        /// <summary>Only the players' avatars, against the background (Camera Clear).</summary>
        AvatarsOnly = 1,
        /// <summary>Its culling layers without the players' avatars.</summary>
        WorldOnly = 2,
    }

    /// <summary>
    /// How mirrors tell players' avatars apart: they share layers with the world. The client fills both in; without
    /// them (SDK Play Mode) every mirror shows everything on its layers.
    /// </summary>
    public static class MirrorAvatars
    {
        /// <summary>A layer only avatars use, which a mirror moves them onto for its own render. -1: none.</summary>
        public static int Layer = -1;

        /// <summary>Adds every renderer of the players' avatars to the list.</summary>
        public static Action<List<Renderer>> Collect;
    }

    /* 
    #### Banter Mirror
    Add a mirror to the object.

    **Properties**
    - `display` - What it shows: 0 everything on its culling layers, 1 only the players' avatars, 2 its layers without the avatars.

    **Code Example**
    ```js
        const gameObject = new BS.GameObject("MyMirror");
        const mirror = await gameObject.AddComponent(new BS.BSMirror());
    ```
    */
    [DefaultExecutionOrder(-1)]
    [RequireComponent(typeof(BSObjectId))]
    [WatchComponent]
    public partial class BSMirror : BSComponentBase
    {
        [Tooltip("The resolution of the mirror's render texture. Higher values improve quality but use more memory.")]
        [See(initial = "1024")][SerializeField] internal int renderTextureSize = 1024;

        [Tooltip("Determines how the mirror camera clears the background. 1 = Skybox, 2 = Solid Color, 3 = Depth Only, 4 = Nothing.")]
        [See(initial = "1")][SerializeField] internal int cameraClear = 1;

        [Tooltip("The background color of the mirror when using solid color clearing (Hex format, e.g., #000000 for black).")]
        [See(initial = "'#000000'")][SerializeField] internal string backgroundColor = "#000000";

        [Tooltip("What the mirror shows: everything on its culling layers, only the players' avatars, or the world without them.")]
        [ShowAsEnum(typeof(MirrorDisplay))]
        [See(initial = "0")][SerializeField] internal int display = 0;


        VRPortalRenderer _renderer;
        GameObject _mirrorObject;

        [Method]
        public void _SetCullingLayer(int layer)
        {
            _renderer?.SetCullingLayer(layer);
        }

        [Method]
        public void _AddCullingLayer(int layer)
        {
            _renderer?.AddCullingLayer(layer);
        }

        internal override void StartStuff()
        {
            SetupMirror();
        }

        internal override void UpdateStuff()
        {

        }
        internal override void DestroyStuff()
        {
            if (_mirrorObject != null)
            {
                Destroy(_mirrorObject);
                _mirrorObject = null;
            }
            _renderer = null;
        }
        internal void UpdateCallback(List<PropertyName> changedProperties)
        {
            SetupMirror(changedProperties);
        }

        void SetupMirror(List<PropertyName> changedProperties = null)
        {
            if (_renderer == null)
            {
                _renderer = gameObject.GetComponentInChildren<VRPortalRenderer>();
            }
            if (_renderer == null)
            {
                _mirrorObject = Instantiate(Resources.Load<GameObject>("Prefabs/BanterMirror3D"));
                _mirrorObject.transform.SetParent(transform, false);
                _renderer = gameObject.GetComponentInChildren<VRPortalRenderer>();
            }
            if (changedProperties?.Contains(PropertyName.renderTextureSize) ?? true)
            {
                _renderer.SetRenderTextureSize(renderTextureSize);
            }
            if (changedProperties?.Contains(PropertyName.cameraClear) ?? true)
            {
                _renderer.SetCameraClear(cameraClear);
            }
            if (changedProperties?.Contains(PropertyName.backgroundColor) ?? true)
            {
                _renderer.SetCameraColor(backgroundColor);
            }
            _renderer.SetDisplay(display);
            SetLoadedIfNot();
        }
    }
}