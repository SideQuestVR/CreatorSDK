using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace BS.AvatarCreator
{
    /// <summary>
    /// A body recording made in the app (Menu > Debug > Body recording; FlexaBody's FlexableRecording CSV): the headset and
    /// controllers in tracking space, played back in the Move step's VR preview. Room-scale motion only: stick walking
    /// and turning (the rig's own moves) are left out.
    /// </summary>
    internal sealed class MotionRecording
    {
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        readonly List<float> times = new List<float>();
        readonly List<Pose> heads = new List<Pose>(), lefts = new List<Pose>(), rights = new List<Pose>();
        float eyeHeight = 1.6f;

        internal string Name { get; private set; }
        internal float Length => times.Count > 0 ? times[times.Count - 1] : 0f;
        /// <summary>How far the head moves over the whole recording, in metres: near zero for a desktop run.</summary>
        internal float HeadTravel { get; private set; }

        /// <summary>The app's recording folder on this machine.</summary>
        internal static string Folder =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData) + "Low", "SideQuest", "AltspaceVR", "FlexableRecordings");

        internal static MotionRecording Load(string path)
        {
            var recording = new MotionRecording { Name = Path.GetFileNameWithoutExtension(path) };
            using var reader = new StreamReader(path);
            var header = reader.ReadLine()?.Split(',');
            if (header == null) throw new InvalidDataException("The file is empty.");
            var col = new Dictionary<string, int>();
            for (int i = 0; i < header.Length; i++) col[header[i]] = i;
            foreach (var name in new[] { "t", "head_px", "lc_px", "rc_px" })
                if (!col.ContainsKey(name)) throw new InvalidDataException($"It isn't a body recording (no {name} column).");
            Vector3 low = Vector3.positiveInfinity, high = Vector3.negativeInfinity;
            string line;
            var sized = false;
            while ((line = reader.ReadLine()) != null)
            {
                var c = line.Split(',');
                if (c.Length < header.Length) continue;
                recording.times.Add(F(c, col, "t"));
                var head = P(c, col, "head");
                recording.heads.Add(head);
                recording.lefts.Add(P(c, col, "lc"));
                recording.rights.Add(P(c, col, "rc"));
                low = Vector3.Min(low, head.position);
                high = Vector3.Max(high, head.position);
                // 0 until FlexaBody's first estimate: take the first real one.
                if (!sized && col.ContainsKey("eye_height") && F(c, col, "eye_height") is var eye && eye > 0.5f)
                {
                    recording.eyeHeight = eye;
                    sized = true;
                }
            }
            if (recording.times.Count < 2) throw new InvalidDataException("It holds no samples.");
            recording.HeadTravel = (high - low).magnitude;
            return recording;
        }

        /// <summary>Head and controllers at <paramref name="t"/> (looped), sized for a player with eyes at <paramref name="eye"/> metres.</summary>
        internal void Evaluate(float t, float eye, out Pose head, out Pose left, out Pose right)
        {
            t = Mathf.Repeat(t, Mathf.Max(0.01f, Length));
            int b = times.BinarySearch(t);
            if (b < 0) b = ~b;
            b = Mathf.Clamp(b, 1, times.Count - 1);
            int a = b - 1;
            float u = Mathf.InverseLerp(times[a], times[b], t);
            float scale = eye / eyeHeight;
            head = Scaled(Lerp(heads[a], heads[b], u), scale);
            left = Scaled(Lerp(lefts[a], lefts[b], u), scale);
            right = Scaled(Lerp(rights[a], rights[b], u), scale);
        }

        static Pose Scaled(Pose p, float s) => new Pose(p.position * s, p.rotation);
        static Pose Lerp(Pose a, Pose b, float u) => new Pose(Vector3.Lerp(a.position, b.position, u), Quaternion.Slerp(a.rotation, b.rotation, u));
        static float F(string[] c, Dictionary<string, int> col, string name) => float.Parse(c[col[name]], Inv);

        static Pose P(string[] c, Dictionary<string, int> col, string prefix)
        {
            var q = new Quaternion(F(c, col, prefix + "_qx"), F(c, col, prefix + "_qy"), F(c, col, prefix + "_qz"), F(c, col, prefix + "_qw"));
            if (q.x == 0f && q.y == 0f && q.z == 0f && q.w == 0f) q = Quaternion.identity;
            return new Pose(new Vector3(F(c, col, prefix + "_px"), F(c, col, prefix + "_py"), F(c, col, prefix + "_pz")), q.normalized);
        }
    }
}
