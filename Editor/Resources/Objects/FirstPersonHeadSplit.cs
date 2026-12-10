using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace BS.SDKEditor.Objects
{
    /// <summary>
    /// Before each platform's build of a custom avatar: every skin on Basis' copy that is partly head gets a mesh with its
    /// head triangles in sub-meshes of their own (<see cref="FirstPersonHeadMesh"/>), and a skin that is all head gets a
    /// tagged copy, so the app can hide the head from the wearer's own camera without reading the mesh. The meshes are saved
    /// in Basis' temporary storage, which Basis empties after each platform; the creator's own meshes are never changed.
    /// </summary>
    internal static class FirstPersonHeadSplit
    {
        internal static void Run(GameObject root, BasisAssetBundleObject settings)
        {
            var folder = settings.TemporaryStorage;
            if (string.IsNullOrWhiteSpace(folder) || !folder.StartsWith("Assets/", StringComparison.Ordinal))
            {
                Debug.LogWarning("[Creator SDK] The avatar's head isn't split for first person: Basis' temporary storage isn't under Assets/.");
                return;
            }
            Directory.CreateDirectory(folder);
            // One saved copy per mesh and head: versions often share their meshes.
            var made = new Dictionary<(Mesh, Transform), Mesh>();
            int split = 0, whole = 0;
            foreach (var animator in root.GetComponentsInChildren<Animator>(true))
            {
                var head = FirstPersonHeadMesh.HeadOf(animator);
                if (head == null) continue;
                foreach (var skin in animator.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    var source = skin.sharedMesh;
                    if (source == null || FirstPersonHeadMesh.TryRead(source, out _)) continue;
                    // A skin on head bones only needs nothing: the app sees that from its bones.
                    if (skin.bones.Length == 0 || !FirstPersonHeadMesh.TouchesHead(skin, head, out var allHead) || allHead) continue;
                    if (skin.GetComponentInParent<Animator>(true) != animator) continue;
                    if (!made.TryGetValue((source, head), out var mesh))
                    {
                        mesh = Make(skin, head, folder);
                        made[(source, head)] = mesh;
                    }
                    if (mesh == null) continue;
                    var subMeshes = source.subMeshCount;
                    if (FirstPersonHeadMesh.TryRead(mesh, out var first) && first > 0)
                    {
                        // More materials than sub-meshes draw the last one again: doubling would change that.
                        var materials = skin.sharedMaterials;
                        if (materials.Length != subMeshes) continue;
                        var doubled = new Material[subMeshes * 2];
                        for (var s = 0; s < subMeshes; s++) doubled[s] = doubled[subMeshes + s] = materials[s];
                        skin.sharedMesh = mesh;
                        skin.sharedMaterials = doubled;
                        split++;
                    }
                    else
                    {
                        skin.sharedMesh = mesh;
                        whole++;
                    }
                }
            }
            if (split + whole > 0) Debug.Log($"[Creator SDK] First-person head: {split} skin(s) split, {whole} all head.");
        }

        /// <summary>The saved, tagged mesh for this skin; null when none of it is head or it can't be split.</summary>
        static Mesh Make(SkinnedMeshRenderer skin, Transform head, string folder)
        {
            var source = skin.sharedMesh;
            bool[] triangles;
            int headCount;
            try
            {
                triangles = FirstPersonHeadMesh.HeadTriangles(skin, head, out headCount);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[Creator SDK] {skin.name}: its head isn't split for first person ({e.Message}).");
                return null;
            }
            if (triangles == null || headCount == 0) return null;
            Mesh mesh;
            int first;
            if (headCount == triangles.Length)
            {
                mesh = UnityEngine.Object.Instantiate(source);
                first = 0;
            }
            else
            {
                if (skin.sharedMaterials.Length != source.subMeshCount) return null;
                mesh = FirstPersonHeadMesh.Split(skin, head, triangles, headCount);
                if (mesh == null) return null;
                first = source.subMeshCount;
            }
            // A saved asset takes its file's name, so the file carries the tag (and a unique part before it).
            mesh.name = FirstPersonHeadMesh.Tag(Safe(source.name) + " " + Guid.NewGuid().ToString("N").Substring(0, 8), first);
            var path = $"{folder}/{mesh.name}.asset";
            AssetDatabase.CreateAsset(mesh, path);
            // As unreadable as the creator's mesh was, so players don't keep a second copy of it in memory.
            if (!source.isReadable)
            {
                var serialized = new SerializedObject(mesh);
                var readable = serialized.FindProperty("m_IsReadable");
                if (readable != null)
                {
                    readable.boolValue = false;
                    serialized.ApplyModifiedPropertiesWithoutUndo();
                }
            }
            AssetDatabase.SaveAssetIfDirty(mesh);
            return AssetDatabase.LoadAssetAtPath<Mesh>(path);
        }

        static string Safe(string name)
        {
            foreach (var c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            return name.Length > 60 ? name.Substring(0, 60) : name;
        }
    }
}
