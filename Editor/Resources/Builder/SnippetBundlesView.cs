using System;
using System.IO;
using System.Text.RegularExpressions;
using BS.SDKEditor.Objects;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace BS.SDKEditor
{
    /// <summary>
    /// The Builder's Snippet bundles tab: builds one prefab into one encrypted bundle (.bee, Windows and Android in one file)
    /// with the Inventory tab's Basis build, into SnippetBundles/ beside Assets. A snippet whose asset address ends in .bee
    /// loads it (BSAssetBundle.IsEncryptedKitUrl); the creator hosts the file. The Builder window keeps this serialized, so
    /// the picked prefab survives the script reload a build ends with.
    /// </summary>
    [Serializable]
    public sealed class SnippetBundlesView
    {
        internal const string FolderName = "SnippetBundles";
        internal const string Extension = ".bee";

        [SerializeField] GameObject _prefab;
        [SerializeField] string _message = "";
        [SerializeField] bool _messageIsError;

        [NonSerialized] ObjectField _prefabField;
        [NonSerialized] Button _build;
        [NonSerialized] Label _file, _result;

        /// <summary>A snippet bundle is building: nothing else may start one.</summary>
        internal static bool Building { get; private set; }

        internal static string Folder => Path.Combine(Path.GetDirectoryName(Application.dataPath), FolderName);

        /// <summary>The bundle's file name: the prefab's name and the start of its GUID, lower case. The same on every build.</summary>
        internal static string FileName(string prefabPath)
        {
            var name = Regex.Replace(Path.GetFileNameWithoutExtension(prefabPath).ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-');
            var guid = AssetDatabase.AssetPathToGUID(prefabPath);
            return $"{(name.Length == 0 ? "snippet" : name)}-{guid.Substring(0, Math.Min(8, guid.Length))}{Extension}";
        }

        internal static string LocalFile(string prefabPath) => Path.Combine(Folder, FileName(prefabPath));

        internal void Build(VisualElement root)
        {
            root.Clear();
            var scroll = new ScrollView(ScrollViewMode.Vertical) { horizontalScrollerVisibility = ScrollerVisibility.Hidden };
            scroll.AddToClassList("builder__scroll");
            root.Add(scroll);
            var content = new VisualElement();
            content.AddToClassList("builder__content");
            scroll.Add(content);

            Text("Build a prefab into an encrypted bundle for a snippet: one .bee file for Windows and Quest. Host it, and put its address in the snippet's asset.", "builder__intro", content);

            Text("Prefab", "builder__section", content);
            _prefabField = new ObjectField { objectType = typeof(GameObject), allowSceneObjects = false, value = _prefab };
            _prefabField.RegisterValueChangedCallback(e => SetPrefab(e.newValue as GameObject));
            content.Add(_prefabField);
            _file = Text("", "builder__value", content);
            _file.AddToClassList("alt-muted");

            var row = new VisualElement();
            row.AddToClassList("builder__button-row");
            content.Add(row);
            _build = new Button(BuildBundle) { text = "Build", tooltip = "Builds the prefab for Windows and Quest into one .bee file. Unity switches to Android and back while it builds." };
            _build.AddToClassList("builder__primary-button");
            row.Add(_build);
            row.Add(new Button(ShowFolder) { text = "Show folder", tooltip = "Opens the " + FolderName + " folder beside Assets." });

            _result = Text("", "builder__value", content);
            Refresh();
        }

        internal void SetPrefab(GameObject prefab)
        {
            if (prefab != null && !EditorUtility.IsPersistent(prefab)) prefab = null;
            _prefab = prefab != null ? prefab.transform.root.gameObject : null;
            _prefabField?.SetValueWithoutNotify(_prefab);
            _message = "";
            Refresh();
        }

        void Refresh()
        {
            if (_build == null) return;
            var path = _prefab != null ? AssetDatabase.GetAssetPath(_prefab) : null;
            _file.text = string.IsNullOrEmpty(path)
                ? "Pick a prefab from the Project window."
                : File.Exists(LocalFile(path))
                    ? $"Built: {FolderName}/{FileName(path)} ({ObjectUploadLogic.FormatBytes(new FileInfo(LocalFile(path)).Length)}). Building again replaces it."
                    : $"Builds to {FolderName}/{FileName(path)}.";
            _build.SetEnabled(!string.IsNullOrEmpty(path) && !Building && !ObjectBundleBuilder.Running);
            _result.text = _message ?? "";
            _result.EnableInClassList("alt-negative", _messageIsError);
        }

        static void ShowFolder()
        {
            Directory.CreateDirectory(Folder);
            EditorUtility.RevealInFinder(Folder + "/");
        }

        async void BuildBundle()
        {
            var prefab = _prefab;
            var path = prefab != null ? AssetDatabase.GetAssetPath(prefab) : null;
            string problem =
                string.IsNullOrEmpty(path) ? "Pick a prefab first." :
                Building || ObjectBundleBuilder.Running ? "Another inventory object or snippet bundle is building. Wait for it to finish." :
                EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling ? "Leave Play mode and let scripts finish compiling first." :
                ObjectBundleBuilder.MissingBuildSupport();
            if (problem != null)
            {
                Show(problem, true);
                return;
            }

            Building = true;
            Show($"Building {prefab.name} for Windows and Quest…", false);
            // Basis switches platforms, which schedules a script reload; this code has to outlive it.
            EditorApplication.LockReloadAssemblies();
            try
            {
                // The build reads the prefab from disk.
                AssetDatabase.SaveAssetIfDirty(prefab);
                using (var result = await ObjectBundleBuilder.Build(prefab, prefab.name))
                {
                    if (result.Error != null)
                    {
                        Show(prefab.name + ": " + result.Error, true);
                        return;
                    }
                    Directory.CreateDirectory(Folder);
                    var to = LocalFile(path);
                    File.Copy(result.FilePath, to, true);
                    Show($"Built {FolderName}/{Path.GetFileName(to)} ({ObjectUploadLogic.FormatBytes(new FileInfo(to).Length)}). {(result.Note != null ? result.Note + " " : "")}Host it, and put its https address in the snippet's asset.", false);
                }
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                Show(prefab.name + ": " + e.Message, true);
            }
            finally
            {
                Building = false;
                EditorApplication.UnlockReloadAssemblies();
                Refresh();
            }
        }

        void Show(string message, bool error)
        {
            _message = message;
            _messageIsError = error;
            if (error) Debug.LogWarning("[Snippet bundles] " + message);
            Refresh();
        }

        static Label Text(string text, string className, VisualElement parent)
        {
            var label = new Label(text);
            label.AddToClassList(className);
            parent.Add(label);
            return label;
        }
    }
}
