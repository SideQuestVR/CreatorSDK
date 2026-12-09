// <mirror source="Assets/Systems/Networking/AttachmentRules.cs" sha256="5e62a0602567aa0e4ac1e4a631169c3b0c781995c81fd636a4466abeea80d0ab" mode="port" />
// AttachmentRules, line for line, in local multiplayer's namespace. MayWear is internal: the app's inventory sets it,
// and there is no inventory here, so anyone may wear anything, as in worlds.
using System;
using System.Text.RegularExpressions;

namespace BS.LocalMultiplayer.Attachments
{
    /// <summary>
    /// What an attachment may be told as, and by whom (LocalAttachmentBridge). An attachment travels in the attaching
    /// player's own user state, under <see cref="KeyPrefix"/> and the object's id; every other player re-parents their own
    /// copy of the object to that player's orb.
    /// </summary>
    internal static class AttachmentRules
    {
        public const string KeyPrefix = "attachment_";

        /// <summary>
        /// What the room accepts in one segment of a state path. A key it refuses fails the whole batch the player sends,
        /// and every batch after it, so nothing else of the player's state reaches anyone.
        /// </summary>
        static readonly Regex Segment = new Regex("^[A-Za-z0-9_\\-:@]{1,64}$", RegexOptions.CultureInvariant);

        /// <summary>The user state key an attachment of <paramref name="objectId"/> is told under; false when the id can't make one.</summary>
        public static bool TryKey(string objectId, out string key)
        {
            key = string.IsNullOrEmpty(objectId) ? null : KeyPrefix + objectId;
            return key != null && Segment.IsMatch(key);
        }

        /// <summary>Whether a key is one the room accepts as a whole path of one segment.</summary>
        public static bool IsValidKey(string key) => key != null && Segment.IsMatch(key);

        /// <summary>
        /// Whether a room session may wear an object (in the app, set by the inventory: a part of someone's inventory
        /// object only its spawner may). Null: anyone may, as in worlds.
        /// </summary>
        internal static Func<string, string, bool> MayWear;

        public static bool Allows(string objectId, string roomSessionId)
        {
            try
            {
                return MayWear == null || MayWear(objectId, roomSessionId);
            }
            catch (Exception)
            {
                return false;
            }
        }
    }
}
