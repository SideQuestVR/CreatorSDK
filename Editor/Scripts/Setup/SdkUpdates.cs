using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Unity.EditorCoroutines.Editor;
using UnityEditor;
using UnityEditor.PackageManager;
using UnityEditor.PackageManager.Requests;
using UnityEngine;
using UnityEngine.Networking;

namespace BS.SDKEditor.Setup
{
    /// <summary>
    /// Finds the newest Creator SDK this editor can install, keeps the project's package registry entry able to
    /// install it, and updates to it. The Setup panel's "SDK version" row shows what it found.
    /// </summary>
    /// <remarks>
    /// Package Manager only looks for a package in a scoped registry whose scopes name it (or a namespace it's in).
    /// The installer wrote the scopes the SDK needed at the time, so when a newer SDK depends on a package from a new
    /// namespace (FlexaBody and Jiggle Physics, from 4.0.42) its update fails with "Package [...] cannot be found".
    /// Once a session this reads the newest version's dependencies from the registry, follows the ones the registry
    /// hosts, and adds any that no scope covers yet to the registry entry the SDK comes from. That keeps both the
    /// panel's Update button and Package Manager's own Update working. It can't help a project whose installed SDK
    /// predates it: that one needs the names added by hand once (the installation guide says how).
    /// </remarks>
    public static class SdkUpdates
    {
        const string LogTag = "[Creator SDK]";
        const string PackageName = PackageManagerUtility.PACKAGE_NAME;
        const string ManifestPath = "Packages/manifest.json";
        // Where the installer points the registry; used to look when the manifest names no registry for the SDK.
        const string DefaultRegistryUrl = "https://greenfield-registry.sdq.st";
        // Per editor session, so domain reloads don't ask the registry again.
        const string ResultKey = "BS.SDK.Update.Result";
        const string UpdatingKey = "BS.SDK.Update.Target";
        const string UpdateErrorKey = "BS.SDK.Update.Error";
        // The registry's answer for a package it doesn't host.
        const string NotHosted = "not hosted";

        static readonly TimeSpan RecheckAfter = TimeSpan.FromHours(1);
        static readonly TimeSpan RetryAfter = TimeSpan.FromMinutes(1);

        static bool s_Checking;
        static double s_CheckStarted;
        static AddRequest s_Add;
        // The update downloaded and Unity is importing it. Statics reset when scripts reload, which is when it's done.
        static bool s_Landing;
        static bool s_AddScopesAfterPlay;

        /// <summary>For a test that drives a real check and update from a batch-mode editor; nothing else sets it.</summary>
        internal static bool RunInBatchMode;

        /// <summary>What the last check found.</summary>
        [Serializable]
        internal sealed class Result
        {
            public string checkedAtUtc;
            /// <summary>The installed version the check ran for.</summary>
            public string current;
            /// <summary>Set when the check couldn't finish.</summary>
            public string error;
            /// <summary>The newest version this editor can install, when it's newer than <see cref="current"/>.</summary>
            public string target;
            /// <summary>The newest version, when this editor can't install it and it's newer than <see cref="current"/>.</summary>
            public string newerNeedsUnity;
            /// <summary>The Unity version <see cref="newerNeedsUnity"/> needs, e.g. 6000.3.21f1.</summary>
            public string unityNeeded;
            /// <summary>Packages <see cref="target"/> needs from the registry that no scope covered when it was checked.</summary>
            public List<string> scopes = new List<string>();

            internal DateTime CheckedAt =>
                DateTime.TryParse(checkedAtUtc, null, System.Globalization.DateTimeStyles.RoundtripKind, out var at) ? at : DateTime.MinValue;

            /// <summary>
            /// JsonUtility stores a null string as "" and reads it back that way; everything that reads a result tests for null.
            /// </summary>
            internal static Result FromJson(string json)
            {
                var result = JsonUtility.FromJson<Result>(json);
                if (result == null)
                    return null;
                result.error = NullIfEmpty(result.error);
                result.target = NullIfEmpty(result.target);
                result.newerNeedsUnity = NullIfEmpty(result.newerNeedsUnity);
                result.unityNeeded = NullIfEmpty(result.unityNeeded);
                result.scopes ??= new List<string>();
                return result;
            }

            static string NullIfEmpty(string text) => string.IsNullOrEmpty(text) ? null : text;
        }

        /// <summary>The last check's result this session, or null.</summary>
        internal static Result Last
        {
            get
            {
                var json = SessionState.GetString(ResultKey, "");
                if (string.IsNullOrEmpty(json))
                    return null;
                try
                {
                    return Result.FromJson(json);
                }
                catch (ArgumentException)
                {
                    return null;
                }
            }
        }

        // A check that threw part way never says it's done; after this long it doesn't count as running.
        internal static bool Checking => s_Checking && EditorApplication.timeSinceStartup - s_CheckStarted < 120;

        /// <summary>Why the last update this session failed, or null.</summary>
        internal static string UpdateError
        {
            get
            {
                var error = SessionState.GetString(UpdateErrorKey, "");
                return string.IsNullOrEmpty(error) ? null : error;
            }
        }

        /// <summary>The version an update started this session is going to, or null.</summary>
        internal static string UpdatingTo
        {
            get
            {
                var target = SessionState.GetString(UpdatingKey, "");
                if (string.IsNullOrEmpty(target))
                    return null;
                if (s_Add != null)
                    return target;
                var current = PackageManagerUtility.currentVersion;
                // Downloaded and being imported. Normally scripts reload next, which resets s_Landing; when they don't
                // compile they don't reload, so the installed version showing up with nothing left to do ends it too.
                if (s_Landing && (current != target || EditorApplication.isCompiling || EditorApplication.isUpdating))
                    return target;
                s_Landing = false;
                SessionState.EraseString(UpdatingKey);
                if (current == target)
                    Debug.Log($"{LogTag} Updated the Creator SDK to {target}." +
                              (EditorUtility.scriptCompilationFailed ? " Some scripts don't compile now: see the errors in the Console." : ""));
                return null;
            }
        }

        /// <summary>Whether the SDK comes from a package registry, the only kind of install this updates.</summary>
        internal static bool FromRegistry => PackageManagerUtility.localPackageInfo?.source == PackageSource.Registry;

        // Only the editor a creator works in: not batch runs (tests, builds), import workers, the standalone Profiler or
        // Multiplayer Play Mode's players, which would each ask the registry and could each write the manifest.
        static bool InCreatorsEditor =>
            (RunInBatchMode || !Application.isBatchMode) && !AssetDatabase.IsAssetImportWorkerProcess() &&
            UnityEditor.MPE.ProcessService.level == UnityEditor.MPE.ProcessLevel.Main && !ProjectSetup.IsVirtualPlayer();

        /// <summary>Starts a check when there's no recent result for the installed version. Returns at once.</summary>
        internal static void CheckIfDue()
        {
            if (Checking || s_Add != null || EditorApplication.isPlayingOrWillChangePlaymode || !InCreatorsEditor || !FromRegistry)
                return;
            var last = Last;
            var current = PackageManagerUtility.currentVersion;
            if (last != null && last.current == current)
            {
                var age = DateTime.UtcNow - last.CheckedAt;
                if (age < (string.IsNullOrEmpty(last.error) ? RecheckAfter : RetryAfter))
                    return;
            }
            s_Checking = true;
            s_CheckStarted = EditorApplication.timeSinceStartup;
            EditorCoroutineUtility.StartCoroutineOwnerless(Check(current));
        }

        /// <summary>Drops the last result, so the next look asks the registry again (the Setup panel's Re-check).</summary>
        internal static void Forget()
        {
            if (!Checking && s_Add == null)
                SessionState.EraseString(ResultKey);
        }

        static IEnumerator Check(string current)
        {
            var result = new Result { current = current };
            var stored = false;
            try
            {
                string manifestText = null;
                try
                {
                    manifestText = File.ReadAllText(ManifestPath);
                }
                catch (Exception e)
                {
                    result.error = "couldn't read Packages/manifest.json (" + e.Message + ")";
                }
                JObject manifest = null;
                if (manifestText != null && !TryParse(manifestText, out manifest))
                    result.error = "Packages/manifest.json isn't valid JSON";

                if (result.error == null)
                {
                    var registry = Text(SdkRegistry(manifest)?["url"]) ?? DefaultRegistryUrl;
                    JObject sdk = null;
                    string error = null;
                    yield return Fetch(registry, PackageName, (document, problem) => { sdk = document; error = problem; });
                    if (sdk == null)
                        result.error = error == NotHosted ? "the package registry doesn't list the SDK" : error;
                    else
                    {
                        var (newest, installable) = PickVersions(sdk, Application.unityVersion);
                        if (installable != null && CompareVersions(installable, current) > 0)
                            result.target = installable;
                        if (newest != null && newest != installable && CompareVersions(newest, current) > 0)
                        {
                            result.newerNeedsUnity = newest;
                            result.unityNeeded = UnityRequirement(VersionInfo(sdk, newest));
                        }
                    }

                    // Every package the update would install from this registry, followed through their own dependencies.
                    // Unity's packages come from Unity's registry, so they're not looked up.
                    if (result.target != null)
                    {
                        var scopes = AllScopes(manifest);
                        var queue = new Queue<KeyValuePair<string, string>>(Dependencies(sdk, result.target));
                        var seen = new HashSet<string>(StringComparer.Ordinal);
                        while (queue.Count > 0 && result.error == null)
                        {
                            var dependency = queue.Dequeue();
                            if (!seen.Add(dependency.Key) || dependency.Key.StartsWith("com.unity.", StringComparison.Ordinal))
                                continue;
                            JObject package = null;
                            yield return Fetch(registry, dependency.Key, (document, problem) => { package = document; error = problem; });
                            if (package == null)
                            {
                                // Not this registry's: Unity's registry or another scoped one serves it.
                                if (error != NotHosted)
                                    result.error = error;
                                continue;
                            }
                            if (!IsCovered(dependency.Key, scopes))
                                result.scopes.Add(dependency.Key);
                            foreach (var next in Dependencies(package, dependency.Value))
                                queue.Enqueue(next);
                        }
                    }
                }

                Store(result);
                stored = true;
                if (result.error == null && result.target != null && result.scopes.Count > 0)
                    AddScopesOutsidePlayMode();
            }
            finally
            {
                // Also when something above threw: a result with the error, so the row doesn't wait on a check that
                // stopped, and another check comes after RetryAfter rather than straight away.
                if (!stored)
                {
                    result.error = "the check stopped part way; see the Console";
                    Store(result);
                }
                s_Checking = false;
                ProjectSetup.NotifyChanged();
            }
        }

        static void Store(Result result)
        {
            result.checkedAtUtc = DateTime.UtcNow.ToString("o");
            SessionState.SetString(ResultKey, JsonUtility.ToJson(result));
        }

        // Writing the manifest in Play mode would have Package Manager resolve mid-session; wait until it ends.
        static void AddScopesOutsidePlayMode()
        {
            if (!EditorApplication.isPlayingOrWillChangePlaymode)
            {
                AddScopes(Last);
                return;
            }
            if (s_AddScopesAfterPlay)
                return;
            s_AddScopesAfterPlay = true;
            EditorApplication.playModeStateChanged += AfterPlay;
        }

        static void AfterPlay(PlayModeStateChange change)
        {
            if (change != PlayModeStateChange.EnteredEditMode)
                return;
            EditorApplication.playModeStateChanged -= AfterPlay;
            s_AddScopesAfterPlay = false;
            var last = Last;
            if (last != null && last.error == null && last.target != null && last.current == PackageManagerUtility.currentVersion)
                AddScopes(last);
        }

        /// <summary>Updates to the version the last check found. Returns whether the update started.</summary>
        internal static bool StartUpdate()
        {
            var last = Last;
            if (s_Add != null || !InCreatorsEditor || EditorApplication.isPlayingOrWillChangePlaymode ||
                last?.target == null || last.current != PackageManagerUtility.currentVersion)
                return false;
            // Normally done when the check ran; again in case the manifest was put back since.
            if (last.scopes.Count > 0)
                AddScopes(last);
            SessionState.SetString(UpdatingKey, last.target);
            SessionState.EraseString(UpdateErrorKey);
            Debug.Log($"{LogTag} Updating the Creator SDK from {last.current} to {last.target}. Unity imports it and recompiles when it's downloaded.");
            s_Add = Client.Add(PackageName + "@" + last.target);
            EditorApplication.update -= WatchUpdate;
            EditorApplication.update += WatchUpdate;
            return true;
        }

        static void WatchUpdate()
        {
            if (s_Add == null)
            {
                EditorApplication.update -= WatchUpdate;
                return;
            }
            if (!s_Add.IsCompleted)
                return;
            EditorApplication.update -= WatchUpdate;
            var target = SessionState.GetString(UpdatingKey, "");
            if (s_Add.Status == StatusCode.Failure)
            {
                var message = s_Add.Error?.message ?? "Package Manager didn't say why";
                Debug.LogError($"{LogTag} Couldn't update the Creator SDK to {target}: {message}");
                SessionState.EraseString(UpdatingKey);
                SessionState.SetString(UpdateErrorKey, message);
                // Look again next time: the failure may be the registry's, or something this check got wrong.
                SessionState.EraseString(ResultKey);
            }
            else
            {
                // Unity imports the new version and reloads scripts; UpdatingTo reports it afterwards.
                s_Landing = true;
            }
            s_Add = null;
            ProjectSetup.NotifyChanged();
        }

        static void AddScopes(Result result)
        {
            if (result == null || result.scopes.Count == 0)
                return;
            string text;
            try
            {
                text = File.ReadAllText(ManifestPath);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"{LogTag} Couldn't read Packages/manifest.json to add {string.Join(", ", result.scopes)} to the " +
                                 $"package registry's scopes ({e.Message}). Creator SDK {result.target} can't install until they're added.");
                return;
            }
            var updated = WithScopes(text, result.scopes, out var added);
            if (updated == null || added.Count == 0)
                return;
            try
            {
                File.WriteAllText(ManifestPath, updated, new UTF8Encoding(false));
            }
            catch (Exception e)
            {
                Debug.LogWarning($"{LogTag} Couldn't add {string.Join(", ", added)} to the package registry's scopes in " +
                                 $"Packages/manifest.json ({e.Message}). Creator SDK {result.target} can't install until they're added.");
                return;
            }
            Debug.Log($"{LogTag} Added {string.Join(", ", added)} to the package registry's scopes in Packages/manifest.json: " +
                      $"Creator SDK {result.target} depends on {(added.Count == 1 ? "it" : "them")}, and Package Manager only looks " +
                      "for a package in the registry whose scopes name it.");
        }

        // -- Registry -----------------------------------------------------------------

        static IEnumerator Fetch(string registry, string package, Action<JObject, string> done)
        {
            using (var request = UnityWebRequest.Get(registry.TrimEnd('/') + "/" + package))
            {
                request.timeout = 20;
                request.SetRequestHeader("Accept", "application/json");
                yield return request.SendWebRequest();
                if (request.responseCode == 404)
                {
                    done(null, NotHosted);
                    yield break;
                }
                if (request.result != UnityWebRequest.Result.Success)
                {
                    done(null, $"couldn't reach the package registry ({request.error})");
                    yield break;
                }
                if (!TryParse(request.downloadHandler.text, out var document))
                {
                    done(null, $"the package registry's answer for {package} isn't JSON");
                    yield break;
                }
                done(document, null);
            }
        }

        // A string value, or null for anything else: registry documents are someone else's data.
        static string Text(JToken token) => token != null && token.Type == JTokenType.String ? (string)token : null;

        static JObject VersionInfo(JObject packument, string version) =>
            version == null ? null : (packument?["versions"] as JObject)?[version] as JObject;

        static IEnumerable<KeyValuePair<string, string>> Dependencies(JObject packument, string version) =>
            (VersionInfo(packument, version)?["dependencies"] as JObject)?.Properties()
            .Where(property => Text(property.Value) != null)
            .Select(property => new KeyValuePair<string, string>(property.Name, Text(property.Value)))
            ?? Enumerable.Empty<KeyValuePair<string, string>>();

        /// <summary>
        /// The newest release version in a registry document, and the newest one an editor of
        /// <paramref name="unityVersion"/> can install (null when none can). Pre-release versions are left out.
        /// </summary>
        internal static (string newest, string installable) PickVersions(JObject packument, string unityVersion)
        {
            var versions = (packument?["versions"] as JObject)?.Properties()
                .Where(property => property.Value is JObject && TryParseVersion(property.Name, out _, out var preRelease) && !preRelease)
                .Select(property => property.Name)
                .OrderByDescending(version => version, Comparer<string>.Create(CompareVersions))
                .ToList() ?? new List<string>();
            var installable = versions.FirstOrDefault(version =>
            {
                var info = VersionInfo(packument, version);
                return EditorCanInstall(unityVersion, Text(info["unity"]), Text(info["unityRelease"]));
            });
            return (versions.FirstOrDefault(), installable);
        }

        /// <summary><see cref="PickVersions(JObject, string)"/> for a registry document's text.</summary>
        internal static (string newest, string installable) PickVersionsFromJson(string packumentJson, string unityVersion) =>
            PickVersions(TryParse(packumentJson, out var packument) ? packument : null, unityVersion);

        static string UnityRequirement(JObject info)
        {
            var unity = Text(info?["unity"]);
            var release = Text(info?["unityRelease"]);
            if (string.IsNullOrEmpty(unity))
                return null;
            return string.IsNullOrEmpty(release) ? unity : unity + "." + release;
        }

        // -- Manifest -----------------------------------------------------------------

        static bool TryParse(string json, out JObject document)
        {
            try
            {
                using (var reader = new JsonTextReader(new StringReader(json)) { DateParseHandling = DateParseHandling.None })
                    document = JObject.Load(reader);
                return true;
            }
            catch (JsonException)
            {
                document = null;
                return false;
            }
        }

        static IEnumerable<JObject> Registries(JObject manifest) =>
            (manifest?["scopedRegistries"] as JArray)?.OfType<JObject>() ?? Enumerable.Empty<JObject>();

        static IEnumerable<string> ScopesOf(JObject registry) =>
            (registry["scopes"] as JArray)?.Select(Text).Where(scope => !string.IsNullOrEmpty(scope)) ?? Enumerable.Empty<string>();

        /// <summary>
        /// The scoped registry the SDK comes from: the one whose scope covering its name is the most specific, as
        /// Package Manager picks it.
        /// </summary>
        static JObject SdkRegistry(JObject manifest) =>
            Registries(manifest)
                .Select(registry => (registry, scope: ScopesOf(registry).Where(scope => IsCovered(PackageName, new[] { scope }))
                    .OrderByDescending(scope => scope.Length).FirstOrDefault()))
                .Where(match => match.scope != null)
                .OrderByDescending(match => match.scope.Length)
                .Select(match => match.registry)
                .FirstOrDefault();

        static List<string> AllScopes(JObject manifest) => Registries(manifest).SelectMany(ScopesOf).ToList();

        /// <summary>
        /// Whether a scope covers a package name: the name itself, or a namespace it's in ("com.sidequest" covers
        /// "com.sidequest.ora", and "com.sidequest.creator-sdk" covers "com.sidequest.creator-sdk.ui-kit").
        /// </summary>
        internal static bool IsCovered(string package, IReadOnlyCollection<string> scopes) =>
            scopes.Any(scope => package == scope || package.StartsWith(scope + ".", StringComparison.Ordinal));

        /// <summary>
        /// The manifest with <paramref name="scopes"/> added to the registry the SDK comes from, or null when there's
        /// nothing to add (or no such registry). A package some registry's scopes already cover is left where it is.
        /// Keeps the file's property order, line endings and final newline.
        /// </summary>
        internal static string WithScopes(string manifestText, IEnumerable<string> scopes, out List<string> added)
        {
            added = new List<string>();
            if (!TryParse(manifestText, out var manifest))
                return null;
            var registry = SdkRegistry(manifest);
            if (registry == null)
                return null;
            var covered = AllScopes(manifest);
            if (!(registry["scopes"] is JArray list))
                registry["scopes"] = list = new JArray();
            foreach (var scope in scopes)
            {
                if (string.IsNullOrEmpty(scope) || IsCovered(scope, covered) || added.Contains(scope))
                    continue;
                list.Add(scope);
                added.Add(scope);
            }
            if (added.Count == 0)
                return null;

            var newline = manifestText.Contains("\r\n") ? "\r\n" : "\n";
            var text = manifest.ToString(Formatting.Indented).Replace("\r\n", "\n");
            if (newline != "\n")
                text = text.Replace("\n", newline);
            if (manifestText.EndsWith("\n", StringComparison.Ordinal))
                text += newline;
            return text;
        }

        // -- Versions -----------------------------------------------------------------

        /// <summary>A version's numbers ("4.0.44" is 4, 0, 44, and "4.1.0-preview.1" is 4, 1, 0 and a pre-release).</summary>
        static bool TryParseVersion(string version, out int[] numbers, out bool preRelease)
        {
            numbers = null;
            preRelease = false;
            if (string.IsNullOrEmpty(version))
                return false;
            var core = version;
            var build = core.IndexOf('+');
            if (build >= 0)
                core = core.Substring(0, build);
            var dash = core.IndexOf('-');
            if (dash >= 0)
            {
                preRelease = true;
                core = core.Substring(0, dash);
            }
            var parts = core.Split('.');
            numbers = new int[parts.Length];
            for (var i = 0; i < parts.Length; i++)
            {
                if (!int.TryParse(parts[i], out numbers[i]))
                    return false;
            }
            return true;
        }

        /// <summary>
        /// Compares versions by their numbers; with the same numbers a pre-release comes before the release. One that
        /// doesn't parse comes before any that does.
        /// </summary>
        internal static int CompareVersions(string a, string b)
        {
            var parsedA = TryParseVersion(a, out var x, out var preA);
            var parsedB = TryParseVersion(b, out var y, out var preB);
            if (!parsedA || !parsedB)
                return (parsedA ? 1 : 0) - (parsedB ? 1 : 0);
            for (var i = 0; i < Math.Max(x.Length, y.Length); i++)
            {
                var difference = (i < x.Length ? x[i] : 0).CompareTo(i < y.Length ? y[i] : 0);
                if (difference != 0)
                    return difference;
            }
            return (preA ? 0 : 1) - (preB ? 0 : 1);
        }

        static readonly Regex EditorVersion = new Regex(@"^(\d+)\.(\d+)(?:\.(\d+)([a-z]+)?(\d+)?)?", RegexOptions.CultureInvariant);
        static readonly Regex ReleaseVersion = new Regex(@"^(\d+)([a-z]+)?(\d+)?$", RegexOptions.CultureInvariant);

        /// <summary>
        /// Whether an editor of <paramref name="editorVersion"/> (e.g. "6000.3.21f1") can install a package that
        /// declares <paramref name="unity"/> ("6000.3") and <paramref name="unityRelease"/> ("21f1"): the same
        /// major.minor at that release or later, or a later major.minor. A package that declares nothing fits any editor.
        /// </summary>
        internal static bool EditorCanInstall(string editorVersion, string unity, string unityRelease)
        {
            if (string.IsNullOrEmpty(unity))
                return true;
            var editor = EditorVersion.Match(editorVersion ?? "");
            var required = EditorVersion.Match(unity);
            if (!editor.Success || !required.Success)
                return true;
            var byMinor = (int.Parse(editor.Groups[1].Value), int.Parse(editor.Groups[2].Value))
                .CompareTo((int.Parse(required.Groups[1].Value), int.Parse(required.Groups[2].Value)));
            if (byMinor != 0)
                return byMinor > 0;
            var release = ReleaseVersion.Match(unityRelease ?? "");
            if (!release.Success || !editor.Groups[3].Success)
                return true;
            var editorRelease = (Number(editor.Groups[3]), ReleaseType(editor.Groups[4].Value), Number(editor.Groups[5]));
            var requiredRelease = (Number(release.Groups[1]), ReleaseType(release.Groups[2].Value), Number(release.Groups[3]));
            return editorRelease.CompareTo(requiredRelease) >= 0;
        }

        static int Number(Group group) => group.Success ? int.Parse(group.Value) : 0;

        // Alpha, beta, final (and the China "c" builds, which are finals), patch.
        static int ReleaseType(string type)
        {
            switch (type)
            {
                case "a": return 0;
                case "b": return 1;
                case "p": return 3;
                default: return 2;
            }
        }

        // -- Startup ------------------------------------------------------------------

#if !GREENFIELD_PROJECT
        [InitializeOnLoadMethod]
        static void OnLoad()
        {
            if (!InCreatorsEditor)
                return;
            EditorApplication.update -= WhenIdle;
            EditorApplication.update += WhenIdle;
        }

        // Once the editor has finished importing and compiling: reports an update that just landed, and keeps the
        // registry's scopes ready for the next one even if the Setup panel is never opened.
        static void WhenIdle()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating ||
                BuildPipeline.isBuildingPlayer)
                return;
            EditorApplication.update -= WhenIdle;
            if (UpdatingTo == null)
                CheckIfDue();
        }
#endif
    }

    /// <summary>The installed SDK version, and an Update button when a newer one is out.</summary>
    sealed class SdkUpdateSetupCheck : SetupCheck
    {
        public override string Id => "sdk.update";
        public override string Title => "SDK version";
        public override int Order => 1;
        public override SetupImportance Importance => SetupImportance.Recommended;
        // A version change reimports and recompiles the SDK: only ever on its own button.
        public override bool InFixAll => false;
        public override string FixLabel => "Update";
        public override string Why => "Each SDK version fixes problems and adds components, and the app keeps up with the newest one.";
        public override string WithoutIt => "Your world is built with the SDK you have: newer components and fixes aren't in it.";
        public override string FixChanges =>
            "Updates com.sidequest.creator-sdk in Packages/manifest.json to the newest version this Unity can install, with the packages " +
            "it depends on, the same as Update in Package Manager. Unity then imports it and recompiles. Packages it needs from the " +
            "SideQuest registry that the registry's scopes don't name yet are added to them when the check runs.";

        public override SetupStatus Evaluate()
        {
            var package = PackageManagerUtility.localPackageInfo;
            if (package == null)
                return SetupStatus.Done("Couldn't tell which version is installed.");
            var current = package.version;
            if (package.source != PackageSource.Registry)
                return SetupStatus.Done($"Version {current}, from {SourceText(package.source)}: it isn't updated from the package registry.");

            var updating = SdkUpdates.UpdatingTo;
            if (updating != null)
                return SetupStatus.Working($"Updating to {updating}...");
            SdkUpdates.CheckIfDue();
            var last = SdkUpdates.Last;
            if (last == null || last.current != current)
                return SdkUpdates.Checking
                    ? SetupStatus.Working("Checking for a newer version...")
                    : SetupStatus.Done($"Version {current}.");
            if (!string.IsNullOrEmpty(last.error))
                return SetupStatus.Done($"Version {current}. Couldn't check for a newer one: {last.error}.");
            if (last.target != null)
            {
                var details = new List<string>();
                if (SdkUpdates.UpdateError != null)
                    details.Add($"The last update failed: {SdkUpdates.UpdateError}");
                if (last.newerNeedsUnity != null)
                    details.Add($"{last.newerNeedsUnity} is out too, but needs Unity {last.unityNeeded} or later.");
                return SetupStatus.NeedsFix($"Version {last.target} is out; this project has {current}",
                    details.Count > 0 ? string.Join("\n", details) : null);
            }
            if (last.newerNeedsUnity != null)
                return SetupStatus.NeedsManualFix($"Version {last.newerNeedsUnity} needs Unity {last.unityNeeded} or later",
                    $"This is Unity {Application.unityVersion}. Install Unity {last.unityNeeded} with Unity Hub, open the project with it, " +
                    "then update here.");
            return SetupStatus.Done($"Version {current}, the newest.");
        }

        public override bool Fix() => SdkUpdates.StartUpdate();

        static string SourceText(PackageSource source)
        {
            switch (source)
            {
                case PackageSource.Embedded: return "a copy in the project's Packages folder";
                case PackageSource.Local: return "a folder on this computer";
                case PackageSource.LocalTarball: return "a package file on this computer";
                case PackageSource.Git: return "a Git repository";
                default: return source.ToString();
            }
        }
    }
}
