using System;
using Newtonsoft.Json;

namespace BS.SDKEditor
{
    /// <summary>
    /// The custom avatar in a user's slot: a file of theirs on SideQuest's CDN
    /// </summary>
    public class SqEditorCustomAvatar
    {
        [JsonProperty("files_id")]
        public long FileId { get; set; }

        /// <summary>"bee" for one built here</summary>
        [JsonProperty("type")]
        public string Type { get; set; }

        [JsonProperty("name")]
        public string Name { get; set; }

        [JsonProperty("last_modified")]
        public DateTimeOffset? LastModified { get; set; }
    }

    /// <summary>
    /// The signed-in user's one custom avatar slot. It is on their account, apart from their inventory and its storage.
    /// </summary>
    public class SqEditorCustomAvatarSlot
    {
        /// <summary>Whether they may fill it now: custom avatars are on for them, and they are at <see cref="MinLevel"/></summary>
        [JsonProperty("enabled")]
        public bool Enabled { get; set; }

        [JsonProperty("min_level")]
        public int MinLevel { get; set; } = 50;

        [JsonProperty("level")]
        public int Level { get; set; }

        /// <summary>The largest file the slot takes</summary>
        [JsonProperty("max_bytes")]
        public long MaxBytes { get; set; }

        /// <summary>What is in it; null when it is empty</summary>
        [JsonProperty("custom_avatar")]
        public SqEditorCustomAvatar CustomAvatar { get; set; }
    }
}
