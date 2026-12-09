#if !GREENFIELD_PROJECT
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using BS;
using BS.Utilities.Async;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Rendering;
using UnityEngine.TestTools;

namespace BS.SDKEditor.Tests
{
    /// <summary>
    /// A Local Space Teleporter in Play mode: a body tagged as the local player crossing its trigger sends the queued
    /// teleport with the destination's landing and facing, an untagged body doesn't, and the portal photographs its
    /// destination when it starts and again when the destination moves. The body is a kinematic stand-in, so this needs
    /// no player; the player's own handling of the teleport is BSFlexaPlayer.Scene.cs.
    /// </summary>
    public class TeleporterTriggerPlayModeTests
    {
        /// <summary>SessionState key: set it before entering Play mode to keep the SDK's bootstrap (Ora, the page, the
        /// Play-mode player) from starting, so a test owns the scene. Read once, at subsystem registration.</summary>
        internal const string SuppressBrowserKey = "BS_PLAY_TEST_SUPPRESS_BROWSER";

        readonly List<Object> owned = new List<Object>();
        BSScene scene;
        UnityAction<Vector3, Vector3, bool, bool> onTeleport;
        int teleports;
        Vector3 landed, facing;
        bool stopped, spawned, schedulerStarted, originalRunInBackground;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void SuppressBrowserBootstrap()
        {
            // This runs before the SDK's BeforeSceneLoad bootstrap, including after the domain reload.
            if (UnityEditor.SessionState.GetBool(SuppressBrowserKey, false))
            {
                BSStarterUpper.SpawnOnPlay = false;
                Debug.Log("SDK_PLAY_TEST_BOOTSTRAP: suppressed Ora startup for an isolated Play-mode test.");
            }
        }

        [UnityTest]
        public IEnumerator TaggedBodyCrossingPortal_UsesQueuedTeleport_AndRefreshesTheDestinationPhoto()
        {
            UnityEditor.SessionState.SetBool(SuppressBrowserKey, true);
            yield return new EnterPlayMode();
            UnityEditor.SessionState.SetBool(SuppressBrowserKey, false);
            originalRunInBackground = Application.runInBackground;
            Application.runInBackground = true;
            UnityGame.SetMainThread();
            scene = BSScene.Instance();
            scene.state = SceneState.UNITY_READY;
            scene.settings = new BSSceneSettings(scene.InstanceID.ToString());
            scene.link = New("Teleporter test scene link").AddComponent<BSLink>();
            scene.link.scene = scene;
            UnityMainThreadTaskScheduler.Default.SetMonoBehaviour(scene.link);
            scene.link.StartCoroutine(UnityMainThreadTaskScheduler.Default.Coroutine());
            schedulerStarted = true;
            onTeleport = (position, rotation, stop, spawn) =>
            {
                teleports++;
                landed = position; facing = rotation; stopped = stop; spawned = spawn;
            };
            scene.events.OnTeleport.AddListener(onTeleport);

            // The viewer the portal photographs for: a main camera at the origin, looking down +Z.
            var viewer = New("Viewer");
            viewer.tag = "MainCamera";
            viewer.AddComponent<Camera>();

            var portalObject = Object.Instantiate(Resources.Load<GameObject>("CreatorConveniences/Prefabs/LocalSpaceTeleporter"));
            owned.Add(portalObject);
            portalObject.transform.position = new Vector3(0f, 0f, 2f);
            var portal = portalObject.GetComponent<BSTeleporter>();
            Assert.That(portal.Destination, Is.Not.Null);
            portal.Destination.SetPositionAndRotation(new Vector3(4f, 0f, 6f), Quaternion.Euler(0f, 90f, 0f));
            Backdrop(new Vector3(7f, 1.6f, 6f), new Color(.8f, .05f, .02f));
            Backdrop(new Vector3(-7f, 1.6f, 6f), new Color(.02f, .1f, .8f));
            yield return WaitForPhoto(portal, portal.DestinationPose.position);
            var firstPhoto = PhotoCenter(portal);
            Assert.That(firstPhoto.r, Is.GreaterThan(firstPhoto.b + .1f), $"the photo of the red backdrop is {firstPhoto}");

            var ordinary = Body("Untagged object crossing the portal", "Untagged");
            yield return Cross(ordinary);
            Assert.That(teleports, Is.Zero, "An ordinary collider cannot activate the local-player trigger.");
            Object.Destroy(ordinary.gameObject);

            var player = Body("Local player stand-in", BSTeleporter.LocalPlayerTag);
            yield return Cross(player);
            yield return WaitForTeleports(1);
            AssertLanding(new Vector3(4f, 0f, 6f), 90f);
            Assert.That(stopped, Is.True);
            Assert.That(spawned, Is.False);

            portal.Destination = null;
            var secondPosition = new Vector3(-4f, 0f, 6f);
            portal.DestinationPosition = portal.transform.InverseTransformPoint(secondPosition);
            portal.DestinationYaw = 270f;
            yield return WaitForPhoto(portal, secondPosition);
            var secondPhoto = PhotoCenter(portal);
            Assert.That(secondPhoto.b, Is.GreaterThan(secondPhoto.r + .1f), $"the photo of the blue backdrop is {secondPhoto}");
            Assert.That(Vector3.Distance(new Vector3(firstPhoto.r, firstPhoto.g, firstPhoto.b), new Vector3(secondPhoto.r, secondPhoto.g, secondPhoto.b)), Is.GreaterThan(.1f));
            // Past the portal's cooldown (0.5 s of game time) before crossing again.
            var ready = Time.time + .6f;
            while (Time.time < ready) yield return null;
            yield return Cross(player);
            yield return WaitForTeleports(2);
            AssertLanding(secondPosition, 270f);
            Debug.Log("SDK_TELEPORT_PLAY_PASS: a tagged body crossing the trigger dispatches the queued teleport, an untagged one doesn't; override/local landing and facing resolve; the destination image is captured and refreshed.");
        }

        // A kinematic body with the local player torso's layer, standing in front of the portal.
        Rigidbody Body(string name, string tag)
        {
            var go = New(name);
            go.tag = tag;
            go.layer = 23;
            var capsule = go.AddComponent<CapsuleCollider>();
            capsule.radius = .2f;
            capsule.height = 1f;
            var body = go.AddComponent<Rigidbody>();
            body.isKinematic = true;
            body.position = new Vector3(0f, 1f, 0f);
            go.transform.position = body.position;
            return body;
        }

        // Moves the body through the portal and out the far side, a physics step at a time, then back to the start.
        IEnumerator Cross(Rigidbody body)
        {
            for (var z = 0f; z <= 4f; z += .25f)
            {
                body.MovePosition(new Vector3(0f, 1f, z));
                yield return PhysicsStep();
            }
            body.position = new Vector3(0f, 1f, 0f);
            yield return PhysicsStep();
        }

        // Until a physics step has run. An Edit-mode test's WaitForFixedUpdate (and WaitForSeconds) is one editor tick,
        // and batch mode ticks many times a step: the body went through the trigger between two steps, never inside it.
        static IEnumerator PhysicsStep()
        {
            var stepped = Time.fixedTime;
            var deadline = Time.realtimeSinceStartup + 1f;
            while (Time.fixedTime == stepped && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(Time.fixedTime, Is.Not.EqualTo(stepped), "No physics step ran.");
        }

        IEnumerator WaitForTeleports(int expectedCount)
        {
            var deadline = Time.realtimeSinceStartup + 4f;
            while (teleports < expectedCount && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(teleports, Is.EqualTo(expectedCount), "Crossing the prefab's trigger must dispatch its queued event.");
        }

        void AssertLanding(Vector3 position, float yaw)
        {
            Assert.That(Vector3.Distance(landed, position), Is.LessThan(.001f));
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(facing.y, yaw)), Is.LessThan(.01f));
        }

        IEnumerator WaitForPhoto(BSTeleporter portal, Vector3 destination)
        {
            var deadline = Time.realtimeSinceStartup + 3f;
            var captured = typeof(BSTeleporter).GetField("capturedDestination", BindingFlags.Instance | BindingFlags.NonPublic);
            while (Time.realtimeSinceStartup < deadline)
            {
                var pose = (Pose)captured.GetValue(portal);
                var block = new MaterialPropertyBlock();
                portal.GetComponent<MeshRenderer>().GetPropertyBlock(block);
                if (block.GetFloat("_HasImage") > .5f && (pose.position - destination).sqrMagnitude < .000001f) yield break;
                yield return null;
            }
            Assert.Fail("The portal's normal startup/update path did not capture the destination image.");
        }

        static Color PhotoCenter(BSTeleporter portal)
        {
            var block = new MaterialPropertyBlock();
            portal.GetComponent<MeshRenderer>().GetPropertyBlock(block);
            var texture = block.GetTexture("_MainTex") as RenderTexture;
            Assert.That(texture, Is.Not.Null);
            var previous = RenderTexture.active;
            var image = new Texture2D(1, 1, TextureFormat.RGB24, false);
            try
            {
                RenderTexture.active = texture;
                image.ReadPixels(new Rect(texture.width / 2, texture.height / 2, 1f, 1f), 0, 0);
                image.Apply();
                return image.GetPixel(0, 0);
            }
            finally { RenderTexture.active = previous; Object.Destroy(image); }
        }

        void Backdrop(Vector3 position, Color color)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            owned.Add(go);
            go.transform.position = position;
            go.transform.localScale = new Vector3(.1f, 8f, 8f);
            // An unlit colour in the pipeline the project renders with: without URP its shader draws in the error magenta,
            // which is as red as it is blue.
            var shader = Shader.Find(GraphicsSettings.currentRenderPipeline != null
                ? "Universal Render Pipeline/Unlit" : "Unlit/Color");
            Assert.That(shader, Is.Not.Null, "an unlit shader");
            var material = new Material(shader) { color = color };
            owned.Add(material);
            go.GetComponent<Renderer>().sharedMaterial = material;
        }
        GameObject New(string name) { var go = new GameObject(name); owned.Add(go); return go; }

        [UnityTearDown]
        public IEnumerator CleanUp()
        {
            UnityEditor.SessionState.SetBool(SuppressBrowserKey, false);
            if (scene != null && onTeleport != null) scene.events.OnTeleport.RemoveListener(onTeleport);
            if (schedulerStarted && UnityMainThreadTaskScheduler.Default.IsRunning)
            {
                LogAssert.Expect(LogType.Error, "EXITED THE COROUTINE, BAD THING TO HAPPEN");
                UnityMainThreadTaskScheduler.Default.Cancel();
                yield return null;
                yield return null;
            }
            for (var i = owned.Count - 1; i >= 0; i--) if (owned[i] != null) Object.Destroy(owned[i]);
            owned.Clear();
            Application.runInBackground = originalRunInBackground;
            yield return null;
            if (Application.isPlaying) yield return new ExitPlayMode();
        }
    }
}
#endif
