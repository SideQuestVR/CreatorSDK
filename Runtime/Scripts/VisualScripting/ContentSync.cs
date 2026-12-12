using System;
using System.Collections.Generic;
using System.Globalization;
using Unity.VisualScripting;
using UnityEngine;

namespace BS
{
    /// <summary>What an On Synced Value Changed node hears: which copy, which value, and what it is now.</summary>
    public sealed class SyncedValueArgs
    {
        public string CopyId;
        public string Key;
        public object Value;
    }

    /// <summary>
    /// Synced values of player content: small named values that the owner's copy of an inventory object or custom avatar sets
    /// (Set Synced Value) and every copy reads (Get Synced Value, On Synced Value Changed). It is how what the owner's scripts
    /// decide is seen by everyone: other copies can't set them.
    /// </summary>
    /// <remarks>
    /// <para>Each copy is named by its scope's copy id, the same on every device. The app sends what the owner's copy sets
    /// (<see cref="Publish"/>), in the owner's own room state, which only the owner can write, and hands what arrives for
    /// another player's copy to <see cref="Receive"/>.</para>
    /// <para>Plain values only: true/false, whole numbers, numbers, text up to <see cref="MaxText"/> characters, Vector2/3/4,
    /// Quaternion and Color. A copy has at most <see cref="MaxKeys"/> of them, set at most <see cref="WritesPerSecond"/>
    /// times a second.</para>
    /// <para>A graph outside player content (a world's, or an object being tried out in the SDK's Play mode) keeps its synced
    /// values on this device: they work, and nothing is sent.</para>
    /// </remarks>
    public static class ContentSync
    {
        public const int MaxKeys = 32;
        public const int MaxKeyLength = 32;
        public const int MaxText = 256;
        public const float WritesPerSecond = 10f;
        const float Burst = 10f;
        /// <summary>Longest encoded value accepted from the network: text and its prefix.</summary>
        const int MaxEncoded = MaxText + 8;

        /// <summary>The event every On Synced Value Changed listens for.</summary>
        public const string ChangedHook = "BSOnSyncedValueChanged";

        /// <summary>Set by the app: sends what the owner's copy set to everyone else (copy id, key, encoded value).</summary>
        public static Action<string, string, string> Publish;

        sealed class Copy
        {
            internal readonly Dictionary<string, object> values = new Dictionary<string, object>(StringComparer.Ordinal);
            internal float tokens = Burst;
            internal float at = float.NegativeInfinity;
        }

        static readonly Dictionary<string, Copy> copies = new Dictionary<string, Copy>(StringComparer.Ordinal);

        // ------------------------------------------------------------------ for the nodes

        /// <summary>Whether the graph runs on its owner's copy. Anything that isn't player content is its own owner.</summary>
        public static bool IsOwner(Flow flow)
        {
#if GREENFIELD_PROJECT
            var scope = flow?.scope;
            return scope == null || scope.isOwner;
#else
            return true;
#endif
        }

        /// <summary>The name of the copy a graph runs in: the same on every device for player content.</summary>
        public static string CopyOf(Flow flow)
        {
#if GREENFIELD_PROJECT
            var scope = flow?.scope;
            if (scope != null) return scope.copyId;
#endif
            return LocalCopyOf(flow?.stack?.gameObject);
        }

        /// <summary>The same for a graph reference (an event's hook is made from one).</summary>
        public static string CopyOf(GraphReference reference)
        {
#if GREENFIELD_PROJECT
            var scope = reference != null && GraphScope.AnyMade ? GraphScope.Of(reference.root) : null;
            if (scope != null) return scope.copyId;
#endif
            return LocalCopyOf(reference?.gameObject);
        }

        static string LocalCopyOf(GameObject go) =>
            go != null ? "local:" + go.transform.root.GetInstanceID().ToString(CultureInfo.InvariantCulture) : "local";

        /// <summary>A synced value of the graph's copy; <paramref name="has"/> is false when it was never set.</summary>
        public static object Get(Flow flow, string key, out bool has) => GetOf(CopyOf(flow), key, out has);

        /// <summary>
        /// A synced value of the copy named <paramref name="copyId"/>, for a linked object's (<see cref="ContentLinks"/>, which
        /// decides whether the graph may read that copy at all). Never sets anything.
        /// </summary>
        internal static object GetOf(string copyId, string key, out bool has)
        {
            has = false;
            if (copyId == null || !IsValidKey(key) || !copies.TryGetValue(copyId, out var copy)) return null;
            has = copy.values.TryGetValue(key, out var value);
            return value;
        }

        /// <summary>
        /// Sets a synced value from the owner's copy and sends it. Throws, with nothing changed, for a key or value that may
        /// not be synced, too many keys, or too many sets a second; a copy that isn't the owner's never gets here (the node
        /// runs only on the owner's copy).
        /// </summary>
        public static void Set(Flow flow, string key, object value)
        {
            if (!IsValidKey(key)) throw Problem("A synced value's name is 1 to " + MaxKeyLength + " letters, digits, '_' or '-'.");
            // Another player's Full Trust copy runs this node too: only the owner's copy writes, the rest do nothing.
            if (!IsOwner(flow)) return;
            var encoded = Encode(value);
            if (encoded == null) throw Problem("A synced value is true/false, a number, text up to " + MaxText + " characters, a Vector or a Color.");
            var id = CopyOf(flow);
            var copy = CopyFor(id);
            if (copy == null) throw Problem("Too many copies have synced values.");
            if (!copy.values.ContainsKey(key) && copy.values.Count >= MaxKeys) throw Problem("A copy may have " + MaxKeys + " synced values.");
            var now = Time.unscaledTime;
            copy.tokens = Mathf.Min(Burst, copy.tokens + (now - copy.at) * WritesPerSecond);
            copy.at = now;
            if (copy.tokens < 1f) throw Problem("Synced values can be set " + WritesPerSecond + " times a second.");
            copy.tokens -= 1f;
            var decoded = Decode(encoded); // what every other copy will have
            if (copy.values.TryGetValue(key, out var old) && Equals(old, decoded)) return;
            copy.values[key] = decoded;
            if (!id.StartsWith("local", StringComparison.Ordinal))
            {
                try
                {
                    Publish?.Invoke(id, key, encoded);
                }
                catch (Exception e)
                {
                    Debug.LogException(e);
                }
            }
            Raise(id, key, decoded);
        }

        // ------------------------------------------------------------------ for the app

        /// <summary>
        /// A value arrived for another player's copy, from its owner. Ignored when it can't be read or the copy has no room
        /// for one more. Main thread.
        /// </summary>
        public static void Receive(string copyId, string key, string encoded)
        {
            if (string.IsNullOrEmpty(copyId) || copyId.StartsWith("local", StringComparison.Ordinal) || !IsValidKey(key)) return;
            if (encoded == null)
            {
                if (copies.TryGetValue(copyId, out var had) && had.values.Remove(key)) Raise(copyId, key, null);
                return;
            }
            if (encoded.Length > MaxEncoded) return;
            var value = Decode(encoded);
            if (value == null) return;
            var copy = CopyFor(copyId);
            if (copy == null || (!copy.values.ContainsKey(key) && copy.values.Count >= MaxKeys)) return;
            if (copy.values.TryGetValue(key, out var old) && Equals(old, value)) return;
            copy.values[key] = value;
            Raise(copyId, key, value);
        }

        /// <summary>The copy is gone: forget its values.</summary>
        public static void Forget(string copyId)
        {
            if (copyId != null) copies.Remove(copyId);
        }

        /// <summary>Copies with values on this device: a bound, as each copy's values are.</summary>
        const int MaxCopies = 512;

        static Copy CopyFor(string id)
        {
            if (copies.TryGetValue(id, out var copy)) return copy;
            if (copies.Count >= MaxCopies) return null;
            return copies[id] = new Copy();
        }

        /// <summary>Only the copy's own graphs hear it: the hook's target is its copy id.</summary>
        static void Raise(string copyId, string key, object value)
        {
            EventBus.Trigger(new EventHook(ChangedHook, copyId), new SyncedValueArgs { CopyId = copyId, Key = key, Value = value });
        }

        static Exception Problem(string message) =>
#if GREENFIELD_PROJECT
            new GraphScopeException(message);
#else
            new InvalidOperationException(message);
#endif

        // ------------------------------------------------------------------ values

        public static bool IsValidKey(string key)
        {
            if (string.IsNullOrEmpty(key) || key.Length > MaxKeyLength) return false;
            foreach (var c in key)
            {
                if (!((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '_' || c == '-')) return false;
            }
            return true;
        }

        static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

        /// <summary>A plain value as the text that travels; null for one that can't be synced.</summary>
        public static string Encode(object value)
        {
            switch (value)
            {
                case bool b: return b ? "b:1" : "b:0";
                case int i: return "i:" + i.ToString(Invariant);
                case long l when l >= int.MinValue && l <= int.MaxValue: return "i:" + l.ToString(Invariant);
                case float f: return Finite(f) ? "f:" + f.ToString("R", Invariant) : null;
                case double d: return Finite((float)d) ? "f:" + ((float)d).ToString("R", Invariant) : null;
                case string s: return s.Length <= MaxText ? "s:" + s : null;
                case Vector2 v: return Finite(v.x, v.y) ? "v2:" + Join(v.x, v.y) : null;
                case Vector3 v: return Finite(v.x, v.y, v.z) ? "v3:" + Join(v.x, v.y, v.z) : null;
                case Vector4 v: return Finite(v.x, v.y, v.z, v.w) ? "v4:" + Join(v.x, v.y, v.z, v.w) : null;
                case Quaternion q: return Finite(q.x, q.y, q.z, q.w) ? "q:" + Join(q.x, q.y, q.z, q.w) : null;
                case Color c: return Finite(c.r, c.g, c.b, c.a) ? "c:" + Join(c.r, c.g, c.b, c.a) : null;
                default: return null;
            }
        }

        /// <summary>The value some text stands for; null when it isn't one of ours.</summary>
        public static object Decode(string text)
        {
            if (string.IsNullOrEmpty(text) || text.Length > MaxEncoded) return null;
            var colon = text.IndexOf(':');
            if (colon < 1) return null;
            var kind = text.Substring(0, colon);
            var body = text.Substring(colon + 1);
            switch (kind)
            {
                case "b": return body == "1" ? true : body == "0" ? (object)false : null;
                case "i": return int.TryParse(body, NumberStyles.Integer, Invariant, out var i) ? (object)i : null;
                case "f": return float.TryParse(body, NumberStyles.Float, Invariant, out var f) && Finite(f) ? (object)f : null;
                case "s": return body.Length <= MaxText ? body : null;
                case "v2": return Floats(body, 2, out var a) ? (object)new Vector2(a[0], a[1]) : null;
                case "v3": return Floats(body, 3, out var b) ? (object)new Vector3(b[0], b[1], b[2]) : null;
                case "v4": return Floats(body, 4, out var c) ? (object)new Vector4(c[0], c[1], c[2], c[3]) : null;
                case "q": return Floats(body, 4, out var d) ? (object)new Quaternion(d[0], d[1], d[2], d[3]) : null;
                case "c": return Floats(body, 4, out var e) ? (object)new Color(e[0], e[1], e[2], e[3]) : null;
                default: return null;
            }
        }

        static bool Finite(params float[] values)
        {
            foreach (var v in values)
            {
                if (float.IsNaN(v) || float.IsInfinity(v)) return false;
            }
            return true;
        }

        static string Join(params float[] values)
        {
            var parts = new string[values.Length];
            for (var i = 0; i < values.Length; i++) parts[i] = values[i].ToString("R", Invariant);
            return string.Join(",", parts);
        }

        static bool Floats(string body, int count, out float[] values)
        {
            values = null;
            var parts = body.Split(',');
            if (parts.Length != count) return false;
            values = new float[count];
            for (var i = 0; i < count; i++)
            {
                if (!float.TryParse(parts[i], NumberStyles.Float, Invariant, out values[i]) || !Finite(values[i])) return false;
            }
            return true;
        }

        /// <summary>Tests: forget everything.</summary>
        internal static void ResetForTests()
        {
            copies.Clear();
            Publish = null;
        }
    }
}
