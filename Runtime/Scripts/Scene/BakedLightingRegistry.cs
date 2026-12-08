using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BS
{
    /// <summary>
    /// Places the lightmaps of <see cref="BSBakedLighting"/> copies in <see cref="LightmapSettings.lightmaps"/> after the
    /// scenes' own. Copies of one prefab share one set of slots. Scene entries are never moved: a released set leaves empty
    /// slots (trimmed at the end), and after every scene change each set is found again, or placed again when the scene
    /// change dropped it.
    /// </summary>
    internal static class BakedLightingRegistry
    {
        sealed class Set
        {
            public Texture2D[] Color, Dir, Mask;
            public bool Directional;
            public int First = -1;
            public readonly List<BSBakedLighting> Users = new List<BSBakedLighting>();
        }

        static readonly List<Set> sets = new List<Set>();
        static readonly HashSet<Texture2D> released = new HashSet<Texture2D>();
        static bool hooked;
        static Texture2D neutralDir;
        static LightmapsMode? modeBefore;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            sets.Clear();
            released.Clear();
            modeBefore = null;
            Unhook();
        }

        internal static void Add(BSBakedLighting lighting)
        {
            Hook();
            var set = Find(lighting.lightmapColor);
            if (set == null)
            {
                set = new Set
                {
                    Color = lighting.lightmapColor,
                    Dir = lighting.lightmapDir,
                    Mask = lighting.shadowMask,
                    Directional = lighting.lightmapsMode == LightmapsMode.CombinedDirectional,
                };
                sets.Add(set);
            }
            if (!set.Users.Contains(lighting)) set.Users.Add(lighting);
            if (set.First >= 0 && Placed(LightmapSettings.lightmaps, set, set.First)) lighting.ApplyLightmaps(set.First);
            else Sync();
        }

        internal static void Remove(BSBakedLighting lighting)
        {
            var set = sets.Find(s => s.Users.Contains(lighting));
            if (set == null) return;
            set.Users.Remove(lighting);
            if (lighting != null) lighting.ApplyLightmaps(-1);
            if (set.Users.Count > 0) return;
            sets.Remove(set);
            foreach (var texture in set.Color)
            {
                if (texture != null) released.Add(texture);
            }
            Sync();
            if (sets.Count == 0) Unhook();
        }

        static void Sync()
        {
            var list = new List<LightmapData>(LightmapSettings.lightmaps);
            var changed = false;

            for (var i = 0; i < list.Count; i++)
            {
                if (list[i].lightmapColor != null && released.Contains(list[i].lightmapColor))
                {
                    list[i] = new LightmapData();
                    changed = true;
                }
            }
            released.Clear();

            var ours = new HashSet<Texture2D>();
            foreach (var set in sets)
            {
                foreach (var texture in set.Color) ours.Add(texture);
            }
            var sceneHasOwn = false;
            foreach (var data in list)
            {
                if (data.lightmapColor != null && !ours.Contains(data.lightmapColor)) sceneHasOwn = true;
            }
            if (!sceneHasOwn && sets.Count > 0)
            {
                var mode = sets.Exists(s => s.Directional) ? LightmapsMode.CombinedDirectional : LightmapsMode.NonDirectional;
                if (LightmapSettings.lightmapsMode != mode)
                {
                    modeBefore ??= LightmapSettings.lightmapsMode;
                    LightmapSettings.lightmapsMode = mode;
                }
            }
            else
            {
                if (!sceneHasOwn && modeBefore.HasValue) LightmapSettings.lightmapsMode = modeBefore.Value;
                modeBefore = null;
            }

            foreach (var set in sets)
            {
                var at = IndexOf(list, set.Color[0]);
                if (at >= 0 && Placed(list, set, at))
                {
                    set.First = at;
                    continue;
                }
                set.First = FreeRun(list, set.Color.Length);
                for (var i = 0; i < set.Color.Length; i++)
                {
                    var data = new LightmapData
                    {
                        lightmapColor = set.Color[i],
                        lightmapDir = set.Directional && i < set.Dir.Length && set.Dir[i] != null ? set.Dir[i] : NeutralDir(),
                        shadowMask = i < set.Mask.Length ? set.Mask[i] : null,
                    };
                    if (set.First + i < list.Count) list[set.First + i] = data;
                    else list.Add(data);
                }
                changed = true;
            }

            while (list.Count > 0 && list[list.Count - 1].lightmapColor == null)
            {
                list.RemoveAt(list.Count - 1);
                changed = true;
            }

            if (changed) LightmapSettings.lightmaps = list.ToArray();
            foreach (var set in sets)
            {
                set.Users.RemoveAll(user => user == null);
                foreach (var user in set.Users) user.ApplyLightmaps(set.First);
            }
        }

        static Set Find(Texture2D[] color) => sets.Find(s => s.Color.Length == color.Length && s.Color[0] == color[0]);

        static int IndexOf(List<LightmapData> list, Texture2D color)
        {
            for (var i = 0; i < list.Count; i++)
            {
                if (list[i].lightmapColor == color) return i;
            }
            return -1;
        }

        static bool Placed(IList<LightmapData> list, Set set, int first)
        {
            if (first + set.Color.Length > list.Count) return false;
            for (var i = 0; i < set.Color.Length; i++)
            {
                if (list[first + i].lightmapColor != set.Color[i]) return false;
            }
            return true;
        }

        /// <summary>The first run of <paramref name="length"/> empty slots, or the end of the list.</summary>
        static int FreeRun(List<LightmapData> list, int length)
        {
            var run = 0;
            for (var i = 0; i < list.Count; i++)
            {
                run = list[i].lightmapColor == null ? run + 1 : 0;
                if (run == length) return i - length + 1;
            }
            return list.Count - run;
        }

        // Decodes a directional lightmap as non-directional: half-Lambert 0.5 divided by w 0.5.
        static Texture2D NeutralDir()
        {
            if (neutralDir != null) return neutralDir;
            neutralDir = new Texture2D(4, 4, TextureFormat.RGBA32, false, true) { name = "BSNeutralLightmapDir", hideFlags = HideFlags.DontSave };
            var pixels = new Color32[16];
            for (var i = 0; i < pixels.Length; i++) pixels[i] = new Color32(128, 128, 128, 128);
            neutralDir.SetPixels32(pixels);
            neutralDir.Apply(false, true);
            return neutralDir;
        }

        static void Hook()
        {
            if (hooked) return;
            hooked = true;
            SceneManager.sceneLoaded += OnSceneLoaded;
            SceneManager.sceneUnloaded += OnSceneUnloaded;
            SceneManager.activeSceneChanged += OnActiveSceneChanged;
        }

        static void Unhook()
        {
            if (!hooked) return;
            hooked = false;
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneUnloaded -= OnSceneUnloaded;
            SceneManager.activeSceneChanged -= OnActiveSceneChanged;
        }

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => Sync();
        static void OnSceneUnloaded(Scene scene) => Sync();
        static void OnActiveSceneChanged(Scene from, Scene to) => Sync();
    }
}
