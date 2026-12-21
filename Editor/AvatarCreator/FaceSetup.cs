using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

namespace BS.AvatarCreator
{
    /// <summary>
    /// Finds how an avatar's mouth can show speech, for the Face tab's <see cref="BSAvatarFace"/>: the VRChat descriptor's lip
    /// sync, the VRM's vowel expressions, Oculus viseme shapes by name, ARKit face shapes mixed into visemes, vowel shapes, a
    /// single mouth-open shape, else the humanoid jaw bone. Also finds the blink shapes and eye bones the preview moves.
    /// </summary>
    internal static class FaceSetup
    {
        internal enum Kind { None, Visemes, Vowels, ArKit, OpenShape, Jaw }

        internal sealed class Found
        {
            public Kind Kind;
            public string From = "";
            public SkinnedMeshRenderer Mouth;
            public List<BSAvatarFace.Shape> Shapes = new List<BSAvatarFace.Shape>();
            public Transform Jaw;
            public float JawOpen;
            public Vector3 JawAxis = Vector3.right;
        }

        const int Sil = 0, PP = 1, FF = 2, TH = 3, DD = 4, KK = 5, CH = 6, SS = 7, NN = 8, RR = 9, AA = 10, E = 11, IH = 12, OH = 13, OU = 14;

        /// <summary>For rigs with vowels only (VRM, MMD): each consonant as a mix of the vowels nearest it.</summary>
        static readonly (int viseme, int vowel, float weight)[] FromVowels =
        {
            (PP, OU, 0.15f), (FF, IH, 0.35f), (TH, E, 0.4f), (DD, E, 0.45f), (KK, AA, 0.4f), (CH, IH, 0.45f), (CH, OU, 0.2f),
            (SS, IH, 0.55f), (NN, E, 0.3f), (RR, OU, 0.45f), (AA, AA, 1f), (E, E, 1f), (IH, IH, 1f), (OH, OH, 1f), (OU, OU, 1f),
        };

        /// <summary>ARKit's 52 face shapes mixed into each viseme (the shapes a mesh lacks are left out).</summary>
        static readonly (int viseme, string shape, float weight)[] ArKit =
        {
            (PP, "mouthPressLeft", 0.6f), (PP, "mouthPressRight", 0.6f), (PP, "mouthClose", 0.3f),
            (FF, "mouthRollLower", 0.6f), (FF, "mouthUpperUpLeft", 0.3f), (FF, "mouthUpperUpRight", 0.3f), (FF, "jawOpen", 0.08f),
            (TH, "jawOpen", 0.2f), (TH, "tongueOut", 0.4f),
            (DD, "jawOpen", 0.3f), (DD, "mouthStretchLeft", 0.2f), (DD, "mouthStretchRight", 0.2f),
            (KK, "jawOpen", 0.35f), (KK, "mouthStretchLeft", 0.3f), (KK, "mouthStretchRight", 0.3f),
            (CH, "jawOpen", 0.2f), (CH, "mouthFunnel", 0.5f), (CH, "mouthShrugUpper", 0.2f),
            (SS, "jawOpen", 0.1f), (SS, "mouthStretchLeft", 0.4f), (SS, "mouthStretchRight", 0.4f), (SS, "mouthSmileLeft", 0.2f), (SS, "mouthSmileRight", 0.2f),
            (NN, "jawOpen", 0.2f), (NN, "mouthClose", 0.1f), (NN, "mouthStretchLeft", 0.2f), (NN, "mouthStretchRight", 0.2f),
            (RR, "jawOpen", 0.25f), (RR, "mouthFunnel", 0.3f), (RR, "mouthPucker", 0.3f),
            (AA, "jawOpen", 0.7f), (AA, "mouthLowerDownLeft", 0.3f), (AA, "mouthLowerDownRight", 0.3f),
            (E, "jawOpen", 0.4f), (E, "mouthStretchLeft", 0.5f), (E, "mouthStretchRight", 0.5f), (E, "mouthSmileLeft", 0.2f), (E, "mouthSmileRight", 0.2f),
            (IH, "jawOpen", 0.3f), (IH, "mouthStretchLeft", 0.3f), (IH, "mouthStretchRight", 0.3f), (IH, "mouthSmileLeft", 0.3f), (IH, "mouthSmileRight", 0.3f),
            (OH, "jawOpen", 0.5f), (OH, "mouthFunnel", 0.6f),
            (OU, "jawOpen", 0.2f), (OU, "mouthPucker", 0.8f),
        };

        static readonly Regex OpenName = new Regex(@"(^|[ _.\-/])(jaw[ _.\-]?(open|down)|mouth[ _.\-]?open|open[ _.\-]?mouth|mth[ _.\-]?a|口開け|あ)([ _.\-]?pose)?$", RegexOptions.IgnoreCase);

        internal static Found Find(GameObject avatar, GameObject source)
        {
            if (avatar == null) return new Found();
            var root = avatar.transform;
            return FromVrc(root, source) ?? FromVrm(root, source) ?? FromNames(root) ?? FromArKit(root) ?? FromOpenShape(root) ?? FromJaw(avatar) ?? new Found();
        }

        static Found FromVrc(Transform root, GameObject source)
        {
            var vrc = VrcReader.Read(source);
            if (vrc == null || !vrc.HasDescriptor) return null;
            var mesh = vrc.VisemeMesh != null ? root.Find(vrc.VisemeMesh)?.GetComponent<SkinnedMeshRenderer>() : null;
            if (vrc.LipSync == 3 && mesh != null && vrc.VisemeShapes.Count >= BSAvatarFace.VisemeCount)
            {
                var found = new Found { Kind = Kind.Visemes, From = "The VRChat descriptor's viseme shapes.", Mouth = mesh };
                for (int v = 1; v < BSAvatarFace.VisemeCount; v++)
                    if (Has(mesh, vrc.VisemeShapes[v])) found.Shapes.Add(new BSAvatarFace.Shape { viseme = v, shape = vrc.VisemeShapes[v], weight = 1f });
                if (found.Shapes.Count > 0) return found;
            }
            if (vrc.LipSync == 2 && mesh != null && Has(mesh, vrc.MouthOpenShape))
                return Open(mesh, vrc.MouthOpenShape, "The VRChat descriptor's mouth-open shape.");
            if (vrc.LipSync == 1 && vrc.JawBone != null && root.Find(vrc.JawBone) is Transform jaw)
            {
                var open = Quaternion.Inverse(vrc.JawClosed) * vrc.JawOpen;
                open.ToAngleAxis(out var angle, out var axis);
                if (angle > 180f) { angle = 360f - angle; axis = -axis; }
                if (angle > 0.5f && axis.sqrMagnitude > 0.5f)
                    return new Found { Kind = Kind.Jaw, From = "The VRChat descriptor's jaw bone.", Jaw = jaw, JawOpen = Mathf.Min(angle, BSAvatarFace.MaxJawOpen), JawAxis = axis.normalized };
            }
            return null;
        }

        static Found FromVrm(Transform root, GameObject source)
        {
            var vrm = VrmSetup.InfoOf(source);
            if (vrm == null || vrm.Faces == null || vrm.Faces.Count == 0) return null;
            var vowels = new Dictionary<int, List<VrmInfo.Face>>();
            foreach (var f in vrm.Faces)
            {
                int v = f.Preset switch { "aa" => AA, "ih" => IH, "ou" => OU, "ee" => E, "oh" => OH, _ => -1 };
                if (v < 0) continue;
                if (!vowels.TryGetValue(v, out var list)) vowels[v] = list = new List<VrmInfo.Face>();
                list.Add(f);
            }
            if (vowels.Count == 0) return null;
            // One mouth mesh: the one the vowels move most.
            var path = vowels.Values.SelectMany(l => l).GroupBy(f => f.Renderer).OrderByDescending(g => g.Count()).First().Key;
            var mesh = root.Find(path)?.GetComponent<SkinnedMeshRenderer>();
            if (mesh == null) return null;
            var found = new Found { Kind = Kind.Vowels, From = "The VRM's vowel expressions (A I U E O); consonants mix them.", Mouth = mesh };
            foreach (var (viseme, vowel, weight) in FromVowels)
                if (vowels.TryGetValue(vowel, out var faces))
                    foreach (var f in faces.Where(f => f.Renderer == path && Has(mesh, f.Shape)))
                        found.Shapes.Add(new BSAvatarFace.Shape { viseme = viseme, shape = f.Shape, weight = weight * f.Weight });
            return found.Shapes.Count > 0 ? found : null;
        }

        /// <summary>Oculus viseme names (and the VRChat, Ready Player Me, VRoid and MMD spellings) on one mesh.</summary>
        static Found FromNames(Transform root)
        {
            Found best = null;
            int bestCount = 0;
            foreach (var mesh in Meshes(root))
            {
                var byViseme = new Dictionary<int, string>();
                foreach (var name in Names(mesh))
                {
                    int v = BSAvatarFace.VisemeOf(name);
                    if (v > 0 && !byViseme.ContainsKey(v)) byViseme[v] = name;
                }
                if (byViseme.Count <= bestCount) continue;
                int consonants = byViseme.Keys.Count(v => v < AA);
                Found found;
                if (consonants >= 5)
                {
                    found = new Found { Kind = Kind.Visemes, From = $"Viseme shapes by name on \"{mesh.name}\".", Mouth = mesh };
                    foreach (var kv in byViseme) found.Shapes.Add(new BSAvatarFace.Shape { viseme = kv.Key, shape = kv.Value, weight = 1f });
                }
                else if (byViseme.Keys.Count(v => v >= AA) >= 3)
                {
                    found = new Found { Kind = Kind.Vowels, From = $"Vowel shapes by name on \"{mesh.name}\"; consonants mix them.", Mouth = mesh };
                    foreach (var (viseme, vowel, weight) in FromVowels)
                        if (byViseme.TryGetValue(vowel, out var shape)) found.Shapes.Add(new BSAvatarFace.Shape { viseme = viseme, shape = shape, weight = weight });
                }
                else continue;
                best = found;
                bestCount = byViseme.Count;
            }
            return best;
        }

        static Found FromArKit(Transform root)
        {
            foreach (var mesh in Meshes(root))
            {
                var names = Names(mesh).ToList();
                string Match(string key) => names.FirstOrDefault(n => Plain(n).EndsWith(Plain(key), StringComparison.Ordinal));
                if (Match("jawOpen") == null) continue;
                var shapes = ArKit.Select(a => (a.viseme, shape: Match(a.shape), a.weight)).Where(a => a.shape != null).ToList();
                if (shapes.Select(s => s.shape).Distinct().Count() < 4) continue;
                var found = new Found { Kind = Kind.ArKit, From = $"ARKit face shapes on \"{mesh.name}\", mixed into visemes.", Mouth = mesh };
                found.Shapes.AddRange(shapes.Select(s => new BSAvatarFace.Shape { viseme = s.viseme, shape = s.shape, weight = s.weight }));
                return found;
            }
            return null;
        }

        static Found FromOpenShape(Transform root)
        {
            foreach (var mesh in Meshes(root))
            {
                var name = Names(mesh).FirstOrDefault(n => OpenName.IsMatch(n));
                if (name != null) return Open(mesh, name, $"A mouth-open shape, \"{name}\": the mouth opens and closes.");
            }
            return null;
        }

        static Found FromJaw(GameObject avatar)
        {
            var animator = avatar.GetComponent<Animator>();
            var jaw = animator != null && animator.avatar != null && animator.avatar.isHuman ? animator.GetBoneTransform(HumanBodyBones.Jaw) : null;
            if (jaw == null) return null;
            return new Found { Kind = Kind.Jaw, From = $"The humanoid jaw bone, \"{jaw.name}\": the mouth opens and closes.", Jaw = jaw, JawOpen = 12f, JawAxis = JawAxisOf(jaw, avatar.transform) };
        }

        /// <summary>The jaw's own axis that is the avatar's right: turning about it opens the mouth (chin down).</summary>
        internal static Vector3 JawAxisOf(Transform jaw, Transform root) => jaw.InverseTransformDirection(root.right).normalized;

        static Found Open(SkinnedMeshRenderer mesh, string shape, string from)
        {
            var found = new Found { Kind = Kind.OpenShape, From = from, Mouth = mesh };
            for (int v = 1; v < BSAvatarFace.VisemeCount; v++)
                if (BSAvatarFace.Openness[v] > 0f) found.Shapes.Add(new BSAvatarFace.Shape { viseme = v, shape = shape, weight = BSAvatarFace.Openness[v] });
            return found;
        }

        static IEnumerable<SkinnedMeshRenderer> Meshes(Transform root) =>
            root.GetComponentsInChildren<SkinnedMeshRenderer>(true).Where(r => r.sharedMesh != null && r.sharedMesh.blendShapeCount > 0)
                .OrderByDescending(r => r.sharedMesh.blendShapeCount);

        internal static IEnumerable<string> Names(SkinnedMeshRenderer mesh)
        {
            var m = mesh != null ? mesh.sharedMesh : null;
            if (m == null) yield break;
            for (int i = 0; i < m.blendShapeCount; i++) yield return m.GetBlendShapeName(i);
        }

        static bool Has(SkinnedMeshRenderer mesh, string shape) =>
            !string.IsNullOrEmpty(shape) && mesh != null && mesh.sharedMesh != null && mesh.sharedMesh.GetBlendShapeIndex(shape) >= 0;

        static string Plain(string s) => Regex.Replace(s ?? "", @"[^A-Za-z0-9]", "").ToLowerInvariant();

        // ------------------------------------------------------------------ eyes

        static readonly Regex BlinkName = new Regex(@"blink|eyes?[ _.-]?clos|close[ _.-]?eyes?|まばたき|目閉じ|eye_?close", RegexOptions.IgnoreCase);
        static readonly Regex SideOnly = new Regex(@"(^|[ _.-])(l|r|left|right)($|[ _.-])|左|右", RegexOptions.IgnoreCase);

        /// <summary>
        /// The shapes that close the eyes: the plainest both-eyes one per mesh (Blink, not Blink_Happy), else the plainest per
        /// side. VRM's own first.
        /// </summary>
        internal static List<(SkinnedMeshRenderer mesh, int index, float weight)> BlinkShapes(GameObject avatar, GameObject source)
        {
            var found = new List<(SkinnedMeshRenderer, int, float)>();
            if (avatar == null) return found;
            var vrm = VrmSetup.InfoOf(source);
            if (vrm != null && vrm.Faces != null)
            {
                var blinks = vrm.Faces.Where(f => f.Preset == "blink").ToList();
                if (blinks.Count == 0) blinks = vrm.Faces.Where(f => f.Preset == "blinkleft" || f.Preset == "blinkright").ToList();
                foreach (var f in blinks)
                    if (avatar.transform.Find(f.Renderer) is Transform at && at.TryGetComponent<SkinnedMeshRenderer>(out var r) && r.sharedMesh != null
                        && r.sharedMesh.GetBlendShapeIndex(f.Shape) is int i && i >= 0)
                        found.Add((r, i, f.Weight));
                if (found.Count > 0) return found;
            }
            foreach (var r in avatar.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (r.sharedMesh == null) continue;
                var shapes = Enumerable.Range(0, r.sharedMesh.blendShapeCount).Where(i => BlinkName.IsMatch(r.sharedMesh.GetBlendShapeName(i))).ToList();
                int Length(int i) => r.sharedMesh.GetBlendShapeName(i).Length;
                var both = shapes.Where(i => !SideOnly.IsMatch(r.sharedMesh.GetBlendShapeName(i))).OrderBy(Length).Take(1);
                var sides = shapes.Where(i => SideOnly.IsMatch(r.sharedMesh.GetBlendShapeName(i))).OrderBy(Length).Take(2);
                foreach (var i in both.Any() ? both : sides) found.Add((r, i, 1f));
            }
            return found;
        }
    }
}
