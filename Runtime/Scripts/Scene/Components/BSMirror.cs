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

    /// <summary>Whose avatars a mirror shows.</summary>
    public enum MirrorAvatarScope
    {
        /// <summary>Every player's.</summary>
        All = 0,
        /// <summary>Only the local player's own (and copies of it on Avatar Mirrors).</summary>
        LocalOnly = 1,
    }

    /// <summary>What fills a mirror's reflection behind objects.</summary>
    public enum MirrorBackground
    {
        Skybox = 1,
        SolidColor = 2,
        DepthOnly = 3,
        Nothing = 4,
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

        /// <summary>Adds the renderers of the local player's own avatar (and copies of it) to the list.</summary>
        public static Action<List<Renderer>> CollectLocal;
    }

    /* 
    #### Banter Mirror
    Add a mirror to the object.

    **Properties**
    - `display` - What it shows: 0 everything on its culling layers, 1 only the players' avatars, 2 its layers without the avatars.
    - `avatars` - Whose avatars: 0 everyone's, 1 only the local player's own.

    **Code Example**
    ```js
        const gameObject = new BS.GameObject("MyMirror");
        const mirror = await gameObject.AddComponent(new BS.Mirror({ display: 1, avatars: 1 }));
        mirror.display = 0;     // change it any time
    ```
    */
    [DefaultExecutionOrder(-1)]
    [RequireComponent(typeof(BSObjectId))]
    [WatchComponent]
    public partial class BSMirror : BSComponentBase
    {
        [Tooltip("The resolution of the mirror's render texture. Higher values improve quality but use more memory.")]
        [See(initial = "1024")][SerializeField] internal int renderTextureSize = 1024;

        [Tooltip("What fills the reflection behind objects.")]
        [ShowAsEnum(typeof(MirrorBackground))]
        [See(initial = "1")][SerializeField] internal int cameraClear = 1;

        [Tooltip("The background colour with Solid Color.")]
        [ShowAsColor]
        [See(initial = "'#000000'")][SerializeField] internal string backgroundColor = "#000000";

        [Tooltip("What the mirror shows: everything on its culling layers, only the players' avatars, or the world without them.")]
        [ShowAsEnum(typeof(MirrorDisplay))]
        [See(initial = "0")][SerializeField] internal int display = 0;

        [Tooltip("Whose avatars the mirror shows: everyone's, or only the local player's own.")]
        [ShowAsEnum(typeof(MirrorAvatarScope))]
        [See(initial = "0")][SerializeField] internal int avatars = 0;

        // One call each, for UnityEvents (a button's click) and Visual Scripting.
        public void ShowEverything() => Display = (int)MirrorDisplay.Everything;
        public void ShowAvatarsOnly() => Display = (int)MirrorDisplay.AvatarsOnly;
        public void ShowWorldOnly() => Display = (int)MirrorDisplay.WorldOnly;
        public void ShowAllAvatars() => Avatars = (int)MirrorAvatarScope.All;
        public void ShowLocalAvatarOnly() => Avatars = (int)MirrorAvatarScope.LocalOnly;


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
            _renderer.SetAvatars(avatars);
            SetLoadedIfNot();
        }
    }
}