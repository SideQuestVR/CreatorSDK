using System;
using System.Collections.Generic;
using System.IO;
using BS.Security;
using UnityEditor;
using UnityEditor.PackageManager;
using UnityEngine;

namespace BS.SDKEditor.Objects
{
    /// <summary>
    /// What the Builder's Inventory or Avatars tab remembers about one object or avatar: the prefab in each of its three slots
    /// (Safe, Balanced, Full Trust; any may be empty, several may be the same prefab) and the built-in shader the creator
    /// picked for each other shader the Safe one uses; for an object, its link tag; for an avatar, the pose each of its prefabs
    /// was lined up in against the robot (<see cref="AvatarAlignmentWindow"/>). Kept as "&lt;first slot's prefab&gt; Setup.asset" beside that prefab, so
    /// it survives restarts and can be committed. Editor only: nothing in a build refers to it.
    /// </summary>
    public sealed class BSContentSetup : ScriptableObject
    {
        /// <summary>One bone of an avatar's alignment.</summary>
        [Serializable]
        internal struct FitBone
        {
            public HumanBodyBones bone;
            /// <summary>Its local rotation, lined up with the robot.</summary>
            public Quaternion rotation;
            /// <summary>Its local rotation in the prefab when it was lined up: a model whose pose changed since needs aligning again.</summary>
            public Quaternion before;
        }

        /// <summary>A prefab's alignment: the bones it turned away from the prefab's own pose (none when that already fit).</summary>
        [Serializable]
        internal sealed class AvatarFit
        {
            public GameObject prefab;
            public List<FitBone> bones = new List<FitBone>();
        }

        [SerializeField] GameObject safe;
        [SerializeField] GameObject balanced;
        [SerializeField] GameObject fullTrust;
        [SerializeField] List<BSContentVariants.ShaderChoice> safeShaders = new List<BSContentVariants.ShaderChoice>();
        [SerializeField] List<AvatarFit> avatarFits = new List<AvatarFit>();
        [SerializeField] string linkTag = "";

        /// <summary>An inventory object's link tag (<see cref="ContentLinks"/>); empty for none. The caller records it for Undo first.</summary>
        internal string LinkTag
        {
            get => linkTag ?? "";
            set => linkTag = value ?? "";
        }

        internal GameObject For(SafetyLevel level) => level == SafetyLevel.Safe ? safe : level == SafetyLevel.Balanced ? balanced : fullTrust;

        /// <summary>The first slot that holds a prefab, Safe first; null when none does.</summary>
        internal GameObject First => safe != null ? safe : balanced != null ? balanced : fullTrust;

        /// <summary>The creator's picks, confirmed: a shader name and the BS/Mobile one for it.</summary>
        internal IReadOnlyList<BSContentVariants.ShaderChoice> SafeShaders => safeShaders;

        internal bool Holds(GameObject prefab) => prefab != null && (safe == prefab || balanced == prefab || fullTrust == prefab);

        /// <summary>Replaces everything it holds. The caller records it for Undo first.</summary>
        internal void Set(GameObject safePrefab, GameObject balancedPrefab, GameObject fullTrustPrefab, IEnumerable<BSContentVariants.ShaderChoice> choices)
        {
            safe = safePrefab;
            balanced = balancedPrefab;
            fullTrust = fullTrustPrefab;
            safeShaders = new List<BSContentVariants.ShaderChoice>(choices ?? Array.Empty<BSContentVariants.ShaderChoice>());
        }

        /// <summary>How <paramref name="prefab"/> was lined up with the robot; null when it hasn't been. Several slots with the same prefab share it.</summary>
        internal AvatarFit FitFor(GameObject prefab)
        {
            if (prefab == null || avatarFits == null) return null;
            foreach (var fit in avatarFits)
            {
                if (fit != null && fit.prefab == prefab) return fit;
            }
            return null;
        }

        /// <summary>Keeps <paramref name="bones"/> as <paramref name="prefab"/>'s alignment, replacing any it had. The caller records it for Undo first.</summary>
        internal void SetFit(GameObject prefab, IEnumerable<FitBone> bones)
        {
            if (prefab == null) return;
            if (avatarFits == null) avatarFits = new List<AvatarFit>();
            var fit = FitFor(prefab);
            if (fit == null)
            {
                fit = new AvatarFit { prefab = prefab };
                avatarFits.Add(fit);
            }
            fit.bones = new List<FitBone>(bones ?? Array.Empty<FitBone>());
        }

        /// <summary>Forgets <paramref name="prefab"/>'s alignment. The caller records it for Undo first. False when it had none.</summary>
        internal bool RemoveFit(GameObject prefab) =>
            prefab != null && avatarFits != null && avatarFits.RemoveAll(fit => fit == null || fit.prefab == prefab) > 0;

        /// <summary>Changes whenever an alignment does (Undo included), for a view to tell it must look again.</summary>
        internal string FitsKey
        {
            get
            {
                if (avatarFits == null || avatarFits.Count == 0) return "";
                var key = new System.Text.StringBuilder();
                foreach (var fit in avatarFits)
                {
                    if (fit == null) continue;
                    var sum = 0d;
                    if (fit.bones != null)
                    {
                        foreach (var bone in fit.bones)
                            sum += (int)bone.bone + bone.rotation.x * 3d + bone.rotation.y * 5d + bone.rotation.z * 7d + bone.rotation.w * 11d;
                    }
                    key.Append(fit.prefab != null ? fit.prefab.GetInstanceID() : 0).Append(':').Append(fit.bones?.Count ?? -1).Append(':')
                        .Append(sum.ToString("R", System.Globalization.CultureInfo.InvariantCulture)).Append(';');
                }
                return key.ToString();
            }
        }

        /// <summary>
        /// The setup that holds <paramref name="prefab"/>: one whose first slot it is if there is one, else any that has it in a
        /// slot. Null when none does.
        /// </summary>
        internal static BSContentSetup Find(GameObject prefab)
        {
            if (prefab == null || !EditorUtility.IsPersistent(prefab)) return null;
            BSContentSetup other = null;
            foreach (var guid in AssetDatabase.FindAssets("t:" + nameof(BSContentSetup)))
            {
                var setup = AssetDatabase.LoadAssetAtPath<BSContentSetup>(AssetDatabase.GUIDToAssetPath(guid));
                if (setup == null || !setup.Holds(prefab)) continue;
                if (setup.First == prefab) return setup;
                if (other == null) other = setup;
            }
            return other;
        }

        /// <summary>
        /// A new setup asset holding these, beside the first slot's prefab (in Assets when that is in a package that can't be
        /// written to). Null, after saying why, when it couldn't be made.
        /// </summary>
        internal static BSContentSetup Create(GameObject safePrefab, GameObject balancedPrefab, GameObject fullTrustPrefab,
            IEnumerable<BSContentVariants.ShaderChoice> choices)
        {
            var setup = CreateInstance<BSContentSetup>();
            setup.Set(safePrefab, balancedPrefab, fullTrustPrefab, choices);
            var first = setup.First;
            if (first == null || !EditorUtility.IsPersistent(first))
            {
                DestroyImmediate(setup);
                return null;
            }
            var path = AssetDatabase.GenerateUniqueAssetPath(FolderFor(first) + "/" + first.name + " Setup.asset");
            try
            {
                AssetDatabase.CreateAsset(setup, path);
                AssetDatabase.SaveAssetIfDirty(setup);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[Creator SDK] Couldn't save {path}, so these slots and shader picks are only kept while this window is open ({e.Message}).");
            }
            if (EditorUtility.IsPersistent(setup)) return setup;
            DestroyImmediate(setup);
            return null;
        }

        static string FolderFor(GameObject prefab)
        {
            var path = AssetDatabase.GetAssetPath(prefab);
            var folder = Path.GetDirectoryName(path)?.Replace('\\', '/');
            if (string.IsNullOrEmpty(folder)) return "Assets";
            // A package from the registry or Git is read-only.
            var package = UnityEditor.PackageManager.PackageInfo.FindForAssetPath(path);
            if (package != null && package.source != PackageSource.Embedded && package.source != PackageSource.Local) return "Assets";
            return folder;
        }
    }
}
