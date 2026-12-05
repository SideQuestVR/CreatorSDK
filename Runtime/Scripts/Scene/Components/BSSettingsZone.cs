using System;
using System.Collections.Generic;
using UnityEngine;

namespace BS
{
    /*
    #### Settings Zone
    Part of the world with its own player physics: no gravity, faster players, the grapple on. See Settings > Zones in the docs.

    A plain component on purpose, with nothing on the bridge and nothing in Visual Scripting: scripts can't add, read or
    change one. The app takes the zones out of the published scene as it loads and keeps its own copy, so moving, hiding
    or cloning the object in play changes nothing.

    **Properties**
    - Shape, Center, Size, Radius - where it is, in the object's own space.
    - Changes - the settings it changes.
    - Applies - while the player is inside, for a time after entering, or until a zone in the same Group.
    */
    [AddComponentMenu("BS/Settings Zone")]
    [DisallowMultipleComponent]
    public class BSSettingsZone : MonoBehaviour
    {
        public enum ZoneShape { Box, Sphere }

        [Serializable]
        public struct Change
        {
            [Tooltip("The setting, by its name on altvr.app.")]
            public string key;
            [Tooltip("Its value. A switch is 1 (on) or 0 (off).")]
            public float value;
        }

        [SerializeField] ZoneShape shape = ZoneShape.Box;
        [SerializeField] Vector3 center = Vector3.zero;
        [SerializeField] Vector3 size = new Vector3(3f, 3f, 3f);
        [Min(0f)][SerializeField] float radius = 1.5f;
        [SerializeField] List<Change> changes = new List<Change>();
        [Tooltip("While Inside: from entering to leaving. For A Time: for Seconds after entering. Until Another: until the player enters a zone of the same Group, or leaves the world.")]
        [SerializeField] BSZoneTracker.Applies applies = BSZoneTracker.Applies.WhileInside;
        [Min(0f)][SerializeField] float seconds = 5f;
        [Tooltip("How long until it works again for the same player, counted from entering.")]
        [Min(0f)][SerializeField] float cooldown;
        [Tooltip("Zones that end each other. One with no changes only ends the others.")]
        [SerializeField] string group = "";

        /// <summary>What this zone does, as it is now. Settings that can't change in play are left out and named.</summary>
        public BSZoneTracker.Zone CaptureRules(out List<string> bad)
        {
            var given = new List<KeyValuePair<string, object>>();
            foreach (var change in changes)
            {
                bool isSwitch = BSPhysicsSetting.TryGet(change.key, out var setting) && setting.IsSwitch;
                given.Add(new KeyValuePair<string, object>(change.key, isSwitch ? (object)(change.value > 0.5f) : change.value));
            }
            return new BSZoneTracker.Zone
            {
                Changes = BSPhysicsChanges.Read(given, out bad), Applies = applies, Seconds = Finite(seconds), Cooldown = Finite(cooldown), Group = group ?? "",
            };
        }

        static float Finite(float value) => float.IsNaN(value) || float.IsInfinity(value) ? 0f : Mathf.Max(0f, value);

        /// <summary>Where it is, as it is now.</summary>
        public Area CaptureArea() => new Area(transform.localToWorldMatrix, shape, center, size, radius);

        /// <summary>A zone's place in the world, apart from any object.</summary>
        public readonly struct Area
        {
            readonly Matrix4x4 _toLocal;
            readonly ZoneShape _shape;
            readonly Vector3 _center, _half;
            readonly float _radius;
            readonly bool _isReal;

            public Area(Matrix4x4 toWorld, ZoneShape shape, Vector3 center, Vector3 size, float radius)
            {
                _shape = shape;
                _center = center;
                _half = new Vector3(Mathf.Abs(size.x), Mathf.Abs(size.y), Mathf.Abs(size.z)) * 0.5f;
                _radius = Mathf.Abs(radius);
                // A scale of 0 has no inside.
                _isReal = Mathf.Abs(toWorld.determinant) > 1e-12f;
                _toLocal = _isReal ? toWorld.inverse : Matrix4x4.identity;
            }

            Area(in Area from, Vector3 delta)
            {
                this = from;
                _toLocal = from._toLocal * Matrix4x4.Translate(-delta);
            }

            /// <summary>The same place after the world moved by this much (a floating origin shift).</summary>
            public Area Moved(Vector3 delta) => new Area(this, delta);

            public bool Contains(Vector3 world)
            {
                if (!_isReal) return false;
                var at = _toLocal.MultiplyPoint3x4(world) - _center;
                return _shape == ZoneShape.Sphere
                    ? at.sqrMagnitude <= _radius * _radius
                    : Mathf.Abs(at.x) <= _half.x && Mathf.Abs(at.y) <= _half.y && Mathf.Abs(at.z) <= _half.z;
            }
        }

#if UNITY_EDITOR
        void OnDrawGizmos()
        {
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.color = new Color(0.2f, 0.9f, 1f, 0.12f);
            if (shape == ZoneShape.Sphere) Gizmos.DrawSphere(center, radius);
            else Gizmos.DrawCube(center, size);
            Gizmos.color = new Color(0.2f, 0.9f, 1f, 0.8f);
            if (shape == ZoneShape.Sphere) Gizmos.DrawWireSphere(center, radius);
            else Gizmos.DrawWireCube(center, size);
        }
#endif
    }
}
