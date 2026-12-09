using System.Collections.Generic;
using System.IO;
using System.Linq;
using BS.Security;
using BS.SDKEditor.Objects;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BS.SDKEditor.Tests
{
    /// <summary>
    /// Lining a custom avatar up with the SDK's robot (the Builder's Align): the robot's T-pose, Auto Align turning an A-posed
    /// model onto it whatever its bones' axes, size or turn, what it leaves alone, <see cref="BSAvatarFit"/> putting a saved
    /// pose back (and ignoring junk), where it may be (an avatar's root only), the setup keeping it by prefab, and the build
    /// putting it on the copy and never on the creator's prefab.
    /// </summary>
    public class AvatarAlignmentTests
    {
        const string Folder = "Assets/AvatarAlignmentTestsTemp";
        /// <summary>Degrees a lined-up direction may be off.</summary>
        const float Close = 1f;

        Scene _scene;
        readonly List<Object> _made = new List<Object>();

        static readonly HumanBodyBones[] Untouched =
        {
            HumanBodyBones.Hips, HumanBodyBones.Spine, HumanBodyBones.Chest, HumanBodyBones.Neck, HumanBodyBones.Head,
            HumanBodyBones.LeftShoulder, HumanBodyBones.RightShoulder, HumanBodyBones.LeftToes, HumanBodyBones.RightToes,
        };

        [SetUp]
        public void SetUp()
        {
            if (AssetDatabase.IsValidFolder(Folder)) AssetDatabase.DeleteAsset(Folder);
            _scene = EditorSceneManager.NewPreviewScene();
        }

        [TearDown]
        public void TearDown()
        {
            EditorSceneManager.ClosePreviewScene(_scene);
            foreach (var made in _made)
            {
                if (made != null) Object.DestroyImmediate(made);
            }
            _made.Clear();
            if (AssetDatabase.IsValidFolder(Folder)) AssetDatabase.DeleteAsset(Folder);
        }

        // ------------------------------------------------------------------------------------------------- the models

        GameObject Holder(string name, bool active = true)
        {
            var holder = new GameObject(name);
            SceneManager.MoveGameObjectToScene(holder, _scene);
            holder.SetActive(active);
            return holder;
        }

        /// <summary>The SDK's robot, asleep, in the T-pose; its bones in <paramref name="bones"/>.</summary>
        GameObject PosedRobot(out Transform[] bones)
        {
            var robot = GhostRobot.Create(Holder("Robot holder").transform, false);
            Assert.IsNotNull(robot, "the SDK's robot");
            bones = BSAvatarFit.HumanBones(robot);
            Assert.IsNotNull(bones, "the robot is humanoid");
            Assert.Greater(AvatarAlignment.PoseRobot(robot.transform, bones), 0);
            return robot;
        }

        /// <summary>
        /// A humanoid made in code: facing +Z with its left at -X, every bone's +Y along it with a twist of its own (as a model
        /// exported from Blender), bones named unlike <see cref="HumanBodyBones"/>; arms in an A-pose with the elbows a little
        /// bent and the palms turned back, fingers curled, the legs apart and the feet turned out and down.
        /// </summary>
        GameObject Humanoid(string name, Transform parent = null)
        {
            var spots = new List<(HumanBodyBones Bone, HumanBodyBones? Parent, Vector3 At)>();
            var at = new Dictionary<HumanBodyBones, Vector3>();
            void Spot(HumanBodyBones bone, HumanBodyBones? parentBone, Vector3 position)
            {
                spots.Add((bone, parentBone, position));
                at[bone] = position;
            }

            Spot(HumanBodyBones.Hips, null, new Vector3(0f, 1f, 0f));
            Spot(HumanBodyBones.Spine, HumanBodyBones.Hips, new Vector3(0f, 1.1f, 0f));
            Spot(HumanBodyBones.Chest, HumanBodyBones.Spine, new Vector3(0f, 1.25f, 0f));
            Spot(HumanBodyBones.Neck, HumanBodyBones.Chest, new Vector3(0f, 1.5f, 0f));
            Spot(HumanBodyBones.Head, HumanBodyBones.Neck, new Vector3(0f, 1.6f, 0f));
            var aims = new Dictionary<HumanBodyBones, Vector3>();
            foreach (var left in new[] { true, false })
            {
                var s = left ? -1f : 1f;
                HumanBodyBones B(string part) => (HumanBodyBones)System.Enum.Parse(typeof(HumanBodyBones), (left ? "Left" : "Right") + part);

                Spot(B("Shoulder"), HumanBodyBones.Chest, new Vector3(s * 0.04f, 1.45f, 0f));
                Spot(B("UpperArm"), B("Shoulder"), new Vector3(s * 0.16f, 1.45f, 0f));
                var arm = new Vector3(s * Mathf.Cos(40f * Mathf.Deg2Rad), -Mathf.Sin(40f * Mathf.Deg2Rad), 0.05f).normalized;
                var forearm = (arm + new Vector3(0f, 0f, 0.2f)).normalized;
                Spot(B("LowerArm"), B("UpperArm"), at[B("UpperArm")] + arm * 0.28f);
                Spot(B("Hand"), B("LowerArm"), at[B("LowerArm")] + forearm * 0.25f);
                var hand = at[B("Hand")];
                var along = forearm;
                var across = Quaternion.AngleAxis(s * 60f, along) * Vector3.ProjectOnPlane(Vector3.forward, along).normalized;
                var palm = Vector3.Cross(along, across).normalized;
                var offsets = new[] { 0.03f, 0.01f, -0.01f, -0.03f };
                var names = new[] { "Index", "Middle", "Ring", "Little" };
                for (var f = 0; f < 4; f++)
                {
                    var proximal = hand + along * 0.09f + across * offsets[f];
                    var first = Quaternion.AngleAxis(20f, across) * along;
                    var second = Quaternion.AngleAxis(40f, across) * along;
                    var third = Quaternion.AngleAxis(60f, across) * along;
                    Spot(B(names[f] + "Proximal"), B("Hand"), proximal);
                    Spot(B(names[f] + "Intermediate"), B(names[f] + "Proximal"), proximal + first * 0.035f);
                    Spot(B(names[f] + "Distal"), B(names[f] + "Intermediate"), proximal + first * 0.035f + second * 0.03f);
                    aims[B(names[f] + "Distal")] = third;
                }
                var thumb = (along * 0.5f + across * 0.8f + palm * 0.3f).normalized;
                var thumbBent = Quaternion.AngleAxis(15f, palm) * thumb;
                var thumbBase = hand + along * 0.02f + across * 0.025f;
                Spot(B("ThumbProximal"), B("Hand"), thumbBase);
                Spot(B("ThumbIntermediate"), B("ThumbProximal"), thumbBase + thumb * 0.035f);
                Spot(B("ThumbDistal"), B("ThumbIntermediate"), thumbBase + thumb * 0.035f + thumbBent * 0.03f);
                aims[B("ThumbDistal")] = Quaternion.AngleAxis(30f, palm) * thumb;

                Spot(B("UpperLeg"), HumanBodyBones.Hips, new Vector3(s * 0.1f, 0.95f, 0f));
                Spot(B("LowerLeg"), B("UpperLeg"), new Vector3(s * 0.12f, 0.52f, 0.03f));
                Spot(B("Foot"), B("LowerLeg"), new Vector3(s * 0.12f, 0.08f, 0f));
                Spot(B("Toes"), B("Foot"), at[B("Foot")] + new Vector3(s * 0.04f, -0.05f, 0.12f));
                aims[B("Toes")] = new Vector3(s * 0.2f, 0f, 1f).normalized;
            }

            // Each bone's +Y points at its first child (or as given for a tip), twisted about itself by an angle of its own.
            var children = new Dictionary<HumanBodyBones, HumanBodyBones>();
            foreach (var (bone, parentBone, _) in spots)
            {
                if (parentBone.HasValue && !children.ContainsKey(parentBone.Value)) children[parentBone.Value] = bone;
            }
            children[HumanBodyBones.LeftHand] = HumanBodyBones.LeftMiddleProximal;
            children[HumanBodyBones.RightHand] = HumanBodyBones.RightMiddleProximal;
            children[HumanBodyBones.Chest] = HumanBodyBones.Neck;

            var root = new GameObject(name);
            if (parent != null) root.transform.SetParent(parent, false);
            else SceneManager.MoveGameObjectToScene(root, _scene);
            var made = new Dictionary<HumanBodyBones, Transform>();
            foreach (var (bone, parentBone, position) in spots)
            {
                var direction = children.TryGetValue(bone, out var child) ? at[child] - position
                    : aims.TryGetValue(bone, out var aim) ? aim : Vector3.up;
                var transform = new GameObject("rig:" + bone).transform;
                transform.SetParent(parentBone.HasValue ? made[parentBone.Value] : root.transform, false);
                transform.position = position;
                transform.rotation = Quaternion.FromToRotation(Vector3.up, direction.normalized) * Quaternion.AngleAxis(((int)bone * 37) % 360, Vector3.up);
                made[bone] = transform;
            }

            var description = new HumanDescription
            {
                human = made.Select(pair =>
                {
                    var mapped = new HumanBone { boneName = pair.Value.name, humanName = HumanTrait.BoneName[(int)pair.Key] };
                    mapped.limit.useDefaultValues = true;
                    return mapped;
                }).ToArray(),
                skeleton = root.GetComponentsInChildren<Transform>(true).Select(t => new SkeletonBone
                {
                    name = t.name, position = t.localPosition, rotation = t.localRotation, scale = t.localScale,
                }).ToArray(),
                upperArmTwist = 0.5f, lowerArmTwist = 0.5f, upperLegTwist = 0.5f, lowerLegTwist = 0.5f,
                armStretch = 0.05f, legStretch = 0.05f,
            };
            var avatar = AvatarBuilder.BuildHumanAvatar(root, description);
            Assert.IsTrue(avatar != null && avatar.isValid && avatar.isHuman, "the test's humanoid");
            avatar.name = name + " Avatar";
            _made.Add(avatar);
            root.AddComponent<Animator>().avatar = avatar;
            return root;
        }

        /// <summary><see cref="Humanoid"/> saved as a prefab, its Avatar saved beside it.</summary>
        GameObject HumanoidPrefab(string name)
        {
            if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets", "AvatarAlignmentTestsTemp");
            var model = Humanoid(name);
            var animator = model.GetComponent<Animator>();
            _made.Remove(animator.avatar);
            AssetDatabase.CreateAsset(animator.avatar, Folder + "/" + name + " Avatar.asset");
            return PrefabUtility.SaveAsPrefabAsset(model, Folder + "/" + name + ".prefab");
        }

        static Transform[] BonesOf(GameObject root)
        {
            var bones = BSAvatarFit.HumanBones(root);
            Assert.IsNotNull(bones, root.name + " is humanoid");
            return bones;
        }

        static float Angle(Vector3 a, Vector3 b) => Vector3.Angle(a, b);

        static Vector3 Flat(Vector3 direction) => Vector3.ProjectOnPlane(direction, Vector3.up);

        /// <summary>Every bone Auto Align turns points where <paramref name="want"/> says (a foot: forward, seen from above; a hand: its palm too).</summary>
        static void AssertLinedUp(AvatarAlignment.Aim[] want, AvatarAlignment.Aim[] have)
        {
            var compared = 0;
            foreach (var (bone, fit) in AvatarAlignment.Order)
            {
                var wanted = want[(int)bone];
                var had = have[(int)bone];
                if (!wanted.Valid) continue;
                Assert.IsTrue(had.Valid, bone + " was measured");
                if (fit == AvatarAlignment.Fit.Yaw)
                {
                    Assert.Less(Angle(Flat(had.Primary), Flat(wanted.Primary)), Close, bone + " points forward");
                }
                else
                {
                    Assert.Less(Angle(had.Primary, wanted.Primary), Close, bone + " points the robot's way");
                }
                if (fit == AvatarAlignment.Fit.Frame && wanted.HasSecondary)
                {
                    Assert.IsTrue(had.HasSecondary, bone + " has a palm");
                    Assert.Less(Angle(Vector3.ProjectOnPlane(had.Secondary, had.Primary), Vector3.ProjectOnPlane(wanted.Secondary, wanted.Primary)), Close,
                        bone + "'s palm faces the robot's way");
                }
                compared++;
            }
            Assert.Greater(compared, 30, "the arms, hands, fingers, legs and feet");
        }

        // ------------------------------------------------------------------------------------------------- the T-pose

        [Test]
        public void TheRobot_IsPutInTheTPose()
        {
            var robot = PosedRobot(out var bones);
            var aims = AvatarAlignment.Measure(robot.transform, bones);
            var tPose = AvatarAlignment.TPose();
            foreach (var (bone, fit) in AvatarAlignment.Order)
            {
                if (!tPose[(int)bone].Valid || bones[(int)bone] == null) continue;
                Assert.IsTrue(aims[(int)bone].Valid, bone + " measured");
                var have = aims[(int)bone].Primary;
                var want = tPose[(int)bone].Primary;
                if (fit == AvatarAlignment.Fit.Yaw) Assert.Less(Angle(Flat(have), Flat(want)), Close, bone.ToString());
                else Assert.Less(Angle(have, want), Close, bone.ToString());
            }
            // Arms out to the sides and level, palms down: across each palm (little finger to index) is forward.
            Assert.Less(aims[(int)HumanBodyBones.LeftUpperArm].Primary.x, -0.95f, "the left arm is at -X");
            Assert.Greater(aims[(int)HumanBodyBones.RightUpperArm].Primary.x, 0.95f);
            foreach (var hand in new[] { HumanBodyBones.LeftHand, HumanBodyBones.RightHand })
            {
                var aim = aims[(int)hand];
                Assert.IsTrue(aim.HasSecondary, hand + " has a palm");
                Assert.Less(Angle(Vector3.ProjectOnPlane(aim.Secondary, aim.Primary), Vector3.forward), Close, hand + " is palm down");
            }
            // The elbows bend backwards a little: a dead straight arm gives FlexaBody no plane to bend it in.
            var bend = Angle(aims[(int)HumanBodyBones.LeftUpperArm].Primary, aims[(int)HumanBodyBones.LeftLowerArm].Primary);
            Assert.AreEqual(AvatarAlignment.ElbowBend, bend, 0.5f);
            Assert.Less(aims[(int)HumanBodyBones.LeftUpperArm].Primary.z, 0f, "the elbow behind the shoulder-to-wrist line");
            Assert.Less(Angle(aims[(int)HumanBodyBones.LeftUpperLeg].Primary, Vector3.down), Close);
        }

        [TestCase(0f, 1f)]
        [TestCase(30f, 1f)]
        [TestCase(-90f, 0.01f)]
        public void AutoAlign_TurnsAnAPosedModelOntoTheRobot(float yaw, float scale)
        {
            var robot = PosedRobot(out var robotBones);
            var want = AvatarAlignment.Measure(robot.transform, robotBones);
            var model = Humanoid("Model");
            model.transform.SetPositionAndRotation(new Vector3(3f, 0.5f, -2f), Quaternion.Euler(0f, yaw, 0f));
            model.transform.localScale = Vector3.one * scale;
            var bones = BonesOf(model);
            var feetPitch = new[] { HumanBodyBones.LeftFoot, HumanBodyBones.RightFoot }
                .Select(foot => AvatarAlignment.Measure(model.transform, bones)[(int)foot].Primary.y).ToArray();
            var untouched = Untouched.Select(bone => bones[(int)bone].localRotation).ToArray();
            var before = AvatarAlignment.Measure(model.transform, bones);
            Assert.Greater(Angle(before[(int)HumanBodyBones.LeftUpperArm].Primary, want[(int)HumanBodyBones.LeftUpperArm].Primary), 30f,
                "the model starts in an A-pose");

            Assert.Greater(AvatarAlignment.Align(model.transform, bones, want), 30);

            var after = AvatarAlignment.Measure(model.transform, bones);
            AssertLinedUp(want, after);
            for (var i = 0; i < Untouched.Length; i++)
                Assert.Less(AvatarFits.Degrees(bones[(int)Untouched[i]].localRotation, untouched[i]), 0.01, Untouched[i] + " is left as modeled");
            // A foot keeps its lie against the ground: it only turns to point forward.
            Assert.AreEqual(feetPitch[0], after[(int)HumanBodyBones.LeftFoot].Primary.y, 0.01f, "the left foot's pitch");
            Assert.AreEqual(feetPitch[1], after[(int)HumanBodyBones.RightFoot].Primary.y, 0.01f, "the right foot's pitch");
        }

        [Test]
        public void AutoAlign_TwiceChangesNothingMore()
        {
            var robot = PosedRobot(out var robotBones);
            var want = AvatarAlignment.Measure(robot.transform, robotBones);
            var model = Humanoid("Model");
            var bones = BonesOf(model);
            AvatarAlignment.Align(model.transform, bones, want);
            var once = AvatarFits.PoseOf(model.transform, bones);

            AvatarAlignment.Align(model.transform, bones, want);

            for (var i = 0; i < bones.Length; i++)
            {
                if (once[i].HasValue) Assert.Less(AvatarFits.Degrees(bones[i].localRotation, once[i].Value), 0.05, ((HumanBodyBones)i).ToString());
            }
        }

        [Test]
        public void AutoAlign_LeavesWhatTheModelLacks_AndAMissingRigAlone()
        {
            var robot = PosedRobot(out var robotBones);
            var want = AvatarAlignment.Measure(robot.transform, robotBones);
            var model = Humanoid("Model");
            var bones = BonesOf(model);
            // No fingers on the left hand: the hand points on the way its forearm points at it (it has no palm to turn by).
            foreach (var finger in new[] { "Thumb", "Index", "Middle", "Ring", "Little" })
            {
                foreach (var joint in new[] { "Proximal", "Intermediate", "Distal" })
                    bones[(int)(HumanBodyBones)System.Enum.Parse(typeof(HumanBodyBones), "Left" + finger + joint)] = null;
            }

            Assert.DoesNotThrow(() => AvatarAlignment.Align(model.transform, bones, want));
            var after = AvatarAlignment.Measure(model.transform, bones);
            Assert.IsTrue(after[(int)HumanBodyBones.LeftHand].Valid);
            Assert.IsFalse(after[(int)HumanBodyBones.LeftHand].HasSecondary, "no fingers, no palm");
            Assert.Less(Angle(after[(int)HumanBodyBones.LeftHand].Primary, want[(int)HumanBodyBones.LeftHand].Primary), Close);
            Assert.Less(Angle(after[(int)HumanBodyBones.RightHand].Primary, want[(int)HumanBodyBones.RightHand].Primary), Close);
            Assert.Less(Angle(after[(int)HumanBodyBones.LeftLowerArm].Primary, want[(int)HumanBodyBones.LeftLowerArm].Primary), Close);

            Assert.AreEqual(0, AvatarAlignment.Align(null, bones, want));
            Assert.AreEqual(0, AvatarAlignment.Align(model.transform, null, want));
            Assert.AreEqual(0, AvatarAlignment.Align(model.transform, new Transform[3], want));
        }

        [Test]
        public void Mirrored_TurnsTheOtherSideTheSameWay()
        {
            var turn = Quaternion.Euler(12f, 34f, -56f);
            var leftHand = new Vector3(-0.4f, 0.2f, 0.3f);
            var rightHand = new Vector3(0.4f, 0.2f, 0.3f);
            var turnedLeft = turn * leftHand;
            var turnedRight = AvatarAlignment.Mirrored(turn) * rightHand;
            Assert.AreEqual(-turnedLeft.x, turnedRight.x, 1e-5f);
            Assert.AreEqual(turnedLeft.y, turnedRight.y, 1e-5f);
            Assert.AreEqual(turnedLeft.z, turnedRight.z, 1e-5f);

            Assert.IsTrue(AvatarAlignment.TryOpposite(HumanBodyBones.LeftIndexDistal, out var right));
            Assert.AreEqual(HumanBodyBones.RightIndexDistal, right);
            Assert.IsTrue(AvatarAlignment.TryOpposite(HumanBodyBones.RightFoot, out var left));
            Assert.AreEqual(HumanBodyBones.LeftFoot, left);
            Assert.IsFalse(AvatarAlignment.TryOpposite(HumanBodyBones.Head, out _));
        }

        // ------------------------------------------------------------------------------------------------- BSAvatarFit

        [Test]
        public void BSAvatarFit_PutsTheSavedPoseOnACopyThatNeverWoke()
        {
            var robot = PosedRobot(out var robotBones);
            var lined = Humanoid("Lined up");
            var linedBones = BonesOf(lined);
            var importPose = AvatarFits.PoseOf(lined.transform, linedBones);
            AvatarAlignment.Align(lined.transform, linedBones, AvatarAlignment.Measure(robot.transform, robotBones));
            var saved = AvatarFits.Capture(lined.transform, linedBones, importPose);
            Assert.That(saved.Count, Is.GreaterThan(30));
            Assert.IsFalse(saved.Any(bone => Untouched.Contains(bone.bone)), "only what it turned is kept");

            var asleep = Humanoid("Copy", Holder("Inactive", false).transform);
            var fit = asleep.AddComponent<BSAvatarFit>();
            fit.bones = AvatarFits.ToBuild(new BSContentSetup.AvatarFit { bones = saved });

            Assert.AreEqual(saved.Count, fit.Apply());

            var copyBones = BonesOf(asleep);
            for (var i = 0; i < copyBones.Length; i++)
            {
                if (copyBones[i] == null) continue;
                // Bones turned less than AvatarFits.Unturned aren't kept: the copy may be that far off.
                Assert.Less(AvatarFits.Degrees(copyBones[i].localRotation, linedBones[i].localRotation), 0.02, ((HumanBodyBones)i).ToString());
            }
        }

        [Test]
        public void BSAvatarFit_LeavesOutWhatIsntABoneOrARotation()
        {
            var model = Humanoid("Model", Holder("Inactive", false).transform);
            var bones = BonesOf(model);
            var pose = AvatarFits.PoseOf(model.transform, bones);
            var fit = model.AddComponent<BSAvatarFit>();
            var turned = Quaternion.Euler(0f, 0f, 30f);
            fit.bones = new[]
            {
                new BSAvatarFit.Bone { bone = HumanBodyBones.LeftUpperArm, rotation = new Quaternion(float.NaN, 0f, 0f, 1f) },
                new BSAvatarFit.Bone { bone = HumanBodyBones.RightUpperArm, rotation = new Quaternion(2f, 0f, 0f, 0f) },
                new BSAvatarFit.Bone { bone = HumanBodyBones.LeftLowerArm, rotation = new Quaternion(0f, 0f, 0f, 0f) },
                new BSAvatarFit.Bone { bone = HumanBodyBones.RightLowerArm, rotation = new Quaternion(float.PositiveInfinity, 0f, 0f, 0f) },
                new BSAvatarFit.Bone { bone = (HumanBodyBones)(-1), rotation = turned },
                new BSAvatarFit.Bone { bone = HumanBodyBones.LastBone, rotation = turned },
                new BSAvatarFit.Bone { bone = (HumanBodyBones)999, rotation = turned },
                new BSAvatarFit.Bone { bone = HumanBodyBones.Jaw, rotation = turned }, // the model has none
                // Off unit length by rounding only: made exactly a rotation.
                new BSAvatarFit.Bone { bone = HumanBodyBones.LeftHand, rotation = new Quaternion(turned.x * 1.0004f, turned.y * 1.0004f, turned.z * 1.0004f, turned.w * 1.0004f) },
            };

            Assert.AreEqual(1, fit.Apply(), "only the left hand");

            Assert.Less(AvatarFits.Degrees(bones[(int)HumanBodyBones.LeftHand].localRotation, turned), 0.01);
            foreach (var bone in new[] { HumanBodyBones.LeftUpperArm, HumanBodyBones.RightUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.RightLowerArm })
                Assert.AreEqual(0.0, AvatarFits.Degrees(bones[(int)bone].localRotation, pose[(int)bone].Value), 1e-4, bone + " is left as it was");

            fit.bones = null;
            Assert.AreEqual(0, fit.Apply());
            var plain = Holder("Plain");
            Assert.IsNull(BSAvatarFit.HumanBones(plain), "no Animator");
            plain.AddComponent<Animator>();
            Assert.IsNull(BSAvatarFit.HumanBones(plain), "no humanoid Avatar");
            var lonely = plain.AddComponent<BSAvatarFit>();
            lonely.bones = new[] { new BSAvatarFit.Bone { bone = HumanBodyBones.Hips, rotation = turned } };
            Assert.AreEqual(0, lonely.Apply());

            Assert.IsTrue(BSAvatarFit.TryRotation(Quaternion.identity, out _));
            Assert.IsFalse(BSAvatarFit.TryRotation(new Quaternion(0f, 0f, 0f, 1.01f), out _));
            Assert.IsFalse(BSAvatarFit.TryRotation(new Quaternion(float.NegativeInfinity, 0f, 0f, 1f), out _));
        }

        // ------------------------------------------------------------------------------------------------- the rules

        [Test]
        public void BSAvatarFit_IsForAnAvatarsRootOnly()
        {
            Assert.AreEqual(ContentRole.Safe, BundleAvatarRules.RoleOf(BundleAvatarRules.FitType), "avatars keep it at every level");
            Assert.AreEqual(ContentRole.Refused, BundleObjectRules.RoleOf(BundleAvatarRules.FitType), "objects may not have it");
            Assert.AreEqual(typeof(BSAvatarFit).FullName, BundleAvatarRules.FitType);

            var root = Holder("Avatar");
            root.AddComponent<BSAvatarFit>();
            Assert.IsFalse(BundleAvatarRules.Problems(root, out _).Any(p => p.Contains("BS Avatar Fit")), "on the root");
            Assert.IsTrue(BundleObjectRules.Problems(root, out _).Any(p => p.Contains("BSAvatarFit") && p.Contains("can't be in an object")));

            var child = new GameObject("Hat");
            child.transform.SetParent(root.transform, false);
            child.AddComponent<BSAvatarFit>();
            Assert.IsTrue(BundleAvatarRules.Problems(root, out _).Any(p => p.Contains("BS Avatar Fit") && p.Contains("Hat")), "anywhere else");
        }

        // ------------------------------------------------------------------------------------------------- the setup

        [Test]
        public void TheSetup_KeepsTheAlignmentByPrefab_AndTellsWhenTheModelChanged()
        {
            var robot = PosedRobot(out var robotBones);
            var prefab = HumanoidPrefab("Fit Avatar");
            var other = HumanoidPrefab("Other Avatar");
            var setup = BSContentSetup.Create(prefab, prefab, other, null);
            Assert.IsNotNull(setup);
            Assert.IsNull(setup.FitFor(prefab), "not aligned yet");
            var key = setup.FitsKey;

            var copy = Object.Instantiate(prefab);
            SceneManager.MoveGameObjectToScene(copy, _scene);
            var bones = BonesOf(copy);
            AvatarAlignment.Align(copy.transform, bones, AvatarAlignment.Measure(robot.transform, robotBones));
            var saved = AvatarFits.Capture(copy.transform, bones, AvatarFits.PoseOf(prefab));
            setup.SetFit(prefab, saved);
            EditorUtility.SetDirty(setup);
            AssetDatabase.SaveAssetIfDirty(setup);

            Assert.AreNotEqual(key, setup.FitsKey, "a view can tell it changed");
            Assert.IsNull(setup.FitFor(other), "the other prefab's is its own");
            var path = AssetDatabase.GetAssetPath(setup);
            var text = File.ReadAllText(path);
            StringAssert.Contains("avatarFits:", text);
            StringAssert.Contains("before:", text, "with the pose it was aligned from");
            StringAssert.Contains(AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(prefab)), text, "kept by the prefab");

            var back = ScriptableObject.CreateInstance<BSContentSetup>();
            _made.Add(back);
            EditorJsonUtility.FromJsonOverwrite(EditorJsonUtility.ToJson(setup), back);
            var kept = back.FitFor(prefab);
            Assert.IsNotNull(kept);
            Assert.AreEqual(saved.Count, kept.bones.Count);
            for (var i = 0; i < saved.Count; i++)
            {
                Assert.AreEqual(saved[i].bone, kept.bones[i].bone);
                Assert.Less(AvatarFits.Degrees(saved[i].rotation, kept.bones[i].rotation), 1e-4);
            }
            Assert.IsFalse(AvatarFits.IsOutOfDate(kept, prefab));

            // Saving again replaces it; one prefab has one alignment.
            setup.SetFit(prefab, saved.Take(3));
            Assert.AreEqual(3, setup.FitFor(prefab).bones.Count);
            setup.SetFit(prefab, saved);

            // The model's pose changed since (re-exported, say): it should be aligned again.
            var prefabPath = AssetDatabase.GetAssetPath(prefab);
            var contents = PrefabUtility.LoadPrefabContents(prefabPath);
            try
            {
                var arm = BSAvatarFit.HumanBones(contents)[(int)HumanBodyBones.LeftUpperArm];
                arm.localRotation = Quaternion.AngleAxis(5f, Vector3.forward) * arm.localRotation;
                PrefabUtility.SaveAsPrefabAsset(contents, prefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(contents);
            }
            prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            Assert.IsNotNull(setup.FitFor(prefab), "still kept by the same prefab");
            Assert.IsTrue(AvatarFits.IsOutOfDate(setup.FitFor(prefab), prefab));

            Assert.IsTrue(setup.RemoveFit(prefab));
            Assert.IsNull(setup.FitFor(prefab));
            Assert.IsFalse(setup.RemoveFit(prefab), "nothing left to remove");
        }

        // ------------------------------------------------------------------------------------------------- the build

        [Test]
        public void TheBuild_PutsTheAlignmentOnTheCopy_NeverOnThePrefab()
        {
            var prefab = HumanoidPrefab("Built Avatar");
            var plain = HumanoidPrefab("Plain Avatar");
            var turned = Quaternion.Euler(0f, 0f, 20f);
            var fits = new Dictionary<GameObject, BSAvatarFit.Bone[]>
            {
                [prefab] = new[] { new BSAvatarFit.Bone { bone = HumanBodyBones.LeftUpperArm, rotation = turned } },
                [plain] = new BSAvatarFit.Bone[0],
            };

            var root = ObjectBundleBuilder.CopyVersions(prefab, prefab, plain, null, _scene, fits);

            var variants = root.GetComponent<BSContentVariants>();
            var fit = variants.For(SafetyLevel.Safe).GetComponent<BSAvatarFit>();
            Assert.IsNotNull(fit, "on the aligned version's copy");
            Assert.AreSame(variants.For(SafetyLevel.Safe), variants.For(SafetyLevel.Balanced), "one copy for both slots");
            Assert.AreEqual(1, fit.bones.Length);
            Assert.AreEqual(HumanBodyBones.LeftUpperArm, fit.bones[0].bone);
            Assert.IsNull(variants.For(SafetyLevel.FullTrust).GetComponent<BSAvatarFit>(), "no alignment, nothing added");
            Assert.IsNull(prefab.GetComponent<BSAvatarFit>(), "the creator's prefab is never changed");
            Assert.IsFalse(BundleAvatarRules.Problems(variants.For(SafetyLevel.Safe), out _).Any(p => p.Contains("BS Avatar Fit")),
                "the app judges each version's copy: it is on that copy's root");

            fits[prefab][0].rotation = Quaternion.identity;
            Assert.AreEqual(turned, fit.bones[0].rotation, "the copy has its own");

            var unaligned = ObjectBundleBuilder.CopyVersions(prefab, null, null, null, _scene);
            Assert.IsNull(unaligned.GetComponent<BSContentVariants>().For(SafetyLevel.Safe).GetComponent<BSAvatarFit>());
        }
    }
}
