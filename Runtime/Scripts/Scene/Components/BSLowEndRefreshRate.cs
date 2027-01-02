using System.Collections.Generic;
using UnityEngine;

namespace BS
{
    /*
    #### Banter Low End Refresh Rate
    The display refresh rate for older standalone headsets (Quest 2 and Quest Pro), apart from every other headset. While
    one is enabled it replaces the world's own refresh rate on those headsets: BS Settings, the world's settings on
    altvr.app and `scene.SetSettings` still decide for the Quest 3, the Quest 3S and newer. It does nothing on PC.

    It counts for the headset class `scene.IsLowEndMobile` tells apart: Quest 2, Quest Pro, Quest 1, Pico 4 and any
    standalone headset the app does not recognise. With several, the one enabled last wins; with none left, the world's
    own rate is back.

    **Properties**
    - `refreshRate` - The rate in Hz, for example 72, 80, 90 or 120. A headset that lacks it uses its highest rate below it. 0 leaves the world's own rate.

    **Code Example**
    ```js
        // 90 Hz for everyone, 72 Hz on Quest 2 and Quest Pro.
        const rates = new BS.GameObject("RefreshRates");
        await rates.AddComponent(new BS.Settings({ refreshRate: 90 }));
        const older = await rates.AddComponent(new BS.LowEndRefreshRate({ refreshRate: 72 }));
        older.refreshRate = 80; // later, in a quieter part of the world
    ```
    */
    [DefaultExecutionOrder(-1)]
    [RequireComponent(typeof(BSObjectId))]
    [WatchComponent]
    [DisallowMultipleComponent]
    [AddComponentMenu("BS/Low End Refresh Rate (Quest 2, Quest Pro)")]
    public partial class BSLowEndRefreshRate : BSComponentBase
    {
        [Tooltip("The display refresh rate on Quest 2, Quest Pro and other older standalone headsets, in Hz: 72, 80, 90 or 120. A headset that lacks it uses its highest rate below it. 0 leaves the world's own rate. Quest 3, Quest 3S and PC are not changed.")]
        [See(initial = "72")][SerializeField] internal float refreshRate = 72f;

        static readonly List<BSLowEndRefreshRate> Enabled = new List<BSLowEndRefreshRate>();
        // The rate in force on this headset, 0 for the world's own. Kept as a value: the settings may ask off the main thread.
        static volatile float _inForce;
        static bool _quitting;

        bool _started;

        /// <summary>The rate to ask the headset for when the world's own is <paramref name="worldRate"/>.</summary>
        public static float For(float worldRate)
        {
            float rate = _inForce;
            return rate > 0f ? rate : worldRate;
        }

        internal override void StartStuff()
        {
            SetLoadedIfNot();
            // From here on rather than OnEnable: a page's AddComponent enables it before its values arrive.
            _started = true;
            if (isActiveAndEnabled) Join();
        }

        internal override void UpdateStuff() { }

        internal override void DestroyStuff() => Leave();

        void OnEnable()
        {
            if (_started) Join();
        }

        void OnDisable() => Leave();

        internal void UpdateCallback(List<PropertyName> changedProperties)
        {
            if (_started) Refresh(scene);
        }

        void Join()
        {
            if (!Enabled.Contains(this)) Enabled.Add(this);
            Refresh(scene);
        }

        void Leave()
        {
            if (Enabled.Remove(this)) Refresh(scene);
        }

        static void Refresh(BSScene scene)
        {
            float rate = 0f;
            if (Enabled.Count > 0 && scene.IsLowEndMobile())
            {
                float wanted = Enabled[Enabled.Count - 1].refreshRate;
                if (wanted > 0f && !float.IsInfinity(wanted)) rate = wanted; // false for NaN too
            }
            if (rate == _inForce) return;
            _inForce = rate;
            // The headset's session is being taken down while the app quits: nothing to ask it any more.
            if (!_quitting) scene.settings?.RaiseRefreshRate();
        }

        static void OnQuitting() => _quitting = true;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetForPlay()
        {
            Enabled.Clear();
            _inForce = 0f;
            _quitting = false;
            Application.quitting -= OnQuitting;
            Application.quitting += OnQuitting;
        }
    }
}
