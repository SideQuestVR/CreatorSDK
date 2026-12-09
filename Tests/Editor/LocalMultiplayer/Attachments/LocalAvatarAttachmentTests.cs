using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Serialization;
using BS.LocalMultiplayer.Attachments;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BS.LocalMultiplayer.Tests
{
    /// <summary>
    /// What this player's body attachments follow: the bones of their own avatar, the ghost robot, found as the SDK's
    /// Play-mode player finds them (SdkAttachments.AvatarBone, the client's GetLocalAvatarBone), never a stand-in of
    /// themselves. Others see the same attachment on this player's orb.
    /// </summary>
    public class LocalAvatarAttachmentTests
    {
        static readonly MethodInfo InstanceSetter = typeof(BSFlexaPlayer).GetProperty(nameof(BSFlexaPlayer.Instance))?.GetSetMethod(true);
        static readonly MethodInfo AvatarSetter = typeof(BSFlexaPlayer).GetProperty(nameof(BSFlexaPlayer.Avatar))?.GetSetMethod(true);
        static readonly MethodInfo Drive = typeof(LocalAttachmentsSystem).GetMethod("DriveBodyAttachments",
            BindingFlags.Instance | BindingFlags.NonPublic);

        readonly List<GameObject> _created = new List<GameObject>();
        BSFlexaPlayer _savedInstance;
        LocalAttachmentsSystem _system;

        [SetUp]
        public void SetUp()
        {
            Assert.IsNotNull(InstanceSetter, "BSFlexaPlayer.Instance has no setter: update this test");
            Assert.IsNotNull(AvatarSetter, "BSFlexaPlayer.Avatar has no setter: update this test");
            Assert.IsNotNull(Drive, "LocalAttachmentsSystem.DriveBodyAttachments is gone: update this test");
            _savedInstance = BSFlexaPlayer.Instance;
        }

        [TearDown]
        public void TearDown()
        {
            _system?.TearDown();
            _system = null;
            InstanceSetter.Invoke(null, new object[] { _savedInstance });
            foreach (var go in _created)
            {
                if (go != null) Object.DestroyImmediate(go);
            }
            _created.Clear();
        }

        GameObject Add(string name)
        {
            var go = new GameObject(name);
            _created.Add(go);
            return go;
        }

        // The ghost robot, awake, bound as FlexaBody binds the avatar it poses (a full-body one, unless handsOnly).
        GameObject Robot(bool bound = true, bool handsOnly = false)
        {
            var robot = GhostRobot.Create(Add("robot holder").transform, active: true);
            Assert.IsNotNull(robot, "the SDK's robot");
            if (bound) robot.AddComponent<SideQuest.FlexaBody.Avatar>().HandsOnly = handsOnly;
            return robot;
        }

        [Test]
        public void EveryPoint_FollowsItsBone_OrTheHipsWhereTheRobotHasNone()
        {
            var robot = Robot();
            var animator = robot.GetComponent<Animator>();
            var hips = animator.GetBoneTransform(HumanBodyBones.Hips);
            Assert.IsNotNull(hips, "the robot is humanoid");
            foreach (AvatarBoneName point in Enum.GetValues(typeof(AvatarBoneName)))
            {
                Assert.IsTrue(AvatarBoneMapping.TryGetHumanBone(point, out var bone), point.ToString());
                var own = animator.GetBoneTransform(bone);
                Assert.AreSame(own != null ? own : hips, SdkAttachments.AvatarBone(robot, point), point.ToString());
            }
        }

        [Test]
        public void AnAvatarFlexaBodyDoesNotPose_GivesNoBone()
        {
            Assert.IsNull(SdkAttachments.AvatarBone(null, AvatarBoneName.HIPS), "no avatar");
            Assert.IsNull(SdkAttachments.AvatarBone(Robot(bound: false), AvatarBoneName.HIPS), "not bound");
            Assert.IsNull(SdkAttachments.AvatarBone(Robot(handsOnly: true), AvatarBoneName.HIPS), "hands only: the hips rest");
        }

        [Test]
        public void SomethingOnTheHips_FollowsTheAvatarsHips_AndFindsThemAgainWhenTheAvatarChanges()
        {
            var player = Add("player").AddComponent<BSFlexaPlayer>();
            InstanceSetter.Invoke(null, new object[] { player });
            var first = Robot();
            AvatarSetter.Invoke(player, new object[] { first });

            var host = new LocalObjectBinderTests.FakeHost(new LocalObjectBinderTests.FakeSession());
            _system = new LocalAttachmentsSystem(host, new AttachmentDiagnostics(null));
            _system.Install(SceneWithUsers());

            var belt = Add("belt");
            var offset = new Vector3(0f, 0.1f, 0.2f);
            // A page's attachment always names its wearer (Attach looks the uid up, as the app's does, and a null one
            // throws there).
            _system.Attach(new BSAttachment
            {
                uid = "uid_me",
                attachmentType = AttachmentType.NonPhysics,
                avatarAttachmentType = AvatarAttachmentType.AttachToAvatar,
                avatarAttachmentPoint = AvatarBoneName.HIPS,
                attachmentPosition = offset,
                attachmentRotation = Quaternion.identity,
                attachedObject = new UnityAndBanterObject { gameObject = belt, id = belt.AddComponent<BSObjectId>() },
            });

            var hips = GhostRobot.Bone(first, HumanBodyBones.Hips);
            hips.SetPositionAndRotation(new Vector3(3f, 1f, -2f), Quaternion.Euler(0f, 90f, 0f));
            Drive.Invoke(_system, null);
            AssertAt(hips.TransformPoint(offset), belt.transform.position, "on the robot's hips");

            // A new avatar: the belt moves to its hips, not to a bone of the old one.
            var second = Robot();
            var newHips = GhostRobot.Bone(second, HumanBodyBones.Hips);
            newHips.position = new Vector3(-5f, 1f, 4f);
            AvatarSetter.Invoke(player, new object[] { second });
            Drive.Invoke(_system, null);
            AssertAt(newHips.TransformPoint(offset), belt.transform.position, "on the new robot's hips");
        }

        static void AssertAt(Vector3 expected, Vector3 actual, string message)
        {
            Assert.That(Vector3.Distance(expected, actual), Is.LessThan(1e-4f), $"{message}: {actual} instead of {expected}");
        }

        // Only what the attachments read: the object registry and the users. No constructor, so no page, input or
        // global scene is touched.
        static BSScene SceneWithUsers()
        {
            var scene = (BSScene)FormatterServices.GetUninitializedObject(typeof(BSScene));
            var objects = typeof(BSScene).GetField("objects", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(objects, "BSScene.objects is gone: update this test");
            objects.SetValue(scene, new ConcurrentDictionary<int, UnityAndBanterObject>());
            scene.users = new List<UserData>();
            return scene;
        }
    }
}
