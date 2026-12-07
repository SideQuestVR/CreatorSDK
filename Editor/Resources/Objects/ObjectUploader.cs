using System;
using System.Collections;
using System.Collections.Generic;

namespace BS.SDKEditor.Objects
{
    /// <summary>What is sent for one object.</summary>
    internal sealed class ObjectUpload
    {
        internal string Name;
        internal string Description;
        internal byte[] Bundle;
        /// <summary>PNGs, the main one first.</summary>
        internal IReadOnlyList<byte[]> Pictures;
        internal SqEditorInventoryStats Stats;
        /// <summary>The creator's object this one takes the place of; null to add it.</summary>
        internal string ReplacesObjectKey;
        /// <summary>A custom avatar rather than an object.</summary>
        internal bool Avatar;
    }

    /// <summary>Uploads an object's files, and makes the object once every one of them has arrived.</summary>
    internal static class ObjectUploader
    {
        /// <summary>Ends with exactly one call to <paramref name="done"/> or <paramref name="failed"/>, which gets plain words.</summary>
        /// <param name="cancelled">Asked before each step.</param>
        internal static IEnumerator Run(SqEditorAppApi api, ObjectUpload upload, Func<bool> cancelled, Action<string, float> progress,
            Action<SqEditorInventoryObject> done, Action<string> failed)
        {
            var total = upload.Pictures.Count + 1;
            var ids = new List<long>();
            for (var i = 0; i < total; i++)
            {
                if (cancelled())
                {
                    failed(ObjectUploadLogic.ErrorText(new OperationCanceledException()));
                    yield break;
                }
                var isBundle = i == 0;
                var step = i;
                var title = isBundle ? (upload.Avatar ? "Uploading the avatar" : "Uploading the object") : $"Uploading picture {i} of {upload.Pictures.Count}";
                void Report(float part) => progress(title, (step + part) / total);
                Report(0f);

                SqEditorCreateUpload file = null;
                Exception error = null;
                // The file name's ending is the type the server stores it as.
                yield return api.UploadFile(isBundle ? "object.bee" : $"picture-{i}.png", isBundle ? upload.Bundle : upload.Pictures[i - 1], "",
                    result => file = result, e => error = e, Report);
                if (file == null)
                {
                    failed(ObjectUploadLogic.UploadErrorText(isBundle ? (upload.Avatar ? "The avatar" : "The object") : "Picture " + i, error ?? NoAnswer()));
                    yield break;
                }
                ids.Add(file.FileId);
            }

            if (cancelled())
            {
                failed(ObjectUploadLogic.ErrorText(new OperationCanceledException()));
                yield break;
            }
            progress(upload.Avatar ? "Adding it to your avatars" : "Adding it to your inventory", 1f);
            var request = ObjectUploadLogic.Request(upload.Name, upload.Description, ids[0], ids.GetRange(1, ids.Count - 1), upload.Stats, upload.ReplacesObjectKey);
            if (upload.Avatar) request.Kind = "avatar";
            SqEditorInventoryObject created = null;
            Exception createError = null;
            yield return api.CreateInventoryObject(request, result => created = result, e => createError = e);
            if (created == null) failed(ObjectUploadLogic.ErrorText(createError ?? NoAnswer()));
            else done(created);
        }

        static Exception NoAnswer() => new SqEditorApiException("SideQuest sent no answer.");
    }
}
