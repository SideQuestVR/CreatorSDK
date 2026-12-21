using System;
using UnityEngine;

namespace BS.Jobs
{
    /// <summary>What one element of a <see cref="BSBuffer"/> holds. Every element is stored as four floats.</summary>
    public enum BSBufferKind
    {
        Float = 0,
        Vector2 = 1,
        Vector3 = 2,
        Vector4 = 3,
        Quaternion = 4,
        Color = 5,
        /// <summary>A whole number held in a float: exact up to 16,777,216.</summary>
        Integer = 6,
        Boolean = 7,
    }

    /// <summary>When a scheduled run has to be finished.</summary>
    public enum BSJobWhen
    {
        /// <summary>Finished before LateUpdate of the frame it was scheduled in.</summary>
        ThisFrame = 0,
        /// <summary>Finished at the start of the next frame, so the workers have the rest of this one.</summary>
        NextFrame = 1,
    }

    /// <summary>
    /// How values sit in a buffer element and in an interpreter register (both are four floats):
    /// a one-lane kind (Float, Integer, Boolean) repeats its value in all four lanes, so it broadcasts over a vector
    /// with plain lane-wise maths; a vector kind uses its first lanes and keeps the rest zero in a buffer.
    /// Integers are whole numbers, Booleans are 1 or 0. Every writer of a buffer keeps these rules.
    /// </summary>
    public static class BSJobValues
    {
        public static int Lanes(BSBufferKind kind)
        {
            switch (kind)
            {
                case BSBufferKind.Vector2: return 2;
                case BSBufferKind.Vector3: return 3;
                case BSBufferKind.Vector4:
                case BSBufferKind.Quaternion:
                case BSBufferKind.Color: return 4;
                default: return 1;
            }
        }

        public static bool IsOneLane(BSBufferKind kind) => Lanes(kind) == 1;

        /// <summary>Whether a buffer of one kind can be read or written as the other (same number of lanes).</summary>
        public static bool SameShape(BSBufferKind a, BSBufferKind b) => Lanes(a) == Lanes(b);

        public static Type TypeOf(BSBufferKind kind)
        {
            switch (kind)
            {
                case BSBufferKind.Float: return typeof(float);
                case BSBufferKind.Vector2: return typeof(Vector2);
                case BSBufferKind.Vector3: return typeof(Vector3);
                case BSBufferKind.Vector4: return typeof(Vector4);
                case BSBufferKind.Quaternion: return typeof(Quaternion);
                case BSBufferKind.Color: return typeof(Color);
                case BSBufferKind.Integer: return typeof(int);
                case BSBufferKind.Boolean: return typeof(bool);
                default: return typeof(float);
            }
        }

        public static bool TryKindOf(Type type, out BSBufferKind kind)
        {
            if (type == typeof(float)) { kind = BSBufferKind.Float; return true; }
            if (type == typeof(Vector3)) { kind = BSBufferKind.Vector3; return true; }
            if (type == typeof(int)) { kind = BSBufferKind.Integer; return true; }
            if (type == typeof(bool)) { kind = BSBufferKind.Boolean; return true; }
            if (type == typeof(Vector2)) { kind = BSBufferKind.Vector2; return true; }
            if (type == typeof(Vector4)) { kind = BSBufferKind.Vector4; return true; }
            if (type == typeof(Quaternion)) { kind = BSBufferKind.Quaternion; return true; }
            if (type == typeof(Color)) { kind = BSBufferKind.Color; return true; }
            if (type == typeof(double)) { kind = BSBufferKind.Float; return true; }
            kind = BSBufferKind.Float;
            return false;
        }

        /// <summary>A graph value in its stored form, with the kind its type gives it. False for anything that is not a number, a boolean or a vector.</summary>
        public static bool TryStore(object value, out Vector4 stored, out BSBufferKind kind)
        {
            switch (value)
            {
                case float f: stored = new Vector4(f, f, f, f); kind = BSBufferKind.Float; return true;
                case Vector3 v3: stored = new Vector4(v3.x, v3.y, v3.z, 0f); kind = BSBufferKind.Vector3; return true;
                case int i: stored = new Vector4(i, i, i, i); kind = BSBufferKind.Integer; return true;
                case bool b: { float x = b ? 1f : 0f; stored = new Vector4(x, x, x, x); kind = BSBufferKind.Boolean; return true; }
                case Vector2 v2: stored = new Vector4(v2.x, v2.y, 0f, 0f); kind = BSBufferKind.Vector2; return true;
                case Vector4 v4: stored = v4; kind = BSBufferKind.Vector4; return true;
                case Quaternion q: stored = new Vector4(q.x, q.y, q.z, q.w); kind = BSBufferKind.Quaternion; return true;
                case Color c: stored = new Vector4(c.r, c.g, c.b, c.a); kind = BSBufferKind.Color; return true;
                case double d: { float x = (float)d; stored = new Vector4(x, x, x, x); kind = BSBufferKind.Float; return true; }
                default: stored = default; kind = BSBufferKind.Float; return false;
            }
        }

        /// <summary>A stored element as the graph value of a kind.</summary>
        public static object Box(Vector4 stored, BSBufferKind kind)
        {
            switch (kind)
            {
                case BSBufferKind.Float: return stored.x;
                case BSBufferKind.Vector2: return new Vector2(stored.x, stored.y);
                case BSBufferKind.Vector3: return new Vector3(stored.x, stored.y, stored.z);
                case BSBufferKind.Vector4: return stored;
                case BSBufferKind.Quaternion: return new Quaternion(stored.x, stored.y, stored.z, stored.w);
                case BSBufferKind.Color: return new Color(stored.x, stored.y, stored.z, stored.w);
                case BSBufferKind.Integer: return (int)stored.x;
                case BSBufferKind.Boolean: return stored.x != 0f;
                default: return stored.x;
            }
        }

        /// <summary>A stored value made to fit a buffer of a kind: one-lane kinds repeat lane x (whole for Integer, 1 or 0 for Boolean), vectors zero the lanes they do not use.</summary>
        public static Vector4 Fit(Vector4 stored, BSBufferKind kind)
        {
            switch (kind)
            {
                case BSBufferKind.Float: return new Vector4(stored.x, stored.x, stored.x, stored.x);
                case BSBufferKind.Integer:
                {
                    float x = stored.x < 0f ? Mathf.Ceil(stored.x) : Mathf.Floor(stored.x);
                    return new Vector4(x, x, x, x);
                }
                case BSBufferKind.Boolean:
                {
                    float x = stored.x != 0f ? 1f : 0f;
                    return new Vector4(x, x, x, x);
                }
                case BSBufferKind.Vector2: return new Vector4(stored.x, stored.y, 0f, 0f);
                case BSBufferKind.Vector3: return new Vector4(stored.x, stored.y, stored.z, 0f);
                default: return stored;
            }
        }
    }
}
