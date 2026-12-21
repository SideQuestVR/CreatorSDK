using System;
using System.Collections.Generic;
using Unity.VisualScripting;
using UnityEngine;

namespace BS
{
    /// <summary>
    /// Another inventory object that Find Linked Objects found: a name for it, and nothing else. Where it is and its synced
    /// values are read through the linked object nodes, which look it up again every time (<see cref="ContentLinks"/>), so a
    /// name kept after the object went, or made some other way, reaches nothing.
    /// </summary>
    public readonly struct LinkedObject : IEquatable<LinkedObject>
    {
        internal readonly string copyId;
        internal readonly string tag;

        internal LinkedObject(string copyId, string tag)
        {
            this.copyId = copyId;
            this.tag = tag;
        }

        public bool Equals(LinkedObject other) =>
            string.Equals(copyId, other.copyId, StringComparison.Ordinal) && string.Equals(tag, other.tag, StringComparison.Ordinal);

        public override bool Equals(object obj) => obj is LinkedObject other && Equals(other);

        /// <summary>The same for every one: nothing about which copy it names leaves this type.</summary>
        public override int GetHashCode() => 0;

        public override string ToString() => "Linked Object";
    }

    /// <summary>
    /// Linked objects: inventory objects that one player spawned, and that their creators gave the same link tag in the Builder,
    /// find each other (Find Linked Objects). A graph can read where the others are (Linked Object Pose) and their synced values
    /// (Read Linked Synced Value), and nothing else: it can't move them, change them or reach any of their parts.
    /// </summary>
    /// <remarks>
    /// <para><b>Only the same spawner's.</b> The app says who spawned each copy it builds: the room session the server recorded
    /// for the spawn, never anything the content says. A graph finds only copies with the same spawner as its own copy, and
    /// never its own. Another player's objects, a world and an avatar are never found, and a graph that isn't in an object the
    /// app built (a world's, an avatar's, one in the SDK's Play mode) finds nothing.</para>
    /// <para><b>Only by tag.</b> A copy whose object has no link tag is never found, whatever looks for it. Finding needs no tag
    /// of the finder's own.</para>
    /// <para><b>Read only.</b> A found object is a <see cref="LinkedObject"/>, not its GameObject. Each read checks again that it
    /// is still there, still has that tag and still has the reader's spawner, so a name gives no more than a find would.</para>
    /// <para>Nothing new is learned: where an object is and the synced values its owner's copy sends are what every player in the
    /// room already has.</para>
    /// <para>Main thread.</para>
    /// </remarks>
    public static class ContentLinks
    {
        /// <summary>A link tag is 1 to this many letters, digits, '_' or '-', as a synced value's name is.</summary>
        public const int MaxTagLength = ContentSync.MaxKeyLength;

        /// <summary>Most objects one find gives: a player has 10 objects in a room at most.</summary>
        public const int MaxFound = 16;

        /// <summary>Copies known at once: a bound, as the room's own limits keep it far below.</summary>
        const int MaxCopies = 512;

        sealed class Copy
        {
            internal string spawner;
            internal string tag;
            internal Transform root;
            internal object owner;
        }

        static readonly Dictionary<string, Copy> copies = new Dictionary<string, Copy>(StringComparer.Ordinal);
        static readonly List<string> scratch = new List<string>();

        /// <summary>A link tag the Builder accepts and the app reads: 1 to <see cref="MaxTagLength"/> letters, digits, '_' or '-'.</summary>
        public static bool IsValidTag(string tag) => ContentSync.IsValidKey(tag);

        // ------------------------------------------------------------------ for the app

        /// <summary>
        /// A copy of an inventory object is here and awake. <paramref name="copyId"/> is its scope's copy id (the one its graphs
        /// run under), <paramref name="spawner"/> who spawned it as the server recorded it, <paramref name="tag"/> its link tag
        /// (empty, or one that isn't valid: it is never found, though its graphs can find others), <paramref name="root"/> what
        /// it moves with. <paramref name="owner"/> is who may take it away (<see cref="Remove"/>): a copy built again under the
        /// same name replaces the one before, which may go after it.
        /// </summary>
        internal static void Add(string copyId, string spawner, string tag, Transform root, object owner)
        {
            if (string.IsNullOrEmpty(copyId) || string.IsNullOrEmpty(spawner) || root == null || owner == null) return;
            if (!copies.ContainsKey(copyId) && copies.Count >= MaxCopies)
            {
                Prune();
                if (copies.Count >= MaxCopies) return;
            }
            copies[copyId] = new Copy { spawner = spawner, tag = IsValidTag(tag) ? tag : "", root = root, owner = owner };
        }

        /// <summary>The copy went (or was switched off): only <paramref name="owner"/>'s entry goes.</summary>
        internal static void Remove(string copyId, object owner)
        {
            if (copyId != null && copies.TryGetValue(copyId, out var copy) && ReferenceEquals(copy.owner, owner)) copies.Remove(copyId);
        }

        /// <summary>Tests: forget everything.</summary>
        internal static void ResetForTests() => copies.Clear();

        // ------------------------------------------------------------------ for the nodes

        /// <summary>
        /// The other copies here that the graph's own copy's spawner spawned with <paramref name="tag"/>, sorted by copy id
        /// (so devices that have the same copies agree), at most <see cref="MaxFound"/>. Empty when the graph isn't in a copy the app told of. Throws for a tag
        /// that can't be one.
        /// </summary>
        public static List<LinkedObject> Find(Flow flow, string tag)
        {
            if (!IsValidTag(tag)) throw Problem("A link tag is 1 to " + MaxTagLength + " letters, digits, '_' or '-'.");
            Charge(flow, 1 + copies.Count / 16);
            var found = new List<LinkedObject>();
            if (!TryGetSelf(flow, out var self, out var mine)) return found;
            scratch.Clear();
            foreach (var pair in copies)
            {
                if (IsLinked(pair.Key, pair.Value, self, mine, tag)) scratch.Add(pair.Key);
            }
            scratch.Sort(StringComparer.Ordinal);
            for (var i = 0; i < scratch.Count && i < MaxFound; i++) found.Add(new LinkedObject(scratch[i], tag));
            scratch.Clear();
            return found;
        }

        /// <summary>Where a linked object is, in world space; false (and nothing) when it isn't linked to the graph's copy now.</summary>
        public static bool TryGetPose(Flow flow, LinkedObject linked, out Vector3 position, out Quaternion rotation)
        {
            position = Vector3.zero;
            rotation = Quaternion.identity;
            if (!TryGet(flow, linked, out var copy)) return false;
            position = copy.root.position;
            rotation = copy.root.rotation;
            return true;
        }

        /// <summary>
        /// A synced value of a linked object, as its owner's copy last set it; <paramref name="has"/> is false when it was never
        /// set, or the object isn't linked to the graph's copy now. Read only: nothing sets another copy's values.
        /// </summary>
        public static object GetSyncedValue(Flow flow, LinkedObject linked, string key, out bool has)
        {
            has = false;
            if (!ContentSync.IsValidKey(key) || !TryGet(flow, linked, out _)) return null;
            return ContentSync.GetOf(linked.copyId, key, out has);
        }

        // ------------------------------------------------------------------ rules

        static bool TryGetSelf(Flow flow, out string self, out Copy mine)
        {
            self = ContentSync.CopyOf(flow);
            mine = null;
#if GREENFIELD_PROJECT
            // Only an object's own graphs link, whatever copy name another kind of content carries.
            var scope = flow?.scope;
            if (scope != null && scope.kind != ContentKind.Object) return false;
#endif
            return self != null && copies.TryGetValue(self, out mine) && IsHere(mine);
        }

        static bool TryGet(Flow flow, LinkedObject linked, out Copy copy)
        {
            copy = null;
            if (linked.copyId == null || !IsValidTag(linked.tag) || !TryGetSelf(flow, out var self, out var mine)) return false;
            return copies.TryGetValue(linked.copyId, out copy) && IsLinked(linked.copyId, copy, self, mine, linked.tag);
        }

        /// <summary>The one rule: another copy, the same spawner, this tag, and here now.</summary>
        static bool IsLinked(string copyId, Copy copy, string self, Copy mine, string tag) =>
            copy != null && copy != mine && !string.Equals(copyId, self, StringComparison.Ordinal)
            && string.Equals(copy.spawner, mine.spawner, StringComparison.Ordinal)
            && copy.tag.Length > 0 && string.Equals(copy.tag, tag, StringComparison.Ordinal)
            && IsHere(copy);

        /// <summary>Not destroyed, and not switched off (a copy being built again, or put away).</summary>
        static bool IsHere(Copy copy) => copy.root != null && copy.root.gameObject.activeInHierarchy;

        /// <summary>Copies destroyed without saying so (one that never woke can't).</summary>
        static void Prune()
        {
            scratch.Clear();
            foreach (var pair in copies)
            {
                if (pair.Value.root == null) scratch.Add(pair.Key);
            }
            foreach (var id in scratch) copies.Remove(id);
            scratch.Clear();
        }

        static void Charge(Flow flow, int cost)
        {
#if GREENFIELD_PROJECT
            flow?.scope?.Charge(cost);
#endif
        }

        static Exception Problem(string message) =>
#if GREENFIELD_PROJECT
            new GraphScopeException(message);
#else
            new InvalidOperationException(message);
#endif
    }
}
