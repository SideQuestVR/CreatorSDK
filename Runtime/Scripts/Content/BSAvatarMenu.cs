using System;
using System.Collections.Generic;
using UnityEngine;

namespace BS
{
    /// <summary>
    /// On the root of a custom avatar: what its wearer picks from the app's emoji menu, in the avatar's own row. Emotes are
    /// humanoid clips that take over the full body, the upper body or the legs, and may show an effect (a child with
    /// particles, a light, a sound) while they play. Toggles show and hide parts (a hat, wings, a prop). Other players see
    /// an emote through the body's movement; which emote is playing and which toggles are on is the wearer's synced state,
    /// so everyone's copy shows the same effects and parts, late joiners too. The Avatar Creator adds it.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("")]
    public sealed class BSAvatarMenu : MonoBehaviour
    {
        public enum Part
        {
            /// <summary>The whole body: the wearer's view stays where it is.</summary>
            FullBody,
            /// <summary>Spine, head and arms: the legs keep walking.</summary>
            UpperBody,
            /// <summary>Hips and legs: the tracked head and hands stay the wearer's.</summary>
            Legs,
        }

        [Serializable]
        public struct Emote
        {
            public string name;
            /// <summary>The emoji shown for it, as its code points in hex joined by '-' (1f483 is 💃).</summary>
            public string emoji;
            public AnimationClip clip;
            public Part part;
            /// <summary>Plays until the wearer moves or picks it again; else once.</summary>
            public bool loop;
            /// <summary>Optional: a part of the avatar shown only while it plays (particles, a light, a sound).</summary>
            public GameObject effect;
        }

        [Serializable]
        public struct Toggle
        {
            public string name;
            public string emoji;
            /// <summary>Whether it starts on.</summary>
            public bool on;
            /// <summary>Parts shown while it is on (hidden while off).</summary>
            public GameObject[] show;
            /// <summary>Parts hidden while it is on (shown while off).</summary>
            public GameObject[] hide;
        }

        public const int MaxEmotes = 8;
        public const int MaxToggles = 8;
        public const int MaxToggleParts = 8;
        public const float MaxSeconds = 30f;
        public const int MaxNameLength = 24;

        public Emote[] emotes = Array.Empty<Emote>();
        public Toggle[] toggles = Array.Empty<Toggle>();

        /// <summary>What keeps <paramref name="emote"/> from being played on the avatar at <paramref name="root"/>; null when nothing does.</summary>
        public static string Problem(Emote emote, Transform root)
        {
            var name = NameProblem(emote.name, emote.emoji, "emote", out var label);
            if (name != null) return name;
            if (emote.clip == null) return label + " has no animation.";
            if (!emote.clip.humanMotion) return label + "'s animation \"" + emote.clip.name + "\" isn't humanoid: set its model's Rig to Humanoid.";
            if (!(emote.clip.length > 0f) || emote.clip.length > MaxSeconds) return label + "'s animation is " + emote.clip.length.ToString("0.#") + " s long; an emote may be up to " + MaxSeconds.ToString("0") + " s.";
            if (!Enum.IsDefined(typeof(Part), emote.part)) return label + " has no body part.";
            if (emote.effect != null && !IsPart(emote.effect, root)) return label + "'s effect must be a part inside the avatar (not its root).";
            if (emote.effect != null && Skeleton(root).Contains(emote.effect.transform)) return label + "'s effect \"" + emote.effect.name + "\" is part of the skeleton: pick a part that only shows something.";
            return null;
        }

        /// <summary>What keeps <paramref name="toggle"/> from working on the avatar at <paramref name="root"/>; null when nothing does.</summary>
        public static string Problem(Toggle toggle, Transform root)
        {
            var name = NameProblem(toggle.name, toggle.emoji, "toggle", out var label);
            if (name != null) return name;
            int count = 0;
            HashSet<Transform> skeleton = null;
            foreach (var list in new[] { toggle.show, toggle.hide })
            {
                if (list == null) continue;
                foreach (var part in list)
                {
                    if (part == null) continue;
                    if (!IsPart(part, root)) return label + " switches \"" + part.name + "\", which isn't a part inside the avatar (or is its root).";
                    skeleton ??= Skeleton(root);
                    if (skeleton.Contains(part.transform)) return label + " switches \"" + part.name + "\", which is part of the skeleton: pick a part that only shows something.";
                    count++;
                }
            }
            if (count == 0) return label + " shows or hides nothing: add a part.";
            if (count > MaxToggleParts) return label + " switches " + count + " parts; a toggle may switch up to " + MaxToggleParts + ".";
            return null;
        }

        static string NameProblem(string name, string emoji, string kind, out string label)
        {
            label = string.IsNullOrWhiteSpace(name) ? "A" + (kind[0] == 'e' ? "n " : " ") + kind : "The " + kind + " \"" + name + "\"";
            if (string.IsNullOrWhiteSpace(name)) return label + " has no name.";
            if (name.Length > MaxNameLength) return label + " has a name longer than " + MaxNameLength + " characters.";
            if (!IsEmojiId(emoji)) return label + " has no emoji.";
            return null;
        }

        /// <summary>Whether <paramref name="part"/> is inside the avatar at <paramref name="root"/>, and not the root itself.</summary>
        public static bool IsPart(GameObject part, Transform root) =>
            part != null && root != null && part.transform != root && part.transform.IsChildOf(root);

        /// <summary>
        /// The skeleton of the avatar at <paramref name="root"/>: its humanoid bones, the bones its skinned meshes use, and
        /// their parents. Switching one off would take the body (and what is held by it) with it.
        /// </summary>
        public static HashSet<Transform> Skeleton(Transform root)
        {
            var skeleton = new HashSet<Transform>();
            if (root == null) return skeleton;
            void Add(Transform bone)
            {
                for (var t = bone; t != null && t != root; t = t.parent)
                    if (!skeleton.Add(t)) break;
            }
            foreach (var skin in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                foreach (var bone in skin.bones)
                    if (bone != null) Add(bone);
            var human = BSAvatarFit.HumanBones(root.gameObject);
            if (human != null)
                foreach (var bone in human)
                    if (bone != null) Add(bone);
            return skeleton;
        }

        /// <summary>
        /// Leaves out every part a toggle or an effect may not switch (outside the avatar, its root, or its skeleton), so
        /// <see cref="Apply"/> never touches one. Indices stay as they are: the wearer's state means the same on every copy.
        /// </summary>
        public void Sanitize()
        {
            var root = transform;
            var skeleton = Skeleton(root);
            bool Allowed(GameObject part) => IsPart(part, root) && !skeleton.Contains(part.transform);
            GameObject[] Clean(GameObject[] parts)
            {
                if (parts == null) return Array.Empty<GameObject>();
                var kept = new List<GameObject>();
                foreach (var part in parts)
                    if (Allowed(part) && kept.Count < MaxToggleParts) kept.Add(part);
                return kept.ToArray();
            }
            if (toggles != null)
                for (int i = 0; i < toggles.Length; i++)
                {
                    toggles[i].show = Clean(toggles[i].show);
                    toggles[i].hide = Clean(toggles[i].hide);
                }
            if (emotes != null)
                for (int i = 0; i < emotes.Length; i++)
                    if (emotes[i].effect != null && !Allowed(emotes[i].effect)) emotes[i].effect = null;
        }

        /// <summary>
        /// The toggles' parts as the <paramref name="on"/> bits say (bit i is toggle i; a part in several follows the last), and
        /// each emote's effect shown only for <paramref name="emote"/> (-1: none). Values from the network are bounded here:
        /// an index out of range shows nothing, a part outside this avatar is never touched.
        /// </summary>
        public void Apply(int on, int emote)
        {
            var root = transform;
            if (toggles != null)
            {
                for (int i = 0; i < toggles.Length && i < MaxToggles; i++)
                {
                    bool state = (on & (1 << i)) != 0;
                    SetParts(toggles[i].show, state, root);
                    SetParts(toggles[i].hide, !state, root);
                }
            }
            if (emotes != null)
            {
                for (int i = 0; i < emotes.Length && i < MaxEmotes; i++)
                {
                    var effect = emotes[i].effect;
                    if (IsPart(effect, root) && effect.activeSelf != (i == emote)) effect.SetActive(i == emote);
                }
            }
        }

        static void SetParts(GameObject[] parts, bool active, Transform root)
        {
            if (parts == null) return;
            for (int i = 0; i < parts.Length && i < MaxToggleParts; i++)
            {
                if (IsPart(parts[i], root) && parts[i].activeSelf != active) parts[i].SetActive(active);
            }
        }

        /// <summary>The toggles' starting bits (bit i set when toggle i starts on).</summary>
        public int DefaultToggles()
        {
            int bits = 0;
            if (toggles == null) return 0;
            for (int i = 0; i < toggles.Length && i < MaxToggles; i++)
                if (toggles[i].on) bits |= 1 << i;
            return bits;
        }

        /// <summary>Code points in hex (1 to 6 digits each), joined by '-', at most 8 of them.</summary>
        public static bool IsEmojiId(string id)
        {
            if (string.IsNullOrEmpty(id) || id.Length > 64) return false;
            var parts = id.Split('-');
            if (parts.Length > 8) return false;
            foreach (var part in parts)
            {
                if (part.Length < 1 || part.Length > 6) return false;
                foreach (var c in part)
                    if (!(c >= '0' && c <= '9' || c >= 'a' && c <= 'f')) return false;
            }
            return true;
        }

        /// <summary>The emoji's text, from its id; empty when it isn't one.</summary>
        public static string EmojiText(string id)
        {
            if (!IsEmojiId(id)) return "";
            var text = new System.Text.StringBuilder();
            foreach (var part in id.Split('-'))
            {
                var code = Convert.ToInt32(part, 16);
                if (code > 0x10FFFF || code >= 0xD800 && code <= 0xDFFF) return "";
                text.Append(char.ConvertFromUtf32(code));
            }
            return text.ToString();
        }

        /// <summary>The id of an emoji's text (its code points); empty for none.</summary>
        public static string EmojiId(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            var parts = new List<string>();
            for (var i = 0; i < text.Length; i++)
            {
                int code;
                if (char.IsHighSurrogate(text[i]))
                {
                    // A pair cut in half (a field's length limit) is left out.
                    if (i + 1 >= text.Length || !char.IsLowSurrogate(text[i + 1])) continue;
                    code = char.ConvertToUtf32(text[i], text[i + 1]);
                    i++;
                }
                else if (char.IsLowSurrogate(text[i])) continue;
                else code = text[i];
                parts.Add(code.ToString("x"));
            }
            if (parts.Count > 8) parts.RemoveRange(8, parts.Count - 8);
            return string.Join("-", parts);
        }
    }
}
