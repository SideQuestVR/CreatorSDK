using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BS.AvatarCreator
{
    /// <summary>
    /// Unity's player loop for FlexaBody's player outside Play mode: Awake, OnEnable and Start once, then each frame the
    /// fixed steps (FixedUpdate and the preview scene's own physics), Update and LateUpdate, in script execution order.
    /// The parts that read the real headset, keyboard or clock are left out: the preview writes their data instead.
    /// </summary>
    internal sealed class FlexaLoop
    {
        // Real devices, the global clock and XR manager, debug drawing, and what the preview has no use for.
        static readonly HashSet<string> Skipped = new HashSet<string>
        {
            "SettingsInstance", "TimeManager", "XRManager", "InputSystemManager", "InputSimSystem", "InputHandTrackingSimSystem",
            "InputExtraTrackingSystem", "MobileInputSystem", "XRTrackingCalibrator", "XRHMDTrackedObject", "XRCalibratedTrackedObject",
            "HandTrackingSystem", "HandLocoJoystick", "HandLocoJoystickRender", "TrueBodyDebug", "TrueBodyIKDebug",
            "TrueBodyIKPhysicsDebug", "LocoBallDebug", "UILineSystem", "DistanceGrabSystem", "GrappleSystem", "FlexableRecorder", "HumanoidAvatarTester", "BirdFlightSound", "BirdFlightSpeedLines", "ScreenGrabSystem",
        };

        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly Dictionary<(Type, string), MethodInfo> Methods = new Dictionary<(Type, string), MethodInfo>();

        readonly MonoBehaviour[] behaviours;
        readonly PhysicsScene physics;
        readonly HashSet<(Type, string)> failed = new HashSet<(Type, string)>();
        float fixedLeft;
        // Bodies set to interpolate, and their poses after the last two steps: drawn between them, as Unity does in Play.
        readonly Rigidbody[] smoothed;
        readonly Pose[] stepBefore, stepNow;
        bool shownBetween;

        internal FlexaLoop(GameObject root, Scene scene)
        {
            physics = scene.GetPhysicsScene();
            var found = root.GetComponentsInChildren<MonoBehaviour>(true)
                .Where(b => b != null && !Skipped.Contains(b.GetType().Name))
                .Select((b, i) => (b, order: Order(b), i))
                .OrderBy(x => x.order).ThenBy(x => x.i)
                .Select(x => x.b);
            behaviours = found.ToArray();
            smoothed = root.GetComponentsInChildren<Rigidbody>(true).Where(r => r.interpolation != RigidbodyInterpolation.None).ToArray();
            stepBefore = new Pose[smoothed.Length];
            stepNow = new Pose[smoothed.Length];
            for (int i = 0; i < smoothed.Length; i++)
                stepBefore[i] = stepNow[i] = new Pose(smoothed[i].transform.position, smoothed[i].transform.rotation);
        }

        static int Order(MonoBehaviour b)
        {
            var script = MonoScript.FromMonoBehaviour(b);
            int order = script != null ? MonoImporter.GetExecutionOrder(script) : 0;
            if (order == 0 && Attribute.GetCustomAttribute(b.GetType(), typeof(DefaultExecutionOrder)) is DefaultExecutionOrder attribute)
                order = attribute.order;
            return order;
        }

        static MethodInfo Find(Type type, string name)
        {
            if (Methods.TryGetValue((type, name), out var method)) return method;
            for (var t = type; t != null && t != typeof(MonoBehaviour); t = t.BaseType)
            {
                method = t.GetMethod(name, Any | BindingFlags.DeclaredOnly, null, Type.EmptyTypes, null);
                if (method != null) break;
            }
            Methods[(type, name)] = method;
            return method;
        }

        /// <summary>Awake (every behaviour on an active object), then OnEnable and Start (the enabled ones).</summary>
        internal void Start()
        {
            Call("Awake", activeOnly: false);
            Call("OnEnable", activeOnly: true);
            Call("Start", activeOnly: true);
        }

        /// <summary>
        /// One frame of <paramref name="dt"/> seconds; <paramref name="input"/> writes the input before each step reads it,
        /// <paramref name="beforeLate"/> runs between Update and LateUpdate.
        /// </summary>
        internal void Frame(float dt, Action input, Action beforeLate = null)
        {
            float step = Time.fixedDeltaTime > 0f ? Time.fixedDeltaTime : 0.02f;
            fixedLeft = Mathf.Min(fixedLeft + dt, step * 5f);
            // The steps work on where the bodies really are, not where they were last drawn.
            if (shownBetween) Show(1f);
            while (fixedLeft >= step)
            {
                fixedLeft -= step;
                input?.Invoke();
                Call("FixedUpdate", activeOnly: true);
                physics.Simulate(step);
                for (int i = 0; i < smoothed.Length; i++)
                {
                    if (smoothed[i] == null) continue;
                    stepBefore[i] = stepNow[i];
                    stepNow[i] = new Pose(smoothed[i].transform.position, smoothed[i].transform.rotation);
                }
            }
            // Fixed steps don't line up with frames (50 against 60 a second: one frame in six has none), so a body moved only
            // by them would stutter: drawn between its last two steps instead, it glides.
            Show(fixedLeft / step);
            input?.Invoke();
            Call("Update", activeOnly: true);
            beforeLate?.Invoke();
            Call("LateUpdate", activeOnly: true);
        }

        void Show(float between)
        {
            for (int i = 0; i < smoothed.Length; i++)
            {
                if (smoothed[i] == null) continue;
                smoothed[i].transform.SetPositionAndRotation(
                    Vector3.Lerp(stepBefore[i].position, stepNow[i].position, between),
                    Quaternion.Slerp(stepBefore[i].rotation, stepNow[i].rotation, between));
            }
            shownBetween = between < 1f;
        }

        void Call(string name, bool activeOnly)
        {
            foreach (var b in behaviours)
            {
                if (b == null || !b.gameObject.activeInHierarchy || (activeOnly && !b.enabled)) continue;
                var method = Find(b.GetType(), name);
                if (method == null) continue;
                try { method.Invoke(b, null); }
                catch (TargetInvocationException e)
                {
                    // One report per behaviour and callback: it keeps running for the rest of the body.
                    if (failed.Add((b.GetType(), name))) Debug.LogException(e.InnerException ?? e);
                }
            }
        }
    }
}
