using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BS.Security;
using GatorDragonGames.JigglePhysics;
using UnityEditor;
using BS;
using SideQuest.FlexaBody;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace BS.AvatarCreator
{
    /// <summary>
    /// A live copy of the avatar in its own preview scene: orbit camera, a humanoid clip played through a manual
    /// PlayableGraph, and jiggle rigs simulated in edit mode. Jiggle is static global state, so the stage owns it while it
    /// runs and hands it back (disposed) before Play mode or a script reload. In VR mode FlexaBody poses the copy from
    /// scripted head and controller motion. "Others" adds a second copy that gets only what the network sends: the synced
    /// bones, sampled at 30 Hz and shown late, every other bone at rest and the avatar's Animator off.
    /// </summary>
    internal sealed partial class AvatarPreviewStage : IDisposable
    {
        static AvatarPreviewStage running;
        static readonly FieldInfo Lookup = typeof(JigglePhysics).GetField("jiggleRootLookup", BindingFlags.Static | BindingFlags.NonPublic);
        object ownedState;

        readonly PreviewRenderUtility utility = new PreviewRenderUtility();
        GameObject instance;
        Animator animator;
        JiggleRig[] rigs = Array.Empty<JiggleRig>();
        PlayableGraph graph;
        AnimationClipPlayable clipPlayable;
        AnimationClip clip;
        Vector3 rootStart;
        float height = 1.75f;
        double lastTick, startTime;
        bool jiggleOwned, disposed;

        internal float Time;
        internal float Speed = 1f;
        internal bool Playing, Loop = true, MoveWithClip;
        /// <summary>Not playing, the avatar stands in a relaxed A-pose (the Move step) instead of its rest pose or a frame.</summary>
        internal bool RelaxAtRest;
        /// <summary>Not playing, the avatar stands in the T-pose it is lined up with the robot in (the Setup step).</summary>
        internal bool TPose;
        /// <summary>The paused clip's frame is shown (the time slider was moved), not the relaxed pose.</summary>
        internal bool ShowFrame;
        /// <summary>Walks the clip round a circle at its own speed: steady travel and turning, so jiggle shows without jumps.</summary>
        /// <summary>The clip walks a circle round where the avatar stands (the jiggle test), instead of on the spot.</summary>
        internal bool Circle
        {
            get => circle;
            set
            {
                if (circle == value) return;
                circle = value;
                circleAlong = 0f;
                // The avatar jumps back to its spot: start the jiggle over rather than fling it.
                if (jiggleOwned) { StopJiggle(); StartJiggle(); }
            }
        }
        bool circle;
        float circleAlong;
        Quaternion rootTurn = Quaternion.identity;
        internal float Yaw = 160f, Pitch = 8f, Zoom = 1f;
        /// <summary>How far the avatar is turned about the vertical (degrees): dragging in the view turns it, so jiggle swings.</summary>
        internal float Spin;
        /// <summary>The camera is only turned by hand: the 2D follow camera and the hands close-up keep the angle it was left at.</summary>
        internal bool FreeOrbit;
        Quaternion SpinTurn => Quaternion.Euler(0f, Spin, 0f);

        /// <summary>The spin and camera as drawn: they follow <see cref="Spin"/>, <see cref="Yaw"/> and <see cref="Pitch"/> smoothly.</summary>
        float shownSpin, spinSpeed, shownYaw, shownPitch;
        bool cameraShown;

        /// <summary>The drawn spin's top speed (degrees a second), so a flung drag turns the avatar briskly, not the jiggle wild.</summary>
        const float MaxSpinSpeed = 900f;

        /// <summary>Springs the drawn spin toward <see cref="Spin"/>: it eases in and settles with a bounce.</summary>
        void FollowSpin(float dt)
        {
            if (dt <= 0f) return;
            // Spin adds up as it is dragged, so it is followed the long way round too (a fast drag past half a turn
            // mustn't spin back); whole turns that it was set across are dropped.
            float behind = Spin - shownSpin;
            if (Mathf.Abs(behind) > 360f) shownSpin += 360f * (int)(behind / 360f);
            // Underdamped (damping ratio 0.45): it starts smoothly from rest, then overshoots and settles with a bounce.
            const float stiffness = 160f, damping = 11.4f;
            // Small steps so a slow editor frame can't blow the spring up.
            for (float left = dt; left > 0f; left -= 0.01f)
            {
                float step = Mathf.Min(0.01f, left);
                spinSpeed = Mathf.Clamp(spinSpeed + ((Spin - shownSpin) * stiffness - spinSpeed * damping) * step, -MaxSpinSpeed, MaxSpinSpeed);
                shownSpin += spinSpeed * step;
            }
        }
        internal GameObject Source { get; private set; }
        internal AnimationClip Clip => clip;
        internal int JiggleRigCount => rigs.Length;
        internal event Action Changed;

        internal enum PreviewMode { Animation, VR }
        internal const float PlayerHeight = 1.75f, EyeShare = 0.93f, SendInterval = 1f / 30f;

        PreviewMode mode;
        bool showOthers;
        FlexaPreview flexa;
        HandGesturePoses handPoses;
        GameObject others, eyeMarker;
        Material eyeMaterial, chainMaterial, groundMaterial;
        Texture2D groundTexture, gridTexture;
        /// <summary>Metres between the floor's grid lines: they stay put as the avatar walks, so walking shows.</summary>
        const float GridCell = 0.5f;
        GameObject ground;
        static readonly Color Backdrop = new Color(0.25f, 0.26f, 0.29f);

        /// <summary>Paths (from the avatar root) of the bones a new jiggle would swing: drawn yellow.</summary>
        internal List<string> HighlightPaths;
        /// <summary>Bones (paths from the avatar root) drawn grey that a click in the view picks (<see cref="PickAt"/>).</summary>
        internal List<string> PickPaths;
        /// <summary>Bones (paths) a jiggle rig moves already: drawn green, and pickable too.</summary>
        internal List<string> JigglingPaths;
        /// <summary>The jiggling bone being tuned (drawn white), and the one under the cursor in the window's lists.</summary>
        internal string SelectedBonePath, ListHoverPath;
        string hoverPath;
        /// <summary>The camera's target moved in its own plane, in metres (x right, y up).</summary>
        internal Vector2 Pan;
        /// <summary>Pixels the picture moves sideways, to centre the avatar between the panels over the view.</summary>
        internal float ViewShift;
        float lastDistance = 2f;
        MaterialPropertyBlock dotColor;
        Transform[] youBones = Array.Empty<Transform>(), othersBones = Array.Empty<Transform>();
        readonly List<(double time, Vector3 hip, Quaternion[] rotations)> sent = new List<(double, Vector3, Quaternion[])>();
        double lastSent;

        /// <summary>Scripted VR motion (MotionTracks), its time, and the gesture per hand (-1: whatever the pose gives).</summary>
        internal int Track;
        internal float TrackTime;
        /// <summary>A body recording from the app played instead of <see cref="Track"/>, or null.</summary>
        internal MotionRecording Recording;
        /// <summary>Head and controllers are handles dragged in the view (<see cref="HandleAt"/>), instead of a track.</summary>
        internal bool Handles;
        /// <summary>The handles' poses in the play space (floor at y 0): head, left controller, right controller.</summary>
        internal readonly Pose[] HandlePoses = new Pose[3];
        internal readonly int[] Gesture = { -1, -1 };
        internal bool FocusHands, ShowEye;

        /// <summary>The camera close on the face (the eyes, else the head bone).</summary>
        internal bool FocusFace;
        /// <summary>Draws the humanoid skeleton, fingers too, over the mesh.</summary>
        internal bool ShowBones;

        /// <summary>Hides the head, as the wearer's own camera does in the app: the head mesh goes, a tucked neck stays.</summary>
        internal bool HideHead
        {
            get => hideHead;
            set
            {
                if (hideHead == value) return;
                hideHead = value;
                if (value) HideHeadNow();
                else ShowHeadAgain();
            }
        }
        bool hideHead;
        readonly List<(Renderer renderer, Mesh mesh, Material[] materials, ShadowCastingMode shadows, bool enabled)> headless =
            new List<(Renderer, Mesh, Material[], ShadowCastingMode, bool)>();
        readonly List<Object> headMade = new List<Object>();
        static readonly string[] HeadPasses =
        {
            "UniversalForward", "UniversalForwardOnly", "SRPDefaultUnlit", "UniversalGBuffer",
            "DepthOnly", "DepthNormals", "DepthNormalsOnly", "MotionVectors", "ShadowCaster",
        };

        void HideHeadNow()
        {
            ShowHeadAgain();
            var head = animator != null && animator.avatar != null && animator.avatar.isHuman ? FirstPersonHeadMesh.HeadOf(animator) : null;
            if (head == null) return;
            var standIns = new Dictionary<Material, Material>();
            Material StandIn(Material material)
            {
                if (material == null) return null;
                if (standIns.TryGetValue(material, out var copy)) return copy;
                copy = new Material(material) { name = material.name + " (head hidden)", hideFlags = HideFlags.HideAndDontSave };
                foreach (var pass in HeadPasses) copy.SetShaderPassEnabled(pass, false);
                headMade.Add(copy);
                return standIns[material] = copy;
            }
            foreach (var r in instance.GetComponentsInChildren<Renderer>(true))
            {
                if (r is SkinnedMeshRenderer skin && skin.sharedMesh != null && skin.bones.Length > 0)
                {
                    try
                    {
                        if (!FirstPersonHeadMesh.TouchesHead(skin, head, out var all)) continue;
                        if (all)
                        {
                            headless.Add((skin, null, null, skin.shadowCastingMode, skin.enabled));
                            skin.enabled = false;
                            continue;
                        }
                        var original = skin.sharedMaterials;
                        int n = skin.sharedMesh.subMeshCount;
                        var triangles = FirstPersonHeadMesh.HeadTriangles(skin, head, out var count);
                        if (triangles == null || original.Length != n) continue;
                        var mesh = FirstPersonHeadMesh.Split(skin, head, triangles, count);
                        if (mesh == null) continue;
                        mesh.hideFlags = HideFlags.HideAndDontSave;
                        headMade.Add(mesh);
                        bool tucked = mesh.subMeshCount == n * 3;
                        var set = new Material[n * (tucked ? 3 : 2)];
                        for (int s = 0; s < n; s++)
                        {
                            set[s] = original[s];
                            set[n + s] = StandIn(original[s]);
                            if (tucked) set[2 * n + s] = original[s];
                        }
                        headless.Add((skin, skin.sharedMesh, original, skin.shadowCastingMode, skin.enabled));
                        skin.sharedMesh = mesh;
                        skin.sharedMaterials = set;
                    }
                    catch (Exception e) { Debug.LogWarning($"[Avatar Creator] {skin.name}: its head can't be hidden ({e.Message})."); }
                }
                else if (r.transform.IsChildOf(head))
                {
                    headless.Add((r, null, null, r.shadowCastingMode, r.enabled));
                    r.enabled = false;
                }
            }
        }

        void ShowHeadAgain()
        {
            foreach (var (renderer, mesh, materials, shadows, enabled) in headless)
            {
                if (renderer == null) continue;
                if (mesh != null && renderer is SkinnedMeshRenderer skin)
                {
                    skin.sharedMesh = mesh;
                    skin.sharedMaterials = materials;
                }
                renderer.shadowCastingMode = shadows;
                renderer.enabled = enabled;
            }
            headless.Clear();
            foreach (var made in headMade)
                if (made != null) Object.DestroyImmediate(made);
            headMade.Clear();
        }
        internal int FocusSide = 1;
        /// <summary>2D hand close-ups: degrees round from the front view (90: from the avatar's right).</summary>
        internal float HandYaw;
        /// <summary>How far the framed hand(s) reach towards the camera: nearer than that is cut away.</summary>
        float handReach = 0.2f;
        internal string VrError { get; private set; }

        /// <summary>The walk clip whose legs "Walk with stick" uses; the play space moves forward at its speed.</summary>
        internal AnimationClip WalkClip;
        /// <summary>The idle clip whose legs the other tracks stand on: in VR the app always gives FlexaBody clip legs.</summary>
        internal AnimationClip IdleClip;
        PlayableGraph walkGraph;
        AnimationClipPlayable walkPlayable;
        readonly Quaternion[] footFrames = new Quaternion[2];
        readonly Vector3[] legAnkles = new Vector3[2], legKnees = new Vector3[2];
        readonly Quaternion[] legFeet = new Quaternion[2];
        float walkAlong;

        /// <summary>Fingers that bend backwards or don't close in a fist (FingerCheck).</summary>
        internal List<string> FingerProblems { get; private set; } = new List<string>();

        /// <summary>What the others' copy lost to <see cref="OthersLevel"/>, one line per kind.</summary>
        internal List<string> OthersNotes { get; } = new List<string>();
        SafetyLevel othersLevel = SafetyLevel.FullTrust;
        Vector3 othersStart;

        /// <summary>The level of the players watching: their copy is stripped to it, as the app does.</summary>
        internal SafetyLevel OthersLevel
        {
            get => othersLevel;
            set { if (othersLevel == value) return; othersLevel = value; if (showOthers) Show(Source); }
        }
        internal bool HasGestures => handPoses != null;

        internal PreviewMode Mode
        {
            get => mode;
            set { if (mode == value) return; mode = value; Show(Source); }
        }

        internal bool ShowOthers
        {
            get => showOthers;
            set { if (showOthers == value) return; showOthers = value; Show(Source); }
        }

        internal AvatarPreviewStage()
        {
            var camera = utility.camera;
            camera.fieldOfView = 30f;
            camera.nearClipPlane = 0.05f;
            camera.farClipPlane = 500f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Backdrop;
            // Key light with soft shadows, a dimmer fill, both turning with the camera (see Draw); a cool sky ambient.
            utility.lights[0].intensity = 1.25f;
            utility.lights[0].color = new Color(1f, 0.97f, 0.92f);
            utility.lights[0].shadows = LightShadows.Soft;
            utility.lights[0].shadowStrength = 0.7f;
            utility.lights[0].shadowBias = 0.02f;
            utility.lights[0].shadowNormalBias = 0.2f;
            utility.lights[1].intensity = 0.45f;
            utility.lights[1].color = new Color(0.85f, 0.9f, 1f);
            utility.lights[1].shadows = LightShadows.None;
            utility.ambientColor = new Color(0.36f, 0.37f, 0.4f);
            MakeGround();
            AssemblyReloadEvents.beforeAssemblyReload += Dispose;
            EditorApplication.playModeStateChanged += OnPlayMode;
            EditorApplication.update += Tick;
            startTime = lastTick = EditorApplication.timeSinceStartup;
        }

        /// <summary>Shows <paramref name="source"/> (a prefab or model asset); a fresh copy, so prefab edits show at once.</summary>
        internal void Show(GameObject source)
        {
            var clipBefore = clip;
            ClearInstance();
            ForgetDrive();
            circleAlong = 0f;
            shownSpin = Spin;
            spinSpeed = 0f;
            Source = source;
            if (source == null || EditorApplication.isPlayingOrWillChangePlaymode) return;
            instance = (GameObject)PrefabUtility.InstantiatePrefab(source, utility.camera.scene);
            instance.hideFlags = HideFlags.HideAndDontSave;
            foreach (var t in instance.GetComponentsInChildren<Transform>(true)) t.gameObject.hideFlags = HideFlags.HideAndDontSave;
            Reskin(instance);
            rootStart = instance.transform.position;
            rootTurn = instance.transform.rotation;
            animator = instance.GetComponent<Animator>();
            if (animator != null) animator.applyRootMotion = false;
            restBones = null;
            height = Mathf.Max(0.3f, AvatarRigCheck.MeshBounds(instance).size.y);
            FindEye();
            ApplyLod();
            if (hideHead) HideHeadNow();
            handPoses = AppOnlyPreview.GesturesFor(instance);
            var names = AppOnlyPreview.GestureNames;
            FingerProblems = new List<string>();
            int flat = Array.IndexOf(names, "Flat"), fist = Array.IndexOf(names, "Clench");
            if (handPoses != null && flat >= 0 && fist >= 0 && animator != null && animator.avatar != null && animator.avatar.isHuman)
            {
                var hands = new[] { animator.GetBoneTransform(HumanBodyBones.LeftHand), animator.GetBoneTransform(HumanBodyBones.RightHand) };
                try { FingerProblems = FingerCheck.Problems(handPoses, hands, flat, fist); }
                catch (Exception e) { FingerProblems.Add("The finger check stopped: " + e.Message); }
            }
            if (animator != null && animator.avatar != null && animator.avatar.isHuman)
            {
                // The feet's rest frame (forward along the avatar, up off the floor) in each foot bone's frame.
                var rest = Quaternion.LookRotation(instance.transform.forward, Vector3.up);
                for (int i = 0; i < 2; i++)
                {
                    var foot = animator.GetBoneTransform(i == 0 ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot);
                    footFrames[i] = foot != null ? Quaternion.Inverse(foot.rotation) * rest : Quaternion.identity;
                }
            }
            VrError = null;
            if (mode == PreviewMode.VR) StartVR();
            if (showOthers) AddOthers(source);
            StartJiggle();
            if (clipBefore != null && mode == PreviewMode.Animation) Play(clipBefore, Playing);
        }

        /// <summary>Edit mode doesn't re-skin preview-scene meshes every frame: the copy would show an older pose.</summary>
        static void Reskin(GameObject copy)
        {
            foreach (var skinned in copy.GetComponentsInChildren<SkinnedMeshRenderer>(true)) skinned.forceMatrixRecalculationPerRender = true;
        }

        void StartVR()
        {
            try
            {
                flexa = new FlexaPreview(utility.camera.scene, PlayerHeight);
                flexa.BodyEstimation = bodyEstimation;
                VrError = flexa.Bind(instance);
                if (VrError == null && seated) SitFlexa();
            }
            catch (Exception e)
            {
                VrError = e.Message;
                Debug.LogException(e);
            }
            if (VrError != null)
            {
                flexa?.Dispose();
                flexa = null;
                return;
            }
            height = PlayerHeight;
            eyeMarker = EditorUtility.CreateGameObjectWithHideFlags("Eye point", HideFlags.HideAndDontSave, typeof(MeshFilter), typeof(MeshRenderer));
            SceneManager.MoveGameObjectToScene(eyeMarker, utility.camera.scene);
            eyeMarker.GetComponent<MeshFilter>().sharedMesh = Resources.GetBuiltinResource<Mesh>("Sphere.fbx");
            eyeMarker.transform.localScale = Vector3.one * 0.035f;
            var renderer = eyeMarker.GetComponent<Renderer>();
            // The eye point is inside the head: drawn over it.
            eyeMaterial = new Material(Shader.Find("Hidden/Internal-Colored")) { hideFlags = HideFlags.HideAndDontSave };
            eyeMaterial.SetColor("_Color", new Color(1f, 0.35f, 0.2f));
            eyeMaterial.SetInt("_ZTest", (int)UnityEngine.Rendering.CompareFunction.Always);
            eyeMaterial.SetInt("_ZWrite", 0);
            eyeMaterial.renderQueue = 4000;
            renderer.sharedMaterial = eyeMaterial;
        }

        /// <summary>A floor disc that fades into the backdrop and catches the key light's shadow.</summary>
        void MakeGround()
        {
            const int size = 128;
            groundTexture = new Texture2D(size, size, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                var r = new Vector2(x - size / 2 + 0.5f, y - size / 2 + 0.5f).magnitude / (size / 2f);
                pixels[y * size + x] = new Color(1f, 1f, 1f, 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.45f, 1f, r)));
            }
            groundTexture.SetPixels32(pixels);
            groundTexture.Apply();
            groundMaterial = new Material(Shader.Find("Universal Render Pipeline/Lit")) { hideFlags = HideFlags.HideAndDontSave };
            groundMaterial.SetTexture("_BaseMap", groundTexture);
            // The grid, as a detail map (albedo x2: 0.5 is no change), so it can slide under the fade.
            const int cell = 32;
            gridTexture = new Texture2D(cell, cell, TextureFormat.RGBA32, true) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 4 };
            var grid = new Color32[cell * cell];
            for (int y = 0; y < cell; y++)
            for (int x = 0; x < cell; x++)
                grid[y * cell + x] = x == 0 || y == 0 ? new Color32(96, 96, 96, 255) : new Color32(128, 128, 128, 255);
            gridTexture.SetPixels32(grid);
            gridTexture.Apply(true);
            groundMaterial.SetTexture("_DetailAlbedoMap", gridTexture);
            groundMaterial.SetFloat("_DetailAlbedoMapScale", 1f);
            groundMaterial.EnableKeyword("_DETAIL_MULX2");
            groundMaterial.SetColor("_BaseColor", new Color(0.5f, 0.51f, 0.54f));
            groundMaterial.SetFloat("_Smoothness", 0.15f);
            groundMaterial.SetFloat("_Surface", 1f);
            groundMaterial.SetFloat("_Blend", 0f);
            groundMaterial.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            groundMaterial.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            groundMaterial.SetFloat("_ZWrite", 0f);
            groundMaterial.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            groundMaterial.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            ground = EditorUtility.CreateGameObjectWithHideFlags("Ground", HideFlags.HideAndDontSave, typeof(MeshFilter), typeof(MeshRenderer));
            utility.AddSingleGO(ground);
            ground.GetComponent<MeshFilter>().sharedMesh = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
            var renderer = ground.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = groundMaterial;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = true;
        }

        void AddOthers(GameObject source)
        {
            OthersNotes.Clear();
            othersStart = rootStart + Vector3.left * Mathf.Max(0.9f, height * 0.6f);
            // The app first picks the version for the viewer's level (or a safer one that fits), then strips it.
            var version = source;
            try
            {
                version = SdkBridge.VersionFor(source, othersLevel, out var reason);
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
            // Made asleep under a hidden holder in the preview scene, so nothing wakes or lands in the open scene before stripping.
            var holder = EditorUtility.CreateGameObjectWithHideFlags("Others (building)", HideFlags.HideAndDontSave);
            SceneManager.MoveGameObjectToScene(holder, utility.camera.scene);
            holder.SetActive(false);
            others = Object.Instantiate(version, holder.transform, false);
            others.transform.SetParent(null, false);
            Object.DestroyImmediate(holder);
            foreach (var t in others.GetComponentsInChildren<Transform>(true)) t.gameObject.hideFlags = HideFlags.HideAndDontSave;
            others.transform.position = othersStart;
            ApplyLod();
            try { SdkBridge.StripFor(others, othersLevel, OthersNotes); }
            catch (Exception e) { OthersNotes.Add("Couldn't strip it like the app: " + (e.InnerException ?? e).Message); }
            foreach (var a in others.GetComponentsInChildren<Animator>(true)) a.enabled = false;
            others.SetActive(true);
            Reskin(others);
            var synced = AppOnlyPreview.SyncedBones;
            youBones = new Transform[synced.Length];
            othersBones = new Transform[synced.Length];
            if (animator == null || animator.avatar == null || !animator.avatar.isHuman) return;
            for (int i = 0; i < synced.Length; i++)
            {
                var bone = animator.GetBoneTransform(synced[i]);
                if (bone == null) continue;
                var path = AnimationUtility.CalculateTransformPath(bone, instance.transform);
                youBones[i] = bone;
                othersBones[i] = path.Length == 0 ? others.transform : others.transform.Find(path) ?? Named(others.transform, bone.name);
            }
            sent.Clear();
            lastSent = 0;
        }

        bool jumping, resumeLoop, resumePlaying;
        AnimationClip resumeClip;

        /// <summary>A one-off clip (a jump) at the spot the avatar is on, then back to the clip it was playing.</summary>
        internal void PlayOnce(AnimationClip once)
        {
            if (once == null || mode != PreviewMode.Animation) return;
            if (!jumping)
            {
                resumeClip = clip;
                resumeLoop = Loop;
                resumePlaying = Playing;
            }
            Time = 0f;
            Play(once, true);
            Loop = false;
            jumping = true;
        }

        internal bool Jumping => jumping;

        /// <summary>Called when a clip stops on its own (the end of one that doesn't loop).</summary>
        internal Action Ended;

        internal void Play(AnimationClip newClip, bool play)
        {
            jumping = false;
            StopGraph();
            clip = newClip;
            Playing = play && clip != null;
            if (Playing) ShowFrame = false;
            if (clip == null || animator == null || animator.avatar == null) return;
            graph = PlayableGraph.Create("Avatar Creator preview");
            graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            clipPlayable = AnimationClipPlayable.Create(graph, clip);
            clipPlayable.SetApplyFootIK(true);
            AnimationPlayableOutput.Create(graph, "Preview", animator).SetSourcePlayable(clipPlayable);
            Time = Mathf.Clamp(Time, 0f, clip.length);
            Evaluate();
        }

        internal void Stop()
        {
            Playing = false;
            ShowFrame = false;
            Time = 0f;
            Play(null, false);
            Show(Source);
        }

        internal void Draw(Rect rect)
        {
            if (instance == null) return;
            Aim();
            utility.BeginPreview(rect, GUIStyle.none);
            Shift(rect);
            DrawHighlight();
            utility.Render(true);
            utility.EndAndDrawPreview(rect);
            DrawLabels(rect);
        }

        double lastAim;
        Vector3 followAt;
        bool followSet;

        // Between the knuckles and the fingertips: the index's middle bone, else any finger's, else the hand (no fingers).
        static readonly int[] MiddleBones = { 4, 7, 10, 13 };

        /// <summary>The middle of a hand: its fingers' roots, else the hand bone (an avatar without finger bones).</summary>
        Vector3? HandAt(int side)
        {
            if (handPoses != null && handPoses.Hands[side] != null) return HandMiddle(side);
            var hand = animator != null && animator.isHuman ? animator.GetBoneTransform(side == 0 ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand) : null;
            return hand != null ? hand.position : (Vector3?)null;
        }

        Vector3 HandMiddle(int side)
        {
            foreach (int b in MiddleBones)
                if (handPoses.Bones[side, b] != null) return handPoses.Bones[side, b].position;
            return handPoses.Hands[side].position;
        }

        /// <summary>Places the camera, lights and floor for the next render.</summary>
        void Aim()
        {
            var center = instance.transform.position + Vector3.up * height * 0.55f;
            // A desktop player: the app's third-person camera, behind the avatar and turning with it.
            bool thirdPerson = mode == PreviewMode.VR && desktop && others == null && FocusPoint == null && !EyeEdit && !FocusHands;
            var aimNow = EditorApplication.timeSinceStartup;
            float aimDt = (float)Math.Min(0.1, aimNow - lastAim);
            lastAim = aimNow;
            if (thirdPerson)
            {
                // Follows like a game camera: it eases after the avatar's turns and steps instead of being bolted on.
                float ease = 1f - Mathf.Exp(-6f * aimDt);
                // Standing and showing a gesture: round to the front, where the hands can be seen.
                if (!FreeOrbit) Yaw = Mathf.LerpAngle(Yaw, ShowsGestureFront ? Spin + 180f : Spin, ease);
                Pitch = Mathf.Clamp(Pitch, 5f, 40f);
                Pan = Vector2.zero;
                var target = instance.transform.position + Vector3.up * height * 0.65f;
                followAt = followSet && (target - followAt).sqrMagnitude < 25f ? Vector3.Lerp(followAt, target, 1f - Mathf.Exp(-8f * aimDt)) : target;
                followSet = true;
                center = followAt;
            }
            else followSet = false;
            // Flying, the body hangs level behind the head: the camera looks at the hips.
            var flyingHips = flying && animator != null && animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.Hips) : null;
            if (flyingHips != null) center = flyingHips.position;
            var distance = height * (thirdPerson ? 2f : 2.2f) * Zoom;
            if (others != null)
            {
                center = Vector3.Lerp(center, others.transform.position + Vector3.up * height * 0.55f, 0.5f);
                distance *= 1.35f;
            }
            if (FocusPoint is Vector3 focus)
            {
                center = focus;
                distance = FocusDistance;
            }
            else if (EyeEdit && EyeWorld is Vector3 eyeAt)
            {
                center = eyeAt;
                distance = 1.1f * Zoom * height / PlayerHeight;
            }
            else if (FocusFace && (EyeWorld ?? HeadBone?.position) is Vector3 faceAt)
            {
                center = faceAt;
                distance = 0.7f * Zoom * height / PlayerHeight;
            }
            else if (FocusHands && HandAt(0) is Vector3 left && HandAt(1) is Vector3 right)
            {
                // Both hands when they are together (a clap, the heart), else the chosen one.
                bool together = Vector3.Distance(left, right) < 0.35f;
                center = together ? Vector3.Lerp(left, right, 0.5f) : FocusSide == 0 ? left : right;
                distance = (together ? 0.75f : 0.5f) * Zoom;
                handReach = (together ? 0.2f : 0.12f) * Zoom;
                // 2D: the camera isn't orbited by hand there; the hands are seen from the front.
                if (desktop && !FreeOrbit) Yaw = Mathf.LerpAngle(Yaw, instance.transform.eulerAngles.y + 180f + HandYaw, 1f - Mathf.Exp(-6f * aimDt));
            }
            // The orbit glides after the mouse instead of jumping with it.
            if (!cameraShown) { shownYaw = Yaw; shownPitch = Pitch; cameraShown = true; }
            float glide = 1f - Mathf.Exp(-14f * aimDt);
            shownYaw = Mathf.LerpAngle(shownYaw, Yaw, glide);
            shownPitch = Mathf.Lerp(shownPitch, Pitch, glide);
            var rotation = Quaternion.Euler(shownPitch, shownYaw, 0f);
            var camera = utility.camera;
            // Close on a hand, whatever stands between it and the camera (the head, hair, a hat) is cut away.
            camera.nearClipPlane = FocusHands && !EyeEdit && FocusPoint == null ? Mathf.Max(0.05f, distance - handReach) : 0.05f;
            // Placing the eye point: a flat (orthographic) front or side view, like a drawing board.
            camera.orthographic = EyeEdit && FocusPoint == null;
            camera.orthographicSize = 0.17f * Zoom * height / PlayerHeight;
            var ground0 = center;
            center += rotation * new Vector3(Pan.x, Pan.y, 0f);
            lastDistance = distance;
            camera.transform.SetPositionAndRotation(center - rotation * Vector3.forward * distance, rotation);
            utility.lights[0].transform.rotation = Quaternion.Euler(50f, shownYaw + 35f, 0f);
            utility.lights[1].transform.rotation = Quaternion.Euler(20f, shownYaw - 70f, 0f);
            if (ground != null)
            {
                var span = others != null ? Vector3.Distance(instance.transform.position, others.transform.position) : 0f;
                var floor = new Vector3(ground0.x, rootStart.y + 0.001f, ground0.z);
                if (FocusHands) floor = new Vector3(instance.transform.position.x, rootStart.y + 0.001f, instance.transform.position.z);
                ground.transform.SetPositionAndRotation(floor, Quaternion.Euler(90f, 0f, 0f));
                var across = height * 2.6f + span;
                ground.transform.localScale = Vector3.one * across;
                // The grid stays where it is in the world while the disc follows the avatar.
                var tiles = across / GridCell;
                groundMaterial.SetTextureScale("_DetailAlbedoMap", new Vector2(tiles, tiles));
                groundMaterial.SetTextureOffset("_DetailAlbedoMap", new Vector2((floor.x - rootStart.x) / GridCell - tiles * 0.5f, (floor.z - rootStart.z) / GridCell - tiles * 0.5f));
            }
        }

        void DrawLabels(Rect rect)
        {
            if (hoverPath != null && instance != null && instance.transform.Find(hoverPath) is Transform hovered)
            {
                var at = ToScreen(hovered.position, rect);
                if (at.HasValue)
                    GUI.Label(new Rect(at.Value.x + 10f, at.Value.y - 9f, 260f, 18f), hovered.name, new GUIStyle(EditorStyles.whiteBoldLabel));
            }
            if (others != null)
            {
                Label(rect, instance, "You");
                Label(rect, others, "Others");
            }
        }

        /// <summary>Moves the picture by <see cref="ViewShift"/> pixels without changing the view's angle.</summary>
        void Shift(Rect rect)
        {
            var camera = utility.camera;
            camera.aspect = rect.width / Mathf.Max(1f, rect.height);
            var projection = Matrix4x4.Perspective(camera.fieldOfView, camera.aspect, camera.nearClipPlane, camera.farClipPlane);
            projection[0, 2] = -2f * ViewShift / Mathf.Max(1f, rect.width);
            camera.projectionMatrix = projection;
        }

        /// <summary>Drags the camera's target with the cursor: <paramref name="delta"/> pixels in a view <paramref name="viewHeight"/> high.</summary>
        internal void PanBy(Vector2 delta, float viewHeight)
        {
            var metresPerPixel = 2f * lastDistance * Mathf.Tan(utility.camera.fieldOfView * 0.5f * Mathf.Deg2Rad) / Mathf.Max(1f, viewHeight);
            Pan += new Vector2(-delta.x, delta.y) * metresPerPixel;
        }

        /// <summary>Back to the whole avatar: no pan, no zoom.</summary>
        internal void Frame()
        {
            Spin = 0f;
            // Back at once, not swung round.
            shownSpin = spinSpeed = 0f;
            Pan = Vector2.zero;
            Zoom = 1f;
        }

        Vector2? ToScreen(Vector3 world, Rect rect)
        {
            var p = utility.camera.WorldToViewportPoint(world);
            if (p.z <= 0f) return null;
            return new Vector2(rect.x + p.x * rect.width, rect.yMax - p.y * rect.height);
        }

        /// <summary>The pickable or jiggling bone whose drawn bone is nearest the cursor, within 10 pixels; null when none.</summary>
        internal string PickAt(Vector2 at, Rect rect)
        {
            if (instance == null) return null;
            string best = null;
            var bestDistance = 10f;
            foreach (var path in (PickPaths ?? new List<string>()).Concat(JigglingPaths ?? new List<string>()))
            {
                var bone = instance.transform.Find(path);
                if (bone == null) continue;
                foreach (var tail in Tails(bone))
                {
                    var a = ToScreen(bone.position, rect);
                    var b = ToScreen(tail, rect);
                    if (!a.HasValue || !b.HasValue) continue;
                    var d = DistanceToSegment(at, a.Value, b.Value);
                    if (d < bestDistance) { bestDistance = d; best = path; }
                }
            }
            return best;
        }

        static float DistanceToSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            var ab = b - a;
            var t = ab.sqrMagnitude > 1e-4f ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude) : 0f;
            return Vector2.Distance(p, a + ab * t);
        }

        /// <summary>Where a bone ends: each child it carries, or for an end bone a short way on along its parent.</summary>
        static IEnumerable<Vector3> Tails(Transform bone)
        {
            var any = false;
            foreach (Transform child in bone)
            {
                if (child.GetComponent<Renderer>() != null || (child.position - bone.position).sqrMagnitude < 1e-8f) continue;
                any = true;
                yield return child.position;
            }
            if (any) yield break;
            var along = bone.parent != null ? bone.position - bone.parent.position : bone.up * 0.05f;
            yield return bone.position + along.normalized * Mathf.Clamp(along.magnitude * 0.5f, 0.02f, 0.08f);
        }

        internal void HoverAt(Vector2 at, Rect rect)
        {
            hoverPath = PickAt(at, rect);
            hoverHandle = HandleAt(at, rect);
        }

        /// <summary>Sets arm and leg space on the shown copies at once (FlexaBody reads them every frame).</summary>
        /// <summary>The most levels any of the avatar's LOD groups or mesh LODs has (0 without any).</summary>
        internal int LodCount => instance == null ? 0 : Math.Max(
            instance.GetComponentsInChildren<LODGroup>(true).Select(g => g.lodCount).DefaultIfEmpty(0).Max(),
            instance.GetComponentsInChildren<Renderer>(true).Select(r => MeshOf(r)?.lodCount ?? 0).DefaultIfEmpty(0).Max());

        static Mesh MeshOf(Renderer r) => r is SkinnedMeshRenderer skinned ? skinned.sharedMesh : r.GetComponent<MeshFilter>()?.sharedMesh;

        /// <summary>The LOD level shown (-1: the camera's distance picks, as in the app).</summary>
        internal int ForcedLod
        {
            get => forcedLod;
            set
            {
                forcedLod = value;
                ApplyLod();
            }
        }

        int forcedLod = -1;

        void ApplyLod()
        {
            foreach (var copy in new[] { instance, others })
                if (copy != null)
                {
                    foreach (var group in copy.GetComponentsInChildren<LODGroup>(true))
                        group.ForceLOD(forcedLod < group.lodCount ? forcedLod : group.lodCount - 1);
                    // Mesh LODs (Optimize's Full bake makes them): -1 lets the camera's distance pick.
                    foreach (var r in copy.GetComponentsInChildren<Renderer>(true))
                        if (MeshOf(r) is Mesh mesh && mesh.lodCount > 1)
                            r.forceMeshLod = (short)(forcedLod < 0 ? -1 : Math.Min(forcedLod, mesh.lodCount - 1));
                }
        }

        /// <summary>Triangles drawn at LOD <paramref name="level"/>: its renderers in every LOD group, and any renderer in none.</summary>
        internal int LodTriangles(int level)
        {
            if (instance == null) return 0;
            var inGroups = new HashSet<Renderer>();
            int count = 0;
            foreach (var group in instance.GetComponentsInChildren<LODGroup>(true))
            {
                var lods = group.GetLODs();
                for (int i = 0; i < lods.Length; i++)
                    foreach (var r in lods[i].renderers)
                    {
                        if (r == null) continue;
                        inGroups.Add(r);
                        if (i == Mathf.Min(level, lods.Length - 1)) count += Triangles(r);
                    }
            }
            foreach (var r in instance.GetComponentsInChildren<Renderer>(true))
                if (!inGroups.Contains(r)) count += Triangles(r, Math.Max(0, level));
            return count;
        }

        static int Triangles(Renderer r, int level = 0)
        {
            var mesh = MeshOf(r);
            if (mesh == null) return 0;
            long indices = 0;
            var lod = Math.Min(level, mesh.lodCount - 1);
            for (int s = 0; s < mesh.subMeshCount; s++) indices += lod > 0 ? mesh.GetLod(s, lod).indexCount : mesh.GetIndexCount(s);
            return (int)(indices / 3);
        }

        internal void SetBodySpace(int arm, int leg)
        {
            foreach (var copy in new[] { instance, others })
                if (copy != null) BodyVolumes.Live(copy, arm, leg);
            flexa?.RescanBodyShape();
        }

        /// <summary>Draws the body shape FlexaBody keeps the arms out of.</summary>
        internal bool ShowVolumes;

        void DrawVolumes()
        {
            if (!ShowVolumes) return;
            var sphere = Resources.GetBuiltinResource<Mesh>("Sphere.fbx");
            dotColor ??= new MaterialPropertyBlock();
            dotColor.SetColor("_Color", new Color(0.3f, 0.85f, 1f, 0.16f));
            foreach (var volume in instance.GetComponentsInChildren<Transform>(true))
                if (volume.name.StartsWith(SideQuest.FlexaBody.AvatarSystem.BodyVolumePrefix))
                    utility.DrawMesh(sphere, volume.localToWorldMatrix * Matrix4x4.Scale(Vector3.one * 2f), chainMaterial, 0, dotColor);
        }

        void DrawHighlight()
        {
            if (instance == null) return;
            EnsureChainMaterial();
            DrawVolumes();
            DrawHandles();
            DrawEye();
            DrawChain();
            DrawSkeleton();
        }

        void DrawSkeleton()
        {
            if (!ShowBones || animator == null || animator.avatar == null || !animator.avatar.isHuman) return;
            dotColor ??= new MaterialPropertyBlock();
            var left = new Color(0.35f, 0.62f, 1f, 0.9f);
            var right = new Color(1f, 0.45f, 0.72f, 0.9f);
            var centre = new Color(0.45f, 0.92f, 0.72f, 0.9f);
            for (var b = HumanBodyBones.Hips; b < HumanBodyBones.LastBone; b++)
            {
                var bone = animator.GetBoneTransform(b);
                if (bone == null) continue;
                var name = b.ToString();
                DrawBone(bone, name.StartsWith("Left") ? left : name.StartsWith("Right") ? right : centre, 0.6f);
            }
        }

        void EnsureChainMaterial()
        {
            if (chainMaterial == null)
            {
                chainMaterial = new Material(Shader.Find("Hidden/Internal-Colored")) { hideFlags = HideFlags.HideAndDontSave };
                chainMaterial.SetColor("_Color", new Color(1f, 0.8f, 0.1f));
                chainMaterial.SetInt("_ZTest", (int)UnityEngine.Rendering.CompareFunction.Always);
                chainMaterial.SetInt("_ZWrite", 0);
                chainMaterial.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                chainMaterial.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                chainMaterial.renderQueue = 4000;
            }
        }

        static Mesh boneMesh;

        /// <summary>An octahedral bone from z 0 to 1 (widest a tenth along), as Blender and Unity draw bones.</summary>
        static Mesh BoneMesh()
        {
            if (boneMesh != null) return boneMesh;
            const float w = 0.1f;
            var v = new[]
            {
                new Vector3(0f, 0f, 0f), new Vector3(-w, -w, w), new Vector3(w, -w, w), new Vector3(w, w, w), new Vector3(-w, w, w), new Vector3(0f, 0f, 1f),
            };
            var tris = new[] { 0, 2, 1, 0, 3, 2, 0, 4, 3, 0, 1, 4, 5, 1, 2, 5, 2, 3, 5, 3, 4, 5, 4, 1 };
            boneMesh = new Mesh { name = "Avatar Creator bone", hideFlags = HideFlags.HideAndDontSave, vertices = v, triangles = tris };
            boneMesh.RecalculateNormals();
            return boneMesh;
        }

        void DrawBone(Transform bone, Color color, float grow = 1f)
        {
            dotColor.SetColor("_Color", color);
            foreach (var tail in Tails(bone))
            {
                var along = tail - bone.position;
                var length = along.magnitude;
                if (length < 1e-4f) continue;
                var up = Mathf.Abs(Vector3.Dot(along / length, Vector3.up)) > 0.95f ? Vector3.forward : Vector3.up;
                // Blender's proportions (widest a tenth of its length), kept visible on tiny bones and slim on long ones.
                var width = Mathf.Clamp(length, 0.04f, 0.12f) * grow;
                var matrix = Matrix4x4.TRS(bone.position, Quaternion.LookRotation(along, up), new Vector3(width, width, length));
                utility.DrawMesh(BoneMesh(), matrix, chainMaterial, 0, dotColor);
            }
        }

        void DrawChain()
        {
            dotColor ??= new MaterialPropertyBlock();
            var green = new Color(0.35f, 0.9f, 0.45f, 0.85f);
            var grey = new Color(0.72f, 0.75f, 0.82f, 0.55f);
            var yellow = new Color(1f, 0.8f, 0.1f, 0.95f);
            var white = new Color(1f, 1f, 1f, 1f);
            var adding = new HashSet<string>(HighlightPaths ?? new List<string>());
            if (PickPaths != null)
                foreach (var path in PickPaths)
                {
                    var bone = instance.transform.Find(path);
                    if (bone == null || adding.Contains(path)) continue;
                    var hot = path == hoverPath || path == ListHoverPath;
                    DrawBone(bone, hot ? white : grey, hot ? 1.3f : 1f);
                }
            if (JigglingPaths != null)
                foreach (var path in JigglingPaths)
                    if (instance.transform.Find(path) is Transform bone)
                    {
                        var hot = path == hoverPath || path == ListHoverPath;
                        DrawBone(bone, path == SelectedBonePath ? white : hot ? Color.Lerp(green, white, 0.5f) : green, path == SelectedBonePath || hot ? 1.35f : 1f);
                    }
            foreach (var path in adding)
                if (instance.transform.Find(path) is Transform bone) DrawBone(bone, yellow, 1.15f);
        }

        void Label(Rect rect, GameObject copy, string text)
        {
            var point = utility.camera.WorldToViewportPoint(copy.transform.position);
            if (point.z <= 0f) return;
            var at = new Vector2(rect.x + point.x * rect.width, rect.yMax - point.y * rect.height + 6f);
            GUI.Label(new Rect(at.x - 40f, at.y, 80f, 18f), text, new GUIStyle(EditorStyles.whiteBoldLabel) { alignment = TextAnchor.UpperCenter });
        }

        void Tick()
        {
            var now = EditorApplication.timeSinceStartup;
            var dt = (float)Math.Min(0.1, now - lastTick);
            lastTick = now;
            if (instance == null) return;
            if (mode == PreviewMode.Animation && Playing && clip != null)
            {
                Time += dt * Speed;
                if (Time > clip.length)
                {
                    if (Loop) Time %= Mathf.Max(0.01f, clip.length);
                    else if (jumping)
                    {
                        // Back to what it did before: the clip, playing or paused, or standing at rest.
                        Loop = resumeLoop;
                        Time = 0f;
                        if (resumeClip != null) Play(resumeClip, resumePlaying);
                        else Stop();
                        Ended?.Invoke();
                    }
                    else
                    {
                        Time = clip.length;
                        Playing = false;
                        Ended?.Invoke();
                    }
                }
            }
            if (mode == PreviewMode.VR && Desktop && DriveDesktop(dt))
            {
                if (eyeMarker != null) eyeMarker.SetActive(false);
                if (!ApplyEmote(Playing ? dt : 0f))
                {
                    ShowGestures(dt);
                    PoseHands();
                    FitHeart(dt);
                }
                Network(now);
                FollowLimbs();
                TickFace(dt);
                TickJiggle(now);
                Changed?.Invoke();
                return;
            }
            if (mode == PreviewMode.VR)
            {
                if (flexa != null)
                {
                    Pose head, left, right;
                    if (Handles)
                    {
                        head = HandlePoses[0];
                        left = HandlePoses[1];
                        right = HandlePoses[2];
                    }
                    else
                    {
                        if (Playing) TrackTime += dt * Speed;
                        if (Recording != null) Recording.Evaluate(TrackTime, PlayerHeight * EyeShare, out head, out left, out right);
                        else MotionTracks.Evaluate(Track, TrackTime, PlayerHeight * EyeShare, out head, out left, out right);
                        if (Recording == null && Track == MotionTracks.Idle) HangHands(ref left, ref right, dt);
                        DriveHead(ref head, ref left, ref right, dt);
                        SeatHead(ref head, ref left, ref right);
                        FlyPoses(ref head, ref left, ref right, dt);
                    }
                    legsLive = false;
                    if (seated || flying) flexa.SetLegs(legAnkles, legKnees, legFeet, 0f);
                    else if (Handles || !Drive(dt)) WalkLegs();
                    if (Handles) PosedLegs();
                    try
                    {
                        flexa.Tick(head, left, right, dt);
                        // The player turns with the stick (Q/E): the view and the 2D camera follow FlexaBody's rig.
                        Spin = flexa.RigRotation.eulerAngles.y;
                        var hips = animator != null && animator.avatar != null && animator.avatar.isHuman ? animator.GetBoneTransform(HumanBodyBones.Hips) : null;
                        if (hips != null && float.IsNaN(hips.position.x)) throw new InvalidOperationException("it posed the avatar at an invalid position (NaN). See the Check step.");
                    }
                    catch (Exception e)
                    {
                        Debug.LogException(e);
                        VrError = "FlexaBody stopped while posing it: " + e.Message;
                        flexa.Dispose();
                        flexa = null;
                    }
                    if (eyeMarker != null && flexa != null)
                    {
                        // Off while the face moves: it sits on the face.
                        eyeMarker.SetActive(ShowEye && !Talk && !Eyes);
                        eyeMarker.transform.position = flexa.EyeWorld;
                    }
                }
                if (!ApplyEmote(Playing ? dt : 0f)) PoseHands();
                Network(now);
                FollowLimbs();
                TickFace(dt);
                TickJiggle(now);
                Changed?.Invoke();
                return;
            }
            if (TPose && !Playing && !jumping) PoseT();
            else if (RelaxAtRest && !Playing && !ShowFrame && !jumping) Relax();
            else if (graph.IsValid()) Evaluate();

            var root = rootStart;
            var turn = rootTurn;
            if (Circle && clip != null)
            {
                if (Playing && !jumping) circleAlong += dt * Speed * ClipSpeed(clip);
                // Round a circle to the right, starting at the spot it stands on, facing along the path.
                var radius = Mathf.Max(1.2f, height * 1.3f);
                var angle = circleAlong / radius;
                root = rootStart + rootTurn * new Vector3(radius * (1f - Mathf.Cos(angle)), 0f, radius * Mathf.Sin(angle));
                turn = rootTurn * Quaternion.Euler(0f, angle * Mathf.Rad2Deg, 0f);
            }
            else if (MoveWithClip && Playing && clip != null)
            {
                var travel = clip.averageSpeed.magnitude * Time;
                root += rootTurn * Vector3.forward * travel;
            }
            FollowSpin(dt);
            var spun = Quaternion.Euler(0f, shownSpin, 0f);
            instance.transform.SetPositionAndRotation(rootStart + spun * (root - rootStart), spun * turn);
            if (!ApplyEmote(Playing ? dt : 0f)) PoseHands();
            Network(now);
            FollowLimbs();
            TickFace(dt);
            TickJiggle(now);
            Changed?.Invoke();
        }

        /// <summary>"Walk with stick": the walk clip sampled on the copy gives FlexaBody its legs while the play space moves on.</summary>
        /// <summary>A clip's travel speed for this avatar: humanoid clips move in human units, scaled as the app's locomotion does.</summary>
        float ClipSpeed(AnimationClip c) =>
            c.averageSpeed.magnitude * (c.humanMotion && animator != null ? animator.humanScale * instance.transform.lossyScale.y : 1f);

        void WalkLegs()
        {
            // "Walk with stick": the stick held forward, the walk slot on the legs; else FlexaBody's own standing feet.
            bool walking = Track == MotionTracks.Walk && Recording == null && !Handles;
            if (walking && SlotClip != null)
            {
                driving = true;
                ShowSlot = BS.BSAvatarLocomotion.Slot.Walk;
                if (Drive(UnityEngine.Time.deltaTime > 0f ? Mathf.Min(0.1f, UnityEngine.Time.deltaTime) : 0.016f)) return;
            }
            flexa.SetLegs(legAnkles, legKnees, legFeet, 0f);
        }

        Transform[] humanBones;
        Quaternion[] savedRotations;
        Vector3 savedHips;

        /// <summary>
        /// Poses the avatar with the leg clip at <paramref name="time"/> only while <paramref name="read"/> takes the legs, then puts
        /// every human bone back, as the app's locomotion does: FlexaBody doesn't drive them all (chest, jaw, fingers).
        /// </summary>
        void SampleLegs(float time, Action read)
        {
            if (humanBones == null)
            {
                humanBones = Enumerable.Range(0, (int)HumanBodyBones.LastBone).Select(b => animator.GetBoneTransform((HumanBodyBones)b)).Where(t => t != null).ToArray();
                savedRotations = new Quaternion[humanBones.Length];
            }
            for (int i = 0; i < humanBones.Length; i++) savedRotations[i] = humanBones[i].localRotation;
            var hips = animator.GetBoneTransform(HumanBodyBones.Hips);
            if (hips != null) savedHips = hips.localPosition;
            walkPlayable.SetTime(time);
            walkGraph.Evaluate();
            read();
            for (int i = 0; i < humanBones.Length; i++) humanBones[i].localRotation = savedRotations[i];
            if (hips != null) hips.localPosition = savedHips;
        }

        /// <summary>Hands FlexaBody the sampled legs, moved by <paramref name="place"/> / <paramref name="turn"/>.</summary>
        void Legs(Func<Vector3, Vector3> place, Func<Quaternion, Quaternion> turn, Vector3 forward)
        {
            float scale = instance.transform.localScale.x;
            for (int i = 0; i < 2; i++)
            {
                var foot = animator.GetBoneTransform(i == 0 ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot);
                var knee = animator.GetBoneTransform(i == 0 ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg);
                if (foot == null || knee == null) return;
                legAnkles[i] = place(foot.position);
                // The app's knee hint: the clip's knee pushed forward, so a near-straight leg still bends the right way.
                legKnees[i] = place(knee.position) + forward * 0.4f * scale;
                legFeet[i] = turn(foot.rotation * footFrames[i]);
            }
            flexa.SetLegs(legAnkles, legKnees, legFeet, 1f);
            legsLive = true;
        }

        static Transform Named(Transform root, string name)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                if (t.name == name) return t;
            return null;
        }

        // Relaxed A-pose: upper arms this far below horizontal, a little forward; elbows this much bent.
        const float RelaxedArmDown = 62f, RelaxedArmForward = 6f, RelaxedElbow = 12f;
        (Transform bone, Vector3 position, Quaternion rotation)[] restBones;

        /// <summary>The rest pose turned onto the T-pose, as the Builder lines the avatar up with the robot.</summary>
        void PoseT()
        {
            if (!RestPose()) return;
            var bones = BSAvatarFit.HumanBones(instance);
            if (bones != null) AvatarAlignment.Align(instance.transform, bones, AvatarAlignment.TPose());
            for (int side = 0; side < 2; side++)
                if (handPoses != null && Gesture[side] < 0) handPoses.Apply(side, HandGesture.Neutral);
        }

        /// <summary>The avatar's own rest pose (its rig's skeleton). False when it isn't humanoid.</summary>
        bool RestPose()
        {
            if (animator == null || animator.avatar == null || !animator.avatar.isHuman) return false;
            if (restBones == null || restBones.Length == 0 || restBones[0].bone == null)
            {
                var byName = instance.GetComponentsInChildren<Transform>(true).GroupBy(t => t.name).ToDictionary(g => g.Key, g => g.First());
                restBones = animator.avatar.humanDescription.skeleton
                    .Where(sb => byName.ContainsKey(sb.name) && byName[sb.name] != instance.transform)
                    .Select(sb => (byName[sb.name], sb.position, sb.rotation)).ToArray();
            }
            foreach (var (bone, position, rotation) in restBones)
            {
                bone.localPosition = position;
                bone.localRotation = rotation;
            }
            return true;
        }

        /// <summary>The rest pose with the arms down by the sides, the elbows a little bent and the hands relaxed.</summary>
        void Relax()
        {
            if (!RestPose()) return;
            var frame = instance.transform;
            for (int side = 0; side < 2; side++)
            {
                var upper = animator.GetBoneTransform(side == 0 ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm);
                var lower = animator.GetBoneTransform(side == 0 ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
                var hand = animator.GetBoneTransform(side == 0 ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
                if (upper == null || lower == null || hand == null) continue;
                var outward = side == 0 ? -frame.right : frame.right;
                float down = RelaxedArmDown * Mathf.Deg2Rad, forward = RelaxedArmForward * Mathf.Deg2Rad;
                var want = (outward * Mathf.Cos(down) - frame.up * Mathf.Sin(down) + frame.forward * Mathf.Sin(forward)).normalized;
                upper.rotation = Quaternion.FromToRotation(lower.position - upper.position, want) * upper.rotation;
                // The elbow bends forward.
                var along = (hand.position - lower.position).normalized;
                var ahead = Vector3.ProjectOnPlane(frame.forward, along).normalized;
                float bend = RelaxedElbow * Mathf.Deg2Rad;
                lower.rotation = Quaternion.FromToRotation(along, along * Mathf.Cos(bend) + ahead * Mathf.Sin(bend)) * lower.rotation;
                if (handPoses != null && Gesture[side] < 0) handPoses.Apply(side, HandGesture.Neutral);
            }
            PoseHands();
        }

        AvatarEmoteLayer emoteLayer;
        /// <summary>Called when a one-off emote has played to its end.</summary>
        internal Action EmoteEnded;
        /// <summary>The emote playing over the preview (its index in the avatar's menu); -1 for none.</summary>
        internal int EmoteIndex { get; private set; } = -1;
        /// <summary>The menu's toggles as the preview shows them (bit i: toggle i on); -1 for their starting state.</summary>
        internal int MenuToggles = -1;

        /// <summary>Plays the avatar menu's emote <paramref name="index"/> over the preview (the clip or FlexaBody), as the app plays it.</summary>
        internal bool PlayEmote(int index)
        {
            StopEmote();
            if (instance == null || animator == null || !instance.TryGetComponent<BSAvatarMenu>(out var menu)) return false;
            if (menu.emotes == null || index < 0 || index >= menu.emotes.Length) return false;
            emoteLayer = AvatarEmoteLayer.Create(animator, menu.emotes[index]);
            if (emoteLayer == null) return false;
            emoteFrom = null;
            EmoteIndex = index;
            playingBeforeEmote = Playing;
            Playing = true;
            ShowFrame = false;
            return true;
        }

        internal void StopEmote()
        {
            if (emoteLayer != null) Playing = playingBeforeEmote;
            emoteLayer?.Dispose();
            emoteLayer = null;
            EmoteIndex = -1;
        }

        // Where the avatar stood when the emote began (AvatarMenuPlayer: a full-body or legs emote ends when the wearer moves).
        Vector3? emoteFrom;
        const float EmoteMoveEnds = 0.6f;

        bool MovedOff(float dt)
        {
            var at = instance.transform.position;
            var from = emoteFrom ?? at;
            emoteFrom = at;
            return dt > 0f && new Vector2(at.x - from.x, at.z - from.z).magnitude / dt > EmoteMoveEnds;
        }

        // Paused before the emote: paused (relaxed) again after it.
        bool playingBeforeEmote;

        // True when the emote poses the arms (the hand gesture stays off).
        bool ApplyEmote(float dt)
        {
            if (instance != null && instance.TryGetComponent<BSAvatarMenu>(out var menu))
                menu.Apply(MenuToggles < 0 ? menu.DefaultToggles() : MenuToggles, EmoteIndex);
            if (emoteLayer == null) return false;
            if (emoteLayer.Emote.part != BSAvatarMenu.Part.UpperBody && MovedOff(dt))
            {
                StopEmote();
                EmoteEnded?.Invoke();
                return false;
            }
            emoteLayer.Apply(dt * Speed, 1f);
            var arms = emoteLayer.Emote.part != BSAvatarMenu.Part.Legs;
            if (emoteLayer.Finished)
            {
                StopEmote();
                EmoteEnded?.Invoke();
            }
            return arms;
        }

        /// <summary>The picked gestures; in VR a hand without one relaxes as the app's controller hands do.</summary>
        void PoseHands()
        {
            if (handPoses == null) return;
            for (int side = 0; side < 2; side++)
                if (Gesture[side] >= 0 && Gesture[side] < handPoses.Poses.GetLength(1)) handPoses.Apply(side, Gesture[side]);
                else if (mode == PreviewMode.VR) handPoses.Apply(side, HandGesture.Neutral);
        }

        /// <summary>Extra limbs copying their humanoid limb (<see cref="BS.BSLimbFollow"/>): in edit mode nothing runs them.</summary>
        void FollowLimbs()
        {
            foreach (var copy in new[] { instance, others })
                if (copy != null)
                    foreach (var follow in copy.GetComponentsInChildren<BS.BSLimbFollow>(true)) follow.Apply();
        }

        /// <summary>What another player gets: the synced bones every 1/30 s, shown <see cref="AppOnlyPreview.RemoteDelay"/> late.</summary>
        void Network(double now)
        {
            if (others == null || youBones.Length == 0 || youBones[0] == null) return;
            others.transform.localScale = instance.transform.localScale;
            others.transform.position = othersStart + (instance.transform.position - rootStart);
            if (now - lastSent >= SendInterval)
            {
                lastSent = now;
                var rotations = new Quaternion[youBones.Length];
                for (int i = 0; i < youBones.Length; i++)
                    if (youBones[i] != null) rotations[i] = i == 0 ? youBones[i].rotation : youBones[i].localRotation;
                sent.Add((now, youBones[0].position - instance.transform.position, rotations));
                while (sent.Count > 2 && now - sent[1].time > 1.0) sent.RemoveAt(0);
            }
            if (sent.Count == 0) return;
            var shown = now - AppOnlyPreview.RemoteDelay;
            int after = sent.FindIndex(s => s.time >= shown);
            if (after < 0) after = sent.Count - 1;
            int before = Mathf.Max(0, after - 1);
            var a = sent[before];
            var b = sent[after];
            float t = b.time > a.time ? Mathf.Clamp01((float)((shown - a.time) / (b.time - a.time))) : 1f;
            for (int i = 0; i < othersBones.Length; i++)
            {
                if (othersBones[i] == null) continue;
                var rotation = Quaternion.Slerp(a.rotations[i], b.rotations[i], t);
                if (i == 0)
                {
                    othersBones[i].SetPositionAndRotation(others.transform.position + Vector3.Lerp(a.hip, b.hip, t), rotation);
                }
                else othersBones[i].localRotation = rotation;
            }
        }

        void TickJiggle(double now)
        {
            if (jiggleOwned && Lookup != null && !ReferenceEquals(Lookup.GetValue(null), ownedState))
            {
                // Someone else (a test run, the Bake Test window) reset the shared jiggle state: take it back.
                jiggleOwned = false;
                if (running == this) running = null;
                StartJiggle();
            }
            if (jiggleOwned && rigs.Length > 0)
            {
                var t = now - startTime;
                JigglePhysics.ScheduleSimulate(t, UnityEngine.Time.fixedDeltaTime);
                JigglePhysics.SchedulePose(t);
                JigglePhysics.CompletePose();
            }
        }

        void Evaluate()
        {
            clipPlayable.SetTime(Time);
            graph.Evaluate();
        }

        void StartJiggle()
        {
            var copies = others != null ? new[] { instance, others } : new[] { instance };
            rigs = NoJiggle ? Array.Empty<JiggleRig>() : copies.SelectMany(c => c.GetComponentsInChildren<JiggleRig>(true)).Where(r => r.enabled && r.gameObject.activeInHierarchy).ToArray();
            if (rigs.Length == 0 || EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (running != null && running != this) running.StopJiggle();
            if (!jiggleOwned)
            {
                const BindingFlags shared = BindingFlags.Static | BindingFlags.NonPublic;
                typeof(JigglePhysics).GetMethod("Initialize", shared)?.Invoke(null, null);
                typeof(JiggleTreeSegment).GetMethod("Initialize", shared)?.Invoke(null, null);
                // Its spare transforms (for chain ends) are only set up on entering Play: after a recompile every update would throw.
                jiggleOwned = true;
                ownedState = Lookup?.GetValue(null);
                running = this;
                startTime = EditorApplication.timeSinceStartup;
            }
            SpareTransforms(copies.Sum(c => c.GetComponentsInChildren<Transform>(true).Length) * 2 + 64);
            foreach (var rig in rigs)
            {
                try { rig.OnInitialize(); }
                catch (Exception e) { Debug.LogWarning($"[Avatar Creator] Jiggle rig on {rig.name} can't run: {e.Message}"); }
            }
        }

        /// <summary>
        /// JigglePhysics fills chain ends with spare transforms it makes on entering Play (with DontDestroyOnLoad, which throws in
        /// edit mode): make enough hidden, unsaved ones up front.
        /// </summary>
        static void SpareTransforms(int count)
        {
            var field = typeof(JiggleMemoryBus).GetField("dummyTransforms", BindingFlags.Static | BindingFlags.NonPublic);
            if (field == null) return;
            var list = field.GetValue(null) as List<Transform> ?? new List<Transform>();
            list.RemoveAll(t => t == null);
            while (list.Count < count)
                list.Add(EditorUtility.CreateGameObjectWithHideFlags($"JigglePhysicsDummyTransform{list.Count}", HideFlags.HideAndDontSave).transform);
            field.SetValue(null, list);
        }

        void StopJiggle()
        {
            if (!jiggleOwned) return;
            JigglePhysics.CompleteSimulation();
            JigglePhysics.CompletePose();
            foreach (var rig in rigs)
                if (rig != null) rig.OnRemove();
            JigglePhysics.SchedulePose(EditorApplication.timeSinceStartup - startTime);
            JigglePhysics.CompletePose();
            JigglePhysics.Dispose();
            jiggleOwned = false;
            if (running == this) running = null;
        }

        void StopGraph()
        {
            if (graph.IsValid()) graph.Destroy();
        }

        void ClearInstance()
        {
            ShowHeadAgain();
            StopEmote();
            Array.Clear(hangGrip, 0, hangGrip.Length);
            humanBones = null;
            StopGraph();
            StopJiggle();
            rigs = Array.Empty<JiggleRig>();
            if (walkGraph.IsValid()) walkGraph.Destroy();
            StopSlots();
            flexa?.Dispose();
            flexa = null;
            if (eyeMarker != null) Object.DestroyImmediate(eyeMarker);
            if (eyeMaterial != null) Object.DestroyImmediate(eyeMaterial);
            if (others != null) Object.DestroyImmediate(others);
            eyeMarker = others = null;
            eyeMaterial = null;
            if (instance != null) Object.DestroyImmediate(instance);
            instance = null;
            animator = null;
            handPoses = null;
            youBones = othersBones = Array.Empty<Transform>();
            sent.Clear();
        }

        void OnPlayMode(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.ExitingEditMode) ClearInstance();
            else if (change == PlayModeStateChange.EnteredEditMode) Show(Source);
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            AssemblyReloadEvents.beforeAssemblyReload -= Dispose;
            EditorApplication.playModeStateChanged -= OnPlayMode;
            EditorApplication.update -= Tick;
            ClearInstance();
            if (chainMaterial != null) Object.DestroyImmediate(chainMaterial);
            if (groundMaterial != null) Object.DestroyImmediate(groundMaterial);
            if (groundTexture != null) Object.DestroyImmediate(groundTexture);
            if (gridTexture != null) Object.DestroyImmediate(gridTexture);
            utility.Cleanup();
        }
    }
}
