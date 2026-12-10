using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;

namespace BS.Security
{
    /// <summary>
    /// Where a component of player content may be. The owner's own copy (who spawned the object, who wears the avatar) keeps
    /// every component that isn't refused; another player's copy keeps one only at the safety level named here or a more trusting
    /// one (<see cref="ContentSafety"/>), and loses it before it wakes otherwise. The numbers follow <see cref="SafetyLevel"/>.
    /// </summary>
    internal enum ContentRole : byte
    {
        Refused = 0,
        /// <summary>On every copy, Safe and up.</summary>
        Safe = 1,
        /// <summary>On the owner's copy, and on others' at Balanced and Full Trust.</summary>
        Balanced = 2,
        /// <summary>On the owner's copy, and on others' only at Full Trust.</summary>
        FullTrust = 3,
    }

    /// <summary>The kinds of player content. The same numbers as the Visual Scripting fork's ContentKind.</summary>
    internal enum PlayerContentKind : byte
    {
        Object = 0,
        Avatar = 1,
    }

    /// <summary>
    /// What one kind of player content may be made of: its components and script assets (from the hand-written table,
    /// Bridge~/content-components.txt, via ContentRules.g.cs), Unity's class ids, what its animations may change, its limits,
    /// and its script graph list. The Builder, the check before a bundle loads, and the copy before it wakes all judge by the
    /// same profile. <see cref="BundleObjectRules.Profile"/> and <see cref="BundleAvatarRules.Profile"/> are the two there are.
    /// </summary>
    internal sealed class ContentProfile
    {
        internal readonly PlayerContentKind Kind;
        /// <summary>"Object" or "Avatar": part of a kept verdict's key, and of what a refusal says.</summary>
        internal readonly string KindName;
        /// <summary>"an object", "an avatar": for messages.</summary>
        internal readonly string Noun;
        /// <summary>Stamped into content when it is built. Raised when a list or limit changes.</summary>
        internal readonly int Version;
        internal readonly int MaxGameObjects;
        /// <summary>What one platform's part may come to unpacked, textures and meshes mostly.</summary>
        internal readonly long MaxDataBytes;
        /// <summary>Compressed sound in one platform's part.</summary>
        internal readonly long MaxAudioBytes;
        internal readonly IReadOnlyDictionary<string, ContentRole> Components;
        internal readonly HashSet<string> Assets;
        internal readonly HashSet<int> Classes;
        internal readonly HashSet<int> AnimatedClasses;

        internal ContentProfile(PlayerContentKind kind, string kindName, string noun, int version, int maxGameObjects, long maxDataBytes,
                                long maxAudioBytes, IReadOnlyDictionary<string, ContentRole> components, HashSet<string> assets,
                                HashSet<int> classes, HashSet<int> animatedClasses)
        {
            Kind = kind;
            KindName = kindName;
            Noun = noun;
            Version = version;
            MaxGameObjects = maxGameObjects;
            MaxDataBytes = maxDataBytes;
            MaxAudioBytes = maxAudioBytes;
            Components = components;
            Assets = assets;
            Classes = classes;
            AnimatedClasses = animatedClasses;
        }

        /// <summary>Where a component of this full type name may be. Refused when the table doesn't have it.</summary>
        internal ContentRole RoleOf(string typeName) =>
            typeName != null && Components.TryGetValue(typeName, out var role) ? role : ContentRole.Refused;

        internal bool IsAllowedClass(int classId) => Classes.Contains(classId);

        internal bool IsAnimatedClass(int classId) => AnimatedClasses.Contains(classId);

        /// <summary>Every type Unity could bind must be in the table by its own name; a missing script never is.</summary>
        internal bool IsAllowedScript(Type[] candidates)
        {
            if (candidates == null || candidates.Length == 0) return false;
            foreach (var type in candidates)
            {
                var name = type.FullName ?? "";
                if (RoleOf(name) == ContentRole.Refused && !Assets.Contains(name)) return false;
            }
            return true;
        }

        // What its graphs may be made of. The client has the lists; elsewhere the Builder's panel reads them, and a name nothing
        // has is refused everywhere.

        /// <summary>A "$type" in a graph: every node type it could name must be listed, and it must name something.</summary>
        internal bool IsAllowedNode(string typeName)
        {
            var candidates = BundleTypeResolver.ResolveSerializedType(typeName);
            if (candidates == null || candidates.Length == 0) return false;
#if GREENFIELD_PROJECT
            foreach (var type in candidates)
            {
                if (typeof(Unity.VisualScripting.IGraphElement).IsAssignableFrom(type) && !Unity.VisualScripting.BanterStubsAllowed.IsNodeTypeIn(GraphKind, type)) return false;
            }
#endif
            return true;
        }

        /// <summary>A type a graph holds as a value.</summary>
        internal bool IsAllowedTypeValue(string typeName)
        {
            var candidates = BundleTypeResolver.ResolveSerializedType(typeName);
            if (candidates == null || candidates.Length == 0) return false;
#if GREENFIELD_PROJECT
            foreach (var type in candidates)
            {
                if (!Unity.VisualScripting.BanterStubsAllowed.IsAllowedTypeValueIn(GraphKind, type)) return false;
            }
#endif
            return true;
        }

        /// <summary>A member a graph uses: listed, in some use, on every type its target could name.</summary>
        internal bool IsAllowedMember(string targetType, string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            var candidates = BundleTypeResolver.ResolveSerializedType(targetType);
            if (candidates == null || candidates.Length == 0) return false;
#if GREENFIELD_PROJECT
            foreach (var type in candidates)
            {
                if (!Unity.VisualScripting.BanterStubsAllowed.IsMemberListedIn(GraphKind, type.FullName + "." + name)) return false;
            }
#endif
            return true;
        }

#if GREENFIELD_PROJECT
        Unity.VisualScripting.ContentKind GraphKind => (Unity.VisualScripting.ContentKind)(byte)Kind;

        string GraphListHash => Kind == PlayerContentKind.Avatar
            ? Unity.VisualScripting.BanterStubsAllowed.AvatarListHash
            : Unity.VisualScripting.BanterStubsAllowed.ObjectListHash;
#endif

        string listHash;

        /// <summary>Changes with every list and limit a verdict depends on: a kept verdict made under others is judged again.</summary>
        internal string ListHash
        {
            get
            {
                if (listHash != null) return listHash;
                var text = new StringBuilder().Append(KindName).Append('/').Append(Version).Append('/').Append(MaxGameObjects)
                    .Append('/').Append(MaxDataBytes).Append('/').Append(MaxAudioBytes);
                var rows = new List<string>();
                foreach (var pair in Components) rows.Add(pair.Key + "=" + (int)pair.Value);
                rows.AddRange(Assets);
                rows.Sort(StringComparer.Ordinal);
                text.Append('\n').Append(string.Join("\n", rows));
                var classes = new List<int>(Classes);
                classes.Sort();
                text.Append('\n').Append(string.Join(",", classes));
                classes = new List<int>(AnimatedClasses);
                classes.Sort();
                text.Append('\n').Append(string.Join(",", classes));
#if GREENFIELD_PROJECT
                text.Append('\n').Append(GraphListHash);
#endif
                using (var sha = SHA256.Create())
                {
                    var hash = sha.ComputeHash(Encoding.UTF8.GetBytes(text.ToString()));
                    return listHash = BitConverter.ToString(hash, 0, 4).Replace("-", "").ToLowerInvariant();
                }
            }
        }
    }
}
