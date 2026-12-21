using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BS.AvatarCreator
{
    /// <summary>
    /// Reads a VRChat avatar's descriptor and PhysBones from its prefab files, without the VRChat SDK: Unity keeps a missing
    /// script's data in the file, so the components are found by script ID in the YAML. Bones come back as paths from the
    /// prefab's root. Nested and base prefabs are read too; overrides of their VRChat components are not.
    /// </summary>
    internal static class VrcReader
    {
        // Script IDs (fileID in the DLL, DLL guid) of the compiled VRChat classes, as in SDK 3.6.1.
        const string BaseDll = "4ecd63eff847044b68db9453ce219299", AvatarsDll = "67cc4cb7839cd3741b63733d5adf0442", DynamicsDll = "2a2c05204084d904aa4945ccff20d8e5";
        const long DescriptorId = 542108242, PipelineId = -1427037861, PhysBoneId = 1661641543, ColliderId = -1631200402;
        const int MaxDepth = 8;

        internal sealed class PhysBone
        {
            /// <summary>Paths from the prefab root: the object the component is on, and the bone its chain starts at.</summary>
            public string Owner, Root;
            public List<string> Ignore = new List<string>();
            public float Pull, Spring, Stiffness, Gravity, Immobile;
        }

        internal sealed class Avatar
        {
            public bool HasDescriptor;
            /// <summary>Path of the descriptor's object ("" for the root).</summary>
            public string DescriptorObject = "";
            /// <summary>The descriptor's view position, local to its object.</summary>
            public Vector3 ViewPosition;
            /// <summary>VRChat's lip sync mode: 1 jaw bone, 2 jaw shape, 3 viseme shapes.</summary>
            public int LipSync, Layers;
            public string VisemeMesh;
            /// <summary>Mode 3: the 15 shapes in Oculus's order. Mode 2: <see cref="MouthOpenShape"/>.</summary>
            public List<string> VisemeShapes = new List<string>();
            public string MouthOpenShape, JawBone;
            /// <summary>Mode 1: the jaw bone's local rotation closed and open.</summary>
            public Quaternion JawClosed = Quaternion.identity, JawOpen = Quaternion.identity;
            public bool EyeLook, Expressions;
            public readonly List<PhysBone> PhysBones = new List<PhysBone>();
            public int Colliders, OtherVrc, OtherScripts;
        }

        sealed class Doc
        {
            public int ClassId;
            public long Id;
            public readonly Dictionary<string, string> Fields = new Dictionary<string, string>();
            public readonly Dictionary<string, List<string>> Lists = new Dictionary<string, List<string>>();
        }

        static readonly Regex Header = new Regex(@"^--- !u!(\d+) &(-?\d+)( stripped)?", RegexOptions.Compiled);
        static readonly Regex Field = new Regex(@"^  ([A-Za-z_]\w*):\s?(.*)$", RegexOptions.Compiled);
        static readonly Regex Ref = new Regex(@"fileID:\s*(-?\d+)(?:,\s*guid:\s*([0-9a-f]{32}))?", RegexOptions.Compiled);
        static readonly Regex Number = new Regex(@"([xyz]):\s*(-?[\d.eE+-]+)", RegexOptions.Compiled);

        static readonly Dictionary<string, (DateTime when, Avatar avatar)> Cache = new Dictionary<string, (DateTime, Avatar)>();

        /// <summary>The VRChat avatar in <paramref name="target"/>'s prefab; null when it has no descriptor or PhysBone.</summary>
        internal static Avatar Read(GameObject target)
        {
            var path = PrefabPathOf(target);
            if (path == null) return null;
            var full = Path.GetFullPath(path);
            var when = File.Exists(full) ? File.GetLastWriteTimeUtc(full) : DateTime.MinValue;
            if (Cache.TryGetValue(path, out var hit) && hit.when == when) return hit.avatar;
            var root = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            var avatar = new Avatar();
            try { ReadFile(path, root, "", avatar, 0); }
            catch (Exception e) when (e is IOException || e is FormatException)
            {
                Debug.LogWarning($"[Avatar Creator] Couldn't read the VRChat data of {path}: {e.Message}");
            }
            avatar = avatar.HasDescriptor || avatar.PhysBones.Count > 0 ? avatar : null;
            Cache[path] = (when, avatar);
            return avatar;
        }

        static string PrefabPathOf(GameObject target)
        {
            if (target == null) return null;
            var path = EditorUtility.IsPersistent(target) ? AssetDatabase.GetAssetPath(target) : PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(target);
            return !string.IsNullOrEmpty(path) && path.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase) ? path : null;
        }

        static void ReadFile(string path, GameObject root, string prefix, Avatar avatar, int depth)
        {
            if (root == null) return;
            var docs = Parse(File.ReadAllLines(Path.GetFullPath(path)));
            var ids = IdsOf(root);
            string PathOf(string value)
            {
                var m = value != null ? Ref.Match(value) : Match.Empty;
                if (!m.Success || !long.TryParse(m.Groups[1].Value, out var id) || id == 0 || !ids.TryGetValue(id, out var o)) return null;
                var t = (o as Component)?.transform ?? (o as GameObject)?.transform;
                return t != null ? Join(prefix, AnimationUtility.CalculateTransformPath(t, root.transform)) : null;
            }

            foreach (var doc in docs)
            {
                if (doc.ClassId == 1001 && depth < MaxDepth)
                {
                    ReadNested(doc, root, prefix, avatar, depth);
                    continue;
                }
                if (doc.ClassId != 114 || !doc.Fields.TryGetValue("m_Script", out var script)) continue;
                var s = Ref.Match(script);
                if (!s.Success || !long.TryParse(s.Groups[1].Value, out var fileId) || fileId == 0) continue;
                var guid = s.Groups[2].Value;
                var owner = PathOf(doc.Fields.TryGetValue("m_GameObject", out var go) ? go : null);
                if (guid == AvatarsDll && fileId == DescriptorId) ReadDescriptor(doc, owner, avatar, PathOf);
                else if (guid == DynamicsDll && fileId == PhysBoneId && owner != null)
                {
                    var bone = new PhysBone
                    {
                        Owner = owner,
                        Root = PathOf(Get(doc, "rootTransform")) ?? owner,
                        Pull = Float(doc, "pull"), Spring = Float(doc, "spring"), Stiffness = Float(doc, "stiffness"),
                        Gravity = Float(doc, "gravity"), Immobile = Float(doc, "immobile"),
                    };
                    if (doc.Lists.TryGetValue("ignoreTransforms", out var ignore))
                        bone.Ignore.AddRange(ignore.Select(PathOf).Where(p => p != null));
                    avatar.PhysBones.Add(bone);
                }
                else if (guid == DynamicsDll && fileId == ColliderId) avatar.Colliders++;
                else if (guid == BaseDll && fileId == PipelineId) { }
                else if (guid == BaseDll || guid == AvatarsDll || guid == DynamicsDll) avatar.OtherVrc++;
                else if (string.IsNullOrEmpty(AssetDatabase.GUIDToAssetPath(guid))) avatar.OtherScripts++;
            }
        }

        /// <summary>A prefab instance in the file: reads its source prefab, with paths under the instance's root here.</summary>
        static void ReadNested(Doc doc, GameObject root, string prefix, Avatar avatar, int depth)
        {
            var m = Ref.Match(Get(doc, "m_SourcePrefab") ?? "");
            if (!m.Success || m.Groups[2].Value.Length == 0) return;
            var sourcePath = AssetDatabase.GUIDToAssetPath(m.Groups[2].Value);
            if (!sourcePath.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase)) return;
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(sourcePath);
            if (source == null) return;
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                if (PrefabUtility.GetCorrespondingObjectFromSource(t) != source.transform) continue;
                var handle = PrefabUtility.GetPrefabInstanceHandle(t);
                if (handle == null || !AssetDatabase.TryGetGUIDAndLocalFileIdentifier(handle, out _, out long id) || id != doc.Id) continue;
                ReadFile(sourcePath, source, Join(prefix, AnimationUtility.CalculateTransformPath(t, root.transform)), avatar, depth + 1);
                return;
            }
        }

        static void ReadDescriptor(Doc doc, string owner, Avatar avatar, Func<string, string> pathOf)
        {
            avatar.HasDescriptor = true;
            avatar.DescriptorObject = owner ?? "";
            avatar.ViewPosition = Vector(Get(doc, "ViewPosition"));
            avatar.LipSync = (int)Float(doc, "lipSync");
            avatar.VisemeMesh = pathOf(Get(doc, "VisemeSkinnedMesh"));
            if (doc.Lists.TryGetValue("VisemeBlendShapes", out var shapes)) avatar.VisemeShapes = shapes.Select(s => s.Trim()).ToList();
            avatar.MouthOpenShape = Get(doc, "MouthOpenBlendShapeName")?.Trim();
            avatar.JawBone = pathOf(Get(doc, "lipSyncJawBone"));
            avatar.JawClosed = Rotation(Get(doc, "lipSyncJawClosed"));
            avatar.JawOpen = Rotation(Get(doc, "lipSyncJawOpen"));
            avatar.EyeLook = Float(doc, "enableEyeLook") > 0.5f;
            avatar.Expressions = Float(doc, "customExpressions") > 0.5f;
            if (Float(doc, "customizeAnimationLayers") > 0.5f && doc.Lists.TryGetValue("baseAnimationLayers", out var layers))
                avatar.Layers = layers.Count(l => Ref.Matches(l).Cast<Match>().Any(r => r.Groups[2].Value.Length > 0 && r.Groups[1].Value != "0"));
        }

        /// <summary>
        /// The file ID of every transform, game object and skinned mesh under <paramref name="root"/>. An object from a nested prefab is
        /// listed under its own ID and under the stripped ID it has in this file (instance ID XOR source ID).
        /// </summary>
        static Dictionary<long, Object> IdsOf(GameObject root)
        {
            var ids = new Dictionary<long, Object>();
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                foreach (var o in new Object[] { t, t.gameObject }.Concat(t.GetComponents<SkinnedMeshRenderer>()))
                {
                    if (AssetDatabase.TryGetGUIDAndLocalFileIdentifier(o, out _, out long id)) ids[id] = o;
                    var source = PrefabUtility.GetCorrespondingObjectFromSource(o);
                    var handle = PrefabUtility.GetPrefabInstanceHandle(o);
                    if (source != null && handle != null && AssetDatabase.TryGetGUIDAndLocalFileIdentifier(source, out _, out long s)
                        && AssetDatabase.TryGetGUIDAndLocalFileIdentifier(handle, out _, out long p))
                        ids[(p ^ s) & long.MaxValue] = o;
                }
            return ids;
        }

        /// <summary>Unity's text serialization, just enough of it: each object's top-level fields and list entries.</summary>
        static List<Doc> Parse(string[] lines)
        {
            var docs = new List<Doc>();
            Doc doc = null;
            string listKey = null;
            foreach (var line in lines)
            {
                var h = Header.Match(line);
                if (h.Success)
                {
                    doc = new Doc { ClassId = int.Parse(h.Groups[1].Value, CultureInfo.InvariantCulture), Id = long.Parse(h.Groups[2].Value, CultureInfo.InvariantCulture) };
                    docs.Add(doc);
                    listKey = null;
                    continue;
                }
                if (doc == null) continue;
                var f = Field.Match(line);
                if (f.Success)
                {
                    doc.Fields[f.Groups[1].Value] = f.Groups[2].Value;
                    listKey = f.Groups[2].Value.Length == 0 ? f.Groups[1].Value : null;
                    continue;
                }
                if (listKey == null) continue;
                if (line.StartsWith("  - ", StringComparison.Ordinal))
                {
                    if (!doc.Lists.TryGetValue(listKey, out var list)) doc.Lists[listKey] = list = new List<string>();
                    list.Add(line.Substring(4));
                }
                else if (line.StartsWith("    ", StringComparison.Ordinal) && doc.Lists.TryGetValue(listKey, out var open) && open.Count > 0)
                    open[open.Count - 1] += "\n" + line.Trim();
            }
            return docs;
        }

        static string Get(Doc doc, string key) => doc.Fields.TryGetValue(key, out var v) ? v : null;

        static float Float(Doc doc, string key) =>
            float.TryParse(Get(doc, key), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0f;

        static Vector3 Vector(string value)
        {
            var v = Vector3.zero;
            if (value == null) return v;
            foreach (Match m in Number.Matches(value))
                if (float.TryParse(m.Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var n)) v[m.Groups[1].Value[0] - 'x'] = n;
            return v;
        }

        static Quaternion Rotation(string value)
        {
            var q = Quaternion.identity;
            if (value == null) return q;
            foreach (Match m in Quat.Matches(value))
                if (float.TryParse(m.Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var n)) q["xyzw".IndexOf(m.Groups[1].Value[0])] = n;
            return q;
        }

        static readonly Regex Quat = new Regex(@"([xyzw]):\s*(-?[\d.eE+-]+)", RegexOptions.Compiled);

        static string Join(string a, string b) => a.Length == 0 ? b : b.Length == 0 ? a : a + "/" + b;
    }
}
