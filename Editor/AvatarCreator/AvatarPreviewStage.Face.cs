using System.Collections.Generic;
using UnityEngine;

namespace BS.AvatarCreator
{
    /// <summary>
    /// The preview's face: Talk runs a spoken phrase's visemes through the avatar's <see cref="BSAvatarFace"/>, as the app's lip
    /// sync does; Eyes blinks with its blink shapes and glances about with its eye bones. Both after the body is posed.
    /// </summary>
    internal sealed partial class AvatarPreviewStage
    {
        internal bool Talk, Eyes;

        /// <summary>A viseme held on the face (index in <see cref="BSAvatarFace.VisemeNames"/>); -1 for none. Talk wins over it.</summary>
        internal int Viseme = -1;

        /// <summary>"Hello, nice to meet you, welcome to my world", as visemes and seconds; then a pause.</summary>
        static readonly (int viseme, float seconds)[] Phrase =
        {
            (5, 0.07f), (11, 0.1f), (4, 0.06f), (13, 0.16f), (0, 0.12f),
            (8, 0.07f), (10, 0.12f), (7, 0.09f), (14, 0.05f), (12, 0.08f), (4, 0.06f), (14, 0.1f), (1, 0.07f), (12, 0.12f), (4, 0.06f), (0, 0.15f),
            (14, 0.07f), (11, 0.08f), (4, 0.05f), (5, 0.06f), (10, 0.1f), (1, 0.07f), (4, 0.05f), (14, 0.08f), (1, 0.06f), (10, 0.1f),
            (14, 0.07f), (11, 0.12f), (9, 0.07f), (4, 0.08f), (0, 0.6f),
        };

        GameObject faceOf;
        BSAvatarFace face;
        readonly float[] talkWeights = new float[BSAvatarFace.VisemeCount];
        float talkTime;
        bool faceShown;

        List<(SkinnedMeshRenderer mesh, int index, float weight)> blinks;
        Transform[] eyeBones;
        Quaternion[] eyeRest;
        float blinkAt = 2f, blinkTime = -1f, glanceAt, eyeClock;
        Vector2 glance, glanceNow;
        bool eyesShown;

        /// <summary>The avatar's saved mouth, when it has one.</summary>
        internal bool CanTalk { get { BindFace(); return face != null && face.HasMouth; } }

        /// <summary>Blink shapes or eye bones to move.</summary>
        internal bool CanMoveEyes { get { BindFace(); return (blinks != null && blinks.Count > 0) || eyeBones != null; } }

        void BindFace()
        {
            if (faceOf == instance) return;
            faceOf = instance;
            face = null;
            blinks = null;
            eyeBones = null;
            faceShown = eyesShown = false;
            if (instance == null) return;
            face = instance.GetComponent<BSAvatarFace>();
            if (face != null) face.Bind();
            blinks = FaceSetup.BlinkShapes(instance, Source);
            if (animator != null && animator.avatar != null && animator.avatar.isHuman)
            {
                var left = animator.GetBoneTransform(HumanBodyBones.LeftEye);
                var right = animator.GetBoneTransform(HumanBodyBones.RightEye);
                if (left != null || right != null)
                {
                    eyeBones = new[] { left, right };
                    eyeRest = new[] { left != null ? left.localRotation : Quaternion.identity, right != null ? right.localRotation : Quaternion.identity };
                }
            }
        }

        void TickFace(float dt)
        {
            BindFace();
            if (instance == null) return;
            if (face != null)
            {
                if (Talk)
                {
                    talkTime += dt;
                    float total = 0f;
                    foreach (var p in Phrase) total += p.seconds;
                    float t = talkTime % total;
                    int now = 0;
                    foreach (var p in Phrase)
                    {
                        if (t < p.seconds) { now = p.viseme; break; }
                        t -= p.seconds;
                    }
                    // Eased toward the viseme now, as the app's lip sync eases its weights.
                    float ease = 1f - Mathf.Exp(-dt * 28f);
                    for (int v = 0; v < talkWeights.Length; v++) talkWeights[v] = Mathf.Lerp(talkWeights[v], v == now && v != 0 ? 1f : 0f, ease);
                    face.Apply(talkWeights);
                    faceShown = true;
                }
                else if (Viseme >= 0)
                {
                    float ease = 1f - Mathf.Exp(-dt * 28f);
                    for (int v = 0; v < talkWeights.Length; v++) talkWeights[v] = Mathf.Lerp(talkWeights[v], v == Viseme && v != 0 ? 1f : 0f, ease);
                    face.Apply(talkWeights);
                    faceShown = true;
                }
                else if (faceShown)
                {
                    System.Array.Clear(talkWeights, 0, talkWeights.Length);
                    face.Clear();
                    faceShown = false;
                }
            }
            if (Eyes) MoveEyes(dt);
            else if (eyesShown) StillEyes();
        }

        void MoveEyes(float dt)
        {
            eyesShown = true;
            eyeClock += dt;
            float closed = 0f;
            if (blinkTime >= 0f)
            {
                blinkTime += dt;
                // Down in 70 ms, up in 110.
                closed = blinkTime < 0.07f ? blinkTime / 0.07f : Mathf.Clamp01(1f - (blinkTime - 0.07f) / 0.11f);
                if (blinkTime > 0.18f) blinkTime = -1f;
            }
            else if (eyeClock >= blinkAt)
            {
                blinkTime = 0f;
                blinkAt = eyeClock + Random.Range(2f, 5f);
            }
            if (blinks != null)
                foreach (var (mesh, index, weight) in blinks)
                    if (mesh != null) mesh.SetBlendShapeWeight(index, 100f * weight * closed);
            if (eyeBones == null || instance == null) return;
            if (eyeClock >= glanceAt)
            {
                glance = new Vector2(Random.Range(-12f, 12f), Random.Range(-5f, 6f));
                if (Random.value < 0.4f) glance = Vector2.zero;
                glanceAt = eyeClock + Random.Range(0.6f, 2.2f);
            }
            // Saccades are quick: most of the way in about 50 ms.
            glanceNow = Vector2.Lerp(glanceNow, glance, 1f - Mathf.Exp(-dt * 40f));
            var up = instance.transform.up;
            var right = instance.transform.right;
            for (int i = 0; i < eyeBones.Length; i++)
            {
                var eye = eyeBones[i];
                if (eye == null) continue;
                eye.localRotation = eyeRest[i];
                eye.rotation = Quaternion.AngleAxis(glanceNow.x, up) * Quaternion.AngleAxis(-glanceNow.y, right) * eye.rotation;
            }
        }

        void StillEyes()
        {
            eyesShown = false;
            blinkTime = -1f;
            if (blinks != null)
                foreach (var (mesh, index, _) in blinks)
                    if (mesh != null) mesh.SetBlendShapeWeight(index, 0f);
            if (eyeBones != null)
                for (int i = 0; i < eyeBones.Length; i++)
                    if (eyeBones[i] != null) eyeBones[i].localRotation = eyeRest[i];
        }
    }
}
