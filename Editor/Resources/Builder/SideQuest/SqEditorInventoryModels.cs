using System;
using System.Collections.Generic;
using Newtonsoft.Json;

namespace BS.SDKEditor
{
    /// <summary>
    /// Someone named in an inventory answer
    /// </summary>
    public class SqEditorInventoryPerson
    {
        [JsonProperty("users_id")]
        public long UserId { get; set; }

        [JsonProperty("name")]
        public string Name { get; set; }
    }

    /// <summary>
    /// What was measured about an object when it was built, for showing
    /// </summary>
    public class SqEditorInventoryStats
    {
        [JsonProperty("triangles")]
        public long Triangles { get; set; }

        [JsonProperty("materials")]
        public long Materials { get; set; }

        /// <summary>Width in metres</summary>
        [JsonProperty("size_x")]
        public double SizeX { get; set; }

        /// <summary>Height in metres</summary>
        [JsonProperty("size_y")]
        public double SizeY { get; set; }

        /// <summary>Depth in metres</summary>
        [JsonProperty("size_z")]
        public double SizeZ { get; set; }

        [JsonProperty("has_scripts")]
        public bool HasScripts { get; set; }

        /// <summary>The version of the object rules it was checked against</summary>
        [JsonProperty("rules_version")]
        public int RulesVersion { get; set; }

        [JsonProperty("unity_version", NullValueHandling = NullValueHandling.Ignore)]
        public string UnityVersion { get; set; }

        [JsonProperty("sdk_version", NullValueHandling = NullValueHandling.Ignore)]
        public string SdkVersion { get; set; }
    }

    /// <summary>
    /// An uploaded object. It never changes: an update is a new object.
    /// </summary>
    public class SqEditorInventoryObject
    {
        [JsonProperty("object_key")]
        public string ObjectKey { get; set; }

        [JsonProperty("name")]
        public string Name { get; set; }

        [JsonProperty("description")]
        public string Description { get; set; }

        [JsonProperty("creator")]
        public SqEditorInventoryPerson Creator { get; set; }

        [JsonProperty("size_bytes")]
        public long SizeBytes { get; set; }

        /// <summary>The pictures' addresses, the main one first</summary>
        [JsonProperty("images")]
        public List<string> Images { get; set; }

        /// <summary>Whether it was taken down, so nobody can load it</summary>
        [JsonProperty("is_blocked")]
        public bool IsBlocked { get; set; }

        [JsonProperty("created_at")]
        public DateTimeOffset? CreatedAt { get; set; }
    }

    /// <summary>
    /// An object in the signed-in user's inventory
    /// </summary>
    public class SqEditorInventoryEntry
    {
        [JsonProperty("object")]
        public SqEditorInventoryObject Object { get; set; }

        /// <summary>Whether the signed-in user made it</summary>
        [JsonProperty("is_mine")]
        public bool IsMine { get; set; }

        [JsonProperty("added_at")]
        public DateTimeOffset? AddedAt { get; set; }
    }

    /// <summary>
    /// A page of the signed-in user's inventory
    /// </summary>
    public class SqEditorInventoryList
    {
        [JsonProperty("items")]
        public List<SqEditorInventoryEntry> Items { get; set; }

        [JsonProperty("has_more")]
        public bool HasMore { get; set; }
    }

    /// <summary>
    /// How much storage the signed-in user's inventory uses and may use
    /// </summary>
    public class SqEditorInventoryStorage
    {
        [JsonProperty("used_bytes")]
        public long UsedBytes { get; set; }

        [JsonProperty("limit_bytes")]
        public long LimitBytes { get; set; }

        [JsonProperty("object_count")]
        public int ObjectCount { get; set; }

        [JsonProperty("max_objects")]
        public int MaxObjects { get; set; }

        /// <summary>The largest one object may be</summary>
        [JsonProperty("max_object_bytes")]
        public long MaxObjectBytes { get; set; }

        [JsonProperty("level")]
        public int Level { get; set; }

        /// <summary>The limit at the next level; null once storage no longer grows</summary>
        [JsonProperty("next_level_limit_bytes")]
        public long? NextLevelLimitBytes { get; set; }

        /// <summary>Whether the user may use an inventory yet</summary>
        [JsonProperty("enabled")]
        public bool Enabled { get; set; }

        /// <summary>Whether graphs in objects run for the user</summary>
        [JsonProperty("scripts_enabled")]
        public bool ScriptsEnabled { get; set; }

        /// <summary>Whether custom avatars are switched on for the user (they still need <see cref="AvatarLevel"/>)</summary>
        [JsonProperty("avatars_enabled")]
        public bool AvatarsEnabled { get; set; }

        /// <summary>The level custom avatars unlock at</summary>
        [JsonProperty("avatar_level")]
        public int AvatarLevel { get; set; } = 50;
    }

    /// <summary>
    /// Makes an object from files that have already been uploaded
    /// </summary>
    public class SqEditorCreateInventoryObject
    {
        [JsonProperty("name")]
        public string Name { get; set; }

        [JsonProperty("description", NullValueHandling = NullValueHandling.Ignore)]
        public string Description { get; set; }

        [JsonProperty("bundle_files_id")]
        public long BundleFileId { get; set; }

        /// <summary>"avatar" for a custom avatar; left out for an object</summary>
        [JsonProperty("kind", NullValueHandling = NullValueHandling.Ignore)]
        public string Kind { get; set; }

        /// <summary>The main picture first</summary>
        [JsonProperty("image_files_ids")]
        public List<long> ImageFileIds { get; set; }

        /// <summary>See <see cref="UploadAssetTypePlatform"/></summary>
        [JsonProperty("platforms")]
        public List<int> Platforms { get; set; }

        [JsonProperty("stats", NullValueHandling = NullValueHandling.Ignore)]
        public SqEditorInventoryStats Stats { get; set; }

        /// <summary>An object of the user's that this one updates: it leaves their inventory, freeing its storage first</summary>
        [JsonProperty("replaces_object_key", NullValueHandling = NullValueHandling.Ignore)]
        public string ReplacesObjectKey { get; set; }
    }
}
