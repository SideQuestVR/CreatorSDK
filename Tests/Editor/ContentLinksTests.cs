using System;
using System.Collections.Generic;
using NUnit.Framework;
using Unity.VisualScripting;
using UnityEngine;
using UnityObject = UnityEngine.Object;

namespace BS.SDKEditor.Tests
{
    /// <summary>
    /// Linked objects (ContentLinks): a graph finds only the other copies its own copy's spawner spawned with the tag asked for,
    /// never itself, another player's, or anything the app didn't tell of; reads only where they are and their synced values;
    /// and a found name reaches nothing once the copy no longer qualifies, nor does one made up.
    /// </summary>
    public class ContentLinksTests
    {
        const string Tag = "cat-furniture";

        readonly List<GameObject> made = new List<GameObject>();
        readonly List<Flow> flows = new List<Flow>();

        [TearDown]
        public void TearDown()
        {
            foreach (var flow in flows) flow.Dispose();
            flows.Clear();
            foreach (var go in made) UnityObject.DestroyImmediate(go);
            made.Clear();
            ContentLinks.ResetForTests();
            ContentSync.ResetForTests();
        }

        /// <summary>A copy with a graph, told of by the app (unless <paramref name="told"/> is false); its flow and copy id.</summary>
        (Flow flow, string id, GameObject root) Copy(string name, string spawner, string tag, bool told = true)
        {
            var root = new GameObject(name);
            made.Add(root);
            var machine = root.AddComponent<ScriptMachine>();
            machine.nest.SwitchToEmbed(new FlowGraph());
            var flow = Flow.New(GraphReference.New(machine, true));
            flows.Add(flow);
            var id = ContentSync.CopyOf(flow);
            if (told) ContentLinks.Add(id, spawner, tag, root.transform, root);
            return (flow, id, root);
        }

        static List<string> Ids(List<LinkedObject> found) => found.ConvertAll(linked => linked.copyId);

        [Test]
        public void FindsOnlyTheSameSpawnersOtherObjectsWithThatTag()
        {
            var cat = Copy("Cat", "player-a", "");
            var bed = Copy("Bed", "player-a", Tag);
            Copy("Their Bed", "player-b", Tag);
            Copy("Lamp", "player-a", "lamp");
            Copy("Rug", "player-a", "");

            CollectionAssert.AreEqual(new[] { bed.id }, Ids(ContentLinks.Find(cat.flow, Tag)));
            CollectionAssert.IsEmpty(ContentLinks.Find(cat.flow, "Cat-Furniture"), "tags are compared exactly");
            CollectionAssert.IsEmpty(ContentLinks.Find(bed.flow, Tag), "never itself, and the other bed is another player's");
        }

        [Test]
        public void AGraphTheAppDidntTellOfFindsNothing()
        {
            Copy("Bed", "player-a", Tag);
            var world = Copy("World Graph", "player-a", Tag, told: false);
            CollectionAssert.IsEmpty(ContentLinks.Find(world.flow, Tag));
        }

        [Test]
        public void EveryDeviceGetsTheSameOrder_AndNoMoreThanTheMost()
        {
            var cat = Copy("Cat", "player-a", "");
            var ids = new List<string>();
            for (var i = 0; i < ContentLinks.MaxFound + 3; i++) ids.Add(Copy("Bed " + i, "player-a", Tag).id);
            ids.Sort(StringComparer.Ordinal);
            CollectionAssert.AreEqual(ids.GetRange(0, ContentLinks.MaxFound), Ids(ContentLinks.Find(cat.flow, Tag)));
        }

        [Test]
        public void ReadsWhereItIs_AndItsSyncedValues()
        {
            var cat = Copy("Cat", "player-a", "");
            var bed = Copy("Bed", "player-a", Tag);
            bed.root.transform.SetPositionAndRotation(new Vector3(1, 2, 3), Quaternion.Euler(0, 90, 0));
            ContentSync.Receive(bed.id, "free", "b:1");

            var linked = ContentLinks.Find(cat.flow, Tag)[0];
            Assert.IsTrue(ContentLinks.TryGetPose(cat.flow, linked, out var position, out var rotation));
            Assert.AreEqual(new Vector3(1, 2, 3), position);
            Assert.That(Quaternion.Angle(Quaternion.Euler(0, 90, 0), rotation), Is.LessThan(0.01f));
            Assert.AreEqual(true, ContentLinks.GetSyncedValue(cat.flow, linked, "free", out var has));
            Assert.IsTrue(has);
            ContentLinks.GetSyncedValue(cat.flow, linked, "missing", out has);
            Assert.IsFalse(has);
            ContentLinks.GetSyncedValue(cat.flow, linked, "not a name!", out has);
            Assert.IsFalse(has);

            bed.root.transform.position = new Vector3(4, 5, 6);
            ContentLinks.TryGetPose(cat.flow, linked, out position, out _);
            Assert.AreEqual(new Vector3(4, 5, 6), position, "where it is now, not where it was found");
        }

        [Test]
        public void AFoundObjectReachesNothingOnceItIsGoneOrSwitchedOff()
        {
            var cat = Copy("Cat", "player-a", "");
            var bed = Copy("Bed", "player-a", Tag);
            ContentSync.Receive(bed.id, "free", "b:1");
            var linked = ContentLinks.Find(cat.flow, Tag)[0];

            bed.root.SetActive(false);
            Assert.IsFalse(ContentLinks.TryGetPose(cat.flow, linked, out var position, out _));
            Assert.AreEqual(Vector3.zero, position);
            Assert.IsNull(ContentLinks.GetSyncedValue(cat.flow, linked, "free", out var has));
            Assert.IsFalse(has);
            CollectionAssert.IsEmpty(ContentLinks.Find(cat.flow, Tag));

            bed.root.SetActive(true);
            Assert.IsTrue(ContentLinks.TryGetPose(cat.flow, linked, out _, out _));
            ContentLinks.Remove(bed.id, bed.root);
            Assert.IsFalse(ContentLinks.TryGetPose(cat.flow, linked, out _, out _));
        }

        [Test]
        public void AMadeUpNameReachesNoMoreThanAFind()
        {
            var cat = Copy("Cat", "player-a", "");
            var theirs = Copy("Their Bed", "player-b", Tag);
            var lamp = Copy("Lamp", "player-a", "lamp");
            var rug = Copy("Rug", "player-a", "");
            ContentSync.Receive(theirs.id, "free", "b:1");

            foreach (var forged in new[]
                     {
                         default(LinkedObject),
                         new LinkedObject(theirs.id, Tag),   // another player's
                         new LinkedObject(lamp.id, Tag),     // the spawner's, under another tag
                         new LinkedObject(rug.id, ""),       // the spawner's, with no tag
                         new LinkedObject(rug.id, "rug"),    // ... whatever tag is claimed
                         new LinkedObject(cat.id, ""),       // itself
                         new LinkedObject("player-a|nothing", Tag),
                     })
            {
                Assert.IsFalse(ContentLinks.TryGetPose(cat.flow, forged, out _, out _), forged.copyId + " / " + forged.tag);
                ContentLinks.GetSyncedValue(cat.flow, forged, "free", out var has);
                Assert.IsFalse(has, forged.copyId + " / " + forged.tag);
            }
        }

        [Test]
        public void ACopyBuiltAgainIsNotTakenAwayByTheOneBefore()
        {
            var cat = Copy("Cat", "player-a", "");
            var bed = Copy("Bed", "player-a", Tag);
            var again = new GameObject("Bed Again");
            made.Add(again);
            ContentLinks.Add(bed.id, "player-a", Tag, again.transform, again);
            ContentLinks.Remove(bed.id, bed.root);
            CollectionAssert.AreEqual(new[] { bed.id }, Ids(ContentLinks.Find(cat.flow, Tag)));
            ContentLinks.Remove(bed.id, again);
            CollectionAssert.IsEmpty(ContentLinks.Find(cat.flow, Tag));
        }

        [Test]
        public void TheAppIgnoresWhatCantBeALink()
        {
            var cat = Copy("Cat", "player-a", "");
            var odd = new GameObject("Odd");
            made.Add(odd);
            ContentLinks.Add("player-a|odd", "player-a", "has spaces", odd.transform, odd);
            ContentLinks.Add("player-a|nobody", "", Tag, odd.transform, odd);
            CollectionAssert.IsEmpty(ContentLinks.Find(cat.flow, Tag));
            // In the app, the scope's own kind of it (which ends the flow).
            Assert.Catch<InvalidOperationException>(() => ContentLinks.Find(cat.flow, "has spaces"));
            Assert.Catch<InvalidOperationException>(() => ContentLinks.Find(cat.flow, ""));
            Assert.IsFalse(ContentLinks.IsValidTag(new string('a', ContentLinks.MaxTagLength + 1)));
            Assert.IsTrue(ContentLinks.IsValidTag(Tag));
        }

        [Test]
        public void AHandleSaysNothingAboutItsCopy()
        {
            var cat = Copy("Cat", "player-a", "");
            Copy("Bed", "player-a", Tag);
            Copy("Bed 2", "player-a", Tag);
            var found = ContentLinks.Find(cat.flow, Tag);
            Assert.AreEqual("Linked Object", found[0].ToString());
            Assert.AreEqual(found[0].GetHashCode(), found[1].GetHashCode());
            Assert.AreNotEqual(found[0], found[1]);
            Assert.AreEqual(found[0], ContentLinks.Find(cat.flow, Tag)[0], "the same object is the same name each time");
        }
    }
}
