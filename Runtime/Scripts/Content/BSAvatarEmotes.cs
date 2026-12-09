using System;
using System.Collections.Generic;
using UnityEngine;

namespace BS
{
    /// <summary>
    /// On the root of a custom avatar: the emotes its wearer can play from the app's emoji menu (a wave, a dance). Each is a
    /// humanoid clip, so it fits the avatar it is on, and takes over the full body, the upper body or the legs while it
    /// plays; tracked head and hands keep the rest. Only the wearer's own copy plays one: other players see it through the
    /// body's pose, like any movement. The Avatar Creator adds it; it does nothing by itself.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("")]
    public sealed class BSAvatarEmotes : MonoBehaviour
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
        }

        public const int MaxEmotes = 8;
        public const float MaxSeconds = 30f;
        public const int MaxNameLength = 24;

        public Emote[] emotes = Array.Empty<Emote>();

        /// <summary>The emotes the app may offer, in order: those within the limits; the rest are left out.</summary>
        public List<Emote> Playable()
        {
            var list = new List<Emote>();
            if (emotes == null) return list;
            foreach (var emote in emotes)
            {
                if (list.Count >= MaxEmotes) break;
                if (Problem(emote) == null) list.Add(emote);
            }
            return list;
        }

        /// <summary>What keeps <paramref name="emote"/> from being played; null when nothing does.</summary>
        public static string Problem(Emote emote)
        {
            var name = string.IsNullOrWhiteSpace(emote.name) ? "An emote" : "The emote \"" + emote.name + "\"";
            if (string.IsNullOrWhiteSpace(emote.name)) return "An emote has no name.";
            if (emote.name.Length > MaxNameLength) return name + " has a name longer than " + MaxNameLength + " characters.";
            if (!IsEmojiId(emote.emoji)) return name + " has no emoji.";
            if (emote.clip == null) return name + " has no animation.";
            if (!emote.clip.humanMotion) return name + "'s animation \"" + emote.clip.name + "\" isn't humanoid: set its model's Rig to Humanoid.";
            if (!(emote.clip.length > 0f) || emote.clip.length > MaxSeconds) return name + "'s animation is " + emote.clip.length.ToString("0.#") + " s long; an emote may be up to " + MaxSeconds.ToString("0") + " s.";
            if (!Enum.IsDefined(typeof(Part), emote.part)) return name + " has no body part.";
            return null;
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
                var code = char.ConvertToUtf32(text, i);
                if (char.IsHighSurrogate(text[i])) i++;
                parts.Add(code.ToString("x"));
            }
            return string.Join("-", parts);
        }
    }
}
