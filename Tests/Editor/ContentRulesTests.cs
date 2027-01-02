using System;
using System.Linq;
using System.Reflection;
using BS.Security;
using NUnit.Framework;
using UnityEngine;

namespace BS.SDKEditor.Tests
{
    /// <summary>
    /// The table of what player content may carry (Bridge~/content-components.txt, via ContentRules.g.cs) and the profiles
    /// that judge by it: every type is real; each is kept on other players' copies from the safety level the rules say; the
    /// world owner's powers and what loads other content are never allowed; the web, cameras and the player only at Full Trust.
    /// </summary>
    public class ContentRulesTests
    {
        static bool TypeExists(string name) => AppDomain.CurrentDomain.GetAssemblies().Any(assembly => assembly.GetType(name, false) != null);

        [Test]
        public void EveryTypeInTheTableExists()
        {
            foreach (var name in ContentRules.ObjectComponents.Keys.Concat(ContentRules.AvatarComponents.Keys)
                         .Concat(ContentRules.ObjectAssets).Concat(ContentRules.AvatarAssets).Distinct())
                Assert.IsTrue(TypeExists(name), name + " is not a type");
        }

        [Test]
        public void SeatsAndWhatTheyRequireAreBalancedOnObjects_AndNeverOnAvatars()
        {
            // A seat's attachment takes only whoever presses to sit; the app takes a plain attachment off others' copies.
            foreach (var type in new[] { "BS.BSSeat", "BS.BSPointerRange", "BS.BSAttachedObject" })
            {
                Assert.AreEqual(ContentRole.Balanced, BundleObjectRules.RoleOf(type), type);
                Assert.AreEqual(ContentRole.Refused, BundleAvatarRules.RoleOf(type), type);
            }
        }

        // Pinned (the plan of 2026-12-08): the world owner's powers, and content that loads other content.
        [TestCase("BS.BSSettings")]
        [TestCase("BS.BSSettingsZone")]
        [TestCase("BS.BSPlayerPhysics")]
        [TestCase("BS.BSMovementWatch")]
        [TestCase("BS.BSLowEndRefreshRate")]
        [TestCase("BS.BSTeleporter")]
        [TestCase("BS.BSPortal")]
        [TestCase("BS.BSInstanceJoin")]
        [TestCase("BS.BSGrantXP")]
        [TestCase("BS.BSVerifyHost")]
        [TestCase("BS.BSVerifyGroup")]
        [TestCase("BS.BSQuestHome")]
        [TestCase("BS.BSPassthrough")]
        [TestCase("BS.BSLargeWorld")]
        [TestCase("BS.BSSpawn")]
        [TestCase("BS.BSSpawnerObject")]
        [TestCase("BS.BSSnippet")]
        [TestCase("BS.BSWorldObject")]
        [TestCase("BS.BSWorldOption")]
        [TestCase("BS.BSAssetBundle")]
        [TestCase("BS.BSKitItem")]
        [TestCase("BS.BSKitAsset")]
        [TestCase("BS.BSMegaphoneVolume")]
        [TestCase("BS.BSPlatformFilter")]
        [TestCase("BS.BSSyncedObject")]
        [TestCase("BS.BSStreetView")]
        // Gaussian splats: worlds and snippet bundles only (2026-12-16).
        [TestCase("BS.BSSplat")]
        [TestCase("BS.BSSplatAsset")]
        [TestCase("Unity.Cinemachine.CinemachineBrain")]
        [TestCase("Unity.Cinemachine.CinemachineCamera")]
        [TestCase("UnityEngine.CharacterController")]
        [TestCase("UnityEngine.AI.NavMeshAgent")]
        [TestCase("UnityEngine.Terrain")]
        [TestCase("UnityEngine.AudioListener")]
        [TestCase("UnityEngine.Canvas")]
        public void NeverAllowed(string type)
        {
            Assert.AreEqual(ContentRole.Refused, BundleObjectRules.RoleOf(type), "object");
            Assert.AreEqual(ContentRole.Refused, BundleAvatarRules.RoleOf(type), "avatar");
        }

        // Pinned: what takes an address, shows a camera or a mirror: only at Full Trust, never below.
        [TestCase("BS.BSBrowser")]
        [TestCase("BS.BSVideoPlayer")]
        [TestCase("UnityEngine.Video.VideoPlayer")]
        [TestCase("BS.BSAudioSource")]
        [TestCase("BS.BSGLTF")]
        [TestCase("BS.BSPhotoWall")]
        [TestCase("BS.BSMaterial")]
        [TestCase("BS.BSUIPanel")]
        [TestCase("UnityEngine.Camera")]
        [TestCase("UnityEngine.ReflectionProbe")]
        [TestCase("BS.BSMirror")]
        [TestCase("BS.BSAvatarMirror")]
        [TestCase("BS.BSCameraFeed")]
        [TestCase("BS.BSFeedMonitor")]
        public void OnlyAtFullTrust(string type)
        {
            foreach (var role in new[] { BundleObjectRules.RoleOf(type), BundleAvatarRules.RoleOf(type) })
            {
                Assert.AreEqual(ContentRole.FullTrust, role, type);
                Assert.IsFalse(ContentSafety.RemoteKeeps(role, SafetyLevel.Safe), type);
                Assert.IsFalse(ContentSafety.RemoteKeeps(role, SafetyLevel.Balanced), type);
                Assert.IsTrue(ContentSafety.RemoteKeeps(role, SafetyLevel.FullTrust), type);
            }
        }

        [TestCase("UnityEngine.AudioSource")]
        [TestCase("UnityEngine.Light")]
        [TestCase("UnityEngine.LineRenderer")]
        [TestCase("UnityEngine.TrailRenderer")]
        [TestCase("UnityEngine.Cloth")]
        [TestCase("UnityEngine.Playables.PlayableDirector")]
        [TestCase("Unity.VisualScripting.ScriptMachine")]
        [TestCase("Unity.VisualScripting.StateMachine")]
        [TestCase("Unity.VisualScripting.Variables")]
        public void ScriptsSoundAndLightFromBalanced(string type)
        {
            foreach (var role in new[] { BundleObjectRules.RoleOf(type), BundleAvatarRules.RoleOf(type) })
            {
                Assert.AreEqual(ContentRole.Balanced, role, type);
                Assert.IsFalse(ContentSafety.RemoteKeeps(role, SafetyLevel.Safe), type);
                Assert.IsTrue(ContentSafety.RemoteKeeps(role, SafetyLevel.Balanced), type);
            }
        }

        [TestCase("UnityEngine.MeshRenderer")]
        [TestCase("UnityEngine.SkinnedMeshRenderer")]
        [TestCase("UnityEngine.SpriteMask")]
        [TestCase("UnityEngine.BillboardRenderer")]
        [TestCase("UnityEngine.ParticleSystem")]
        [TestCase("GatorDragonGames.JigglePhysics.JiggleRig")]
        [TestCase("BS.BSText")]
        [TestCase("BS.BSContentVariants")]
        public void LooksFromSafe(string type)
        {
            Assert.AreEqual(ContentRole.Safe, BundleObjectRules.RoleOf(type), "object");
            Assert.AreEqual(ContentRole.Safe, BundleAvatarRules.RoleOf(type), "avatar");
            Assert.IsTrue(ContentSafety.RemoteKeeps(ContentRole.Safe, SafetyLevel.Safe));
        }

        [TestCase("UnityEngine.Rigidbody", "Safe")]
        [TestCase("UnityEngine.BoxCollider", "Safe")]
        [TestCase("UnityEngine.HingeJoint", "Safe")]
        [TestCase("UnityEngine.ConfigurableJoint", "Safe")]
        [TestCase("BS.BSHingeJoint", "Safe")]
        [TestCase("BS.BSGrababble", "Safe")]
        [TestCase("BS.BSHeldEvents", "Balanced")]
        [TestCase("BS.BSSeat", "Balanced")]
        [TestCase("BS.BSLight", "Balanced")]
        public void AvatarsHaveNoPhysicsHoldingOrSeats(string type, string inAnObject)
        {
            Assert.AreEqual((ContentRole)Enum.Parse(typeof(ContentRole), inAnObject), BundleObjectRules.RoleOf(type), "objects may");
            Assert.AreEqual(ContentRole.Refused, BundleAvatarRules.RoleOf(type), "avatars may not");
        }

        [Test]
        public void TheRolesAreTheLevels()
        {
            Assert.AreEqual((int)SafetyLevel.Safe, (int)ContentRole.Safe);
            Assert.AreEqual((int)SafetyLevel.Balanced, (int)ContentRole.Balanced);
            Assert.AreEqual((int)SafetyLevel.FullTrust, (int)ContentRole.FullTrust);
            Assert.IsFalse(ContentSafety.RemoteKeeps(ContentRole.Refused, SafetyLevel.FullTrust));
        }

        static int UnitysClassId(string name)
        {
            var unityType = typeof(UnityEditor.Editor).Assembly.GetType("UnityEditor.UnityType");
            var find = unityType?.GetMethod("FindTypeByName", BindingFlags.Public | BindingFlags.Static);
            var id = unityType?.GetProperty("persistentTypeID", BindingFlags.Public | BindingFlags.Instance);
            Assume.That(find != null && id != null, "UnityEditor.UnityType isn't there to ask");
            return (int)id.GetValue(find.Invoke(null, new object[] { name }));
        }

        [Test]
        public void ConstraintClassIdsAreUnitysOwn()
        {
            Assert.AreEqual(UnitysClassId("AimConstraint"), BundleObjectRules.ConstraintClasses.Aim);
            Assert.AreEqual(UnitysClassId("LookAtConstraint"), BundleObjectRules.ConstraintClasses.LookAt);
            Assert.AreEqual(UnitysClassId("ParentConstraint"), BundleObjectRules.ConstraintClasses.Parent);
            Assert.AreEqual(UnitysClassId("PositionConstraint"), BundleObjectRules.ConstraintClasses.Position);
            Assert.AreEqual(UnitysClassId("RotationConstraint"), BundleObjectRules.ConstraintClasses.Rotation);
            Assert.AreEqual(UnitysClassId("ScaleConstraint"), BundleObjectRules.ConstraintClasses.Scale);
        }

        [Test]
        public void TheLevelsClassIdsAreUnitysOwn()
        {
            Assert.AreEqual(UnitysClassId("Camera"), BundleObjectRules.LevelClasses.Camera);
            Assert.AreEqual(UnitysClassId("HingeJoint"), BundleObjectRules.LevelClasses.HingeJoint);
            Assert.AreEqual(UnitysClassId("RenderTexture"), BundleObjectRules.LevelClasses.RenderTexture);
            Assert.AreEqual(UnitysClassId("FixedJoint"), BundleObjectRules.LevelClasses.FixedJoint);
            Assert.AreEqual(UnitysClassId("CharacterJoint"), BundleObjectRules.LevelClasses.CharacterJoint);
            Assert.AreEqual(UnitysClassId("SpringJoint"), BundleObjectRules.LevelClasses.SpringJoint);
            Assert.AreEqual(UnitysClassId("ConfigurableJoint"), BundleObjectRules.LevelClasses.ConfigurableJoint);
            Assert.AreEqual(UnitysClassId("Cloth"), BundleObjectRules.LevelClasses.Cloth);
            Assert.AreEqual(UnitysClassId("ReflectionProbe"), BundleObjectRules.LevelClasses.ReflectionProbe);
            Assert.AreEqual(UnitysClassId("BillboardAsset"), BundleObjectRules.LevelClasses.BillboardAsset);
            Assert.AreEqual(UnitysClassId("BillboardRenderer"), BundleObjectRules.LevelClasses.BillboardRenderer);
            Assert.AreEqual(UnitysClassId("PlayableDirector"), BundleObjectRules.LevelClasses.PlayableDirector);
            Assert.AreEqual(UnitysClassId("VideoPlayer"), BundleObjectRules.LevelClasses.VideoPlayer);
            Assert.AreEqual(UnitysClassId("VideoClip"), BundleObjectRules.LevelClasses.VideoClip);
            Assert.AreEqual(UnitysClassId("SpriteMask"), BundleObjectRules.LevelClasses.SpriteMask);
        }

        [Test]
        public void AnAvatarsFileHasNoJoints()
        {
            foreach (var joint in new[]
                     {
                         BundleObjectRules.LevelClasses.HingeJoint, BundleObjectRules.LevelClasses.FixedJoint, BundleObjectRules.LevelClasses.SpringJoint,
                         BundleObjectRules.LevelClasses.ConfigurableJoint, BundleObjectRules.LevelClasses.CharacterJoint,
                     })
            {
                Assert.IsTrue(BundleObjectRules.Classes.Contains(joint), joint.ToString());
                Assert.IsFalse(BundleAvatarRules.Classes.Contains(joint), joint.ToString());
            }
            Assert.IsTrue(BundleAvatarRules.Classes.Contains(BundleObjectRules.LevelClasses.Cloth));
        }

        [Test]
        public void EachKindIsCheckedByItsOwnProfile()
        {
            Assert.AreEqual("Object", BundleCheckOptions.Object().KindName);
            Assert.AreEqual("Avatar", BundleCheckOptions.Avatar().KindName);
            Assert.IsTrue(BundleCheckOptions.Avatar().ObjectRules && BundleCheckOptions.Avatar().EnforceAllowList);
            Assert.AreNotEqual(BundleObjectRules.ListHash, BundleAvatarRules.ListHash);
            Assert.IsFalse(BundleAvatarRules.Classes.Contains(54), "no Rigidbody class in an avatar");
            Assert.IsTrue(BundleObjectRules.Classes.Contains(54));
        }

        // ------------------------------------------------------------------ the upload caps

        [Test]
        public void TheUploadCapsCountJiggleBones_AsFullTrustDoes()
        {
            Assert.AreEqual(ContentSafety.LimitsFor(PlayerContentKind.Object, SafetyLevel.FullTrust).JiggleBones, BundleObjectRules.MaxJiggleBones);
            Assert.AreEqual(ContentSafety.LimitsFor(PlayerContentKind.Avatar, SafetyLevel.FullTrust).JiggleBones, BundleAvatarRules.MaxJiggleBones);
        }

        [Test]
        public void ContentVariantsGoOnlyOnTheRoot_AndACameraOnlyIntoATexture()
        {
            var root = new GameObject("Thing");
            var texture = new RenderTexture(16, 16, 0);
            try
            {
                root.AddComponent<BSContentVariants>();
                Assert.IsFalse(BundleObjectRules.Problems(root, out _).Any(p => p.Contains("BS Content Variants")), "on the root");
                Assert.IsFalse(BundleAvatarRules.Problems(root, out _).Any(p => p.Contains("BS Content Variants")), "on the root");

                var child = new GameObject("Part");
                child.transform.SetParent(root.transform, false);
                child.AddComponent<BSContentVariants>();
                Assert.IsTrue(BundleObjectRules.Problems(root, out _).Any(p => p.Contains("BS Content Variants") && p.Contains("Part")));
                Assert.IsTrue(BundleAvatarRules.Problems(root, out _).Any(p => p.Contains("BS Content Variants") && p.Contains("Part")));
                UnityEngine.Object.DestroyImmediate(child);

                var lens = new GameObject("Lens");
                lens.transform.SetParent(root.transform, false);
                var camera = lens.AddComponent<Camera>();
                Assert.IsTrue(BundleObjectRules.Problems(root, out _).Any(p => p.Contains("draws to the screen")));
                camera.targetTexture = texture;
                Assert.IsFalse(BundleObjectRules.Problems(root, out _).Any(p => p.Contains("draws to the screen")));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
                UnityEngine.Object.DestroyImmediate(texture);
            }
        }

        [Test]
        public void AnObjectHasOneScriptMachineAndOneAnimator_OnItsRoot()
        {
            var root = new GameObject("Lamp");
            try
            {
                root.AddComponent<Unity.VisualScripting.ScriptMachine>();
                root.AddComponent<Animator>();
                Assert.IsFalse(BundleObjectRules.Problems(root, out _).Any(p => p.Contains("Script Machine") || p.Contains("Animator")), "one of each, on the root");

                var part = new GameObject("Shade");
                part.transform.SetParent(root.transform, false);
                var second = part.AddComponent<Unity.VisualScripting.ScriptMachine>();
                Assert.IsTrue(BundleObjectRules.Problems(root, out _).Any(p => p.Contains("2 Script Machines")));
                UnityEngine.Object.DestroyImmediate(second);
                part.AddComponent<Animator>();
                Assert.IsTrue(BundleObjectRules.Problems(root, out _).Any(p => p.Contains("2 Animators")));

                UnityEngine.Object.DestroyImmediate(root.GetComponent<Animator>());
                UnityEngine.Object.DestroyImmediate(root.GetComponent<Unity.VisualScripting.ScriptMachine>());
                part.AddComponent<Unity.VisualScripting.ScriptMachine>();
                var problems = BundleObjectRules.Problems(root, out _);
                Assert.IsTrue(problems.Any(p => p.Contains("Its Script Machine is on \"Shade\"")), string.Join("\n", problems));
                Assert.IsTrue(problems.Any(p => p.Contains("Its Animator is on \"Shade\"")), string.Join("\n", problems));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }
    }
}
