using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BS.SDKEditor.Objects
{
    /// <summary>
    /// The scene of Align (<see cref="AvatarAlignmentWindow"/>): a stage of its own in the Scene view, so the scenes that are open
    /// stay as they are and come back when it closes. It holds the SDK's robot as a ghost in the T-pose, which can't be picked or
    /// changed, and an unlinked copy of the avatar prefab over it, scaled to the robot's size (the scale is only for showing: the
    /// alignment is the bones' turns). Nothing on the copy runs. The prefab itself is never touched.
    /// </summary>
    internal sealed class AvatarAlignmentStage : PreviewSceneStage
    {
        /// <summary>Just before a stage closes, while its copy is still there to save from.</summary>
        internal static event Action<AvatarAlignmentStage> Closing;

        // Serialized, so a stage that outlives a script reload still knows its parts.
        [SerializeField] GameObject _prefab;
        [SerializeField] GameObject _avatar;
        [SerializeField] GameObject _robot;
        [SerializeField] Transform[] _bones;
        [SerializeField] Transform[] _robotBones;
        [SerializeField] Quaternion[] _import;
        [SerializeField] bool[] _imported;
        [SerializeField] string _problem;
        [NonSerialized] List<BSContentSetup.FitBone> _pose;
        [NonSerialized] AvatarAlignment.Aim[] _robotAims;
        [NonSerialized] Quaternion?[] _importPose;

        internal GameObject Prefab => _prefab;
        /// <summary>The avatar's copy.</summary>
        internal GameObject Avatar => _avatar;
        internal GameObject Robot => _robot;
        /// <summary>The copy's humanoid bones, indexed by <see cref="HumanBodyBones"/>.</summary>
        internal Transform[] Bones => _bones;
        /// <summary>What is missing, in plain words; null when nothing is.</summary>
        internal string Problem => string.IsNullOrEmpty(_problem) ? null : _problem;

        /// <summary>The prefab's own pose: each bone's local rotation (null where the avatar has none).</summary>
        internal Quaternion?[] ImportPose
        {
            get
            {
                if (_importPose != null || _import == null || _imported == null) return _importPose;
                _importPose = new Quaternion?[_import.Length];
                for (var i = 0; i < _import.Length && i < _imported.Length; i++)
                {
                    if (_imported[i]) _importPose[i] = _import[i];
                }
                return _importPose;
            }
        }

        /// <summary>Where the robot's bones point in the T-pose; null without the robot.</summary>
        internal AvatarAlignment.Aim[] RobotAims
        {
            get
            {
                if (_robotAims == null && _robot != null && _robotBones != null && _robotBones.Length > 0)
                    _robotAims = AvatarAlignment.Measure(_robot.transform, _robotBones);
                return _robotAims;
            }
        }

        internal bool IsReady => _prefab != null && _avatar != null && _bones != null && _bones.Length == (int)HumanBodyBones.LastBone && ImportPose != null;

        /// <summary>A stage for <paramref name="prefab"/>, its copy in <paramref name="pose"/> (an alignment) when there is one. Open it with StageUtility.GoToStage.</summary>
        internal static AvatarAlignmentStage Create(GameObject prefab, IEnumerable<BSContentSetup.FitBone> pose)
        {
            var stage = CreateInstance<AvatarAlignmentStage>();
            stage.hideFlags = HideFlags.DontSave;
            stage._prefab = prefab;
            stage._pose = pose != null ? new List<BSContentSetup.FitBone>(pose) : null;
            return stage;
        }

        protected override bool OnOpenStage()
        {
            if (!base.OnOpenStage()) return false;
            if (_prefab == null)
            {
                _problem = "The avatar's prefab is gone.";
                return true;
            }
            try
            {
                Build();
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                _problem = "The alignment view couldn't be made: " + e.Message;
            }
            return true;
        }

        protected override void OnCloseStage()
        {
            try
            {
                Closing?.Invoke(this);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }
            _avatar = _robot = null;
            _bones = _robotBones = null;
            _robotAims = null;
            base.OnCloseStage();
        }

        protected override GUIContent CreateHeaderContent() =>
            new GUIContent("Align " + (_prefab != null ? _prefab.name : "avatar"), AssetPreview.GetMiniTypeThumbnail(typeof(UnityEngine.Avatar)));

        protected override void OnFirstTimeOpenStageInSceneView(SceneView sceneView)
        {
            base.OnFirstTimeOpenStageInSceneView(sceneView);
            // From the front, the whole robot in view.
            var bounds = new Bounds(new Vector3(0f, 0.9f, 0f), new Vector3(1.8f, 1.8f, 0.5f));
            if (_robot != null)
            {
                var renderers = _robot.GetComponentsInChildren<Renderer>(true);
                if (renderers.Length > 0)
                {
                    bounds = renderers[0].bounds;
                    foreach (var renderer in renderers) bounds.Encapsulate(renderer.bounds);
                }
            }
            sceneView.LookAt(bounds.center, Quaternion.LookRotation(Vector3.back), bounds.extents.magnitude, false, true);
        }

        void Build()
        {
            var light = new GameObject("Light").AddComponent<Light>();
            SceneManager.MoveGameObjectToScene(light.gameObject, scene);
            light.type = LightType.Directional;
            light.intensity = 1.1f;
            light.shadows = LightShadows.None;
            // From in front of the avatar, above and a little to one side.
            light.transform.rotation = Quaternion.Euler(35f, 160f, 0f);

            var holder = new GameObject("Holder");
            SceneManager.MoveGameObjectToScene(holder, scene);
            try
            {
                _robot = GhostRobot.Create(holder.transform, true);
                if (_robot != null)
                {
                    _robot.transform.SetParent(null, false);
                    _robotBones = BSAvatarFit.HumanBones(_robot);
                    if (_robotBones != null) AvatarAlignment.PoseRobot(_robot.transform, _robotBones);
                    // It is only there to line up with.
                    SceneVisibilityManager.instance.DisablePicking(_robot, true);
                    foreach (var part in _robot.GetComponentsInChildren<Transform>(true)) part.gameObject.hideFlags |= HideFlags.NotEditable;
                }
                if (RobotAims == null) _problem = "The SDK's robot is missing, so there is nothing to line up with. Reinstall the Creator SDK.";

                // Made under an inactive parent, so nothing on it wakes; it stays quiet once it is out.
                holder.SetActive(false);
                var copy = UnityEngine.Object.Instantiate(_prefab, holder.transform);
                copy.name = _prefab.name;
                Quieten(copy);
                copy.transform.SetParent(null, false);
                _avatar = copy;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(holder);
            }

            var bones = BSAvatarFit.HumanBones(_avatar);
            if (bones == null)
            {
                _problem = "It needs a humanoid rig: an Animator on the prefab's root, with a model whose Rig is set to Humanoid.";
                return;
            }
            _bones = bones;
            _import = new Quaternion[bones.Length];
            _imported = new bool[bones.Length];
            for (var i = 0; i < bones.Length; i++)
            {
                if (bones[i] == null || bones[i] == _avatar.transform) continue;
                _import[i] = bones[i].localRotation;
                _imported[i] = true;
            }
            _importPose = null;
            PlaceOverRobot();
            if (_pose != null) AvatarFits.Apply(_avatar.transform, _bones, _pose);
        }

        /// <summary>The copy scaled to the robot's hip height, its hips on the robot's: only so the two can be compared.</summary>
        void PlaceOverRobot()
        {
            var hips = _bones[(int)HumanBodyBones.Hips];
            if (hips == null) return;
            var robotHips = _robotBones != null ? _robotBones[(int)HumanBodyBones.Hips] : null;
            var robotHeight = robotHips != null ? robotHips.position.y - _robot.transform.position.y : 0.9f;
            var height = hips.position.y - _avatar.transform.position.y;
            if (height > 1e-4f && robotHeight > 1e-4f && !float.IsInfinity(robotHeight / height))
                _avatar.transform.localScale *= robotHeight / height;
            var target = robotHips != null ? robotHips.position : new Vector3(0f, robotHeight, 0f);
            _avatar.transform.position += target - hips.position;
        }

        /// <summary>Nothing on the copy runs, moves its bones, collides or draws through a camera of its own.</summary>
        static void Quieten(GameObject copy)
        {
            foreach (var behaviour in copy.GetComponentsInChildren<Behaviour>(true))
            {
                // Null where a script is missing.
                if (behaviour != null) behaviour.enabled = false;
            }
            foreach (var collider in copy.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
            foreach (var cloth in copy.GetComponentsInChildren<Cloth>(true)) cloth.enabled = false;
        }
    }
}
