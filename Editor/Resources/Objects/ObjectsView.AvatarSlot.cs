using System;
using System.IO;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace BS.SDKEditor.Objects
{
    /// <summary>
    /// The Avatars tab's side of the view: the account's one custom avatar slot. It is not part of the inventory and takes no
    /// inventory storage. Building and uploading puts the new avatar in the slot; SideQuest deletes the file it replaces.
    /// </summary>
    public sealed partial class ObjectsView
    {
        SqEditorCustomAvatarSlot _slot;

        /// <summary>Reads the slot again. Throws what went wrong, after showing it.</summary>
        async Task LoadSlot()
        {
            var request = ++_accountRequest;
            _accountLoading = true;
            RefreshAll();
            SqEditorCustomAvatarSlot slot = null;
            Exception error = null;
            try
            {
                slot = await Call<SqEditorCustomAvatarSlot>((done, failed) => _api.GetCustomAvatarSlot(done, failed));
            }
            catch (Exception e)
            {
                error = e;
            }
            // Signed out, closed or asked again meanwhile.
            if (request != _accountRequest) return;
            _accountLoading = false;
            // The same reading of an error as for the inventory: 403 with no reason is a sign-in from before the permission.
            _account = error != null ? ObjectUploadLogic.Account(null, error) : slot != null && slot.Enabled ? ObjectAccount.Ready : ObjectAccount.NotAvailable;
            _accountError = error == null ? null : ObjectUploadLogic.SlotErrorText(error);
            if (error == null) _slot = slot;
            else if (_account != ObjectAccount.Unknown) _slot = null;
            RefreshAll();
            if (error != null) throw error;
        }

        void RefreshSlot()
        {
            // Shown whenever it was read: one that may no longer be filled can still be seen and emptied.
            Show(_mine, _api?.User != null && _slot != null);
            var avatar = _slot?.CustomAvatar;
            _mineSummary.text = avatar == null
                ? "Empty. Build and upload an avatar to fill it."
                : _slot.Enabled ? "One avatar at a time: uploading another replaces it. Wear it from Me > Avatar in the app."
                : "Custom avatars aren't available for your account now, so it isn't worn. You can still remove it.";
            _mineList.Clear();
            _thumbnailQueue.Clear();
            Show(_mineList, avatar != null);
            if (avatar != null) _mineList.Add(SlotRow(avatar));
        }

        VisualElement SlotRow(SqEditorCustomAvatar avatar)
        {
            var row = Element("checklist-row");
            row.AddToClassList("objects__entry");
            row.AddToClassList("checklist-row--last");
            var body = Element("checklist-row__body", row);
            Text(string.IsNullOrEmpty(avatar.Name) ? "Your custom avatar" : WithoutBee(avatar.Name), "checklist-row__title", body);
            var facts = avatar.LastModified is DateTimeOffset date ? "Uploaded " + ObjectUploadLogic.FormatDate(date) : "In your slot";
            if (!string.Equals(avatar.Type, "bee", StringComparison.OrdinalIgnoreCase))
                facts += ". It wasn't built here, so the app can't wear it: upload one from this tab";
            Text(facts + ".", "checklist-row__details", body);
            var actions = Element("checklist-row__actions", row);
            RowButton("Remove", "Empties your avatar slot. SideQuest deletes the file.", ClearSlot, actions);
            return row;
        }

        /// <summary>Uploads the built file and puts it in the slot, replacing (after asking) what is there.</summary>
        async Task UploadToSlot(string name, string filePath)
        {
            // Read again now: it may have been filled or emptied elsewhere meanwhile.
            ShowProgress("Checking your avatar slot", 0f);
            try
            {
                await LoadSlot();
            }
            catch (Exception)
            {
                // What it came to is in _account and _accountError.
            }
            if (_accountError != null || _slot == null)
            {
                SetMessage(_accountError ?? "Your avatar slot couldn't be read. Try again.", true);
                return;
            }
            if (_account != ObjectAccount.Ready)
            {
                SetMessage(_slot.Level < _slot.MinLevel ? $"Custom avatars unlock at level {_slot.MinLevel}." : "Custom avatars aren't available for your account yet.", true);
                return;
            }
            var bytes = new FileInfo(filePath).Length;
            var most = _slot.MaxBytes > 0 ? Math.Min(_slot.MaxBytes, ObjectUploadLogic.DefaultMaxObjectBytes) : ObjectUploadLogic.DefaultMaxObjectBytes;
            if (bytes > most)
            {
                // The file holds every version: what they share is stored once.
                SetMessage($"It came to {ObjectUploadLogic.FormatBytes(bytes)}, all its versions for Windows and Quest together; a custom avatar may be at most {ObjectUploadLogic.FormatBytes(most)}. Share meshes and textures between its versions to make it smaller. Your avatar slot is as it was.", true);
                return;
            }
            if (Cancelled()) return;
            if (_slot.CustomAvatar != null && !EditorUtility.DisplayDialog("Upload \"" + name + "\"",
                    "Your avatar slot holds one avatar. This one replaces the avatar in it, and SideQuest deletes the old one.", "Replace it", "Cancel"))
            {
                SetMessage(ObjectUploadLogic.SlotErrorText(new OperationCanceledException()), false);
                return;
            }

            var data = File.ReadAllBytes(filePath);
            if (Cancelled()) return;
            ShowProgress("Uploading the avatar", 0f);
            SqEditorCreateUpload file = null;
            Exception error = null;
            // The file name's ending is the type the server stores it as.
            await Call<bool>((done, failed) => Watched(_api.UploadFile(name + ".bee", data, "", result => file = result, e => error = e,
                part => ShowProgress("Uploading the avatar", part)), () => done(true)));
            if (file == null)
            {
                SetMessage(ObjectUploadLogic.SlotUploadErrorText(error ?? new SqEditorApiException("SideQuest sent no answer.")), true);
                return;
            }

            // Uploaded: from here it goes in the slot, or the upload is deleted. Cancel no longer stops it halfway.
            ShowProgress("Putting it in your avatar slot", 1f);
            try
            {
                await Call<bool>((done, failed) => _api.SetCustomAvatar(file.FileId, () => done(true), failed));
            }
            catch (Exception e)
            {
                SetMessage(ObjectUploadLogic.SlotErrorText(e), true);
                await DeleteUpload(file.FileId);
                return;
            }
            SetMessage($"Uploaded \"{name}\" ({ObjectUploadLogic.FormatBytes(data.LongLength)}) to your avatar slot. Wear it from Me > Avatar in the app.", false);
        }

        /// <summary>An upload that didn't go in the slot: nothing uses it, so it goes.</summary>
        async Task DeleteUpload(long filesId)
        {
            try
            {
                await Call<bool>((done, failed) => _api.DeleteFile(filesId, () => done(true), failed));
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[Creator SDK] The uploaded avatar file {filesId} couldn't be deleted ({e.Message}). It is in your SideQuest files, where you can delete it.");
            }
        }

        /// <summary>A slot file's name without its ".bee" (names are free text: no path rules apply).</summary>
        static string WithoutBee(string name) =>
            name.EndsWith(".bee", StringComparison.OrdinalIgnoreCase) ? name.Substring(0, name.Length - 4) : name;

        /// <summary>Runs <paramref name="routine"/>, then <paramref name="finished"/>, whatever it reported.</summary>
        static System.Collections.IEnumerator Watched(System.Collections.IEnumerator routine, Action finished)
        {
            yield return routine;
            finished();
        }

        async void ClearSlot()
        {
            if (_busy || _slot?.CustomAvatar == null) return;
            if (!EditorUtility.DisplayDialog("Empty your avatar slot?",
                    "SideQuest deletes your custom avatar, and you wear your usual look until you upload another.", "Remove it", "Cancel"))
                return;
            _busy = true;
            RefreshAll();
            try
            {
                await Call<bool>((done, failed) => _api.ClearCustomAvatar(() => done(true), failed));
                SetMessage("Your avatar slot is empty.", false);
            }
            catch (Exception e)
            {
                SetMessage(ObjectUploadLogic.SlotErrorText(e), true);
            }
            finally
            {
                _busy = false;
            }
            if (Alive) RefreshAccount();
        }
    }
}
