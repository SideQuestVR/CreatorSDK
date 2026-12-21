using System;
using UnityEngine;

namespace BS
{
    /// <summary>
    /// On a custom avatar's root: how its mouth shows speech. The app's lip sync gives it 15 viseme weights (Oculus's set) and
    /// it puts them on the avatar in whichever ways are set: blendshapes (one or a mix per viseme: Oculus or ARKit names, a
    /// single mouth-open shape), a jaw bone that opens, bone poses per viseme, or a sprite atlas of mouths. The Avatar
    /// Creator's Face tab fills it in. An avatar without it still talks when its shapes carry Oculus or VRChat viseme names.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("")]
    public sealed class BSAvatarFace : MonoBehaviour
    {
        public const int VisemeCount = 15;

        /// <summary>The visemes in Oculus's order: silence, the consonants, then the vowels.</summary>
        public static readonly string[] VisemeNames = { "sil", "PP", "FF", "TH", "DD", "kk", "CH", "SS", "nn", "RR", "aa", "E", "ih", "oh", "ou" };

        /// <summary>How far each viseme opens the mouth (0-1): what a jaw or a single mouth-open shape shows.</summary>
        public static readonly float[] Openness = { 0f, 0f, 0.1f, 0.2f, 0.3f, 0.35f, 0.25f, 0.1f, 0.2f, 0.25f, 1f, 0.6f, 0.45f, 0.8f, 0.4f };

        public const float MaxJawOpen = 35f;
        public const int MaxCells = 64;
        public const int MaxBones = 32;

        /// <summary>One blendshape a viseme moves, and how far (0-1 of the shape) at full weight.</summary>
        [Serializable]
        public struct Shape
        {
            public int viseme;
            public string shape;
            public float weight;
        }

        /// <summary>A bone's local pose.</summary>
        [Serializable]
        public struct BonePose
        {
            public Vector3 position;
            public Quaternion rotation;
        }

        [Header("Blendshapes")]
        /// <summary>The mesh with the mouth shapes; null: none.</summary>
        public SkinnedMeshRenderer mouth;
        /// <summary>The shapes per viseme (a viseme may move several, a shape may serve several visemes).</summary>
        public Shape[] shapes = Array.Empty<Shape>();

        [Header("Jaw")]
        /// <summary>The jaw bone; null: none.</summary>
        public Transform jaw;
        /// <summary>Degrees <see cref="jaw"/> opens at a fully open vowel, around <see cref="jawAxis"/> (its own space).</summary>
        public float jawOpen;
        public Vector3 jawAxis = Vector3.right;

        [Header("Bone poses")]
        /// <summary>The mouth bones each viseme poses.</summary>
        public Transform[] bones = Array.Empty<Transform>();
        /// <summary>
        /// Per viseme, each bone's local pose: <see cref="VisemeCount"/> × <see cref="bones"/>.Length, viseme by viseme. The
        /// first (silence) is the rest the others move from.
        /// </summary>
        public BonePose[] poses = Array.Empty<BonePose>();

        [Header("Sprite atlas")]
        /// <summary>The renderer whose texture is a grid of mouths; null: none.</summary>
        public Renderer sprite;
        /// <summary>Which of its materials.</summary>
        public int spriteMaterial;
        /// <summary>The texture property whose tiling and offset pick the cell (_BaseMap, _MainTex ...).</summary>
        public string spriteProperty = "_BaseMap";
        public int columns = 4, rows = 4;
        /// <summary>The cell (left to right, top to bottom) each viseme shows.</summary>
        public int[] cells = new int[VisemeCount];

        int[] shapeIndex;
        float[] shapeWeight;
        Quaternion jawRest;
        BonePose[] boneRest;
        MaterialPropertyBlock block;
        int shownCell = -1;
        bool bound;

        /// <summary>True when it moves anything.</summary>
        public bool HasMouth =>
            (mouth != null && shapes != null && shapes.Length > 0) || (jaw != null && jawOpen > 0f) || HasBonePoses || (sprite != null && Cells > 1);

        bool HasBonePoses => bones != null && bones.Length > 0 && poses != null && poses.Length == bones.Length * VisemeCount;
        int Cells => Mathf.Clamp(columns, 1, 16) * Mathf.Clamp(rows, 1, 16);

        /// <summary>
        /// Reads what it moves from: the shape indices, and the jaw's and bones' rest as they are now (the avatar standing at
        /// rest). <see cref="Apply"/> binds on first use; call again after the avatar's meshes change.
        /// </summary>
        public void Bind()
        {
            bound = true;
            var mesh = mouth != null ? mouth.sharedMesh : null;
            shapeIndex = new int[shapes != null ? shapes.Length : 0];
            for (int i = 0; i < shapeIndex.Length; i++)
                shapeIndex[i] = mesh != null && !string.IsNullOrEmpty(shapes[i].shape) ? mesh.GetBlendShapeIndex(shapes[i].shape) : -1;
            shapeWeight = new float[mesh != null ? mesh.blendShapeCount : 0];
            if (jaw != null) jawRest = jaw.localRotation;
            if (HasBonePoses)
            {
                boneRest = new BonePose[bones.Length];
                for (int b = 0; b < bones.Length; b++)
                    if (bones[b] != null) boneRest[b] = new BonePose { position = bones[b].localPosition, rotation = bones[b].localRotation };
            }
            shownCell = -1;
        }

        /// <summary>
        /// Shows <paramref name="weights"/>: one per viseme in <see cref="VisemeNames"/>' order, 0-1, loudness already in. All
        /// zero is the closed mouth.
        /// </summary>
        public void Apply(float[] weights)
        {
            if (weights == null || weights.Length < VisemeCount) return;
            if (!bound) Bind();
            ApplyShapes(weights);
            ApplyJaw(weights);
            ApplyBones(weights);
            ApplySprite(weights);
        }

        /// <summary>Back to the closed mouth.</summary>
        public void Clear() => Apply(new float[VisemeCount]);

        float[] pending;
        bool live;

        /// <summary>
        /// Like <see cref="Apply"/>, but shown in this frame's LateUpdate, after whatever animates the avatar has posed it (the
        /// app's lip sync calls this). It stops once the mouth has closed.
        /// </summary>
        public void Show(float[] weights)
        {
            if (weights == null || weights.Length < VisemeCount) return;
            pending ??= new float[VisemeCount];
            Array.Copy(weights, pending, VisemeCount);
            live = true;
        }

        void LateUpdate()
        {
            if (!live) return;
            Apply(pending);
            bool open = false;
            for (int v = 0; v < VisemeCount && !open; v++) open = pending[v] > 0f;
            live = open;
        }

        void ApplyShapes(float[] weights)
        {
            if (mouth == null || shapeIndex == null || shapeIndex.Length == 0) return;
            Array.Clear(shapeWeight, 0, shapeWeight.Length);
            for (int i = 0; i < shapeIndex.Length; i++)
            {
                int index = shapeIndex[i];
                int viseme = shapes[i].viseme;
                if (index < 0 || index >= shapeWeight.Length || viseme < 0 || viseme >= VisemeCount) continue;
                shapeWeight[index] += Mathf.Clamp01(weights[viseme]) * Mathf.Clamp01(shapes[i].weight);
            }
            for (int i = 0; i < shapeIndex.Length; i++)
            {
                int index = shapeIndex[i];
                if (index < 0 || index >= shapeWeight.Length) continue;
                mouth.SetBlendShapeWeight(index, 100f * Mathf.Min(1f, shapeWeight[index]));
            }
        }

        void ApplyJaw(float[] weights)
        {
            if (jaw == null || jawOpen <= 0f || jawAxis.sqrMagnitude < 1e-6f) return;
            float open = Open(weights);
            jaw.localRotation = jawRest * Quaternion.AngleAxis(open * Mathf.Min(jawOpen, MaxJawOpen), jawAxis.normalized);
        }

        /// <summary>How open the mouth is (0-1) for these viseme weights.</summary>
        public static float Open(float[] weights)
        {
            float open = 0f;
            for (int v = 0; v < VisemeCount; v++) open += Mathf.Clamp01(weights[v]) * Openness[v];
            return Mathf.Clamp01(open);
        }

        void ApplyBones(float[] weights)
        {
            if (!HasBonePoses || boneRest == null) return;
            int count = bones.Length;
            for (int b = 0; b < count; b++)
            {
                var bone = bones[b];
                if (bone == null) continue;
                var silence = poses[b];
                Vector3 position = boneRest[b].position;
                Quaternion rotation = boneRest[b].rotation;
                for (int v = 1; v < VisemeCount; v++)
                {
                    float w = Mathf.Clamp01(weights[v]);
                    if (w <= 0f) continue;
                    var pose = poses[v * count + b];
                    position += (pose.position - silence.position) * w;
                    var delta = Quaternion.Inverse(Normal(silence.rotation)) * Normal(pose.rotation);
                    rotation *= Quaternion.Slerp(Quaternion.identity, delta, w);
                }
                bone.localPosition = position;
                bone.localRotation = rotation;
            }
        }

        static Quaternion Normal(Quaternion q)
        {
            float m = Mathf.Sqrt(q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w);
            return m > 1e-6f && !float.IsNaN(m) ? new Quaternion(q.x / m, q.y / m, q.z / m, q.w / m) : Quaternion.identity;
        }

        void ApplySprite(float[] weights)
        {
            if (sprite == null || cells == null || cells.Length < VisemeCount) return;
            int strongest = 0;
            float best = 0.15f;
            for (int v = 1; v < VisemeCount; v++)
                if (weights[v] > best) { best = weights[v]; strongest = v; }
            int cols = Mathf.Clamp(columns, 1, 16), rowCount = Mathf.Clamp(rows, 1, 16);
            int cell = Mathf.Clamp(cells[strongest], 0, cols * rowCount - 1);
            if (cell == shownCell) return;
            shownCell = cell;
            block ??= new MaterialPropertyBlock();
            int slot = Mathf.Max(0, spriteMaterial);
            sprite.GetPropertyBlock(block, slot);
            float w = 1f / cols, h = 1f / rowCount;
            block.SetVector((string.IsNullOrEmpty(spriteProperty) ? "_BaseMap" : spriteProperty) + "_ST",
                new Vector4(w, h, (cell % cols) * w, 1f - (cell / cols + 1) * h));
            sprite.SetPropertyBlock(block, slot);
        }

        /// <summary>What keeps it off an avatar rooted at <paramref name="root"/>, or null.</summary>
        public string Problem(Transform root)
        {
            if (transform != root) return "BS Avatar Face is on \"" + name + "\". It belongs on the avatar's root.";
            bool Inside(Component c) => c == null || c.transform == root || c.transform.IsChildOf(root);
            if (!Inside(mouth) || !Inside(jaw) || !Inside(sprite)) return "BS Avatar Face points at something outside the avatar.";
            if (bones != null)
            {
                if (bones.Length > MaxBones) return $"BS Avatar Face poses {bones.Length} bones; up to {MaxBones} may.";
                foreach (var b in bones) if (!Inside(b)) return "BS Avatar Face poses a bone outside the avatar.";
                if (bones.Length > 0 && (poses == null || poses.Length != bones.Length * VisemeCount))
                    return "BS Avatar Face's bone poses don't match its bones: set them again in the Face tab.";
            }
            if (shapes != null && shapes.Length > VisemeCount * 8) return "BS Avatar Face moves too many shapes.";
            if (jawOpen < 0f || jawOpen > MaxJawOpen) return $"BS Avatar Face opens the jaw {jawOpen:0}°; up to {MaxJawOpen:0}° may.";
            if (columns < 1 || rows < 1 || columns * rows > MaxCells) return $"BS Avatar Face's mouth atlas has {columns}×{rows} cells; up to {MaxCells} may.";
            return null;
        }

        /// <summary>
        /// The viseme a blendshape's name stands for (Oculus, Ready Player Me, VRChat, VRoid and vowel spellings), or -1.
        /// </summary>
        public static int VisemeOf(string shapeName)
        {
            if (string.IsNullOrWhiteSpace(shapeName)) return -1;
            string key = shapeName.Trim();
            int dot = key.LastIndexOf('.');
            if (dot >= 0 && key.StartsWith("blendShape", StringComparison.OrdinalIgnoreCase)) key = key.Substring(dot + 1);
            foreach (var prefix in Prefixes)
                if (key.Length > prefix.Length && key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                {
                    key = key.Substring(prefix.Length);
                    break;
                }
            for (int v = 0; v < VisemeCount; v++)
                if (string.Equals(key, VisemeNames[v], StringComparison.OrdinalIgnoreCase)) return v;
            switch (key.ToUpperInvariant())
            {
                case "A": return 10;
                case "I": return 12;
                case "U": return 14;
                case "O": return 13;
                case "N": return 8;
                case "SILENCE": case "NEUTRAL": return 0;
            }
            return -1;
        }

        static readonly string[] Prefixes = { "viseme_", "viseme.", "viseme/", "vrc.v_", "fcl_mth_", "v_", "mouth_", "lip_" };
    }
}
