using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BS.Security;
using SideQuest.FlexaBody;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

namespace BS.AvatarCreator
{
    /// <summary>
    /// Test drive: Play mode with a saved avatar on the real FlexaBody player, in 2D or in a headset, bound by the player's
    /// own loader as the app binds a worn avatar. Beside it, a remote copy: what others get over the network (the synced
    /// bones, late) and what their safety level lets it run. It plays every move but stays where it was made, so the
    /// player can walk round it.
    /// <para>It plays the open scene. A scene with its own FlexaBody player (or the SDK's, made at Play) keeps it; else the
    /// whole player is dropped in where the Scene view looks, with a floor under it when there is none. Nothing is saved:
    /// all of it, and the player settings it changed, end with Play mode.</para>
    /// </summary>
    internal static class AvatarTestDrive
    {
        const string PlayerPrefab = "Packages/com.sidequest.creator-sdk/Runtime/Objects/Player/BSFlexaPlayer.prefab";

        /// <summary>How the other player's copy is sent and shown.</summary>
        [Serializable]
        internal sealed class Network
        {
            public bool Others = true;
            public SafetyLevel Level = SafetyLevel.Balanced;
            public int LatencyMs = 80;
            public int JitterMs = 20;
            public float LossPercent;
            public int SendRate = 30;
        }

        const string Key = "BS.AvatarCreator.TestDrive";
        static readonly Vector3 OthersOffset = new Vector3(1.4f, 0f, 0f);

        internal static Network Net = Load();
        internal static bool VR;
        /// <summary>Why the last test drive didn't start, or what it lacks; null when all is well.</summary>
        internal static string Problem;
        /// <summary>The avatar on the player now (Play mode).</summary>
        internal static GameObject Worn { get; private set; }
        internal static GameObject OthersCopy => others;
        /// <summary>What the other player's copy lost to its safety level.</summary>
        internal static readonly List<string> OthersNotes = new List<string>();
        internal static event Action Changed;

        static string pendingPath;
        static int waitFrames;
        static GameObject others;
        static Transform[] youBones = Array.Empty<Transform>(), othersBones = Array.Empty<Transform>();
        static Transform youLeftFoot, youRightFoot;
        /// <summary>How far the feet bones sit above the floor at rest (the ankle height): the lowest bone stays that far up.</summary>
        static float soleLift;
        static readonly List<Packet> packets = new List<Packet>();
        static double lastSent;
        static bool startedXR;

        struct Packet
        {
            public double Sent, Arrives;
            public Vector3 Hip;
            public Quaternion[] Rotations;
        }

        /// <summary>Only the switch is kept; the network itself is the app's usual one.</summary>
        static Network Load()
        {
            var json = EditorPrefs.GetString(Key + ".Net", "");
            var stored = new Network();
            if (!string.IsNullOrEmpty(json)) JsonUtility.FromJsonOverwrite(json, stored);
            return new Network { Others = stored.Others };
        }

        /// <summary>The network options changed: kept for the next test drive, and the copy remade with its level.</summary>
        internal static void NetChanged()
        {
            EditorPrefs.SetString(Key + ".Net", JsonUtility.ToJson(Net));
            if (EditorApplication.isPlaying && Worn != null) MakeOthers();
        }

        /// <summary>Starts a test drive of <paramref name="prefab"/>: in VR when a headset answers, else in 2D.</summary>
        internal static void Start(GameObject prefab) => Start(prefab, vr: true);

        /// <summary>Starts a test drive of <paramref name="prefab"/> (in Play mode already: wears it now).</summary>
        internal static void Start(GameObject prefab, bool vr)
        {
            Problem = null;
            VR = vr;
            var path = AssetDatabase.GetAssetPath(prefab);
            if (string.IsNullOrEmpty(path))
            {
                Problem = "Save the avatar first: the test drive wears the saved prefab.";
                return;
            }
            SessionState.SetString(Key, path);
            SessionState.SetBool(Key + ".VR", vr);
            if (EditorApplication.isPlaying)
            {
                SetXR(vr);
                Arm(path);
                return;
            }
            // Where the player goes if the scene has none: under the Scene view's centre.
            var view = SceneView.lastActiveSceneView;
            var at = view != null ? view.pivot : Vector3.zero;
            var facing = view != null ? Vector3.ProjectOnPlane(view.rotation * Vector3.forward, Vector3.up) : Vector3.forward;
            SessionState.SetVector3(Key + ".At", at);
            SessionState.SetFloat(Key + ".Yaw", facing.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(facing).eulerAngles.y : 0f);
            EditorApplication.isPlaying = true;
        }

        /// <summary>Ends the test drive (Play mode).</summary>
        internal static void Stop()
        {
            SessionState.EraseString(Key);
            if (EditorApplication.isPlaying) EditorApplication.isPlaying = false;
        }

        internal static bool Driving => EditorApplication.isPlaying && !string.IsNullOrEmpty(SessionState.GetString(Key, ""));

        [InitializeOnLoadMethod]
        static void Hook()
        {
            EditorApplication.playModeStateChanged += PlayModeChanged;
            // After the domain reload that enters Play mode, the state change has already gone by.
            if (EditorApplication.isPlaying && Driving && Worn == null) EditorApplication.delayCall += Begin;
        }

        static void PlayModeChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.EnteredPlayMode && Driving) Begin();
            else if (state == PlayModeStateChange.ExitingPlayMode) End();
        }

        static void Begin()
        {
            if (Worn != null || pendingPath != null) return;
            VR = SessionState.GetBool(Key + ".VR", false);
            SetXR(VR);
            Arm(SessionState.GetString(Key, ""));
        }

        static void Arm(string path)
        {
            pendingPath = path;
            waitFrames = 0;
            EditorApplication.update -= WaitForPlayer;
            EditorApplication.update += WaitForPlayer;
        }

        // The player wears its own avatar in Start (the SDK's ghost robot): put this one on after that.
        static void WaitForPlayer()
        {
            if (!EditorApplication.isPlaying || pendingPath == null)
            {
                EditorApplication.update -= WaitForPlayer;
                return;
            }
            if (++waitFrames < 10) return;
            var player = Object.FindAnyObjectByType<FlexabodyPlayer>();
            if (player == null)
            {
                // The SDK makes its player in its first frames; a scene without one gets this one.
                if (waitFrames < 30) return;
                if (SpawnPlayer() == null)
                {
                    pendingPath = null;
                    EditorApplication.update -= WaitForPlayer;
                    Changed?.Invoke();
                }
                waitFrames = 0;
                return;
            }
            var body = player.GetComponentInChildren<AvatarSystem>(true);
            if (body == null)
            {
                Problem = "The scene's FlexaBody player has no AvatarSystem.";
                pendingPath = null;
                EditorApplication.update -= WaitForPlayer;
                Changed?.Invoke();
                return;
            }
            EditorApplication.update -= WaitForPlayer;
            var path = pendingPath;
            pendingPath = null;
            // FlexaBody sets its own facing from its rig, not from the root: turn the spawned player the Scene view's way.
            if (spawned != null && player.GetComponentInChildren<Teleporter>(true) is Teleporter teleporter)
                teleporter.TeleportTo(spawnAt, spawnYaw);
            Wear(body, AssetDatabase.LoadAssetAtPath<GameObject>(path));
        }

        static GameObject spawned, floor, group;
        static Vector3 spawnAt;
        static Quaternion spawnYaw = Quaternion.identity;

        /// <summary>
        /// Everything the test drive adds sits under one root, "Test drive", in the player's scene (FlexaBody keeps its
        /// player in DontDestroyOnLoad). A scene's own player stays where it is.
        /// </summary>
        static void Group(GameObject go, GameObject player)
        {
            if (go == null) return;
            if (group == null)
            {
                group = new GameObject("Test drive");
                var scene = player != null ? player.scene : go.scene;
                if (scene.name == "DontDestroyOnLoad") Object.DontDestroyOnLoad(group);
                else if (scene.IsValid() && scene != group.scene) UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(group, scene);
            }
            go.transform.SetParent(group.transform, true);
        }
        static BSFlexaDefaults.Snapshot savedSettings;

        /// <summary>The whole player, set up as the SDK sets up its Play-mode player, its camera the main one.</summary>
        static FlexabodyPlayer SpawnPlayer()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefab);
            if (prefab == null)
            {
                Problem = PlayerPrefab + " is missing: there is no player to put on.";
                return null;
            }
            var at = SessionState.GetVector3(Key + ".At", Vector3.zero);
            var yaw = Quaternion.Euler(0f, SessionState.GetFloat(Key + ".Yaw", 0f), 0f);
            if (Physics.Raycast(at + Vector3.up * 50f, Vector3.down, out var hit, 200f, ~0, QueryTriggerInteraction.Ignore)) at = hit.point;
            else
            {
                at.y = 0f;
                floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
                floor.name = "Test drive floor";
                floor.transform.SetPositionAndRotation(at, Quaternion.identity);
                floor.transform.localScale = new Vector3(4f, 1f, 4f);
            }
            // Made under an inactive parent, so nothing on the rig wakes before its settings are set.
            var holder = new GameObject("Test drive player (making)");
            holder.SetActive(false);
            var root = Object.Instantiate(prefab, holder.transform);
            root.name = "Test drive player";
            root.SetActive(false);
            root.transform.SetParent(null, false);
            Object.Destroy(holder);
            root.transform.SetPositionAndRotation(at, yaw);
            spawnAt = at;
            spawnYaw = yaw;
            var settings = root.GetComponentInChildren<SettingsInstance>(true);
            if (settings != null)
            {
                savedSettings = BSFlexaDefaults.Save(settings);
                BSFlexaDefaults.Apply(settings, VR ? PlayerDeviceMode.XR : PlayerDeviceMode.Desktop);
            }
            foreach (var camera in Object.FindObjectsByType<Camera>(FindObjectsSortMode.None))
                if (camera.enabled && camera.CompareTag("MainCamera")) camera.enabled = false;
            foreach (var listener in Object.FindObjectsByType<AudioListener>(FindObjectsSortMode.None))
                listener.enabled = false;
            root.SetActive(true);
            spawned = root;
            Group(root, root);
            Group(floor, root);
            return root.GetComponentInChildren<FlexabodyPlayer>(true);
        }

        static void Wear(AvatarSystem body, GameObject prefab)
        {
            if (prefab == null)
            {
                Problem = "The saved prefab is gone.";
                Changed?.Invoke();
                return;
            }
            var loader = body.GetComponentInParent<FlexabodyPlayer>().GetComponentInChildren<HumanoidAvatarLoader>(true);
            if (loader == null)
            {
                loader = body.gameObject.AddComponent<HumanoidAvatarLoader>();
                // The app's finger driver.
                JsonUtility.FromJsonOverwrite("{\"_fingerPosing\":1}", loader);
            }
            loader.AvatarSystem = body;
            loader.HandsOnly = false;
            var previous = body.Avatar != null ? body.Avatar.gameObject : null;
            var copy = Object.Instantiate(prefab);
            copy.SetActive(false); // bound before anything poses it; Load activates it
            copy.name = prefab.name + " (test drive)";
            if (loader.Load(copy) == null)
            {
                Object.Destroy(copy);
                Problem = "FlexaBody couldn't bind it (the Console says why).";
                Changed?.Invoke();
                return;
            }
            if (previous != null && previous != copy)
            {
                if (previous == Worn) Object.Destroy(previous);
                else previous.SetActive(false);
            }
            // As in the app: limbs posed far from the bind pose are not culled.
            foreach (var r in copy.GetComponentsInChildren<SkinnedMeshRenderer>(true)) r.updateWhenOffscreen = true;
            Worn = copy;
            var playerRoot = body.GetComponentInParent<FlexabodyPlayer>().transform.root;
            Group(copy, playerRoot.gameObject);
            // In a headset, the wearer's own camera leaves the head out, as the app does.
            OwnHead.Clear();
            if (VR) OwnHead.Apply(copy, playerRoot);
            MakeOthers();
            RenderPipelineManager.beginContextRendering -= BeforeRender;
            RenderPipelineManager.beginContextRendering += BeforeRender;
            Changed?.Invoke();
        }

        /// <summary>A test drive lasts one Play session: the next Play is the scene's own again (its XR, its avatar).</summary>
        static void End()
        {
            SessionState.EraseString(Key);
            OwnHead.Clear();
            EditorApplication.update -= WaitForPlayer;
            RenderPipelineManager.beginContextRendering -= BeforeRender;
            pendingPath = null;
            Worn = null;
            others = null;
            spawned = floor = group = null;
            packets.Clear();
            // The settings assets the spawned player shares are put back as they were.
            savedSettings?.Restore();
            savedSettings = null;
            if (startedXR) StopXR();
            startedXR = false;
            Changed?.Invoke();
        }

        // ---- The other player's copy -----------------------------------------------------------------------------------

        static void MakeOthers()
        {
            if (others != null) Object.Destroy(others);
            others = null;
            OthersNotes.Clear();
            packets.Clear();
            lastSent = 0;
            if (!Net.Others || Worn == null) return;
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(SessionState.GetString(Key, ""));
            if (source == null) return;
            GameObject version;
            try
            {
                version = SdkBridge.VersionFor(source, Net.Level, out var reason);
                if (version == null)
                {
                    OthersNotes.Add("They see no avatar: " + reason);
                    return;
                }
                if (!string.IsNullOrEmpty(reason)) OthersNotes.Add("They get a safer version: " + reason);
            }
            catch (Exception e)
            {
                version = source;
                OthersNotes.Add("Couldn't pick their version like the app: " + (e.InnerException ?? e).Message);
            }
            // Made asleep, so nothing on it wakes before it is stripped as the app strips it for this viewer.
            var holder = new GameObject("Others (building)");
            holder.SetActive(false);
            others = Object.Instantiate(version, holder.transform, false);
            others.name = source.name + " (as others see it)";
            others.transform.SetParent(null, false);
            Object.Destroy(holder);
            try { SdkBridge.StripFor(others, Net.Level, OthersNotes); }
            catch (Exception e) { OthersNotes.Add("Couldn't strip it like the app: " + (e.InnerException ?? e).Message); }
            foreach (var a in others.GetComponentsInChildren<Animator>(true)) a.enabled = false;
            foreach (var r in others.GetComponentsInChildren<SkinnedMeshRenderer>(true)) r.updateWhenOffscreen = true;
            others.transform.SetPositionAndRotation(Worn.transform.position + OthersOffset, Worn.transform.rotation);
            others.transform.localScale = Worn.transform.localScale;
            others.SetActive(true);
            Group(others, null);

            var animator = Worn.GetComponentsInChildren<Animator>(true).FirstOrDefault(a => a.avatar != null && a.avatar.isHuman);
            var synced = AppOnlyPreview.SyncedBones;
            youBones = new Transform[synced.Length];
            othersBones = new Transform[synced.Length];
            if (animator == null) return;
            youLeftFoot = animator.GetBoneTransform(HumanBodyBones.LeftFoot);
            youRightFoot = animator.GetBoneTransform(HumanBodyBones.RightFoot);
            // Measured on the copy at rest, which stands with its root on the floor.
            var restAnimator = others.GetComponentsInChildren<Animator>(true).FirstOrDefault(a => a.avatar != null && a.avatar.isHuman);
            var restFeet = restAnimator != null ? new[] { restAnimator.GetBoneTransform(HumanBodyBones.LeftFoot), restAnimator.GetBoneTransform(HumanBodyBones.RightFoot) }.Where(f => f != null).ToArray() : Array.Empty<Transform>();
            soleLift = restFeet.Length > 0 ? Mathf.Clamp(restFeet.Min(f => f.position.y) - others.transform.position.y, 0f, 0.3f) : 0.08f;
            for (int i = 0; i < synced.Length; i++)
            {
                var bone = animator.GetBoneTransform(synced[i]);
                if (bone == null) continue;
                var path = AnimationUtility.CalculateTransformPath(bone, Worn.transform);
                youBones[i] = bone;
                othersBones[i] = path.Length == 0 ? others.transform : others.transform.Find(path);
            }
        }

        // After the frame's poses (FlexaBody's LateUpdate), before it is drawn: send, and show what has arrived.
        static void BeforeRender(ScriptableRenderContext context, List<Camera> cameras)
        {
            if (!EditorApplication.isPlaying || Worn == null || others == null || youBones.Length == 0 || youBones[0] == null) return;
            double now = Time.realtimeSinceStartupAsDouble;
            float interval = 1f / Mathf.Max(1, Net.SendRate);
            if (now - lastSent >= interval)
            {
                lastSent = now;
                if (Random.value * 100f >= Net.LossPercent)
                {
                    // In the player's own frame (between the feet, facing its way), so the copy moves on the spot;
                    // its lowest bone (feet standing, knees and hands crawling) stays on the floor.
                    var hip = youBones[0];
                    float lowest = float.MaxValue;
                    foreach (var bone in youBones)
                        if (bone != null) lowest = Mathf.Min(lowest, bone.position.y);
                    var feet = youLeftFoot != null && youRightFoot != null ? (youLeftFoot.position + youRightFoot.position) * 0.5f : hip.position;
                    var forward = Vector3.ProjectOnPlane(Worn.transform.forward, Vector3.up);
                    var frame = Quaternion.Inverse(forward.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(forward) : Quaternion.identity);
                    var rotations = new Quaternion[youBones.Length];
                    for (int i = 0; i < youBones.Length; i++)
                        if (youBones[i] != null) rotations[i] = i == 0 ? frame * hip.rotation : youBones[i].localRotation;
                    packets.Add(new Packet
                    {
                        Sent = now,
                        Arrives = now + (Net.LatencyMs + Random.value * Net.JitterMs) / 1000.0,
                        Hip = frame * new Vector3(hip.position.x - feet.x, 0f, hip.position.z - feet.z) + Vector3.up * (hip.position.y - lowest + soleLift),
                        Rotations = rotations,
                    });
                }
                while (packets.Count > 2 && now - packets[1].Sent > 2.0) packets.RemoveAt(0);
            }

            // The receiver shows the sender's poses a buffer late, from the packets that have arrived (in send order).
            double shown = now - Net.LatencyMs / 1000.0 - AppOnlyPreview.RemoteDelay;
            int before = -1, after = -1;
            for (int i = 0; i < packets.Count; i++)
            {
                if (packets[i].Arrives > now) continue;
                if (packets[i].Sent <= shown) before = i;
                else if (after < 0) after = i;
            }
            if (before < 0 && after < 0) return;
            var a = packets[before >= 0 ? before : after];
            var b = packets[after >= 0 ? after : before];
            float t = b.Sent > a.Sent ? Mathf.Clamp01((float)((shown - a.Sent) / (b.Sent - a.Sent))) : 1f;
            others.transform.localScale = Worn.transform.localScale;
            for (int i = 0; i < othersBones.Length; i++)
            {
                if (othersBones[i] == null || a.Rotations == null) continue;
                var rotation = Quaternion.Slerp(a.Rotations[i], b.Rotations[i], t);
                if (i == 0) othersBones[i].SetPositionAndRotation(others.transform.TransformPoint(Vector3.Lerp(a.Hip, b.Hip, t) / Mathf.Max(1e-4f, others.transform.lossyScale.y)), others.transform.rotation * rotation);
                else othersBones[i].localRotation = rotation;
            }
        }

        // ---- 2D or headset ----------------------------------------------------------------------------------------------

        static readonly Type GeneralSettings = Type.GetType("UnityEngine.XR.Management.XRGeneralSettings, Unity.XR.Management");

        static object Manager => GeneralSettings?.GetProperty("Instance", BindingFlags.Public | BindingFlags.Static)?.GetValue(null) is object settings
            ? GeneralSettings.GetProperty("Manager")?.GetValue(settings) : null;

        /// <summary>Starts or stops the headset for this Play session (the project's XR setting decides only at Play).</summary>
        static void SetXR(bool vr)
        {
            bool active = UnityEngine.XR.XRSettings.isDeviceActive;
            var manager = Manager;
            if (vr == active) return;
            if (manager == null)
            {
                if (vr) Problem = "No XR Plug-in Management in this project: it plays in 2D.";
                return;
            }
            var type = manager.GetType();
            if (vr)
            {
                type.GetMethod("InitializeLoaderSync")?.Invoke(manager, null);
                if (type.GetProperty("activeLoader")?.GetValue(manager) == null)
                {
                    // No headset: the same drive in 2D.
                    VR = false;
                    SessionState.SetBool(Key + ".VR", false);
                    Problem = "No headset found: playing in 2D.";
                    return;
                }
                type.GetMethod("StartSubsystems")?.Invoke(manager, null);
                startedXR = true;
            }
            else StopXR();
        }

        static void StopXR()
        {
            var manager = Manager;
            if (manager == null) return;
            var type = manager.GetType();
            type.GetMethod("StopSubsystems")?.Invoke(manager, null);
            type.GetMethod("DeinitializeLoader")?.Invoke(manager, null);
        }

        /// <summary>
        /// The worn avatar's head left out of the wearer's own camera (in the player), as the app does: renderers that are all
        /// head draw only their shadow, and a skin that is partly head gets a split copy whose head sub-meshes take a stand-in
        /// that draws only the shadow, with the neck tucked in round the cut. Every other camera, mirrors too, sees all of it.
        /// </summary>
        static class OwnHead
        {
            sealed class Split
            {
                public SkinnedMeshRenderer Renderer;
                public Material[] Shown, Hidden;
            }

            /// <summary>Passes the stand-in leaves out; its shadow stays.</summary>
            static readonly string[] DrawnPasses =
            {
                "UniversalForward", "UniversalForwardOnly", "SRPDefaultUnlit", "UniversalGBuffer",
                "DepthOnly", "DepthNormals", "DepthNormalsOnly", "MotionVectors",
            };

            static readonly List<Split> splits = new List<Split>();
            static readonly List<(Renderer renderer, ShadowCastingMode mode)> whole = new List<(Renderer, ShadowCastingMode)>();
            static readonly List<Object> made = new List<Object>();
            static Transform player;
            static bool hidden;

            internal static void Apply(GameObject avatar, Transform playerRoot)
            {
                var animator = avatar.GetComponentsInChildren<Animator>(true).FirstOrDefault(a => a.avatar != null && a.avatar.isHuman);
                var head = animator != null ? FirstPersonHeadMesh.HeadOf(animator) : null;
                if (head == null) return;
                player = playerRoot;
                var standIns = new Dictionary<Material, Material>();
                Material StandIn(Material material)
                {
                    if (material == null) return null;
                    if (standIns.TryGetValue(material, out var copy)) return copy;
                    copy = new Material(material) { name = material.name + " (first person, hidden)", hideFlags = HideFlags.DontSave };
                    foreach (var pass in DrawnPasses) copy.SetShaderPassEnabled(pass, false);
                    made.Add(copy);
                    return standIns[material] = copy;
                }
                foreach (var r in avatar.GetComponentsInChildren<Renderer>(true))
                {
                    if (r is SkinnedMeshRenderer skin && skin.sharedMesh != null && skin.bones.Length > 0)
                    {
                        try
                        {
                            if (!FirstPersonHeadMesh.TouchesHead(skin, head, out var all)) continue;
                            if (all)
                            {
                                whole.Add((skin, skin.shadowCastingMode));
                                continue;
                            }
                            var n = skin.sharedMesh.subMeshCount;
                            var original = skin.sharedMaterials;
                            var triangles = FirstPersonHeadMesh.HeadTriangles(skin, head, out var count);
                            if (triangles == null || original.Length != n) continue;
                            var mesh = FirstPersonHeadMesh.Split(skin, head, triangles, count);
                            if (mesh == null) continue;
                            mesh.hideFlags = HideFlags.DontSave;
                            made.Add(mesh);
                            bool tucked = mesh.subMeshCount == n * 3;
                            var shown = new Material[n * 2];
                            var hiddenSet = new Material[n * (tucked ? 3 : 2)];
                            for (int s = 0; s < n; s++)
                            {
                                shown[s] = shown[n + s] = hiddenSet[s] = original[s];
                                hiddenSet[n + s] = StandIn(original[s]);
                                if (tucked) hiddenSet[2 * n + s] = original[s];
                            }
                            skin.sharedMesh = mesh;
                            skin.sharedMaterials = shown;
                            splits.Add(new Split { Renderer = skin, Shown = shown, Hidden = hiddenSet });
                        }
                        catch (Exception e) { Debug.LogWarning($"[Avatar Creator] {skin.name}: its head stays in first person ({e.Message})."); }
                    }
                    else if (r.transform.IsChildOf(head)) whole.Add((r, r.shadowCastingMode));
                }
                RenderPipelineManager.beginCameraRendering += Begin;
                RenderPipelineManager.endCameraRendering += Finish;
            }

            static bool Own(Camera camera) => player != null && camera != null && camera.cameraType == CameraType.Game && camera.transform.IsChildOf(player);

            static void Begin(ScriptableRenderContext context, Camera camera)
            {
                if (hidden || !Own(camera)) return;
                foreach (var (renderer, _) in whole)
                    if (renderer != null) renderer.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
                foreach (var split in splits)
                    if (split.Renderer != null) split.Renderer.sharedMaterials = split.Hidden;
                hidden = true;
            }

            static void Finish(ScriptableRenderContext context, Camera camera)
            {
                if (hidden && Own(camera)) Show();
            }

            static void Show()
            {
                if (!hidden) return;
                foreach (var (renderer, mode) in whole)
                    if (renderer != null) renderer.shadowCastingMode = mode;
                foreach (var split in splits)
                    if (split.Renderer != null) split.Renderer.sharedMaterials = split.Shown;
                hidden = false;
            }

            internal static void Clear()
            {
                RenderPipelineManager.beginCameraRendering -= Begin;
                RenderPipelineManager.endCameraRendering -= Finish;
                Show();
                splits.Clear();
                whole.Clear();
                foreach (var o in made)
                    if (o != null) Object.Destroy(o);
                made.Clear();
                player = null;
            }
        }
    }
}
