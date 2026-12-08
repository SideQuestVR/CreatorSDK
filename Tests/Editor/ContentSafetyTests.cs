using System;
using System.Collections.Generic;
using BS.Security;
using NUnit.Framework;
using Unity.VisualScripting;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BS.SDKEditor.Tests
{
    /// <summary>The safety levels: their limits, which version a viewer gets, and what another player's copy loses.</summary>
    public class ContentSafetyTests
    {
        readonly List<Object> made = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            foreach (var thing in made)
                if (thing != null) Object.DestroyImmediate(thing);
            made.Clear();
        }

        GameObject Make(string name, Transform parent = null)
        {
            var go = new GameObject(name);
            if (parent != null) go.transform.SetParent(parent, false);
            else
            {
                go.SetActive(false);
                made.Add(go);
            }
            return go;
        }

        /// <summary>A child with a renderer of <paramref name="materials"/> distinct materials.</summary>
        GameObject Version(Transform root, string name, int materials)
        {
            var version = Make(name, root);
            var renderer = version.AddComponent<MeshRenderer>();
            var list = new Material[materials];
            for (var i = 0; i < materials; i++)
            {
                list[i] = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                made.Add(list[i]);
            }
            renderer.sharedMaterials = list;
            return version;
        }

        [Test]
        public void TheLimitsAreShanes()
        {
            var safe = ContentSafety.LimitsFor(PlayerContentKind.Avatar, SafetyLevel.Safe);
            var full = ContentSafety.LimitsFor(PlayerContentKind.Avatar, SafetyLevel.FullTrust);
            Assert.AreEqual(32000, safe.Triangles);
            Assert.AreEqual(4, safe.Materials);
            Assert.AreEqual(1, safe.ParticleSystems);
            Assert.AreEqual(30, safe.Particles);
            Assert.AreEqual(12, safe.JiggleBones);
            Assert.AreEqual(70000, full.Triangles);
            Assert.AreEqual(16, full.Materials);
            Assert.AreEqual(24, full.JiggleBones);
            var objectSafe = ContentSafety.LimitsFor(PlayerContentKind.Object, SafetyLevel.Safe);
            Assert.AreEqual(0, objectSafe.ParticleSystems, "objects have no particles at Safe");
            Assert.AreEqual(objectSafe.DataBytes, safe.DataBytes, "the same data limit for avatars and objects");
        }

        [Test]
        public void RolesAreKeptFromTheirLevelUp()
        {
            Assert.IsTrue(ContentSafety.RemoteKeeps(ContentRole.Safe, SafetyLevel.Safe));
            Assert.IsFalse(ContentSafety.RemoteKeeps(ContentRole.Balanced, SafetyLevel.Safe));
            Assert.IsTrue(ContentSafety.RemoteKeeps(ContentRole.Balanced, SafetyLevel.Balanced));
            Assert.IsFalse(ContentSafety.RemoteKeeps(ContentRole.FullTrust, SafetyLevel.Balanced));
            Assert.IsTrue(ContentSafety.RemoteKeeps(ContentRole.FullTrust, SafetyLevel.FullTrust));
            Assert.IsFalse(ContentSafety.RemoteKeeps(ContentRole.Refused, SafetyLevel.FullTrust));
            Assert.IsFalse(ContentSafety.RemoteRunsScripts(SafetyLevel.Safe));
            Assert.IsTrue(ContentSafety.RemoteRunsScripts(SafetyLevel.Balanced));
            Assert.IsFalse(ContentSafety.RemoteRunsOwnerNodes(SafetyLevel.Balanced));
            Assert.IsTrue(ContentSafety.RemoteRunsOwnerNodes(SafetyLevel.FullTrust));
        }

        [Test]
        public void AViewerGetsTheirLevelsVersion_OrTheNextSaferOne()
        {
            var root = Make("root");
            var safe = Version(root.transform, "safe", 2);
            var full = Version(root.transform, "full", 10);
            var variants = root.AddComponent<BSContentVariants>();
            variants.safe = safe;
            variants.fullTrust = full;

            var choice = ContentSafety.Choose(root, PlayerContentKind.Avatar, SafetyLevel.FullTrust);
            Assert.AreSame(full, choice.Version);
            Assert.AreEqual("", choice.Reason);

            choice = ContentSafety.Choose(root, PlayerContentKind.Avatar, SafetyLevel.Balanced);
            Assert.AreSame(safe, choice.Version, "no Balanced version: the next safer one");
            Assert.AreEqual(SafetyLevel.Safe, choice.MadeFor);
            StringAssert.Contains("no Balanced version", choice.Reason);

            Assert.AreSame(full, ContentSafety.OwnersVersion(root, out var madeFor), "the owner's copy is the most trusting");
            Assert.AreEqual(SafetyLevel.FullTrust, madeFor);
        }

        [Test]
        public void AVersionOverItsLimitsFallsToTheNextSaferOne_AndNoneLeavesNothing()
        {
            var root = Make("root");
            var safe = Version(root.transform, "safe", 6);
            var balanced = Version(root.transform, "balanced", 9);
            var variants = root.AddComponent<BSContentVariants>();
            variants.safe = safe;
            variants.balanced = balanced;

            // Balanced allows 8 materials: its own version has 9, Safe's has 6.
            var choice = ContentSafety.Choose(root, PlayerContentKind.Object, SafetyLevel.Balanced);
            Assert.AreSame(safe, choice.Version);
            StringAssert.Contains("materials", choice.Reason);

            // Safe allows 4: nothing fits.
            choice = ContentSafety.Choose(root, PlayerContentKind.Object, SafetyLevel.Safe);
            Assert.IsNull(choice.Version);
            StringAssert.Contains("materials", choice.Reason);
        }

        [Test]
        public void AnOldSingleRootIsEveryVersion()
        {
            var root = Make("old");
            root.AddComponent<MeshRenderer>();
            Assert.AreSame(root, ContentSafety.Choose(root, PlayerContentKind.Object, SafetyLevel.Safe).Version);
            Assert.AreSame(root, ContentSafety.OwnersVersion(root, out _));
        }

        [Test]
        public void BsLightGoesFromEveryCopy_AndAnExtraLightIsDestroyedNotSwitchedOff()
        {
            var root = Make("copy");
            Make("lamp a", root.transform).AddComponent<BSLight>();
            Make("lamp b", root.transform).AddComponent<BSLight>();
            Assert.AreEqual(2, root.GetComponentsInChildren<Light>(true).Length, "BS Light brings a Light");

            var notes = new List<string>();
            ContentSafety.RemoveEverywhere(root, notes);
            Assert.IsEmpty(root.GetComponentsInChildren<BSLight>(true));
            Assert.AreEqual(2, root.GetComponentsInChildren<Light>(true).Length, "their lights stay");

            ContentSafety.Strip(root, PlayerContentKind.Object, SafetyLevel.Balanced, notes);
            var lights = root.GetComponentsInChildren<Light>(true);
            Assert.AreEqual(1, lights.Length, "the extra one is gone, not off: nothing can switch it back on");
            Assert.IsTrue(lights[0].enabled);
        }

        [Test]
        public void WhatRequiresARemovedComponentGoesWithIt()
        {
            var root = Make("copy");
            var lamp = Make("lamp", root.transform);
            lamp.AddComponent<BSLight>();
            // Safe keeps no lights: the Light goes, and so does the BS Light that requires it.
            ContentSafety.Strip(root, PlayerContentKind.Object, SafetyLevel.Safe, new List<string>());
            Assert.IsEmpty(root.GetComponentsInChildren<Light>(true));
            Assert.IsEmpty(root.GetComponentsInChildren<BSLight>(true));
        }

#if GREENFIELD_PROJECT
        // ContentRootMarker is in the Visual Scripting fork, which only the app has.
        [Test]
        public void AWorldsGraphAddsNothingToPlayerContent()
        {
            var root = Make("copy");
            var part = Make("part", root.transform);
            var elsewhere = Make("world prop");
            var addComponent = new Member(typeof(GameObject), nameof(GameObject.AddComponent));

            Assert.IsFalse(ContentSafety.IsPlayerContent(part));
            ContentSafety.MarkAsPlayerContent(root);
            Assert.IsTrue(ContentSafety.IsPlayerContent(part));
            Assert.Throws<InvalidOperationException>(() => ContentRootMarker.RefuseAdding(part, addComponent));
            Assert.Throws<InvalidOperationException>(() => ContentRootMarker.RefuseAdding(part.transform, addComponent));
            Assert.DoesNotThrow(() => ContentRootMarker.RefuseAdding(elsewhere, addComponent), "the world's own objects");
            Assert.DoesNotThrow(() => ContentRootMarker.RefuseAdding(part, new Member(typeof(GameObject), nameof(GameObject.SetActive))));
        }
#endif

        [Test]
        public void ExtrasPastTheCountsAreTakenOff()
        {
            var root = Make("copy");
            Make("light a", root.transform).AddComponent<Light>();
            Make("light b", root.transform).AddComponent<Light>();
            var first = Make("sparks a", root.transform).AddComponent<ParticleSystem>();
            var firstMain = first.main;
            firstMain.maxParticles = 500;
            Make("sparks b", root.transform).AddComponent<ParticleSystem>();

            var notes = new List<string>();
            ContentSafety.Strip(root, PlayerContentKind.Object, SafetyLevel.Balanced, notes);

            Assert.AreEqual(1, root.GetComponentsInChildren<Light>(true).Length, "Balanced objects keep 1 light");
            Assert.AreEqual(1, root.GetComponentsInChildren<ParticleSystem>(true).Length, "and 1 particle system");
            Assert.AreEqual(100, root.GetComponentInChildren<ParticleSystem>(true).main.maxParticles, "clamped to 100 particles");
            Assert.IsNotEmpty(notes);
        }
    }
}
