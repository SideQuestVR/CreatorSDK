using System.Reflection;
using BS;
using NUnit.Framework;
using SideQuest.FlexaBody;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BS.SDKEditor.Tests
{
    public class GripHologramStateTests
    {
        Scene scene;
        GrabHandle handle;
        PhysicsHand hand;
        BSGripHologram hologram;

        [SetUp]
        public void SetUp()
        {
            scene = EditorSceneManager.NewPreviewScene();
            var target = New("Grip target");
            target.transform.position = new Vector3(3000, 100, 3000);
            handle = target.AddComponent<GrabHandle>();
            handle.Col = target.AddComponent<BoxCollider>();
            var wrist = New("Local hand");
            var body = wrist.AddComponent<Rigidbody>();
            body.isKinematic = true;
            hand = wrist.AddComponent<PhysicsHand>();
            SetHand(HandID.Right, body);
            hologram = new BSGripHologram();
        }

        // FlexaBody's PhysicsHand is set up by its prefab: its hand and body are serialized fields.
        void SetHand(HandID id, Rigidbody body)
        {
            var fields = new UnityEditor.SerializedObject(hand);
            fields.FindProperty("_rb").objectReferenceValue = body;
            fields.FindProperty("_handId").intValue = (int)id;
            fields.ApplyModifiedPropertiesWithoutUndo();
        }

        GameObject New(string name)
        {
            var go = new GameObject(name);
            SceneManager.MoveGameObjectToScene(go, scene);
            return go;
        }

        [TearDown]
        public void TearDown()
        {
            hologram.Dispose();
            EditorSceneManager.ClosePreviewScene(scene);
        }

        [Test]
        public void TriggerReadyPose_UsesThePreviewedHandsInputSettings()
        {
            var held = handle.gameObject.AddComponent<BSHeldEvents>();
            var fields = new UnityEditor.SerializedObject(held);
            fields.FindProperty("blockLeftTrigger").boolValue = true;
            fields.FindProperty("blockRightTrigger").boolValue = false;
            fields.ApplyModifiedPropertiesWithoutUndo();
            hologram.Update(handle, hand, Vector3.zero, 1f);
            var trigger = typeof(BSGripHologram).GetField("fittedTrigger", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(trigger.GetValue(hologram), Is.False);
            SetHand(HandID.Left, hand.RB);
            hologram.Update(handle, hand, Vector3.zero, 1f);
            Assert.That(trigger.GetValue(hologram), Is.True);
        }

        /// <summary>A player a world made tiny or huge: their hint is as much smaller or bigger, with its palm on the same
        /// place, and follows a change of size while it shows.</summary>
        [TestCase(HandID.Left)]
        [TestCase(HandID.Right)]
        public void TheHintIsThePlayersSize_WithItsPalmWhereItWas(HandID id)
        {
            SetHand(id, hand.RB);
            bool left = id == HandID.Left;
            var palm = EditorGrabPosePreview.PalmOffset(left);
            const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
            Matrix4x4 Drawn() => BSGripHologram.Matrix((Pose)typeof(BSGripHologram).GetField("wrist", fields).GetValue(hologram),
                left, (float)typeof(BSGripHologram).GetField("size", fields).GetValue(hologram));
            // The palm in the drawn hand: its mesh is a right hand's, mirrored for the left.
            var inHand = new Vector3(left ? -palm.x : palm.x, palm.y, palm.z);

            hologram.Update(handle, hand, palm, 1f);
            var normal = Drawn();
            Assert.That(normal.GetColumn(2).magnitude, Is.EqualTo(1f).Within(1e-4f));
            foreach (float size in new[] { .25f, 4f })
            {
                hologram.Update(handle, hand, palm, 1f, size);
                var drawn = Drawn();
                for (int axis = 0; axis < 3; axis++)
                    Assert.That(((Vector3)drawn.GetColumn(axis)).magnitude, Is.EqualTo(size).Within(1e-3f * size));
                Assert.That(Vector3.Distance(drawn.MultiplyPoint3x4(inHand), normal.MultiplyPoint3x4(inHand)), Is.LessThan(.002f));
                Assert.That(typeof(BSGripHologram).GetField("fittedSize", fields).GetValue(hologram), Is.EqualTo(size), "fitted again");
            }
        }

        [Test]
        public void EnterLeaveAndClear_FadeOnlyTheLocalInstance_WithoutMutatingTargets()
        {
            var count = scene.rootCount;
            var components = handle.GetComponents<Component>().Length;
            var position = handle.transform.position;
            var other = new BSGripHologram();
            hologram.Update(handle, hand, EditorGrabPosePreview.PalmOffset(false), .05f);
            Assert.That(hologram.Target, Is.SameAs(handle));
            Assert.That(hologram.IsVisible, Is.True);
            Assert.That(hologram.Opacity, Is.EqualTo(.4f).Within(.001f));
            Assert.That(other.IsVisible, Is.False);
            Assert.That(BSGripHologram.SharedMaterial.GetFloat("_Opacity"), Is.EqualTo(1f));
            hologram.Update(null, null, Vector3.zero, .01f);
            Assert.That(hologram.Target, Is.Null);
            Assert.That(hologram.Opacity, Is.EqualTo(.32f).Within(.001f));
            hologram.Update(null, null, Vector3.zero, .1f);
            Assert.That(hologram.IsVisible, Is.False);
            hologram.Update(handle, hand, Vector3.zero, .1f);
            hologram.Clear();
            Assert.That(hologram.IsVisible, Is.False);
            Assert.That(scene.rootCount, Is.EqualTo(count));
            Assert.That(handle.GetComponents<Component>().Length, Is.EqualTo(components));
            Assert.That(handle.transform.position, Is.EqualTo(position));
            Assert.That(handle.WorldObj, Is.Null);
        }
    }
}
