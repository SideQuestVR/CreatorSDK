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
        public void EveryLimitAVersionIsOver_IsSaid_AndOneRootIsJudgedOnce()
        {
            var limits = ContentSafety.LimitsFor(PlayerContentKind.Object, SafetyLevel.Safe);
            var heavy = new SafetyMeasure { Triangles = 40000, Materials = 6, DataBytes = 40L * 1024 * 1024 };
            var over = ContentSafety.Excesses(heavy, limits);
            CollectionAssert.AreEqual(new[] { SafetyLimit.Triangles, SafetyLimit.Materials, SafetyLimit.DataBytes }, over.ConvertAll(e => e.Limit));
            Assert.AreEqual(6, over[1].Has);
            Assert.AreEqual(4, over[1].Allows);
            var problem = ContentSafety.FitProblem(heavy, limits, "Safe");
            StringAssert.StartsWith("has ", problem);
            StringAssert.Contains(", 6 materials (Safe allows 4) and 40 MB of meshes and textures (Safe allows 32 MB)", problem);
            Assert.IsNull(ContentSafety.FitProblem(new SafetyMeasure(), limits, "Safe"));
            Assert.AreEqual(33, ContentSafety.Megabytes(32L * 1024 * 1024 + 1), "a byte over 32 MB doesn't read as 32");

            // Made before the levels: the one prefab is every slot, and one verdict.
            var middling = OldRoot("middling", 6);
            Assert.AreSame(middling, ContentSafety.Choose(middling, PlayerContentKind.Object, SafetyLevel.Balanced).Version);
            var choice = ContentSafety.Choose(middling, PlayerContentKind.Object, SafetyLevel.Safe);
            Assert.IsNull(choice.Version);
            Assert.IsTrue(choice.OneVersion);
            Assert.AreEqual("it has 6 materials (Safe allows 4)", choice.Reason);
            Assert.AreEqual(SafetyLevel.Balanced, ContentSafety.ShownFrom(middling, PlayerContentKind.Object, SafetyLevel.Safe));
            Assert.AreEqual(SafetyLevel.FullTrust, ContentSafety.ShownFrom(middling, PlayerContentKind.Object, SafetyLevel.Balanced), "only the levels above it");

            var heavyRoot = OldRoot("heavy", 20);
            choice = ContentSafety.Choose(heavyRoot, PlayerContentKind.Object, SafetyLevel.FullTrust);
            Assert.IsNull(choice.Version);
            Assert.AreEqual(1, choice.Refused.Count, "three slots, one prefab: judged once");
            Assert.AreEqual(SafetyLevel.FullTrust, choice.Refused[0].Slot);
            Assert.AreEqual("it has 20 materials (Full Trust allows 16)", choice.Reason);
            Assert.IsNull(ContentSafety.ShownFrom(heavyRoot, PlayerContentKind.Object, SafetyLevel.Safe), "over Full Trust: no level shows it");
            Assert.IsNull(ContentSafety.ShownFrom(heavyRoot, PlayerContentKind.Object, SafetyLevel.FullTrust), "nothing above Full Trust");
        }

        [Test]
        public void MeshParticles_CountTheirTriangles_AsTheLevelsCopyDrawsThem()
        {
            var root = Make("sparks");
            var particles = root.AddComponent<ParticleSystem>();
            var main = particles.main;
            main.maxParticles = 500;
            var drawn = root.GetComponent<ParticleSystemRenderer>();
            drawn.renderMode = ParticleSystemRenderMode.Mesh;
            var mesh = new Mesh { vertices = new Vector3[30], triangles = new int[30] }; // 10 triangles
            made.Add(mesh);
            drawn.SetMeshes(new[] { mesh });

            Assert.AreEqual(5000, ContentSafety.MeasureOf(root).Triangles, "as made: every particle");
            // Objects at Balanced keep one system of 100 particles, at Safe none.
            Assert.AreEqual(1000, ContentSafety.MeasureFor(root, ContentSafety.LimitsFor(PlayerContentKind.Object, SafetyLevel.Balanced)).Triangles);
            Assert.AreEqual(0, ContentSafety.MeasureFor(root, ContentSafety.LimitsFor(PlayerContentKind.Object, SafetyLevel.Safe)).Triangles);

            drawn.renderMode = ParticleSystemRenderMode.Billboard;
            Assert.AreEqual(0, ContentSafety.MeasureOf(root).Triangles, "billboards aren't meshes");
        }

        [Test]
        public void TextureData_CountsAlikeOnEveryPlatform()
        {
            var dxt1 = new Texture2D(256, 256, TextureFormat.DXT1, false);
            var dxt5 = new Texture2D(256, 256, TextureFormat.DXT5, false);
            var raw = new Texture2D(256, 256, TextureFormat.RGBA32, false);
            made.Add(dxt1);
            made.Add(dxt5);
            made.Add(raw);
            Assert.AreEqual(256 * 256 / 2, BundleObjectRules.LevelBytesOf(dxt1), "compressed: 4 bits a pixel");
            Assert.AreEqual(BundleObjectRules.LevelBytesOf(dxt1), BundleObjectRules.LevelBytesOf(dxt5), "whatever it is compressed to");
            Assert.AreEqual(256 * 256 * 4, BundleObjectRules.LevelBytesOf(raw), "uncompressed: its own size");
            Assert.AreEqual(256 * 256, BundleObjectRules.BytesOf(dxt5), "the memory budget still counts the real format");

            var mesh = new Mesh { vertices = new Vector3[3], triangles = new[] { 0, 1, 2 } };
            made.Add(mesh);
            Assert.AreEqual(3 * 12 + 3 * 2, BundleObjectRules.LevelBytesOf(mesh), "positions at 32 bits, 16-bit indices");
        }

        /// <summary>A loaded root made before the levels (no variants): one renderer of <paramref name="materials"/> materials.</summary>
        GameObject OldRoot(string name, int materials)
        {
            var root = Make(name);
            var list = new Material[materials];
            for (var i = 0; i < materials; i++)
            {
                list[i] = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                made.Add(list[i]);
            }
            root.AddComponent<MeshRenderer>().sharedMaterials = list;
            return root;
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
