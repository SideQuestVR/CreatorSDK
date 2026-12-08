using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using BS.Security;
using BS.SDKEditor.Setup;
using Unity.EditorCoroutines.Editor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UIElements;

namespace BS.SDKEditor.Objects
{
    /// <summary>
    /// The Builder's Inventory tab: checks, photographs, builds and uploads one prefab as an object players can keep in their
    /// inventory, and lists the creator's inventory. What it decides is in <see cref="ObjectUploadLogic"/>. The Avatars tab is
    /// the same view for custom avatars (<see cref="ForAvatars"/>): judged by the avatar rules and built the same way, but
    /// uploaded into the account's one custom avatar slot, which is not part of the inventory (ObjectsView.AvatarSlot.cs).
    /// </summary>
    /// <remarks>The Builder window's tabs host it and keep it serialized, so its state survives the script reload a build
    /// ends with.</remarks>
    [Serializable]
    public sealed partial class ObjectsView
    {
        [SerializeField] bool _avatars;

        /// <summary>The view for custom avatars rather than objects.</summary>
        internal static ObjectsView ForAvatars() => new ObjectsView { _avatars = true };

        internal bool IsAvatars => _avatars;

        /// <summary>One of two wordings: for objects, or for custom avatars.</summary>
        string W(string objects, string avatars) => _avatars ? avatars : objects;

        const string BuilderStyleSheetPath = PackageManagerUtility.PACKAGE_DIRECTORY_PATH + "/Editor/Resources/Builder/BuilderWindow.uss";
        const string StyleSheetPath = PackageManagerUtility.PACKAGE_DIRECTORY_PATH + "/Editor/Resources/Objects/ObjectsWindow.uss";
        // The same site as the API below: a code from one environment doesn't work on the other.
        const string LinkPageUrl = "https://altvr.app/link";
        const int ThumbnailSize = 128;
        const int ThumbnailsAtOnce = 4;

        public bool isTestEnvironment = false;

        // Kept through script reloads, which a build ends with.
        [SerializeField] GameObject _prefab;
        [SerializeField] string _name = "";
        [SerializeField] string _description = "";
        [SerializeField] float _heroYaw = ObjectView.HeroYaw;
        [SerializeField] string _updatingKey = "";
        [SerializeField] string _message = "";
        [SerializeField] bool _messageIsError;

        SqEditorAppApi _api;
        LoginManager _login;
        ObjectAccount _account;
        string _accountError;
        bool _accountLoading;
        int _accountRequest;
        SqEditorInventoryStorage _storage;
        List<SqEditorInventoryEntry> _entries = new List<SqEditorInventoryEntry>();

        List<ObjectCheck> _checks = new List<ObjectCheck>();
        BundleObjectRules.Summary _summary;
        Hash128 _prefabHash;
        bool _prefabUnsaved;
        readonly List<ObjectPicture> _pictures = new List<ObjectPicture>();
        bool _picturesWanted;
        long _builtBytes;

        bool _busy;
        bool _building;
        bool _cancelled;

        readonly Dictionary<string, Texture2D> _thumbnails = new Dictionary<string, Texture2D>();
        readonly Queue<string> _thumbnailQueue = new Queue<string>();
        int _thumbnailsLoading;

        VisualElement _notice, _updating, _checkSection, _checkList, _pictureSection, _pictureStrip, _storageUsed, _storageNew, _storageSection, _mine, _mineList;
        Label _noticeText, _updatingText, _facts, _checkSummary, _pictureNote, _storageText, _why, _result, _mineSummary;
        Button _noticeButton, _build, _cancel, _turnLeft, _turnRight, _retake, _refresh;
        ObjectField _prefabField;
        TextField _nameField, _descriptionField;
        ProgressBar _progress;
        Action _noticeAction;

        // ----------------------------------------------------------------- menus

        internal static GameObject SelectedPrefab =>
            Selection.activeObject is GameObject selected && EditorUtility.IsPersistent(selected) ? selected.transform.root.gameObject : null;

        // ---------------------------------------------------------------- window

        // The window that hosts this view: gone (Unity's null) once it is closed.
        [NonSerialized] EditorWindow _host;
        [NonSerialized] VisualElement _root;

        bool Alive => _host != null && _root != null;

        /// <summary>The signed-in user's level, read with their inventory storage (or avatar slot); 0 until then or when signed out.</summary>
        internal int Level => _api?.User == null ? 0 : _avatars ? _slot?.Level ?? 0 : _storage != null ? _storage.Level : 0;

        internal void Enable()
        {
            EditorApplication.playModeStateChanged -= OnPlayModeChanged;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
        }

        internal void Disable()
        {
            EditorApplication.playModeStateChanged -= OnPlayModeChanged;
            _accountRequest++;
            _login?.Dispose();
            if (_api != null) _api.LoggedOut -= OnLoggedOut;
            ClearPictures();
            foreach (var texture in _thumbnails.Values)
            {
                if (texture != null) UnityEngine.Object.DestroyImmediate(texture);
            }
            _thumbnails.Clear();
            _thumbnailQueue.Clear();
        }

        // A build that is running stops at its next step.
        internal void Destroy() => _cancelled = true;

        void OnPlayModeChanged(PlayModeStateChange change) => RefreshControls();

        internal void Focus()
        {
            ApplySkin();
            if (_login == null || _busy) return;
            var before = _api.User?.UserId;
            _api.ReloadSession();
            if (_api.User != null && _api.User.UserId != before)
            {
                // Signed in through the Builder's header meanwhile.
                _login.StopAll();
                _login.SetLoginState();
            }
            _login.OnWindowFocused();
        }

        void ApplySkin()
        {
            if (_root == null) return;
            _root.EnableInClassList("builder--dark", EditorGUIUtility.isProSkin);
            _root.EnableInClassList("builder--light", !EditorGUIUtility.isProSkin);
        }

        /// <summary>Builds the view into <paramref name="root"/> (the tab's page) for <paramref name="host"/>.</summary>
        internal void Build(VisualElement root, EditorWindow host)
        {
            _root = root;
            _host = host;
            root.Clear();
            foreach (var path in new[] { BuilderStyleSheetPath, SdkSetupWindow.ChecklistStyleSheetPath, StyleSheetPath })
            {
                var styles = AssetDatabase.LoadAssetAtPath<StyleSheet>(path);
                if (styles == null) continue;
                root.styleSheets.Remove(styles);
                root.styleSheets.Add(styles);
            }
            ApplySkin();

            var window = Element("builder", root);
            var signIn = new Button { text = "Sign in", tooltip = "Opens the SideQuest link page with your code already filled in." };
            var code = Text("Fetching code...", "builder__code");
            var signedIn = Element("builder__signed-in");
            var greeting = Text("", "alt-account", signedIn);
            var signOut = Text("Sign out", "alt-link", signedIn);
            signOut.AddToClassList("builder__sign-out");
            BuildHeader(window, signIn, code, signedIn);
            Text(W("Turn a prefab into an object for your inventory: players bring it into worlds, and can save their own copy.",
                   "Turn a humanoid prefab into your custom avatar. It goes in your account's one avatar slot, apart from your inventory: you wear it in every world that allows custom avatars, and nobody else can wear it."), "builder__intro", window);

            var scroll = new ScrollView(ScrollViewMode.Vertical) { horizontalScrollerVisibility = ScrollerVisibility.Hidden };
            scroll.AddToClassList("builder__scroll");
            window.Add(scroll);
            var content = Element("builder__content", scroll);
            BuildNotice(content);
            BuildPrefabSection(content);
            BuildUploadSection(content);
            BuildMineSection(content);

            StartSession(signIn, code, signedIn, greeting, signOut);
            _picturesWanted = false;
            SetPrefab(_prefab, false);
            RefreshAll();
            // Only runs while the window shows. Saving the prefab, or anything it uses, shows up as a new hash.
            root.schedule.Execute(Tick).Every(1000);
        }

        void BuildHeader(VisualElement window, Button signIn, Label code, VisualElement signedIn)
        {
            // The Builder window's own header signs in for every tab: this one only carries the controls this view's
            // sign-in drives, and stays hidden. The view picks the shared session up in Focus.
            var header = Element("builder__header", window);
            header.style.display = DisplayStyle.None;
            Element("builder__logo", header);
            var titles = Element("builder__titles", header);
            Text(W("Inventory", "Avatars"), "builder__title", titles);
            var version = PackageManagerUtility.currentVersion;
            Text(string.IsNullOrEmpty(version) ? "" : "Version " + version, "builder__version", titles);
            var account = Element("builder__account", header);
            signIn.AddToClassList("builder__primary-button");
            account.Add(signIn);
            account.Add(code);
            account.Add(signedIn);
            signIn.clicked += () => _login.PrepareSignIn(login =>
                Application.OpenURL(string.IsNullOrEmpty(login?.Code) ? LinkPageUrl : LinkPageUrl + "?code=" + Uri.EscapeDataString(login.Code)));
        }

        void BuildNotice(VisualElement content)
        {
            _notice = Element("objects__notice", content);
            _noticeText = Text("", "objects__notice-text", _notice);
            _noticeButton = SmallButton("", () => _noticeAction?.Invoke(), _notice);
        }

        void BuildPrefabSection(VisualElement content)
        {
            Text(W("Object", "Avatar"), "builder__section", content);
            _updating = Element("objects__notice", content);
            _updatingText = Text("", "objects__notice-text", _updating);
            SmallButton("Stop", StopUpdating, _updating);

            _prefabField = new ObjectField("Prefab") { objectType = typeof(GameObject), allowSceneObjects = false };
            _prefabField.AddToClassList("objects__field");
            _prefabField.RegisterValueChangedCallback(_ => SetPrefab(_prefabField.value as GameObject, true));
            content.Add(_prefabField);

            // The fields' own labels send the same event up, so the value is read rather than taken from it.
            _nameField = new TextField("Name") { maxLength = ObjectUploadLogic.MaxNameLength };
            _nameField.AddToClassList("objects__field");
            _nameField.RegisterValueChangedCallback(_ =>
            {
                _name = _nameField.value;
                RefreshControls();
            });
            content.Add(_nameField);

            _descriptionField = new TextField("Description") { maxLength = ObjectUploadLogic.MaxDescriptionLength, multiline = true };
            _descriptionField.AddToClassList("objects__field");
            _descriptionField.AddToClassList("objects__description");
            _descriptionField.RegisterValueChangedCallback(_ => _description = _descriptionField.value);
            content.Add(_descriptionField);
            // The slot keeps a file, with no description.
            Show(_descriptionField, !_avatars);
            _facts = Text("", "builder__value", content);
            _facts.AddToClassList("alt-muted");

            _checkSection = Element("builder__checklist", content);
            var heading = Element("checklist__heading", _checkSection);
            Text("Checklist", "checklist__title", heading);
            Element("checklist__spacer", heading);
            _checkSummary = Text("", "checklist__summary", _checkSection);
            _checkList = Element("checklist__list", _checkSection);

            _pictureSection = Element("objects__pictures", content);
            var pictureHeading = Element("checklist__heading", _pictureSection);
            Text("Pictures", "checklist__title", pictureHeading);
            Element("checklist__spacer", pictureHeading);
            _turnLeft = SmallButton("Turn left", () => TurnHero(-45f), pictureHeading);
            _turnRight = SmallButton("Turn right", () => TurnHero(45f), pictureHeading);
            _retake = SmallButton("Retake", WantPictures, pictureHeading);
            _turnLeft.tooltip = _turnRight.tooltip = W("Turns the object in the main picture.", "Turns the avatar in the main picture.");
            _pictureStrip = Element("objects__strip", _pictureSection);
            _pictureNote = Text("", "checklist__summary", _pictureSection);
        }

        void BuildUploadSection(VisualElement content)
        {
            _storageSection = Element("objects__storage", content);
            Text("Storage", "checklist__title", _storageSection);
            var bar = Element("objects__bar", _storageSection);
            _storageUsed = Element("objects__bar-used", bar);
            _storageNew = Element("objects__bar-new", bar);
            _storageText = Text("", "builder__value", _storageSection);
            _storageText.AddToClassList("alt-muted");

            var actions = Element("builder__actions", content);
            var buttons = Element("objects__build-row", actions);
            _build = new Button(OnBuildClicked) { text = "Build and upload" };
            _build.AddToClassList("builder__primary-button");
            _build.AddToClassList("objects__build");
            buttons.Add(_build);
            _cancel = SmallButton("Cancel", () =>
            {
                _cancelled = true;
                _cancel.SetEnabled(false);
            }, buttons);
            _why = Text("", "builder__value", actions);
            _why.AddToClassList("alt-muted");
            _progress = new ProgressBar { lowValue = 0f, highValue = 1f };
            _progress.AddToClassList("objects__progress");
            actions.Add(_progress);
            _result = Text("", "objects__result", actions);
            Show(_progress, false);
        }

        void BuildMineSection(VisualElement content)
        {
            _mine = Element("objects__mine", content);
            var heading = Element("checklist__heading", _mine);
            Text(W("Your inventory", "Your avatar slot"), "checklist__title", heading);
            Element("checklist__spacer", heading);
            _refresh = SmallButton("Refresh", () => RefreshAccount(), heading);
            _mineSummary = Text("", "checklist__summary", _mine);
            _mineList = Element("checklist__list", _mine);
        }

        // --------------------------------------------------------------- account

        void StartSession(Button signIn, Label code, VisualElement signedIn, Label greeting, Label signOut)
        {
            _login?.Dispose();
            if (_api != null) _api.LoggedOut -= OnLoggedOut;
            // The World Builder's own client and saved session: signing in to one signs in the other.
            _api = new SqEditorAppApi(new SqEditorAppApiConfig(isTestEnvironment ? BuilderWindow.SQ_API_CLIENT_ID_TEST : BuilderWindow.SQ_API_CLIENT_ID,
                Application.persistentDataPath, isTestEnvironment));
            _api.LoggedOut += OnLoggedOut;
            // It also looks after the World Builder's upload controls, which this window doesn't have.
            _login = new LoginManager(_api, new Toggle(), code, signIn, signedIn, greeting, new Label(), new VisualElement(), signOut);
            _login.OnLoginCompleted += () => RefreshAccount();
            _login.SetLoginState();
            if (_api.User != null) _login.RefreshUser();
            else _login.OnWindowFocused();
        }

        void OnLoggedOut()
        {
            _accountRequest++;
            _accountLoading = false;
            _account = ObjectAccount.Unknown;
            _accountError = null;
            _storage = null;
            _slot = null;
            _entries.Clear();
            RefreshAll();
        }

        async void RefreshAccount()
        {
            try
            {
                await LoadAccount();
            }
            catch (Exception e)
            {
                // Already shown: LoadAccount keeps what went wrong.
                if (!(e is SqEditorApiException)) Debug.LogException(e);
            }
        }

        /// <summary>Reads the storage and the inventory (or the avatar slot) again. Throws what went wrong, after showing it.</summary>
        async Task LoadAccount()
        {
            if (_api.User == null) return;
            if (_avatars)
            {
                await LoadSlot();
                return;
            }
            var request = ++_accountRequest;
            _accountLoading = true;
            RefreshAll();
            SqEditorInventoryStorage storage = null;
            var entries = new List<SqEditorInventoryEntry>();
            Exception error = null;
            try
            {
                storage = await Call<SqEditorInventoryStorage>((done, failed) => _api.GetInventoryStorage(done, failed));
                if (storage != null && storage.Enabled) entries = await Call<List<SqEditorInventoryEntry>>((done, failed) => _api.ListInventory(done, failed));
            }
            catch (Exception e)
            {
                error = e;
            }
            // Signed out, closed or asked again meanwhile.
            if (request != _accountRequest) return;
            _accountLoading = false;
            _account = ObjectUploadLogic.Account(storage, error);
            _accountError = error == null ? null : ObjectUploadLogic.ErrorText(error);
            if (error == null)
            {
                _storage = storage;
                _entries = entries;
            }
            else if (_account != ObjectAccount.Unknown)
            {
                _storage = null;
                _entries.Clear();
            }
            RefreshAll();
            if (error != null) throw error;
        }

        /// <summary>One API call as a task. Ends even if the call throws or never answers.</summary>
        static Task<T> Call<T>(Func<Action<T>, Action<Exception>, IEnumerator> call)
        {
            var result = new TaskCompletionSource<T>();
            // Owned by nothing: closing the window must not leave a build waiting for ever with script reloads locked.
            EditorCoroutineUtility.StartCoroutineOwnerless(Watch(call(value => result.TrySetResult(value), error => result.TrySetException(error)),
                error => result.TrySetException(error)));
            return result.Task;
        }

        static IEnumerator Watch(IEnumerator routine, Action<Exception> failed)
        {
            var stack = new Stack<IEnumerator>();
            stack.Push(routine);
            while (stack.Count > 0)
            {
                object current;
                try
                {
                    if (!stack.Peek().MoveNext())
                    {
                        stack.Pop();
                        continue;
                    }
                    current = stack.Peek().Current;
                }
                catch (Exception e)
                {
                    failed(e);
                    yield break;
                }
                if (current is IEnumerator nested) stack.Push(nested);
                else yield return current;
            }
            failed(new SqEditorApiException("SideQuest sent no answer."));
        }

        // ---------------------------------------------------------------- prefab

        internal void SetPrefab(GameObject prefab, bool chosen)
        {
            if (prefab != null) prefab = prefab.transform.root.gameObject;
            if (chosen && prefab != _prefab)
            {
                if (prefab != null && string.IsNullOrEmpty(_updatingKey)) UseDetailsFor(prefab);
                _heroYaw = ObjectView.HeroYaw;
                SetMessage("", false);
            }
            _prefab = prefab;
            _builtBytes = 0;
            // A window that has only just been opened: CreateGUI shows it.
            if (_prefabField == null) return;
            _prefabField.SetValueWithoutNotify(prefab);
            RefreshFields();
            CheckPrefab();
            ClearPictures();
            WantPictures();
        }

        void UseDetailsFor(GameObject prefab)
        {
            var uploaded = ObjectUploadLogic.FindMine(_entries, ObjectMappings.Load().KeyFor(GuidOf(prefab)));
            if (uploaded != null)
            {
                UseDetailsOf(uploaded.Object);
                return;
            }
            // What is there was typed before any prefab was picked, or belongs to the one before this.
            if (_prefab != null || string.IsNullOrWhiteSpace(_name)) _name = ObjectUploadLogic.CleanName(prefab.name);
            if (_prefab != null) _description = "";
        }

        void UseDetailsOf(SqEditorInventoryObject item)
        {
            _name = item.Name ?? "";
            _description = item.Description ?? "";
        }

        void RefreshFields()
        {
            _nameField.SetValueWithoutNotify(_name);
            _descriptionField.SetValueWithoutNotify(_description);
        }

        static string GuidOf(GameObject prefab) => AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(prefab));

        static Hash128 HashOf(GameObject prefab) => prefab == null ? default : AssetDatabase.GetAssetDependencyHash(AssetDatabase.GetAssetPath(prefab));

        static bool IsOpenAndUnsaved(GameObject prefab)
        {
            var stage = PrefabStageUtility.GetCurrentPrefabStage();
            return prefab != null && stage != null && stage.scene.isDirty && stage.assetPath == AssetDatabase.GetAssetPath(prefab);
        }

        void Tick()
        {
            if (!_busy && !EditorApplication.isCompiling && !EditorApplication.isUpdating)
            {
                if (HashOf(_prefab) != _prefabHash)
                {
                    _builtBytes = 0;
                    CheckPrefab();
                    WantPictures();
                }
                else if (IsOpenAndUnsaved(_prefab) != _prefabUnsaved)
                {
                    CheckPrefab();
                }
            }
            RefreshControls();
        }

        void CheckPrefab()
        {
            _prefabHash = HashOf(_prefab);
            _prefabUnsaved = IsOpenAndUnsaved(_prefab);
            _summary = null;
            _checks = new List<ObjectCheck>();
            if (_prefab != null)
            {
                var warnings = new List<string>();
                List<string> problems;
                if (_avatars)
                {
                    problems = BundleAvatarRules.Problems(_prefab, out var avatar, warnings);
                    _summary = avatar.AsObjectSummary();
                    problems.AddRange(ObjectUploadLogic.ScriptProblems(ValidateVisualScripting.CollectDisallowedInAvatar(_prefab)));
                }
                else
                {
                    problems = BundleObjectRules.Problems(_prefab, out _summary, warnings);
                    problems.AddRange(ObjectUploadLogic.ScriptProblems(ValidateVisualScripting.CollectDisallowedInObject(_prefab)));
                }
                _checks = ObjectUploadLogic.Checks(problems, warnings, _summary, _prefab.GetComponentsInChildren<Renderer>(true).Length > 0, _prefabUnsaved);
            }

            Show(_checkSection, _prefab != null);
            Show(_pictureSection, _prefab != null && !_avatars);
            Show(_facts, _summary != null);
            _facts.text = _summary == null ? "" : ObjectUploadLogic.FactsText(_summary);
            _checkSummary.text = ObjectUploadLogic.ChecksSummary(_checks);
            _checkList.Clear();
            Show(_checkList, _checks.Count > 0);
            for (var i = 0; i < _checks.Count; i++) _checkList.Add(CheckRow(_checks[i], i == _checks.Count - 1));
            RefreshControls();
        }

        static VisualElement CheckRow(ObjectCheck check, bool last)
        {
            var row = Element("checklist-row");
            row.AddToClassList("checklist-row--compact");
            if (last) row.AddToClassList("checklist-row--last");
            var icon = Element("checklist-row__icon", row);
            var name = check.Severity == ObjectCheckSeverity.Error ? "console.erroricon.sml" : check.Severity == ObjectCheckSeverity.Warning ? "console.warnicon.sml" : "console.infoicon.sml";
            if (EditorGUIUtility.IconContent(name).image is Texture2D image) icon.style.backgroundImage = new StyleBackground(image);
            var body = Element("checklist-row__body", row);
            var text = Text(check.Text, "objects__check", body);
            if (check.Severity == ObjectCheckSeverity.Error) text.AddToClassList("alt-negative");
            if (check.Severity == ObjectCheckSeverity.Warning) text.AddToClassList("alt-warning");
            return row;
        }

        // -------------------------------------------------------------- pictures

        void WantPictures()
        {
            // The avatar slot keeps no pictures.
            if (_avatars || _picturesWanted || _prefab == null || _busy) return;
            _picturesWanted = true;
            _pictureNote.text = "Taking pictures...";
            // Next time the window draws, so it opens, and says what it is doing, before it stops for a moment.
            _root.schedule.Execute(() =>
            {
                _picturesWanted = false;
                if (_prefab != null && !_busy) TakePictures(ObjectView.Hero(_heroYaw), ObjectView.Front, ObjectView.Side, ObjectView.Back);
            });
        }

        void TurnHero(float degrees)
        {
            if (_prefab == null || _busy) return;
            // The camera goes round the object, so it turns the other way.
            _heroYaw = Mathf.Repeat(_heroYaw - degrees, 360f);
            TakePictures(ObjectView.Hero(_heroYaw));
        }

        void TakePictures(params ObjectView[] views)
        {
            try
            {
                foreach (var picture in ObjectPhotographer.Take(_prefab, views))
                {
                    var at = _pictures.FindIndex(old => old.Name == picture.Name);
                    if (at < 0)
                    {
                        _pictures.Add(picture);
                        continue;
                    }
                    _pictures[at].Dispose();
                    _pictures[at] = picture;
                }
                _pictureNote.text = _pictures.Any(picture => picture.Blank) ? "The object doesn't show in every picture. Those that are empty are left out, unless they all are." : "";
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                _pictureNote.text = "The pictures couldn't be taken: " + e.Message;
            }
            Show(_pictureNote, _pictureNote.text.Length > 0);
            ShowPictures();
            RefreshControls();
        }

        void ShowPictures()
        {
            _pictureStrip.Clear();
            foreach (var picture in _pictures)
            {
                var item = Element("objects__picture", _pictureStrip);
                var image = new Image { image = picture.Texture, scaleMode = ScaleMode.ScaleToFit };
                image.AddToClassList("objects__picture-image");
                item.Add(image);
                Text(picture.Name, "objects__picture-name", item);
            }
        }

        void ClearPictures()
        {
            foreach (var picture in _pictures) picture.Dispose();
            _pictures.Clear();
            _pictureStrip?.Clear();
        }

        // ------------------------------------------------------- build and upload

        /// <summary>Why the button does nothing; null when it works.</summary>
        string WhyNot()
        {
            if (_busy) return "";
            if (EditorApplication.isPlayingOrWillChangePlaymode) return "Stop Play mode to build.";
            if (EditorApplication.isCompiling) return "Waiting for scripts to finish compiling...";
            if (_api?.User == null) return "Sign in to build and upload.";
            if (_account != ObjectAccount.Ready) return _accountLoading ? W("Checking your inventory...", "Checking your avatar slot...") : "";
            if (_prefab == null) return "Pick a prefab.";
            if (string.IsNullOrWhiteSpace(_name)) return "Give it a name.";
            if (ObjectUploadLogic.Blocks(_checks)) return "Fix the problems on the checklist first.";
            if (_pictures.Count == 0 && !_avatars) return "Its pictures haven't been taken yet.";
            return null;
        }

        async void OnBuildClicked()
        {
            if (WhyNot() != null) return;
            _busy = true;
            _building = true;
            _cancelled = false;
            _builtBytes = 0;
            SetMessage("", false);
            RefreshAll();
            // Building switches the platform, and the script reload that follows would end this halfway.
            EditorApplication.LockReloadAssemblies();
            try
            {
                await BuildAndUpload();
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                SetMessage("It went wrong: " + e.Message, true);
            }
            finally
            {
                EditorUtility.ClearProgressBar();
                EditorApplication.UnlockReloadAssemblies();
                _busy = false;
                _building = false;
                Show(_progress, false);
                RefreshAll();
            }
            if (Alive) RefreshAccount();
        }

        async Task BuildAndUpload()
        {
            var missing = ObjectBundleBuilder.MissingBuildSupport();
            if (missing != null)
            {
                SetMessage(missing, true);
                return;
            }
            // Again: it may have changed since it was last looked at.
            CheckPrefab();
            if (ObjectUploadLogic.Blocks(_checks))
            {
                SetMessage("Fix the problems on the checklist first.", true);
                return;
            }
            var guid = GuidOf(_prefab);
            var upload = new ObjectUpload
            {
                Name = ObjectUploadLogic.CleanName(_name),
                Description = _description,
                Pictures = PicturesToSend(),
                Stats = ObjectUploadLogic.StatsFor(_summary, Application.unityVersion, PackageManagerUtility.currentVersion),
            };
            var updating = _updatingKey;

            ShowProgress("Building for Windows and Quest", 0f);
            // A moment for the window to show it: Unity stops while it builds.
            await Task.Delay(50);
            using (var built = await ObjectBundleBuilder.Build(_prefab, upload.Name))
            {
                if (built.Error != null)
                {
                    SetMessage(built.Error, true);
                    return;
                }
                _builtBytes = built.Bytes;
                if (Cancelled()) return;
                if (_avatars)
                {
                    await UploadToSlot(upload.Name, built.FilePath);
                    return;
                }

                // Read again now: something may have been added or removed while it built.
                ShowProgress("Checking your storage", 0f);
                try
                {
                    await LoadAccount();
                }
                catch (Exception)
                {
                    // What it came to is in _account and _accountError.
                }
                if (_account != ObjectAccount.Ready || _storage == null || _accountError != null)
                {
                    SetMessage(_accountError ?? "Your inventory couldn't be read. Try again.", true);
                    return;
                }
                if (Cancelled()) return;

                var existing = ObjectUploadLogic.FindMine(_entries, string.IsNullOrEmpty(updating) ? ObjectMappings.Load().KeyFor(guid) : updating);
                var plan = ObjectUploadLogic.Plan(upload.Name, built.Bytes, _storage, existing);
                if (plan.Refusal != null)
                {
                    SetMessage(plan.Refusal, true);
                    return;
                }
                if (plan.Question != null)
                {
                    var replace = AskReplace(upload.Name, plan);
                    if (replace == null)
                    {
                        SetMessage(ObjectUploadLogic.ErrorText(new OperationCanceledException()), false);
                        return;
                    }
                    if (replace == true) upload.ReplacesObjectKey = existing.Object.ObjectKey;
                }

                upload.Bundle = File.ReadAllBytes(built.FilePath);
            }

            string failure = null;
            var created = await Call<SqEditorInventoryObject>((done, failed) => ObjectUploader.Run(_api, upload, () => _cancelled, ShowProgress, done, why =>
            {
                failure = why;
                done(null);
            }));
            if (created == null)
            {
                SetMessage(failure, true);
                return;
            }
            _updatingKey = "";
            SetMessage($"Uploaded \"{created.Name}\" ({ObjectUploadLogic.FormatBytes(created.SizeBytes)}). It is in your inventory.", false);
            try
            {
                ObjectMappings.Load().Set(guid, created.ObjectKey);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Debug.LogWarning($"[Creator SDK] Couldn't note this upload in {ObjectMappings.DefaultPath}, so uploading the prefab again won't offer to replace it ({e.Message}).");
            }
        }

        List<byte[]> PicturesToSend()
        {
            var showing = _pictures.Where(picture => !picture.Blank).ToList();
            return (showing.Count > 0 ? showing : _pictures.Take(1)).Take(ObjectUploadLogic.MaxPictures).Select(picture => picture.Png).ToList();
        }

        bool Cancelled()
        {
            if (_cancelled) SetMessage(_avatars ? ObjectUploadLogic.SlotErrorText(new OperationCanceledException()) : ObjectUploadLogic.ErrorText(new OperationCanceledException()), false);
            return _cancelled;
        }

        /// <summary>True to replace, false to keep both, null to stop.</summary>
        static bool? AskReplace(string name, ObjectUploadPlan plan)
        {
            var title = "Upload \"" + name + "\"";
            if (plan.CanReplace && plan.CanKeepBoth)
            {
                var answer = EditorUtility.DisplayDialogComplex(title, plan.Question, "Replace mine", "Cancel", "Keep both");
                return answer == 0 ? true : answer == 2 ? false : (bool?)null;
            }
            var go = EditorUtility.DisplayDialog(title, plan.Question, plan.CanReplace ? "Replace mine" : "Keep both", "Cancel");
            return go ? plan.CanReplace : (bool?)null;
        }

        void ShowProgress(string title, float part)
        {
            Show(_progress, true);
            _progress.title = title;
            _progress.value = Mathf.Clamp01(part);
        }

        void SetMessage(string message, bool isError)
        {
            _message = message ?? "";
            _messageIsError = isError;
            if (_message.Length > 0)
            {
                if (isError) Debug.LogWarning("[Creator SDK] " + _message);
                else Debug.Log("[Creator SDK] " + _message);
            }
            RefreshMessage();
        }

        // ------------------------------------------------------------- inventory

        void StartUpdating(SqEditorInventoryEntry entry)
        {
            _updatingKey = entry.Object.ObjectKey;
            UseDetailsOf(entry.Object);
            var path = AssetDatabase.GUIDToAssetPath(ObjectMappings.Load().PrefabFor(_updatingKey) ?? "");
            var prefab = string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadAssetAtPath<GameObject>(path);
            // Without one, the prefab already picked stays: the creator says which it is.
            SetMessage("", false);
            SetPrefab(prefab != null ? prefab : _prefab, false);
            RefreshAll();
            _root.Q<ScrollView>().scrollOffset = Vector2.zero;
        }

        void StopUpdating()
        {
            _updatingKey = "";
            RefreshAll();
        }

        async void Remove(SqEditorInventoryEntry entry)
        {
            if (_busy) return;
            var name = entry.Object.Name;
            if (!EditorUtility.DisplayDialog((entry.IsMine ? "Delete \"" : "Remove \"") + name + "\"?",
                    entry.IsMine ? "It leaves your inventory. Anyone who saved it keeps it." : "Your copy leaves your inventory. It stays with whoever made it.",
                    entry.IsMine ? "Delete" : "Remove", "Cancel"))
                return;
            _busy = true;
            RefreshAll();
            try
            {
                await Call<bool>((done, failed) => _api.RemoveInventoryObject(entry.Object.ObjectKey, () => done(true), failed));
                if (_updatingKey == entry.Object.ObjectKey) _updatingKey = "";
                SetMessage((entry.IsMine ? "Deleted \"" : "Removed \"") + name + "\".", false);
            }
            catch (Exception e)
            {
                SetMessage(ObjectUploadLogic.ErrorText(e), true);
            }
            finally
            {
                _busy = false;
            }
            if (Alive) RefreshAccount();
        }

        VisualElement EntryRow(SqEditorInventoryEntry entry, bool last)
        {
            var item = entry.Object;
            var row = Element("checklist-row");
            row.AddToClassList("objects__entry");
            if (last) row.AddToClassList("checklist-row--last");
            var image = new Image { scaleMode = ScaleMode.ScaleToFit };
            image.AddToClassList("objects__thumbnail");
            row.Add(image);
            var picture = item.Images?.FirstOrDefault();
            if (!string.IsNullOrEmpty(picture))
            {
                image.userData = picture;
                if (_thumbnails.TryGetValue(picture, out var texture)) image.image = texture;
                else _thumbnailQueue.Enqueue(picture);
            }

            var body = Element("checklist-row__body", row);
            Text(item.Name, "checklist-row__title", body).tooltip = item.Description;
            var facts = ObjectUploadLogic.FormatBytes(item.SizeBytes);
            if (item.CreatedAt is DateTimeOffset date) facts += ", uploaded " + ObjectUploadLogic.FormatDate(date);
            Text(facts, "checklist-row__details", body);
            var whose = entry.IsMine ? "Made by you" : "Saved" + (string.IsNullOrEmpty(item.Creator?.Name) ? " copy" : " from " + item.Creator.Name);
            var owner = Text(item.IsBlocked ? whose + ". Taken down: nobody can use it." : whose, "checklist-row__details", body);
            if (item.IsBlocked) owner.AddToClassList("alt-negative");

            var actions = Element("checklist-row__actions", row);
            if (entry.IsMine) RowButton("Update", "Build a new version of it from a prefab.", () => StartUpdating(entry), actions);
            RowButton(entry.IsMine ? "Delete" : "Remove", null, () => Remove(entry), actions);
            return row;
        }

        void LoadThumbnails()
        {
            while (_thumbnailsLoading < ThumbnailsAtOnce && _thumbnailQueue.Count > 0)
            {
                var url = _thumbnailQueue.Dequeue();
                if (_thumbnails.ContainsKey(url)) continue;
                // Claimed, so it is asked for once.
                _thumbnails[url] = null;
                _thumbnailsLoading++;
                var request = UnityWebRequestTexture.GetTexture(Thumbnail(url), true);
                request.SendWebRequest().completed += _ =>
                {
                    _thumbnailsLoading--;
                    var texture = request.result == UnityWebRequest.Result.Success ? DownloadHandlerTexture.GetContent(request) : null;
                    request.Dispose();
                    if (!Alive || !_thumbnails.ContainsKey(url))
                    {
                        if (texture != null) UnityEngine.Object.DestroyImmediate(texture);
                        return;
                    }
                    if (texture != null) texture.hideFlags = HideFlags.HideAndDontSave;
                    _thumbnails[url] = texture;
                    foreach (var image in _mineList.Query<Image>().Where(image => url.Equals(image.userData)).ToList()) image.image = texture;
                    LoadThumbnails();
                };
            }
        }

        static string Thumbnail(string url)
        {
            url = Get.Decodable(url);
            return url.Contains("?") ? url : url + "?size=" + ThumbnailSize;
        }

        // --------------------------------------------------------------- showing

        void RefreshAll()
        {
            if (_notice == null) return;
            RefreshNotice();
            RefreshStorage();
            RefreshMine();
            RefreshControls();
            RefreshMessage();
        }

        void RefreshNotice()
        {
            string text = null, button = null;
            _noticeAction = null;
            if (_api?.User == null)
            {
                text = W("Sign in with your SideQuest account, at the top of this window, to upload objects and see your inventory.",
                         "Sign in with your SideQuest account, at the top of this window, to upload your custom avatar.");
            }
            else if (_accountLoading)
            {
                if (_avatars ? _slot == null : _storage == null) text = W("Checking your inventory...", "Checking your avatar slot...");
            }
            else if (_account == ObjectAccount.NotAvailable)
            {
                text = !_avatars ? "Inventories aren't available for your account yet. You can still check and photograph a prefab here."
                    : _slot != null && _slot.Level < _slot.MinLevel
                        ? $"Custom avatars unlock at level {_slot.MinLevel}; you are level {_slot.Level}. You can still check an avatar here."
                        : "Custom avatars aren't available for your account yet. You can still check an avatar here.";
                button = "Check again";
                _noticeAction = RefreshAccount;
            }
            else if (_account == ObjectAccount.SignInAgain)
            {
                text = W("Your sign-in is from before inventories. Sign out, then sign in again.", "Your sign-in is from before custom avatars. Sign out, then sign in again.");
                button = "Sign out";
                _noticeAction = () => _api.Logout();
            }
            else if (_account == ObjectAccount.Unknown && _accountError != null)
            {
                text = _accountError;
                button = "Try again";
                _noticeAction = RefreshAccount;
            }
            Show(_notice, text != null);
            _noticeText.text = text ?? "";
            Show(_noticeButton, button != null);
            _noticeButton.text = button ?? "";

            var updating = ObjectUploadLogic.FindMine(_entries, _updatingKey);
            Show(_updating, updating != null);
            _updatingText.text = updating == null ? ""
                : $"Updating \"{updating.Object.Name}\" ({ObjectUploadLogic.FormatBytes(updating.Object.SizeBytes)}). Pick its prefab, then build and upload.";
        }

        void RefreshStorage()
        {
            Show(_storageSection, _storage != null);
            if (_storage == null) return;
            var used = ObjectUploadLogic.StorageFraction(_storage);
            var withNew = ObjectUploadLogic.StorageFraction(_storage, _builtBytes);
            _storageUsed.style.width = Length.Percent(used * 100f);
            _storageNew.style.width = Length.Percent((withNew - used) * 100f);
            _storageUsed.EnableInClassList("objects__bar-used--full", _storage.UsedBytes > _storage.LimitBytes);
            _storageText.text = ObjectUploadLogic.StorageText(_storage) +
                                (_builtBytes > 0 ? $" This {W("object", "avatar")} came to {ObjectUploadLogic.FormatBytes(_builtBytes)}." : "");
        }

        void RefreshMine()
        {
            Show(_mine, _api?.User != null && _account == ObjectAccount.Ready);
            if (_avatars)
            {
                RefreshSlot();
                return;
            }
            _mineSummary.text = _entries.Count == 0 ? "Nothing in it yet."
                : $"{_entries.Count} {(_entries.Count == 1 ? "object" : "objects")}. An update is a new object: everyone who saved the old one keeps it.";
            _mineList.Clear();
            _thumbnailQueue.Clear();
            Show(_mineList, _entries.Count > 0);
            for (var i = 0; i < _entries.Count; i++) _mineList.Add(EntryRow(_entries[i], i == _entries.Count - 1));
            LoadThumbnails();
        }

        void RefreshControls()
        {
            if (_build == null) return;
            var why = WhyNot();
            _build.SetEnabled(why == null);
            _why.text = why ?? "";
            Show(_why, !string.IsNullOrEmpty(why));
            Show(_cancel, _building);
            _cancel.SetEnabled(!_cancelled);
            foreach (var element in new VisualElement[] { _prefabField, _nameField, _descriptionField, _turnLeft, _turnRight, _retake, _refresh, _mineList, _updating, _notice })
                element.SetEnabled(!_busy);
        }

        void RefreshMessage()
        {
            if (_result == null) return;
            _result.text = _message;
            Show(_result, _message.Length > 0);
            _result.EnableInClassList("alt-negative", _messageIsError);
        }

        static void Show(VisualElement element, bool show) => element.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;

        static VisualElement Element(string className, VisualElement parent = null)
        {
            var element = new VisualElement();
            element.AddToClassList(className);
            parent?.Add(element);
            return element;
        }

        static Label Text(string text, string className, VisualElement parent = null)
        {
            var label = new Label(text);
            label.AddToClassList(className);
            parent?.Add(label);
            return label;
        }

        static Button SmallButton(string text, Action clicked, VisualElement parent)
        {
            var button = new Button(clicked) { text = text };
            button.AddToClassList("builder__small-button");
            button.AddToClassList("objects__small-button");
            parent.Add(button);
            return button;
        }

        static void RowButton(string text, string tooltip, Action clicked, VisualElement parent)
        {
            var button = new Button(clicked) { text = text, tooltip = tooltip };
            button.AddToClassList("checklist-row__action");
            parent.Add(button);
        }
    }
}
