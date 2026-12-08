using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace BS.SDKEditor.Tests
{
    /// <summary>Synced values: what travels, what is refused, and the limits a copy keeps to.</summary>
    public class ContentSyncTests
    {
        [SetUp]
        public void SetUp() => ContentSync.ResetForTests();

        [TearDown]
        public void TearDown() => ContentSync.ResetForTests();

        static IEnumerable<object> Plain()
        {
            yield return true;
            yield return 42;
            yield return 1.25f;
            yield return "hello";
            yield return new Vector2(1, 2);
            yield return new Vector3(1, 2, 3);
            yield return new Vector4(1, 2, 3, 4);
            yield return new Quaternion(0, 0.6f, 0, 0.8f);
            yield return new Color(0.1f, 0.2f, 0.3f, 1f);
        }

        [TestCaseSource(nameof(Plain))]
        public void PlainValuesGoAndComeBackTheSame(object value) => Assert.AreEqual(value, ContentSync.Decode(ContentSync.Encode(value)));

        [Test]
        public void OthersAreNotSynced()
        {
            Assert.IsNull(ContentSync.Encode(float.NaN));
            Assert.IsNull(ContentSync.Encode(new Vector3(float.PositiveInfinity, 0, 0)));
            Assert.IsNull(ContentSync.Encode(new string('x', ContentSync.MaxText + 1)));
            Assert.IsNull(ContentSync.Encode(new object()));
            var go = new GameObject();
            try { Assert.IsNull(ContentSync.Encode(go)); }
            finally { UnityEngine.Object.DestroyImmediate(go); }
            Assert.IsNull(ContentSync.Decode("x:1"));
            Assert.IsNull(ContentSync.Decode("f:NaN"));
            Assert.IsNull(ContentSync.Decode("v3:1,2"));
            Assert.IsNull(ContentSync.Decode("s:" + new string('x', ContentSync.MaxText + 1)));
        }

        [TestCase("speed", true)]
        [TestCase("light-on_2", true)]
        [TestCase("", false)]
        [TestCase("has space", false)]
        [TestCase("dot.ted", false)]
        [TestCase("0123456789012345678901234567890123", false)]
        public void Names(string key, bool valid) => Assert.AreEqual(valid, ContentSync.IsValidKey(key));

        [Test]
        public void ACopyKeepsToItsLimits()
        {
            // Outside player content (no scope): kept on this device, under the same limits.
            for (var i = 0; i < 10; i++) ContentSync.Set(null, "k" + i, i);
            Assert.Catch<InvalidOperationException>(() => ContentSync.Set(null, "k10", 10), "10 sets a second at most");
        }

        [Test]
        public void ReceivedValuesNeedAKnownCopyAndAName()
        {
            var raised = new List<SyncedValueArgs>();
            void Heard(SyncedValueArgs args) => raised.Add(args);
            Unity.VisualScripting.EventBus.Register<SyncedValueArgs>(new Unity.VisualScripting.EventHook(ContentSync.ChangedHook, "rsid|obj"), Heard);
            try
            {
                ContentSync.Receive("rsid|obj", "on", "b:1");
                ContentSync.Receive("rsid|obj", "on", "b:1"); // the same again: no event
                ContentSync.Receive("rsid|obj", "bad name", "b:1");
                ContentSync.Receive("local:1", "on", "b:1"); // nothing arrives for this device's own
                ContentSync.Receive("rsid|obj", "x", "not a value");
                Assert.AreEqual(1, raised.Count);
                Assert.AreEqual(true, raised[0].Value);
                ContentSync.Receive("rsid|obj", "on", null); // taken away
                Assert.AreEqual(2, raised.Count);
                Assert.IsNull(raised[1].Value);
            }
            finally
            {
                Unity.VisualScripting.EventBus.Unregister(new Unity.VisualScripting.EventHook(ContentSync.ChangedHook, "rsid|obj"), (Action<SyncedValueArgs>)Heard);
            }
        }

        [Test]
        public void AFullCopyTakesNoNewNames()
        {
            for (var i = 0; i < ContentSync.MaxKeys; i++) ContentSync.Receive("rsid|obj", "k" + i, "i:" + i);
            var raised = 0;
            void Heard(SyncedValueArgs args) => raised++;
            Unity.VisualScripting.EventBus.Register<SyncedValueArgs>(new Unity.VisualScripting.EventHook(ContentSync.ChangedHook, "rsid|obj"), Heard);
            try
            {
                ContentSync.Receive("rsid|obj", "one-more", "i:1");
                Assert.AreEqual(0, raised);
                ContentSync.Receive("rsid|obj", "k0", "i:99"); // a name it has still changes
                Assert.AreEqual(1, raised);
            }
            finally
            {
                Unity.VisualScripting.EventBus.Unregister(new Unity.VisualScripting.EventHook(ContentSync.ChangedHook, "rsid|obj"), (Action<SyncedValueArgs>)Heard);
            }
        }
    }
}
