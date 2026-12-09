using System.Collections.Generic;
using SideQuest.FlexaBody;
using UnityEngine;

namespace BS.AvatarCreator
{
    /// <summary>
    /// Closes both hands into the app's fist and looks at each finger (not the thumb): every joint should bend the same
    /// way as the hand's other joints, and the fingertip should come in towards the wrist. A finger whose joint bends
    /// the other way has a rolled or mirrored bone; one that doesn't close has its joints' axes off.
    /// </summary>
    internal static class FingerCheck
    {
        static readonly string[] Fingers = { "thumb", "index finger", "middle finger", "ring finger", "little finger" };
        static readonly string[] Joints = { "knuckle", "middle joint", "end joint" };
        const float MinBend = 15f;

        /// <summary>Problems on the copy whose finger bones <paramref name="poses"/> holds; the bones are left as found.</summary>
        internal static List<string> Problems(HandGesturePoses poses, Transform[] hands, int flat, int fist)
        {
            var problems = new List<string>();
            int bones = poses.Bones.GetLength(1);
            var saved = new Quaternion[2, bones];
            for (int s = 0; s < 2; s++)
                for (int b = 0; b < bones; b++)
                    if (poses.Bones[s, b] != null) saved[s, b] = poses.Bones[s, b].localRotation;
            // Each fingertip in its end bone's own frame (as the app's hand rig finds it), so the end joint's bend counts.
            var tipLocal = new Vector3[2, 5];
            for (int s = 0; s < 2; s++)
                for (int f = 0; f < 5; f++)
                {
                    var end = poses.Bones[s, f * 3 + 2];
                    if (end == null) continue;
                    tipLocal[s, f] = Quaternion.Inverse(saved[s, f * 3 + 2]) * end.localPosition * 0.75f;
                }
            try
            {
                for (int side = 0; side < 2; side++)
                {
                    var hand = hands[side];
                    if (hand == null || !poses.Posed(side)) continue;
                    poses.Apply(side, flat);
                    var open = Tips(poses, side, tipLocal);
                    poses.Apply(side, fist);
                    var closed = Tips(poses, side, tipLocal);

                    // The hand's own closing axis: the mean of every finger joint's bend axis.
                    var axes = new Vector3[5, 3];
                    var angles = new float[5, 3];
                    var mean = Vector3.zero;
                    for (int f = 1; f < 5; f++)
                    {
                        if (poses.Bones[side, f * 3] == null) continue;
                        var previous = hand.position;
                        for (int j = 0; j < 3; j++)
                        {
                            var joint = poses.Bones[side, f * 3 + j].position;
                            var next = j < 2 ? poses.Bones[side, f * 3 + j + 1].position : closed[f];
                            var into = joint - previous;
                            var outOf = next - joint;
                            axes[f, j] = Vector3.Cross(into, outOf).normalized;
                            angles[f, j] = Vector3.Angle(into, outOf);
                            if (angles[f, j] > MinBend) mean += axes[f, j];
                            previous = joint;
                        }
                    }
                    if (mean.sqrMagnitude < 1e-6f) continue;
                    mean.Normalize();
                    var hand_ = side == 0 ? "Left" : "Right";
                    for (int f = 1; f < 5; f++)
                    {
                        if (poses.Bones[side, f * 3] == null) continue;
                        for (int j = 0; j < 3; j++)
                            if (angles[f, j] > MinBend && Vector3.Dot(axes[f, j], mean) < -0.3f)
                                problems.Add($"{hand_} {Fingers[f]} bends backwards at its {Joints[j]} in a fist.");
                        float length = 0f;
                        for (int j = 0; j < 2; j++)
                            length += Vector3.Distance(poses.Bones[side, f * 3 + j].position, poses.Bones[side, f * 3 + j + 1].position);
                        float inwards = Vector3.Distance(open[f], hand.position) - Vector3.Distance(closed[f], hand.position);
                        if (length > 1e-4f && inwards < 0.3f * length)
                            problems.Add($"{hand_} {Fingers[f]} hardly closes in a fist.");
                    }
                }
            }
            finally
            {
                for (int s = 0; s < 2; s++)
                    for (int b = 0; b < bones; b++)
                        if (poses.Bones[s, b] != null) poses.Bones[s, b].localRotation = saved[s, b];
            }
            return problems;
        }

        static Vector3[] Tips(HandGesturePoses poses, int side, Vector3[,] tipLocal)
        {
            var tips = new Vector3[5];
            for (int f = 0; f < 5; f++)
                if (poses.Bones[side, f * 3 + 2] != null) tips[f] = poses.Bones[side, f * 3 + 2].TransformPoint(tipLocal[side, f]);
            return tips;
        }
    }
}
