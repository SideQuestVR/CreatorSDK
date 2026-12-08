using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using Unity.VisualScripting;
using UnityEngine;
using UnityEngine.XR;

namespace BS
{
    /// <summary>Which of the local player's hands hold something.</summary>
    [Flags]
    public enum HeldHands : byte
    {
        None = 0,
        Left = 1,
        Right = 2,
        Both = Left | Right,
    }

    /// <summary>A part of the local player that Holder Pose reads.</summary>
    public enum HolderPart : byte
    {
        Head = 0,
        LeftHand = 1,
        RightHand = 2,
    }

    /// <summary>What Self Cast found: where, which way the surface faces, and how far. Never what it hit.</summary>
    public struct SelfCastHit
    {
        public bool Hit;
        public Vector3 Point;
        public Vector3 Normal;
        public float Distance;
    }

    /// <summary>
    /// What an object's scripts may know about whoever holds it, and the one look around them it may take: for the holder nodes
    /// (Is Held By Me, Holder Id, Holder Pose, Holder Haptics) and Self Cast. These run on other players' copies at Balanced, so
    /// none of them names a player, reaches another player's body, or senses one:
    /// <list type="bullet">
    /// <item>Is Held By Me and Holder Pose are about the player on this device, and only while they hold this object. A copy
    /// that isn't the owner's can't send anything anywhere.</item>
    /// <item>Holder Id is an opaque token, the same on every device in one room and different in every other: it says "the
    /// same person as before", never who.</item>
    /// <item>Holder Haptics buzzes only the local hand that holds this object, gently (<see cref="MaxHapticAmplitude"/>), and
    /// not often (<see cref="MaxHapticsPerSecond"/>).</item>
    /// <item>Self Cast starts inside the object's bounds, reaches <see cref="MaxCastDistance"/> metres, never sees players
    /// (<see cref="CastMask"/>) or the object itself, and says only where it hit.</item>
    /// </list>
    /// The app knows who holds what (its grab system): it fills the hooks below. Without them, nothing is held.
    /// </summary>
    public static class ContentHolder
    {
        public const float MaxCastDistance = 10f;
        public const int MaxCastsPerFrame = 4;
        public const int MaxCastsPerSecond = 40;
        public const float MaxHapticAmplitude = 0.5f;
        public const float MaxHapticSeconds = 0.5f;
        public const int MaxHapticsPerSecond = 10;
        /// <summary>Of everything a cast passes through, this many are looked at for the nearest that isn't the object's own.</summary>
        const int CastBuffer = 16;

        /// <summary>
        /// The layers a cast sees: never the players' own colliders (body 23, hands 24, fingertips 5), the menus (22, 25) or what
        /// draws avatars and the app's own views (26-31). Ignore Raycast (2) is left out as everywhere.
        /// </summary>
        public static readonly int CastMask = Physics.DefaultRaycastLayers
            & ~((1 << 5) | (1 << 22) | (1 << 23) | (1 << 24) | (1 << 25) | (1 << 26) | (1 << 27) | (1 << 28) | (1 << 29) | (1 << 30) | (1 << 31));

        // ------------------------------------------------------------------ set by the app

        /// <summary>
        /// Set by the app: which of the local player's hands hold <c>go</c> (the copy's root), or a part of it, or what it is part
        /// of. <see cref="HeldHands.None"/> when neither does. Null: nothing is ever held.
        /// </summary>
        public static Func<GameObject, HeldHands> LocalHands;

        /// <summary>
        /// Set by the app: who holds <c>go</c> (the copy's root), any player, the local one included, by whatever stable key the app
        /// knows them by in this room (their network client id, say). Null or empty when nobody does. It never reaches a graph:
        /// Holder Id is a hash of it and <see cref="RoomKey"/>.
        /// </summary>
        public static Func<GameObject, string> HolderKey;

        /// <summary>
        /// Set by the app when it joins a room: the same on every device in that room, different in every other room (and every
        /// visit, where it can be), and not something content can learn (the room's instance id with the session's start, say).
        /// Null: each device hashes with a secret of its own, so tokens still name nobody but differ between devices.
        /// </summary>
        public static string RoomKey;

        /// <summary>
        /// Set by the app: the local player's head and hands, in world space, for Holder Pose. Null, or null for a part: the head is
        /// the main camera, and a hand is unknown.
        /// </summary>
        public static Func<HolderPart, Transform> LocalPart;

        /// <summary>
        /// Set by the app, if it likes: plays a haptic impulse on these local hands (amplitude 0 to 1, seconds). Null: the XR
        /// controller at each hand.
        /// </summary>
        public static Action<HeldHands, float, float> LocalHaptic;

        // Tests set these.
        internal static Func<float> timeNow = () => Time.unscaledTime;
        internal static Func<int> frameNow = () => Time.frameCount;

        // ------------------------------------------------------------------ for the nodes

        /// <summary>The copy a graph runs in: its root for player content, the machine's GameObject elsewhere.</summary>
        public static GameObject CopyOf(Flow flow)
        {
#if GREENFIELD_PROJECT
            var scope = flow?.scope;
            if (scope != null) return scope.root;
#endif
            return flow?.stack?.gameObject;
        }

        /// <summary>Which local hands hold the graph's copy.</summary>
        public static HeldHands HandsHolding(Flow flow)
        {
            var copy = CopyOf(flow);
            var hook = LocalHands;
            if (copy == null || hook == null) return HeldHands.None;
            try
            {
                return hook(copy) & HeldHands.Both;
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                return HeldHands.None;
            }
        }

        public static bool IsHeldByMe(Flow flow) => HandsHolding(flow) != HeldHands.None;

        /// <summary>An opaque token for whoever holds the graph's copy, the same on every device in this room; "" when nobody does.</summary>
        public static string HolderId(Flow flow)
        {
            var copy = CopyOf(flow);
            var hook = HolderKey;
            if (copy == null || hook == null) return "";
            string key;
            try
            {
                key = hook(copy);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                return "";
            }
            return string.IsNullOrEmpty(key) ? "" : TokenOf(key);
        }

        static readonly string deviceSecret = Guid.NewGuid().ToString("N");
        static readonly Dictionary<string, string> tokens = new Dictionary<string, string>(StringComparer.Ordinal);

        /// <summary>The token for one holder key in this room. Never the key: a hash of it with the room's key.</summary>
        internal static string TokenOf(string key)
        {
            var salted = "holder\n" + (RoomKey ?? deviceSecret) + "\n" + key;
            if (tokens.TryGetValue(salted, out var token)) return token;
            using (var sha = SHA256.Create())
            {
                var hash = sha.ComputeHash(Encoding.UTF8.GetBytes(salted));
                token = BitConverter.ToString(hash, 0, 8).Replace("-", "").ToLowerInvariant();
            }
            if (tokens.Count >= 256) tokens.Clear();
            tokens[salted] = token;
            return token;
        }

        /// <summary>A part of the local player, in world space, while they hold the graph's copy; false (and nothing) otherwise.</summary>
        public static bool TryGetPose(Flow flow, HolderPart part, out Vector3 position, out Quaternion rotation)
        {
            position = Vector3.zero;
            rotation = Quaternion.identity;
            if (!IsHeldByMe(flow)) return false;
            Transform where = null;
            try
            {
                where = LocalPart?.Invoke(part);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }
            if (where == null && part == HolderPart.Head)
            {
                var camera = Camera.main;
                where = camera != null ? camera.transform : null;
            }
            if (where == null) return false;
            position = where.position;
            rotation = where.rotation;
            return true;
        }

        /// <summary>
        /// Buzzes the local hands that hold the graph's copy, gently and not often. False when nothing played: not held here, or
        /// too often.
        /// </summary>
        public static bool Haptic(Flow flow, float amplitude, float seconds)
        {
            var hands = HandsHolding(flow);
            if (hands == HeldHands.None) return false;
            if (float.IsNaN(amplitude) || float.IsNaN(seconds)) return false;
            amplitude = Mathf.Clamp(amplitude, 0f, MaxHapticAmplitude);
            seconds = Mathf.Clamp(seconds, 0f, MaxHapticSeconds);
            if (amplitude <= 0f || seconds <= 0f) return false;
            if (!LimitsOf(flow).haptics.TryTake(timeNow())) return false;
            var hook = LocalHaptic;
            try
            {
                if (hook != null) hook(hands, amplitude, seconds);
                else
                {
                    if ((hands & HeldHands.Left) != 0) Buzz(XRNode.LeftHand, amplitude, seconds);
                    if ((hands & HeldHands.Right) != 0) Buzz(XRNode.RightHand, amplitude, seconds);
                }
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                return false;
            }
            return true;
        }

        static void Buzz(XRNode node, float amplitude, float seconds)
        {
            var device = InputDevices.GetDeviceAtXRNode(node);
            if (device.isValid && device.TryGetHapticCapabilities(out var capabilities) && capabilities.supportsImpulse)
                device.SendHapticImpulse(0, amplitude, seconds);
        }

        /// <summary>
        /// A ray from <paramref name="origin"/>, moved inside the copy's bounds, up to <paramref name="distance"/> metres
        /// (at most <see cref="MaxCastDistance"/>). It never sees players or the copy's own colliders, and passes through
        /// triggers. No hit when the copy has cast too often (<see cref="MaxCastsPerFrame"/>, <see cref="MaxCastsPerSecond"/>).
        /// </summary>
        public static SelfCastHit Cast(Flow flow, Vector3 origin, Vector3 direction, float distance)
        {
            var miss = new SelfCastHit();
            var copy = CopyOf(flow);
            if (copy == null || !IsFinite(origin) || !IsFinite(direction) || float.IsNaN(distance)) return miss;
            distance = Mathf.Clamp(distance, 0f, MaxCastDistance);
            if (distance <= 0f || direction.sqrMagnitude < 1e-12f) return miss;
            if (!LimitsOf(flow).TryCast(frameNow(), timeNow())) return miss;
            var start = BoundsOf(flow, copy).ClosestPoint(origin);
            var count = Physics.RaycastNonAlloc(start, direction.normalized, hits, distance, CastMask, QueryTriggerInteraction.Ignore);
            var best = -1;
            for (var i = 0; i < count; i++)
            {
                var collider = hits[i].collider;
                if (collider == null || IsOwn(flow, copy, collider)) continue;
                if (best < 0 || hits[i].distance < hits[best].distance) best = i;
            }
            if (best < 0) return miss;
            return new SelfCastHit { Hit = true, Point = hits[best].point, Normal = hits[best].normal, Distance = hits[best].distance };
        }

        static readonly RaycastHit[] hits = new RaycastHit[CastBuffer];

        static bool IsFinite(Vector3 v) => !float.IsNaN(v.x) && !float.IsNaN(v.y) && !float.IsNaN(v.z)
                                           && !float.IsInfinity(v.x) && !float.IsInfinity(v.y) && !float.IsInfinity(v.z);

        static bool IsOwn(Flow flow, GameObject copy, Component part)
        {
#if GREENFIELD_PROJECT
            var scope = flow?.scope;
            if (scope != null) return scope.Owns(part);
#endif
            return part.transform == copy.transform || part.transform.IsChildOf(copy.transform);
        }

        static readonly List<Renderer> renderers = new List<Renderer>();
        static readonly List<Collider> colliders = new List<Collider>();

        /// <summary>The world bounds of the copy's own renderers and colliders that are showing; its root's position when there are none.</summary>
        internal static Bounds BoundsOf(Flow flow, GameObject copy)
        {
            var has = false;
            var bounds = new Bounds(copy.transform.position, Vector3.zero);
            try
            {
                copy.GetComponentsInChildren(false, renderers);
                foreach (var renderer in renderers)
                {
                    if (renderer == null || !renderer.enabled || !IsOwn(flow, copy, renderer)) continue;
                    if (has) bounds.Encapsulate(renderer.bounds);
                    else bounds = renderer.bounds;
                    has = true;
                }
                copy.GetComponentsInChildren(false, colliders);
                foreach (var collider in colliders)
                {
                    if (collider == null || !collider.enabled || !IsOwn(flow, copy, collider)) continue;
                    if (has) bounds.Encapsulate(collider.bounds);
                    else bounds = collider.bounds;
                    has = true;
                }
            }
            finally
            {
                renderers.Clear();
                colliders.Clear();
            }
            return bounds;
        }

        // ------------------------------------------------------------------ how often

        /// <summary>A steady allowance: <c>rate</c> a second, up to <c>rate</c> at once.</summary>
        internal sealed class Allowance
        {
            readonly float rate;
            float tokens, at = float.NegativeInfinity;

            internal Allowance(float rate)
            {
                this.rate = rate;
                tokens = rate;
            }

            internal bool TryTake(float now)
            {
                if (!float.IsNegativeInfinity(at) && now > at) tokens = Mathf.Min(rate, tokens + (now - at) * rate);
                at = now;
                if (tokens < 1f) return false;
                tokens -= 1f;
                return true;
            }
        }

        internal sealed class Limits
        {
            internal readonly Allowance haptics = new Allowance(MaxHapticsPerSecond);
            internal readonly Allowance casts = new Allowance(MaxCastsPerSecond);
            int castFrame = int.MinValue, castsThisFrame;

            internal bool TryCast(int frame, float now)
            {
                if (frame != castFrame)
                {
                    castFrame = frame;
                    castsThisFrame = 0;
                }
                if (castsThisFrame >= MaxCastsPerFrame || !casts.TryTake(now)) return false;
                castsThisFrame++;
                return true;
            }
        }

        static readonly ConditionalWeakTable<object, Limits> limits = new ConditionalWeakTable<object, Limits>();

        /// <summary>One copy's allowances: of its scope for player content, of the machine's GameObject elsewhere.</summary>
        internal static Limits LimitsOf(Flow flow)
        {
            object key = null;
#if GREENFIELD_PROJECT
            key = flow?.scope;
#endif
            key ??= (object)flow?.stack?.gameObject ?? typeof(ContentHolder);
            return limits.GetValue(key, _ => new Limits());
        }
    }
}
