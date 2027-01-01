using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using BS.Security;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace BS.SDKEditor.Objects
{
    internal enum ObjectCheckSeverity
    {
        Info,
        Warning,
        Error,
    }

    /// <summary>One line of the Inventory Builder's checklist. An error stops the build.</summary>
    internal sealed class ObjectCheck
    {
        internal readonly ObjectCheckSeverity Severity;
        internal readonly string Text;

        internal ObjectCheck(ObjectCheckSeverity severity, string text)
        {
            Severity = severity;
            Text = text;
        }
    }

    internal enum ObjectAccount
    {
        /// <summary>Couldn't be found out. <see cref="ObjectUploadLogic.ErrorText"/> says why.</summary>
        Unknown,
        Ready,
        /// <summary>Inventories aren't switched on for this account.</summary>
        NotAvailable,
        /// <summary>The sign-in was made before inventories: signing out and in again fixes it.</summary>
        SignInAgain,
    }

    /// <summary>What may be done with an object that has just been built, and what to ask first.</summary>
    internal sealed class ObjectUploadPlan
    {
        /// <summary>Why it can't be uploaded at all; null when it can.</summary>
        internal string Refusal;
        internal bool CanKeepBoth;
        internal bool CanReplace;
        /// <summary>What to ask; null when there's nothing to ask and it can just be uploaded.</summary>
        internal string Question;
    }

    /// <summary>
    /// The Inventory Builder's decisions, with no window and no network in them: what the checklist says, whether an
    /// object fits, what to ask before replacing one, what is sent, and what an error means in plain words.
    /// </summary>
    internal static class ObjectUploadLogic
    {
        internal const int MaxNameLength = 80;
        internal const int MaxDescriptionLength = 500;
        internal const int MaxPictures = 6;
        /// <summary>The largest object, should the account's answer not say.</summary>
        internal const long DefaultMaxObjectBytes = 100000000;

        internal static readonly int[] Platforms = { (int)UploadAssetTypePlatform.Windows, (int)UploadAssetTypePlatform.Android };

        // ---------------------------------------------------------------- words

        /// <summary>1 MB is 1,048,576 bytes, as everywhere storage is shown.</summary>
        internal static string FormatBytes(long bytes)
        {
            var value = Math.Max(0, bytes);
            if (value < 1024) return value + (value == 1 ? " byte" : " bytes");
            if (value < 1048576) return (value / 1024d).ToString("0", CultureInfo.InvariantCulture) + " KB";
            return (value / 1048576d).ToString("0.#", CultureInfo.InvariantCulture) + " MB";
        }

        /// <summary>Rounded down, so it never promises room that isn't there.</summary>
        static string FormatRoom(long bytes) =>
            bytes < 1048576 ? FormatBytes(bytes) : (Math.Floor(bytes / 104857.6d) / 10d).ToString("0.#", CultureInfo.InvariantCulture) + " MB";

        internal static string CleanName(string name) => Shorten(name, MaxNameLength);

        internal static string CleanDescription(string description) => Shorten(description, MaxDescriptionLength);

        static string Shorten(string text, int max)
        {
            text = (text ?? "").Trim();
            if (text.Length <= max) return text;
            // Never half of a surrogate pair.
            var end = char.IsHighSurrogate(text[max - 1]) ? max - 1 : max;
            return text.Substring(0, end).TrimEnd();
        }

        static string Quoted(string name) => "\"" + name + "\"";

        internal static string FormatDate(DateTimeOffset date) => date.ToLocalTime().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        // ------------------------------------------------------------- checklist

        internal const int MaxScriptProblems = 10;

        /// <summary>What its graphs use that objects can't (ValidateVisualScripting.CollectDisallowedInObject), as problems.</summary>
        internal static IEnumerable<string> ScriptProblems(IReadOnlyList<string> uses)
        {
            for (var i = 0; i < uses.Count && i < MaxScriptProblems; i++) yield return "Its scripts use something objects can't: " + uses[i] + ".";
            if (uses.Count > MaxScriptProblems) yield return "Its scripts use " + (uses.Count - MaxScriptProblems).ToString("N0", CultureInfo.InvariantCulture) + " more things objects can't.";
        }

        /// <summary>
        /// An object that attaches to players, as a problem. The app takes the component off every copy, so it would only lie there.
        /// Asked here and not in BundleObjectRules.Problems, which the app runs too: objects made before this still load. A seat's
        /// own Attached Object is fine: it puts the player on the object.
        /// </summary>
        internal static IEnumerable<string> AttachmentProblems(GameObject prefab)
        {
            var on = prefab.GetComponentsInChildren<BSAttachedObject>(true).Where(a => a.GetComponent<BSSeat>() == null).Select(a => a.name).ToList();
            if (on.Count == 0) yield break;
            yield return "Objects can't attach to players. Remove the Attached Object on \"" + on[0] + "\""
                + (on.Count > 1 ? " and " + (on.Count - 1).ToString("N0", CultureInfo.InvariantCulture) + " more." : ".");
        }

        /// <summary>What to tell the creator before building, the worst first.</summary>
        internal static List<ObjectCheck> Checks(IEnumerable<string> problems, IEnumerable<string> warnings, BundleObjectRules.Summary summary,
            bool hasRenderers, bool unsavedPrefab)
        {
            var checks = new List<ObjectCheck>();
            foreach (var problem in problems) checks.Add(new ObjectCheck(ObjectCheckSeverity.Error, problem));
            if (unsavedPrefab)
                checks.Add(new ObjectCheck(ObjectCheckSeverity.Warning, "Unsaved prefab changes · only saved gets built"));
            foreach (var warning in warnings) checks.Add(new ObjectCheck(ObjectCheckSeverity.Warning, warning));
            if (!hasRenderers)
                checks.Add(new ObjectCheck(ObjectCheckSeverity.Warning, "Nothing draws · empty pictures"));
            if (summary != null && summary.HasGraphs)
                checks.Add(new ObjectCheck(ObjectCheckSeverity.Info, "Its scripts run on your own copy, and on other players' copies at Balanced and Full Trust."));
            if (summary != null && summary.Colliders == 0)
                checks.Add(new ObjectCheck(ObjectCheckSeverity.Info, "No collider · gets a pick-up box, collides with nothing"));
            return checks;
        }

        internal static bool Blocks(IEnumerable<ObjectCheck> checks) => checks.Any(check => check.Severity == ObjectCheckSeverity.Error);

        internal static string ChecksSummary(IReadOnlyCollection<ObjectCheck> checks)
        {
            var errors = checks.Count(check => check.Severity == ObjectCheckSeverity.Error);
            var warnings = checks.Count(check => check.Severity == ObjectCheckSeverity.Warning);
            if (errors > 0) return errors == 1 ? "1 problem to fix before it can be built." : errors + " problems to fix before it can be built.";
            if (warnings > 0) return warnings == 1 ? "Ready to build, with 1 warning." : "Ready to build, with " + warnings + " warnings.";
            return "Ready to build.";
        }

        internal static string FactsText(BundleObjectRules.Summary summary)
        {
            var size = summary.Bounds.size;
            return string.Format(CultureInfo.InvariantCulture, "Size {0:0.##} × {1:0.##} × {2:0.##} m", size.x, size.y, size.z);
        }

        internal static SqEditorInventoryStats StatsFor(BundleObjectRules.Summary summary, string unityVersion, string sdkVersion)
        {
            var size = summary.Bounds.size;
            return new SqEditorInventoryStats
            {
                Triangles = summary.Triangles,
                Materials = summary.Materials,
                SizeX = Millimetres(size.x),
                SizeY = Millimetres(size.y),
                SizeZ = Millimetres(size.z),
                HasScripts = summary.HasGraphs,
                RulesVersion = BundleObjectRules.Version,
                UnityVersion = unityVersion,
                SdkVersion = sdkVersion,
            };
        }

        static double Millimetres(float metres) => float.IsNaN(metres) || float.IsInfinity(metres) ? 0 : Math.Round(metres, 3);

        // -------------------------------------------------------------- versions

        /// <summary>The three slots, safest first: the order they are shown in, and "the first slot" is the first filled one.</summary>
        internal static readonly SafetyLevel[] Levels = { SafetyLevel.Safe, SafetyLevel.Balanced, SafetyLevel.FullTrust };

        /// <summary>The slots a prefab with no setup goes in: every one whose limits it fits, or Full Trust when it fits none.</summary>
        internal static List<SafetyLevel> SlotsFor(GameObject prefab, PlayerContentKind kind)
        {
            var slots = new List<SafetyLevel>();
            if (prefab == null) return slots;
            foreach (var level in Levels)
            {
                if (ContentSafety.FitProblem(prefab, kind, level) == null) slots.Add(level);
            }
            if (slots.Count == 0) slots.Add(SafetyLevel.FullTrust);
            return slots;
        }

        /// <summary>What a slot's field says when the pointer rests on it.</summary>
        internal static string SlotTooltip(PlayerContentKind kind, SafetyLevel level)
        {
            var limits = ContentSafety.LimitsFor(kind, level);
            var gets = level == SafetyLevel.Safe ? "no scripts, a limited set of components, and the built-in shaders you pick for it"
                : level == SafetyLevel.Balanced ? "scripts, a larger set of components and your own shaders"
                : "everything your own copy has. Only players who trust you choose it";
            return $"The version other players at {ContentSafety.Name(level)} get. Their copies have {gets}. Up to {limits.Triangles:N0} triangles, " +
                   $"{limits.Materials} materials and {limits.DataBytes / 1048576} MB of meshes and textures.";
        }

        /// <summary>
        /// A version too big for its slot's level, as a problem; null when it fits. What is over the kind's own limits as well
        /// is left out: the kind's rules have a row for it already.
        /// </summary>
        internal static string FitText(GameObject version, PlayerContentKind kind, SafetyLevel level)
        {
            if (version == null) return null;
            var measure = ContentSafety.MeasureFor(version, ContentSafety.LimitsFor(kind, level));
            var avatar = kind == PlayerContentKind.Avatar;
            if (measure.Triangles > (avatar ? BundleAvatarRules.MaxTriangles : BundleObjectRules.MaxTriangles)) measure.Triangles = 0;
            if (measure.Materials > (avatar ? BundleAvatarRules.MaxMaterials : BundleObjectRules.MaxMaterials)) measure.Materials = 0;
            if (measure.DataBytes > (avatar ? BundleAvatarRules.MaxDataBytes : BundleObjectRules.MaxDataBytes)) measure.DataBytes = 0;
            return FitText(level, ContentSafety.FitProblem(measure, ContentSafety.LimitsFor(kind, level), ContentSafety.Name(level)));
        }

        /// <summary>A version too big for its slot's level, as a problem; null when it fits.</summary>
        internal static string FitText(SafetyLevel level, string fitProblem)
        {
            if (fitProblem == null) return null;
            var name = ContentSafety.Name(level);
            return $"It {fitProblem}, so other players at {name} get a safer version instead (or none). " +
                   (level == SafetyLevel.FullTrust ? "Make it lighter." : "Make it lighter, or move it to a slot that allows more.");
        }

        /// <summary>
        /// What other players' copies at <paramref name="level"/> lose from a version: the components the level doesn't keep,
        /// then lights, sounds, particles and jiggle bones past its counts. The owner's copy keeps them all.
        /// </summary>
        internal static List<string> TakenOff(GameObject version, PlayerContentKind kind, SafetyLevel level)
        {
            var lines = new List<string>();
            if (version == null) return lines;
            var profile = kind == PlayerContentKind.Avatar ? BundleAvatarRules.Profile : BundleObjectRules.Profile;
            var name = ContentSafety.Name(level);
            var parts = new SortedSet<string>(StringComparer.Ordinal);
            foreach (var component in version.GetComponentsInChildren<Component>(true))
            {
                if (component == null || component is Transform || component is BSLight) continue;
                var type = component.GetType().FullName ?? "";
                var role = profile.RoleOf(type);
                // One that is refused everywhere is a problem of its own.
                if (role != ContentRole.Refused && !ContentSafety.RemoteKeeps(role, level)) parts.Add(BundleObjectRules.ShortName(type));
            }
            if (parts.Count > 0) lines.Add($"Other players' copies at {name} have these taken off: {string.Join(", ", parts)}. Your own copy keeps them.");
            if (version.GetComponentsInChildren<BSLight>(true).Length > 0)
                lines.Add("BS Light is taken off every copy, yours too: its light stays a plain Light, held to each level's count of lights.");

            var measure = ContentSafety.MeasureOf(version);
            var limits = ContentSafety.LimitsFor(kind, level);
            Past(measure.Lights, limits.Lights, "UnityEngine.Light", "light", "lights");
            Past(measure.AudioSources, limits.AudioSources, "UnityEngine.AudioSource", "audio source", "audio sources");
            Past(measure.ParticleSystems, limits.ParticleSystems, "UnityEngine.ParticleSystem", "particle system", "particle systems");
            if (limits.TrailsAndLines >= 0)
                Past(measure.TrailsAndLines, limits.TrailsAndLines, "UnityEngine.TrailRenderer", "trail or line renderer", "trail and line renderers");
            if (limits.ParticleSystems > 0 && measure.Particles > limits.Particles && Keeps("UnityEngine.ParticleSystem"))
                lines.Add($"Its particle systems hold up to {measure.Particles:N0} particles; other players' copies at {name} hold up to {limits.Particles:N0}.");
            if (measure.JiggleBones > limits.JiggleBones && Keeps(BundleObjectRules.JiggleRigType))
                lines.Add($"Its jiggle rigs move {measure.JiggleBones:N0} bones; other players' copies at {name} keep the rigs that fit in {limits.JiggleBones}.");
            return lines;

            bool Keeps(string type) => ContentSafety.RemoteKeeps(profile.RoleOf(type), level);

            void Past(int count, int most, string type, string one, string many)
            {
                // Taken off by kind already when the level doesn't keep any.
                if (count <= most || !Keeps(type)) return;
                lines.Add($"It has {count} {(count == 1 ? one : many)}; other players' copies at {name} keep {(most == 0 ? "none" : "the first " + most)}.");
            }
        }

        /// <summary>
        /// Who an empty slot leaves out, and what they see: the next safer version there is, else the wearer's usual look (an
        /// avatar) or a placeholder (an object). Null while every slot is empty.
        /// </summary>
        internal static string FallbackText(SafetyLevel empty, ICollection<SafetyLevel> filled, bool avatars)
        {
            if (filled == null || filled.Count == 0) return null;
            var who = "Players at " + ContentSafety.Name(empty) +
                      (empty == SafetyLevel.Safe ? " (the default on Quest)" : empty == SafetyLevel.Balanced ? " (the default on PC)" : "");
            for (var at = (int)empty - 1; at >= 1; at--)
            {
                if (filled.Contains((SafetyLevel)at)) return $"{who} get your {ContentSafety.Name((SafetyLevel)at)} version.";
            }
            return avatars ? who + " see your usual look." : who + " see a placeholder: a see-through box the size of your object.";
        }

        /// <summary>For a slot holding the same prefab as a safer one, whose rows say the rest.</summary>
        internal static string SameAsText(SafetyLevel first) => $"Same prefab as {ContentSafety.Name(first)} · checks there";

        // ---------------------------------------------------------- Safe shaders

        /// <summary>A shader the Safe version uses that isn't one of the built-in BS/Mobile ones.</summary>
        internal sealed class SafeShader
        {
            internal string Name;
            /// <summary>How many of the version's materials use it.</summary>
            internal int Materials;
            /// <summary>The porting map's choice (<see cref="MobileShaders.MobileNameFor"/>), shown until the creator picks.</summary>
            internal string Suggested;
        }

        /// <summary>
        /// Every shader the Safe version's renderers draw with that isn't a BS/Mobile one, by name. Other players' Safe copies
        /// draw each with the built-in shader the creator picks for it.
        /// </summary>
        internal static List<SafeShader> ShadersToPick(GameObject safe)
        {
            var found = new SortedDictionary<string, SafeShader>(StringComparer.Ordinal);
            if (safe == null) return new List<SafeShader>();
            var counted = new HashSet<Material>();
            foreach (var renderer in safe.GetComponentsInChildren<Renderer>(true))
            {
                foreach (var material in renderer.sharedMaterials)
                {
                    if (material == null || !counted.Add(material)) continue;
                    var shader = material.shader;
                    var name = shader != null ? shader.name : "";
                    if (name.Length == 0 || MobileShaders.IsMobile(name)) continue;
                    if (!found.TryGetValue(name, out var use))
                        found[name] = use = new SafeShader { Name = name, Suggested = MobileShaders.MobileNameFor(name, material) };
                    use.Materials++;
                }
            }
            return found.Values.ToList();
        }

        /// <summary>The built-in shader the creator picked for <paramref name="shader"/>; null while they haven't.</summary>
        internal static string PickFor(IEnumerable<BSContentVariants.ShaderChoice> picks, string shader)
        {
            if (picks == null || string.IsNullOrEmpty(shader)) return null;
            foreach (var pick in picks)
            {
                if (string.Equals(pick.shader, shader, StringComparison.Ordinal) && MobileShaders.IsMobile(pick.mobileShader)) return pick.mobileShader;
            }
            return null;
        }

        /// <summary>How many of the Safe version's shaders have no pick yet. The build waits for none.</summary>
        internal static int Unpicked(IEnumerable<SafeShader> shaders, IEnumerable<BSContentVariants.ShaderChoice> picks) =>
            shaders?.Count(shader => PickFor(picks, shader.Name) == null) ?? 0;

        /// <summary>The picks with <paramref name="shader"/>'s set to <paramref name="mobileShader"/>; the others as they were.</summary>
        internal static List<BSContentVariants.ShaderChoice> WithPick(IEnumerable<BSContentVariants.ShaderChoice> picks, string shader, string mobileShader)
        {
            var result = (picks ?? Enumerable.Empty<BSContentVariants.ShaderChoice>())
                .Where(pick => !string.Equals(pick.shader, shader, StringComparison.Ordinal)).ToList();
            result.Add(new BSContentVariants.ShaderChoice { shader = shader, mobileShader = mobileShader });
            return result;
        }

        /// <summary>
        /// What a build carries: the pick for each shader the Safe version uses now, in its order. Picks for shaders it no
        /// longer uses stay in the setup, in case they come back, but not in the build.
        /// </summary>
        internal static BSContentVariants.ShaderChoice[] PicksToBuild(IEnumerable<SafeShader> shaders, IEnumerable<BSContentVariants.ShaderChoice> picks)
        {
            var result = new List<BSContentVariants.ShaderChoice>();
            foreach (var shader in shaders ?? Enumerable.Empty<SafeShader>())
            {
                var pick = PickFor(picks, shader.Name);
                if (pick != null) result.Add(new BSContentVariants.ShaderChoice { shader = shader.Name, mobileShader = pick });
            }
            return result.ToArray();
        }

        internal static string ShadersSummary(int shaders, int unpicked)
        {
            if (shaders == 0) return "Every material in it uses a built-in shader, so other players' Safe copies look as you made it.";
            if (unpicked > 0)
                return "Other players' copies at Safe draw only with the built-in shaders. Pick one for each shader it uses: " +
                       (unpicked == 1 ? "1 is left." : unpicked + " are left.") + " Your own copy, and the other versions, keep their own.";
            return "Other players' copies at Safe draw each of these with the built-in shader you picked. Your own copy, and the other versions, keep their own.";
        }

        // --------------------------------------------------------------- storage

        internal static string StorageText(SqEditorInventoryStorage storage)
        {
            if (storage == null) return "";
            var text = FormatBytes(storage.UsedBytes) + " of " + FormatBytes(storage.LimitBytes) + " used (level " + storage.Level + ").";
            return storage.NextLevelLimitBytes is long next && next > storage.LimitBytes
                ? text + " Level " + (storage.Level + 1) + " holds " + FormatBytes(next) + "."
                : text;
        }

        /// <summary>0 to 1, for the storage bar.</summary>
        internal static float StorageFraction(SqEditorInventoryStorage storage, long extraBytes = 0)
        {
            if (storage == null || storage.LimitBytes <= 0) return 0f;
            return (float)Math.Min(1d, Math.Max(0d, (storage.UsedBytes + (double)extraBytes) / storage.LimitBytes));
        }

        // ------------------------------------------------------ what happens next

        /// <summary>Your own object with this key, if it is still in your inventory.</summary>
        internal static SqEditorInventoryEntry FindMine(IEnumerable<SqEditorInventoryEntry> entries, string objectKey)
        {
            if (entries == null || string.IsNullOrEmpty(objectKey)) return null;
            return entries.FirstOrDefault(entry => entry?.Object != null && entry.IsMine &&
                                                   string.Equals(entry.Object.ObjectKey, objectKey, StringComparison.OrdinalIgnoreCase));
        }

        /// <param name="size">What was built, in bytes.</param>
        /// <param name="existing">The creator's object it may replace; null when it isn't an update of anything.</param>
        internal static ObjectUploadPlan Plan(string name, long size, SqEditorInventoryStorage storage, SqEditorInventoryEntry existing)
        {
            var max = storage.MaxObjectBytes > 0 ? storage.MaxObjectBytes : DefaultMaxObjectBytes;
            if (size > max)
            {
                return new ObjectUploadPlan
                {
                    Refusal = $"{Quoted(name)} came to {FormatBytes(size)}, all its versions for Windows and Quest together. One object may be at most {FormatRoom(max)}.",
                };
            }

            var freed = existing?.Object.SizeBytes ?? 0;
            var plan = new ObjectUploadPlan
            {
                CanKeepBoth = storage.UsedBytes + size <= storage.LimitBytes && HasPlace(storage, 0),
                CanReplace = existing != null && storage.UsedBytes - freed + size <= storage.LimitBytes && HasPlace(storage, 1),
            };
            if (!plan.CanKeepBoth && !plan.CanReplace)
                plan.Refusal = NoRoom(name, size, storage, existing);
            else if (existing != null)
                plan.Question = Question(size, storage, existing, plan);
            return plan;
        }

        static bool HasPlace(SqEditorInventoryStorage storage, int leaving) => storage.MaxObjects <= 0 || storage.ObjectCount - leaving < storage.MaxObjects;

        static string NoRoom(string name, long size, SqEditorInventoryStorage storage, SqEditorInventoryEntry existing)
        {
            if (!HasPlace(storage, existing == null ? 0 : 1))
                return $"Your inventory is full: it holds {storage.ObjectCount} objects, and the most is {storage.MaxObjects}. Remove one first.";
            var freed = existing?.Object.SizeBytes ?? 0;
            var room = storage.LimitBytes - storage.UsedBytes + freed;
            var text = $"{Quoted(name)} came to {FormatBytes(size)}, and you have {FormatRoom(Math.Max(0, room))} left of {FormatBytes(storage.LimitBytes)}";
            text += existing == null ? "." : $", counting the {FormatBytes(freed)} of the one it would replace.";
            text += $" It needs {FormatBytes(size - room)} more. Make it smaller, or remove something from your inventory.";
            if (storage.NextLevelLimitBytes is long next && storage.UsedBytes - freed + size <= next)
                text += $" It would fit at level {storage.Level + 1} ({FormatBytes(next)}).";
            return text;
        }

        static string Question(long size, SqEditorInventoryStorage storage, SqEditorInventoryEntry existing, ObjectUploadPlan plan)
        {
            var old = existing.Object;
            var uploaded = old.CreatedAt is DateTimeOffset date ? ", uploaded " + FormatDate(date) : "";
            var text = $"You already have {Quoted(old.Name)} in your inventory ({FormatBytes(old.SizeBytes)}{uploaded}). The new one is {FormatBytes(size)}.\n\n";
            text += plan.CanReplace
                ? "Replace mine: the old one leaves your inventory, and its storage is free again.\n"
                : $"The new one doesn't fit in its place: you have {FormatBytes(storage.LimitBytes)} in all.\n";
            text += plan.CanKeepBoth
                ? "Keep both: the new one is added beside it.\n"
                : $"There isn't room to keep both: you have {FormatRoom(Math.Max(0, storage.LimitBytes - storage.UsedBytes))} left.\n";
            return text + "\nEveryone who saved the old one keeps it either way.";
        }

        internal static SqEditorCreateInventoryObject Request(string name, string description, long bundleFileId, IEnumerable<long> pictureFileIds,
            SqEditorInventoryStats stats, string replacesObjectKey)
        {
            description = CleanDescription(description);
            return new SqEditorCreateInventoryObject
            {
                Name = CleanName(name),
                Description = description.Length == 0 ? null : description,
                BundleFileId = bundleFileId,
                ImageFileIds = pictureFileIds.ToList(),
                Platforms = Platforms.ToList(),
                Stats = stats,
                ReplacesObjectKey = string.IsNullOrEmpty(replacesObjectKey) ? null : replacesObjectKey,
            };
        }

        // ---------------------------------------------------------------- errors

        internal static ObjectAccount Account(SqEditorInventoryStorage storage, Exception error)
        {
            if (error == null) return storage != null && storage.Enabled ? ObjectAccount.Ready : ObjectAccount.NotAvailable;
            switch ((error as SqEditorApiException)?.HttpCode)
            {
                // The API says why in JSON; a sign-in without the inventory permissions is refused before it gets that far.
                case 403: return Problem(error) == null ? ObjectAccount.SignInAgain : ObjectAccount.NotAvailable;
                case 404: return ObjectAccount.NotAvailable;
                default: return ObjectAccount.Unknown;
            }
        }

        /// <summary>What an answer from the inventory API means, in plain words.</summary>
        internal static string ErrorText(Exception error)
        {
            if (error is OperationCanceledException) return "Cancelled. Nothing was added to your inventory.";
            if (error is SqEditorApiNetworkException) return "Couldn't reach SideQuest. Check your connection and try again.";
            var code = (error as SqEditorApiException)?.HttpCode;
            if (code == null) return error.Message;
            var problem = Problem(error);
            var detail = Detail(problem);
            switch (code)
            {
                case 400: return detail.Length > 0 ? "SideQuest didn't accept it: " + detail : "SideQuest didn't accept it.";
                case 401: return "Your session has expired. Sign in again.";
                case 403 when problem == null: return "Your sign-in is from before inventories. Sign out, then sign in again.";
                case 403 when (string)problem["type"] == "INVENTORY_FULL": return FullText(problem["extra_data"] as JObject);
                case 403: return detail.Length > 0 ? detail : "Inventories aren't available for your account yet.";
                case 404: return detail.Length > 0 ? detail : "That object isn't in your inventory any more.";
                case 413: return "It is too big to upload.";
                case 420:
                case 429: return detail.Length > 0 ? detail : "You are uploading objects too quickly. Try again later.";
                default: return code >= 500 ? $"SideQuest had a problem ({code}). Try again in a little while." : $"SideQuest refused it ({code}). {detail}".TrimEnd();
            }
        }

        /// <summary>For a file that didn't reach storage.</summary>
        internal static string UploadErrorText(string what, Exception error)
        {
            if (error is OperationCanceledException) return ErrorText(error);
            var code = (error as SqEditorApiException)?.HttpCode;
            var detail = Detail(Problem(error));
            string why;
            if (error is SqEditorApiNetworkException || code >= 500) why = "SideQuest couldn't be reached. Check your connection and try again.";
            else if (code == 401) why = "your session has expired. Sign in again.";
            else if (code != null) why = detail.Length > 0 ? detail : $"it was refused ({code}).";
            else why = error.Message;
            return $"{what} didn't upload: {why} Nothing was added to your inventory.";
        }

        /// <summary>What an answer about the custom avatar slot means, in plain words. The slot is not part of the inventory.</summary>
        internal static string SlotErrorText(Exception error)
        {
            if (error is OperationCanceledException) return "Cancelled. Your avatar slot is as it was.";
            if (error is SqEditorApiNetworkException) return "Couldn't reach SideQuest. Check your connection and try again.";
            var code = (error as SqEditorApiException)?.HttpCode;
            if (code == null) return error.Message;
            var problem = Problem(error);
            var detail = Detail(problem);
            switch (code)
            {
                case 400: return detail.Length > 0 ? "SideQuest didn't accept it: " + detail : "SideQuest didn't accept it.";
                case 401: return "Your session has expired. Sign in again.";
                case 403 when problem == null: return "Your sign-in is from before custom avatars. Sign out, then sign in again.";
                case 403: return detail.Length > 0 ? detail : "Custom avatars aren't available for your account yet.";
                case 404: return detail.Length > 0 ? detail : "SideQuest couldn't find your account or the uploaded file.";
                case 413: return "It is too big to upload.";
                case 420:
                case 429: return detail.Length > 0 ? detail : "You are uploading too quickly. Try again later.";
                default: return code >= 500 ? $"SideQuest had a problem ({code}). Try again in a little while." : $"SideQuest refused it ({code}). {detail}".TrimEnd();
            }
        }

        /// <summary>For an avatar file that didn't reach storage.</summary>
        internal static string SlotUploadErrorText(Exception error)
        {
            if (error is OperationCanceledException) return SlotErrorText(error);
            var code = (error as SqEditorApiException)?.HttpCode;
            var detail = Detail(Problem(error));
            string why;
            if (error is SqEditorApiNetworkException || code >= 500) why = "SideQuest couldn't be reached. Check your connection and try again.";
            else if (code == 401) why = "your session has expired. Sign in again.";
            else if (code != null) why = detail.Length > 0 ? detail : $"it was refused ({code}).";
            else why = error.Message;
            return $"The avatar didn't upload: {why} Your avatar slot is as it was.";
        }

        static string FullText(JObject numbers)
        {
            if (!(Number(numbers, "used_bytes") is long used) || !(Number(numbers, "limit_bytes") is long limit) || !(Number(numbers, "needed_bytes") is long needed))
                return "It doesn't fit in your inventory. Remove something first.";
            return $"It doesn't fit in your inventory: it needs {FormatBytes(needed)}, and {FormatRoom(Math.Max(0, limit - used))} of your {FormatBytes(limit)} is left. Remove something first.";
        }

        static long? Number(JObject from, string name)
        {
            var token = from?[name];
            return token != null && (token.Type == JTokenType.Integer || token.Type == JTokenType.Float) ? (long?)token.Value<double>() : null;
        }

        static string Detail(JObject problem) => problem?["detail"] is JValue value && value.Type == JTokenType.String ? ((string)value).Trim() : "";

        /// <summary>The API's problem JSON; null when the answer was anything else.</summary>
        static JObject Problem(Exception error)
        {
            var body = (error as SqEditorApiException)?.ResponseBody;
            if (string.IsNullOrWhiteSpace(body)) return null;
            try
            {
                return JToken.Parse(body) is JObject problem && problem["type"]?.Type == JTokenType.String ? problem : null;
            }
            catch (JsonException)
            {
                return null;
            }
        }
    }

    /// <summary>
    /// Which object each prefab was last uploaded as, so uploading it again can offer to replace that one. Kept in the
    /// project, by the prefab asset's GUID; a missing or unreadable file only means nothing is offered.
    /// </summary>
    internal sealed class ObjectMappings
    {
        internal const string DefaultPath = "ProjectSettings/BSInventoryObjects.json";

        readonly SortedDictionary<string, string> _keys = new SortedDictionary<string, string>(StringComparer.Ordinal);
        readonly string _path;

        ObjectMappings(string path)
        {
            _path = path;
        }

        internal static ObjectMappings Load(string path = DefaultPath)
        {
            var mappings = new ObjectMappings(path);
            try
            {
                if (File.Exists(path) && JToken.Parse(File.ReadAllText(path)) is JObject file && file["objects"] is JObject objects)
                {
                    foreach (var pair in objects)
                    {
                        if (pair.Value.Type == JTokenType.String && !string.IsNullOrEmpty((string)pair.Value)) mappings._keys[pair.Key] = (string)pair.Value;
                    }
                }
            }
            catch (Exception e) when (e is JsonException || e is IOException || e is UnauthorizedAccessException)
            {
                mappings._keys.Clear();
            }
            return mappings;
        }

        internal string KeyFor(string prefabGuid) => !string.IsNullOrEmpty(prefabGuid) && _keys.TryGetValue(prefabGuid, out var key) ? key : null;

        internal string PrefabFor(string objectKey) =>
            _keys.FirstOrDefault(pair => string.Equals(pair.Value, objectKey, StringComparison.OrdinalIgnoreCase)).Key;

        internal void Set(string prefabGuid, string objectKey)
        {
            if (string.IsNullOrEmpty(prefabGuid) || string.IsNullOrEmpty(objectKey)) return;
            _keys[prefabGuid] = objectKey;
            File.WriteAllText(_path, JsonConvert.SerializeObject(new { objects = _keys }, Formatting.Indented) + "\n");
        }
    }
}
