using UnityEngine;

namespace BS.AvatarCreator
{
    /// <summary>Scripted headset and controller motion for the VR preview, in the rig's frame (floor at y 0, facing +z).</summary>
    internal static class MotionTracks
    {
        internal static readonly string[] Names = { "Stand", "Look around", "Reach high and low", "Crouch", "Lean", "Wave", "Turn in place", "Point and clap", "Walk with stick" };

        /// <summary>The track whose legs come from the walk clip while the play space moves forward.</summary>
        internal const int Walk = 8;

        /// <summary>The Idle preview's track (not in <see cref="Names"/>): arms hanging, the controllers pointing down so the wrists stay straight.</summary>
        internal const int Idle = 9;

        /// <summary>Seconds one round of the track takes; the preview loops it.</summary>
        internal static float Length(int track) => track switch
        {
            1 => 6f,
            2 => 6f,
            3 => 4f,
            4 => 6f,
            5 => 3f,
            6 => 8f,
            7 => 4f,
            8 => 1f,
            _ => 4f,
        };

        /// <summary>Head and controllers at <paramref name="t"/> seconds for a player with eyes at <paramref name="eye"/> metres.</summary>
        internal static void Evaluate(int track, float t, float eye, out Pose head, out Pose left, out Pose right)
        {
            float phase = Mathf.Repeat(t / Length(track), 1f);
            float wave = Mathf.Sin(phase * Mathf.PI * 2f);
            float yaw = 0f, pitch = 0f, roll = 0f;
            var headAt = new Vector3(0f, eye, 0f);
            var l = Rest(eye, 0);
            var r = Rest(eye, 1);
            var lRot = Quaternion.Euler(-20f, 0f, 0f);
            var rRot = lRot;

            switch (track)
            {
                case 0:
                    headAt.y += 0.005f * wave;
                    break;
                case 1:
                    yaw = 70f * wave;
                    pitch = 25f * Mathf.Sin(phase * Mathf.PI * 4f);
                    break;
                case 2:
                {
                    // Up over the head for the first half, down to the floor for the second.
                    float up = Mathf.Clamp01(Mathf.Sin(phase * Mathf.PI * 2f));
                    float down = Mathf.Clamp01(-Mathf.Sin(phase * Mathf.PI * 2f));
                    headAt.y -= eye * 0.35f * down;
                    headAt.z += 0.15f * down;
                    pitch = -25f * up + 45f * down;
                    l = Vector3.Lerp(l, new Vector3(-0.2f, eye + 0.45f, 0.1f), up);
                    r = Vector3.Lerp(r, new Vector3(0.2f, eye + 0.45f, 0.1f), up);
                    l = Vector3.Lerp(l, new Vector3(-0.2f, 0.12f, 0.45f), down);
                    r = Vector3.Lerp(r, new Vector3(0.2f, 0.12f, 0.45f), down);
                    lRot = rRot = Quaternion.Euler(-80f * up + 60f * down, 0f, 0f);
                    break;
                }
                case 3:
                {
                    float crouch = 0.5f - 0.5f * Mathf.Cos(phase * Mathf.PI * 2f);
                    headAt.y -= eye * 0.42f * crouch;
                    headAt.z += 0.1f * crouch;
                    l += new Vector3(-0.05f, -eye * 0.3f * crouch, 0.25f * crouch);
                    r += new Vector3(0.05f, -eye * 0.3f * crouch, 0.25f * crouch);
                    break;
                }
                case 4:
                {
                    float side = Mathf.Sin(phase * Mathf.PI * 2f), front = Mathf.Sin(phase * Mathf.PI * 4f);
                    headAt += new Vector3(0.25f * side, -0.05f * Mathf.Abs(side) - 0.08f * Mathf.Max(0f, front), 0.25f * Mathf.Max(0f, front));
                    roll = -15f * side;
                    l += new Vector3(0.2f * side, 0f, 0.1f * Mathf.Max(0f, front));
                    r += new Vector3(0.2f * side, 0f, 0.1f * Mathf.Max(0f, front));
                    break;
                }
                case 5:
                    r = new Vector3(0.3f + 0.1f * wave, eye + 0.1f, 0.15f);
                    rRot = Quaternion.Euler(-70f, 0f, 35f * wave);
                    yaw = 8f * wave;
                    break;
                case 6:
                {
                    yaw = 360f * phase;
                    var turn = Quaternion.Euler(0f, yaw, 0f);
                    l = turn * l;
                    r = turn * r;
                    lRot = rRot = turn * lRot;
                    break;
                }
                case 7:
                {
                    // Point ahead with the right hand, then clap in front of the chest.
                    float clap = Mathf.Clamp01(-wave * 1.5f);
                    float point = Mathf.Clamp01(wave * 1.5f);
                    r = Vector3.Lerp(r, new Vector3(0.15f, eye - 0.15f, 0.55f), point);
                    rRot = Quaternion.Slerp(rRot, Quaternion.Euler(0f, 0f, 0f), point);
                    var gap = 0.02f + 0.1f * Mathf.Abs(Mathf.Sin(t * 9f));
                    var chest = new Vector3(0f, eye - 0.35f, 0.3f);
                    l = Vector3.Lerp(l, chest + new Vector3(-gap, 0f, 0f), clap);
                    r = Vector3.Lerp(r, chest + new Vector3(gap, 0f, 0f), clap);
                    lRot = Quaternion.Slerp(lRot, Quaternion.Euler(-30f, 0f, 90f), clap);
                    rRot = Quaternion.Slerp(rRot, Quaternion.Euler(-30f, 0f, -90f), clap);
                    break;
                }
                case Idle:
                {
                    // Breathing; the hands hang at the sides and sway a little with it.
                    headAt.y += 0.005f * wave;
                    l = new Vector3(-0.21f, eye * 0.5f, 0.03f + 0.01f * wave);
                    r = new Vector3(0.21f, eye * 0.5f, 0.03f + 0.01f * wave);
                    lRot = rRot = Quaternion.Euler(72f, 0f, 0f);
                    break;
                }
                case Walk:
                {
                    // Looking ahead, a slight bob twice per stride; hands swing a little against the steps.
                    headAt.y += 0.015f * Mathf.Cos(phase * Mathf.PI * 4f);
                    pitch = 5f;
                    l += new Vector3(0f, 0f, 0.08f * wave);
                    r += new Vector3(0f, 0f, -0.08f * wave);
                    break;
                }
            }
            head = new Pose(headAt, Quaternion.Euler(pitch, yaw, roll));
            left = new Pose(l, lRot);
            right = new Pose(r, rRot);
        }

        static Vector3 Rest(float eye, int side) => new Vector3(side == 0 ? -0.22f : 0.22f, eye * 0.56f, 0.12f);
    }
}
