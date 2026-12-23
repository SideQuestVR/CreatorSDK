using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.Audio;

namespace BS
{
    /// <summary>
    /// Keeps the clips of a world's Audio Random Containers loaded. Unity 6000.3 reads the load state of every playing
    /// container clip each frame without checking that its sound exists (AudioRandomContainerRuntime::
    /// CleanUpFinishedClipPlayables, UUM-147143), and crashes on one that is not loaded: Preload Audio Data off and
    /// paused before its first sound, a streamed clip whose last channel ended, or a load that failed.
    /// Remove once the editor has Unity's fix.
    /// </summary>
    [DefaultExecutionOrder(32000)] // after every script that can play a sound this frame, before Unity's audio update
    internal sealed class BSRandomContainerGuard : MonoBehaviour
    {
        // Unity keeps these types internal; link.xml preserves the whole audio module.
        static readonly Type ContainerType = typeof(AudioSource).Assembly.GetType("UnityEngine.Audio.AudioRandomContainer");
        static readonly Type ElementType = typeof(AudioSource).Assembly.GetType("UnityEngine.Audio.AudioContainerElement");
        const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly PropertyInfo Elements = ContainerType?.GetProperty("elements", Members);
        static readonly PropertyInfo Clip = ElementType?.GetProperty("audioClip", Members);
        static readonly PropertyInfo Enabled = ElementType?.GetProperty("enabled", Members);

        struct Entry { public AudioClip Clip; public object Element; public AudioResource Container; }

        static BSRandomContainerGuard instance;
        readonly List<Entry> entries = new List<Entry>();

        /// <summary>For a kit prefab, before its copy can play: finds the containers again if it plays one.</summary>
        internal static void WatchPrefab(GameObject prefab)
        {
            foreach (var source in prefab.GetComponentsInChildren<AudioSource>(true))
            {
                if (source.resource == null || source.resource is AudioClip) continue;
                WatchLoaded();
                return;
            }
        }

        /// <summary>Finds the containers in memory. Call once a world's scene is loaded.</summary>
        internal static void WatchLoaded()
        {
            try
            {
                FindContainers();
            }
            catch (Exception e)
            {
                Debug.LogException(e); // never the world's load
            }
        }

        static void FindContainers()
        {
            if (Elements == null || Clip == null || Enabled == null)
            {
                Debug.LogWarning("[Audio] Unity's Audio Random Container has changed, so its clips are not kept loaded.");
                return;
            }
            var containers = Resources.FindObjectsOfTypeAll(ContainerType);
            if (instance == null)
            {
                if (containers.Length == 0) return;
                var host = new GameObject("BSRandomContainerGuard") { hideFlags = HideFlags.HideInHierarchy };
                DontDestroyOnLoad(host);
                instance = host.AddComponent<BSRandomContainerGuard>();
            }
            instance.entries.Clear();
            foreach (var container in containers)
            {
                if (!(Elements.GetValue(container) is Array elements)) continue;
                foreach (var element in elements)
                {
                    if (element is UnityEngine.Object o && o != null && Clip.GetValue(element) is AudioClip clip && clip != null)
                        instance.entries.Add(new Entry { Clip = clip, Element = element, Container = (AudioResource)container });
                }
            }
            instance.enabled = instance.entries.Count > 0;
            instance.LateUpdate();
            if (containers.Length > 0)
                Debug.Log($"[Audio] Keeping {instance.entries.Count} clips of {containers.Length} random containers loaded.");
        }

        void LateUpdate()
        {
            for (var i = entries.Count - 1; i >= 0; i--)
            {
                var entry = entries[i];
                if (entry.Clip == null) { entries.RemoveAt(i); continue; } // the world left
                if (entry.Clip.loadState != AudioDataLoadState.Unloaded) continue;
                entry.Clip.LoadAudioData();
                if (entry.Clip.loadState != AudioDataLoadState.Unloaded) continue;
                // No sound to give Unity: the container stops picking this clip, and whatever plays it stops now.
                entries.RemoveAt(i);
                Debug.LogWarning($"[Audio] '{entry.Clip.name}' in '{entry.Container.name}' can't be loaded, so it is skipped.");
                if (entry.Element is UnityEngine.Object o && o != null) Enabled.SetValue(entry.Element, false);
                foreach (var source in FindObjectsByType<AudioSource>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                    if (source.resource == entry.Container) source.Stop();
            }
        }
    }
}
