using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace BS
{
    /// <summary>
    /// DataBridge exists to give the SDK access to data
    /// that can't be accessed outside the Banter client itself.
    /// </summary>
    public class DataBridge
    {
        /// <summary>
        /// Page requests with nothing behind them in this client: they're refused rather than acknowledged and dropped. A
        /// host that implements one removes it from this set and listens to its event.
        /// </summary>
        public readonly HashSet<string> UnsupportedRequests = new HashSet<string>
        {
            APICommands.OPEN_PAGE, APICommands.SEND_MENU_BROWSER_MESSAGE, APICommands.START_TTS, APICommands.STOP_TTS,
            APICommands.AI_IMAGE, APICommands.AI_MODEL, APICommands.BASE_64_TO_CDN, APICommands.SELECT_FILE,
        };

        public Func<bool> IsSpaceFavourited = () => false;
        public Func<bool> IsSpaceOwner = () => false;
        public Func<BSSynced, BSObjectId, bool> NSODoIOwn = (_, _) => false;

        public Action<BSAttachment> AttachObject = _ => { };
        public Action<BSAttachment> DetachObject = _ => { };

        /// <summary>
        /// Lets go of what the LOCAL player holds, as a normal release does (held events, the page's release
        /// event, any networked drop). Arguments: the object to let go of, or null for whatever the hand holds;
        /// the hand, as a <see cref="HandSide"/> value, or -1 for both. True when something was let go. The
        /// client (and the SDK's Play-mode player) install the real one; nothing holds anything without them.
        /// </summary>
        public Func<UnityEngine.GameObject, int, bool> ReleaseGrab = (_, _) => false;

        public Action<long> CloneAvatar = _ => { };

        public Action<(string eventName, KeyValuePair<string, string>[] keyValues)> SendTelemetry = _ => { };

        /// <summary>
        /// Reads and writes the current world's persisted files, and mints world-role tokens
        /// ("roleToken"). Unimplemented here on purpose: both are authenticated calls as the
        /// signed-in SideQuest user, and the SDK has no auth and no reference to the platform SDK.
        /// The Banter client installs the real one.
        /// </summary>
        public Func<PersistFileRequest, Task<PersistFileResult>> PersistFile
            = r => Task.FromResult(PersistFileResult.Unavailable(r != null && r.Op == "roleToken"
                ? "role tokens are not available in this build"
                : "persisted files are not available in this build"));
    }

    /// <summary>What the page asked for. <see cref="Name"/> is already prefixed and sanitised.</summary>
    public class PersistFileRequest
    {
        /// <summary>One of "set", "get", "list", "remove", "info", "roleToken".</summary>
        public string Op;

        /// <summary>The full on-world file name, e.g. "__persisted_shanes_editor.json". Empty for list/info.</summary>
        public string Name;

        /// <summary>The bytes to store, for "set" only.</summary>
        public string Data;

        /// <summary>For "roleToken": the page's nonce, echoed in the token. Null for none.</summary>
        public string Nonce;
    }

    /// <summary>The reply, serialised straight back to the page.</summary>
    public class PersistFileResult
    {
        public bool ok;
        public string error;

        // set / get
        public string name;
        public string data;
        public string url;
        public long filesId;
        public int bytes;
        public string savedAt;

        // list
        public List<PersistFileEntry> files;

        // info
        public string worldId;
        public string slug;
        public bool signedIn;
        public bool canWrite;

        /// <summary>Why a write is impossible, for a UI that wants to say so before trying.</summary>
        public string reason;

        // roleToken: the signed token and, for display only, what it says. Left out of every other reply.
        [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)] public string token;
        [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)] public string role;
        [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)] public bool? staff;
        [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)] public string expiresAt;

        public static PersistFileResult Unavailable(string why)
            => new PersistFileResult { ok = false, error = why, reason = why };
    }

    public class PersistFileEntry
    {
        public string name;
        public long filesId;
        public int bytes;
        public string updated;
        public string url;
    }
}
