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
    /// The Builder's Inventory tab: checks, photographs, builds and uploads an object players can keep in their inventory, from
    /// up to three prefabs, its Safe, Balanced and Full Trust versions (ObjectsView.Slots.cs), and lists the creator's
    /// inventory. What it decides is in <see cref="ObjectUploadLogic"/>. The Avatars tab is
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

        // Kept through script reloads, which a build ends with. The slots are in ObjectsView.Slots.cs.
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

        /// <summary>Every slot's checks together: any error stops the build.</summary>
        List<ObjectCheck> _checks = new List<ObjectCheck>();
        /// <summary>The owner's version's numbers, and whether any version has scripts: what the upload says about it.</summary>
        BundleObjectRules.Summary _summary;
        readonly List<ObjectPicture> _pictures = new List<ObjectPicture>();
        bool _picturesWanted;
        long _builtBytes;

        bool _busy;
        bool _building;
        bool _cancelled;

        readonly Dictionary<string, Texture2D> _thumbnails = new Dictionary<string, Texture2D>();
        readonly Queue<string> _thumbnailQueue = new Queue<string>();
        int _thumbnailsLoading;

        VisualElement _notice, _updating, _checkSection, _pictureSection, _pictureStrip, _storageUsed, _storageNew, _storageSection, _mine, _mineList;
        Label _noticeText, _updatingText, _checkSummary, _pictureNote, _storageText, _why, _result, _mineSummary;
        Button _noticeButton, _build, _cancel, _turnLeft, _turnRight, _retake, _refresh;
        TextField _nameField, _descriptionField, _linkTagField;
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
            Undo.undoRedoPerformed -= OnUndoRedo;
            Undo.undoRedoPerformed += OnUndoRedo;
        }

        internal void Disable()
        {
            EditorApplication.playModeStateChanged -= OnPlayModeChanged;
            Undo.undoRedoPerformed -= OnUndoRedo;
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
            // What the tab is for is the Builder's line above the tabs (BuilderWindow.TabIntro).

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
            _picturedKey = null;
            ReadSetup();
            ShowSlots();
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
            // Avatars have no name or description to give: their one heading is the versions' ("Avatar versions").
            if (!_avatars) Text("Object", "builder__section", content);
            _updating = Element("objects__notice", content);
            _updatingText = Text("", "objects__notice-text", _updating);
            SmallButton("Stop", StopUpdating, _updating);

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

            // Kept in the setup with the slots, so an update keeps it; saved when the field is left.
            _linkTagField = new TextField("Link tag") { maxLength = ContentLinks.MaxTagLength, isDelayed = true };
            _linkTagField.AddToClassList("objects__field");
            _linkTagField.tooltip = "Optional. Your objects with the same link tag can find each other in their scripts when you spawn them " +
                                    "(Find Linked Objects), and read where they are and their synced values. Letters, digits, '_' and '-'.";
            _linkTagField.RegisterValueChangedCallback(_ =>
            {
                var tag = (_linkTagField.value ?? "").Trim();
                if (tag == (_linkTag ?? "")) return;
                _linkTag = tag;
                Save("Change link tag");
                RefreshControls();
            });
            content.Add(_linkTagField);
            // The slot holds one file, which each upload replaces: no name or description to give (the file is named after the prefab).
            Show(_nameField, !_avatars);
            Show(_descriptionField, !_avatars);
            Show(_linkTagField, !_avatars);

            BuildSlots(content);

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
            Show(_pictureSection, false);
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

        /// <summary>
        /// The name and description of what <paramref name="prefab"/>, now the first slot's, was uploaded as; else its own name,
        /// unless the creator typed one before any prefab was picked. <paramref name="before"/> is the first slot's prefab before.
        /// </summary>
        void UseDetailsFor(GameObject prefab, GameObject before)
        {
            var uploaded = ObjectUploadLogic.FindMine(_entries, MappedKey());
            if (uploaded != null)
            {
                UseDetailsOf(uploaded.Object);
                return;
            }
            // What is there was typed before any prefab was picked, or belongs to the one before this.
            if (before != null || string.IsNullOrWhiteSpace(_name)) _name = ObjectUploadLogic.CleanName(prefab.name);
            if (before != null) _description = "";
        }

        /// <summary>What the avatar's file is called in the slot: the first slot's prefab, so the slot shows which avatar it holds.</summary>
        string AvatarFileName()
        {
            var name = ObjectUploadLogic.CleanName(Prefab != null ? Prefab.name : "");
            return name.Length > 0 ? name : "Custom avatar";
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
            _linkTagField.SetValueWithoutNotify(LinkTag);
        }

        static string GuidOf(GameObject prefab) => AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(prefab));

        static Hash128 HashOf(GameObject prefab) => prefab == null ? default : AssetDatabase.GetAssetDependencyHash(AssetDatabase.GetAssetPath(prefab));

        static bool IsOpenAndUnsaved(GameObject prefab)
        {
            var stage = PrefabStageUtility.GetCurrentPrefabStage();
            return prefab != null && stage != null && stage.scene.isDirty && stage.assetPath == AssetDatabase.GetAssetPath(prefab);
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
            if (_avatars || _picturesWanted || OwnersPrefab == null || _busy) return;
            _picturesWanted = true;
            _pictureNote.text = "Taking pictures...";
            // Next time the window draws, so it opens, and says what it is doing, before it stops for a moment.
            _root.schedule.Execute(() =>
            {
                _picturesWanted = false;
                if (OwnersPrefab != null && !_busy) TakePictures(ObjectView.Hero(_heroYaw), ObjectView.Front, ObjectView.Side, ObjectView.Back);
            });
        }

        void TurnHero(float degrees)
        {
            if (OwnersPrefab == null || _busy) return;
            // The camera goes round the object, so it turns the other way.
            _heroYaw = Mathf.Repeat(_heroYaw - degrees, 360f);
            TakePictures(ObjectView.Hero(_heroYaw));
        }

        void TakePictures(params ObjectView[] views)
        {
            try
            {
                foreach (var picture in ObjectPhotographer.Take(OwnersPrefab, views))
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
            if (Prefab == null) return "Put a prefab in at least one of the three slots.";
            if (!_avatars && string.IsNullOrWhiteSpace(_name)) return "Give it a name.";
            if (LinkTag.Length > 0 && !ContentLinks.IsValidTag(LinkTag)) return ObjectBundleBuilder.LinkTagRule;
            if (ObjectUploadLogic.Blocks(_checks)) return "Fix the problems on the checklist first.";
            if (ObjectUploadLogic.Unpicked(_shaders, _picks) > 0) return "Pick a built-in shader for each of the Safe version's shaders.";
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
            // Again: it may have changed since it was last looked at, the Safe version's shaders too.
            if (ReadSetup()) ShowSlotFields();
            CheckSlots();
            if (ObjectUploadLogic.Blocks(_checks))
            {
                SetMessage("Fix the problems on the checklist first.", true);
                return;
            }
            if (ObjectUploadLogic.Unpicked(_shaders, _picks) > 0)
            {
                SetMessage("Pick a built-in shader for each of the Safe version's shaders first.", true);
                return;
            }
            var guid = GuidOf(Prefab);
            var upload = new ObjectUpload
            {
                Name = _avatars ? AvatarFileName() : ObjectUploadLogic.CleanName(_name),
                Description = _description,
                Pictures = PicturesToSend(),
                Stats = ObjectUploadLogic.StatsFor(_summary, Application.unityVersion, PackageManagerUtility.currentVersion),
            };
            var updating = _updatingKey;

            ShowProgress("Building for Windows and Quest", 0f);
            // A moment for the window to show it: Unity stops while it builds.
            await Task.Delay(50);
            using (var built = await ObjectBundleBuilder.Build(_safe, _balanced, _fullTrust, ObjectUploadLogic.PicksToBuild(_shaders, _picks), upload.Name, FitsToBuild(), _avatars, LinkTag))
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

                var existing = ObjectUploadLogic.FindMine(_entries, string.IsNullOrEmpty(updating) ? MappedKey() : updating);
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
            // Without one, the slots already filled stay: the creator says which it is.
            SetMessage("", false);
            if (prefab != null) SetPrefab(prefab, false);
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
            foreach (var element in new VisualElement[] { _nameField, _descriptionField, _linkTagField, _turnLeft, _turnRight, _retake, _refresh, _mineList, _updating, _notice, _shaderList })
                element.SetEnabled(!_busy);
            foreach (var slot in _slotViews) slot.Field.SetEnabled(!_busy);
            RefreshFitButtons();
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
