using System;
using System.Collections.Generic;
using UnityEngine;

namespace BS
{
    /*
    #### Banter Movement Watch
    Asks the app to tell the world when a player moves in a way its settings don't allow: the scene's `player-anomaly`
    event (Visual Scripting: On Player Anomaly). Without one in the world, nothing is watched. The app never punishes
    anyone: the world decides what a report is worth. See Settings > Anti-cheat in the docs.

    **Properties**
    - `kinds` - What to watch for, separated by commas: speed, teleport, hover, wall, gravity, time, ability. Empty watches for all of them. Once a watch has been on, the app keeps watching for the rest of the visit with the strictest values any had: turning it off or loosening it changes nothing.
    - `margin` - How far past what is allowed counts, for speed, teleport and hover: 1.5 is half as much again (1 to 10).
    - `seconds` - How long speeding or hovering must go on before it counts (0.1 to 60).

    **Code Example**
    ```js
        const watch = await new BS.GameObject("Watch").AddComponent(new BS.MovementWatch({ kinds: "speed,teleport,gravity", margin: 1.5, seconds: 0.5 }));
        BS.BanterScene.GetInstance().On("player-anomaly", e => console.log(e.detail.user.name, e.detail.kind, e.detail.source));
    ```
    */
    [DefaultExecutionOrder(-1)]
    [RequireComponent(typeof(BSObjectId))]
    [WatchComponent]
    [DisallowMultipleComponent]
    [AddComponentMenu("BS/Movement Watch")]
    public partial class BSMovementWatch : BSComponentBase
    {
        public static readonly string[] AllKinds = { "speed", "teleport", "hover", "wall", "gravity", "time", "ability" };

        [Tooltip("What to watch for, separated by commas: speed, teleport, hover, wall, gravity, time, ability. Empty watches for all of them.")]
        [See(initial = "")][SerializeField] internal string kinds = "";

        [Tooltip("How far past what is allowed counts, for speed, teleport and hover: 1.5 is half as much again (1 to 10).")]
        [See(initial = "1.5")][SerializeField] internal float margin = 1.5f;

        [Tooltip("How long speeding or hovering must go on before it counts, in seconds (0.1 to 60).")]
        [See(initial = "0.5")][SerializeField] internal float seconds = 0.5f;

        [Serializable]
        public struct IgnoreArea
        {
            public Vector3 center;
            public Vector3 size;
        }

        [Tooltip("Boxes, in this object's space, where movement isn't judged: vehicles, launch pads, moving platforms.")]
        [SerializeField] internal List<IgnoreArea> ignoreAreas = new List<IgnoreArea>();

        static readonly List<BSMovementWatch> Enabled = new List<BSMovementWatch>();

        /// <summary>The one in force: the first enabled in the world, or null when nothing is watched.</summary>
        public static BSMovementWatch Active => Enabled.Count > 0 ? Enabled[0] : null;

        public float EffectiveMargin => float.IsNaN(margin) ? 1.5f : Mathf.Clamp(margin, 1f, 10f);
        public float EffectiveSeconds => float.IsNaN(seconds) ? 0.5f : Mathf.Clamp(seconds, 0.1f, 60f);

        /// <summary>Whether a kind ("speed", "gravity"...) is watched for.</summary>
        public bool Watches(string kind)
        {
            if (string.IsNullOrWhiteSpace(kinds)) return true;
            foreach (var part in kinds.Split(','))
                if (string.Equals(part.Trim(), kind, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        /// <summary>Whether a world position is inside one of the areas where movement isn't judged.</summary>
        public bool Ignores(Vector3 world)
        {
            if (ignoreAreas == null || ignoreAreas.Count == 0) return false;
            var local = transform.InverseTransformPoint(world);
            foreach (var area in ignoreAreas)
            {
                var at = local - area.center;
                var half = new Vector3(Mathf.Abs(area.size.x), Mathf.Abs(area.size.y), Mathf.Abs(area.size.z)) * 0.5f;
                if (Mathf.Abs(at.x) <= half.x && Mathf.Abs(at.y) <= half.y && Mathf.Abs(at.z) <= half.z) return true;
            }
            return false;
        }

        internal override void StartStuff() => SetLoadedIfNot();

        internal override void UpdateStuff() { }

        internal override void DestroyStuff() => Enabled.Remove(this);

        void OnEnable()
        {
            if (!Enabled.Contains(this)) Enabled.Add(this);
        }

        void OnDisable() => Enabled.Remove(this);

        internal void UpdateCallback(List<PropertyName> changedProperties) { }

#if UNITY_EDITOR
        void OnDrawGizmosSelected()
        {
            if (ignoreAreas == null) return;
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.color = new Color(1f, 0.6f, 0.1f, 0.8f);
            foreach (var area in ignoreAreas) Gizmos.DrawWireCube(area.center, area.size);
        }
#endif
    }
}
