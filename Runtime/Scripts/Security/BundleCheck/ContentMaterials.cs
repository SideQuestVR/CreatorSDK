using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BS.Security
{
    /// <summary>
    /// Materials the app made for a copy of player content (<see cref="ContentShaders"/>): destroyed with it. A copy can be
    /// destroyed before it ever woke (a build that fails after the swap), and then Unity never calls OnDestroy; so every holder
    /// is tracked, and the materials of one destroyed without waking go at the next <see cref="Sweep"/>: when materials are
    /// next made, when any copy goes, and when a scene unloads.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("")]
    internal sealed class ContentMaterials : MonoBehaviour
    {
        static readonly List<ContentMaterials> tracked = new List<ContentMaterials>();

        readonly List<Material> made = new List<Material>();

        /// <summary>Holders not yet released (tests).</summary>
        internal static int Tracked => tracked.Count;

#if GREENFIELD_PROJECT
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Hook() => SceneManager.sceneUnloaded += _ => Sweep();
#endif

        /// <summary>
        /// Swaps the shaders of <paramref name="content"/> as <paramref name="level"/> asks (only another player's Safe copy is
        /// changed), with the creator's choices from <paramref name="choices"/>, and keeps what it made to destroy later.
        /// </summary>
        internal static void Apply(GameObject content, bool ownersCopy, SafetyLevel level = SafetyLevel.Safe, BSContentVariants choices = null)
        {
            Sweep();
            var made = new List<Material>();
            try
            {
                ContentShaders.Apply(content, ownersCopy, level, choices, made);
            }
            finally
            {
                // Kept even when the swap threw part way: what it made so far is ours to destroy.
                if (made.Count > 0)
                {
                    if (content != null)
                    {
                        var holder = content.AddComponent<ContentMaterials>();
                        holder.made.AddRange(made);
                        tracked.Add(holder);
                    }
                    else DestroyAll(made);
                }
            }
        }

        /// <summary>Destroys the materials of every holder destroyed (Unity's null) without OnDestroy having run.</summary>
        internal static void Sweep()
        {
            for (var i = tracked.Count - 1; i >= 0; i--)
            {
                var holder = tracked[i];
                if (holder != null) continue; // alive: its OnDestroy will do it
                DestroyAll(holder.made); // the managed object outlives the component
                tracked.RemoveAt(i);
            }
        }

        void OnDestroy()
        {
            DestroyAll(made);
            tracked.Remove(this);
            Sweep();
        }

        static void DestroyAll(List<Material> materials)
        {
            foreach (var material in materials)
            {
                if (material == null) continue;
                if (Application.isPlaying) Destroy(material);
                else DestroyImmediate(material);
            }
            materials.Clear();
        }
    }
}
