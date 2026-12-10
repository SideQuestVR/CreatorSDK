using System;
using UnityEngine;

namespace BS
{
    /// <summary>
    /// On the root of a custom avatar: how it walks, runs, turns, crouches and jumps. It starts from one of the app's
    /// locomotion styles and replaces any of that style's clips with the avatar's own humanoid clips, slot by slot; a slot
    /// it leaves empty plays the style's clip. The slots are the app's locomotion blend tree. Each own clip carries its travel
    /// speed (or turn rate), measured by the Avatar Creator on this avatar, so the feet match the ground. The Avatar Creator adds it.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("")]
    public sealed class BSAvatarLocomotion : MonoBehaviour
    {
        /// <summary>The app's locomotion styles: the clips a slot left empty plays.</summary>
        public enum Style { Male, Female, Robot, Zombie }

        /// <summary>The app's locomotion blend tree, one clip each.</summary>
        public enum Slot
        {
            Idle, Walk, Jog, Run, WalkBack,
            StrafeWalkLeft, StrafeWalkRight, StrafeRunLeft, StrafeRunRight,
            TurnLeft, TurnRight,
            CrouchIdle, CrouchWalk,
            JumpStart, Fall, Land,
        }

        [Serializable]
        public struct Clip
        {
            public Slot slot;
            public AnimationClip clip;
            /// <summary>
            /// Metres per second at human scale 1 for a moving slot, degrees per second for a turn; 0 for one that stays put
            /// or wasn't measured (the style's speed is used then).
            /// </summary>
            public float speed;
        }

        public const int SlotCount = 16;
        public const float MaxSeconds = 30f;
        /// <summary>Fastest a moving slot may travel (m/s at human scale 1), and a turn may turn (degrees/s).</summary>
        public const float MaxSpeed = 12f, MaxTurnRate = 720f;

        public Style style;
        public Clip[] clips = Array.Empty<Clip>();

        /// <summary>The slot's name in the app's locomotion controller and style set.</summary>
        public static string AppName(Slot slot) => slot switch
        {
            Slot.StrafeWalkLeft => "StrafeWalk_Left",
            Slot.StrafeWalkRight => "StrafeWalk_Right",
            Slot.StrafeRunLeft => "StrafeRun_Left",
            Slot.StrafeRunRight => "StrafeRun_Right",
            Slot.TurnLeft => "Turn_Left",
            Slot.TurnRight => "Turn_Right",
            _ => slot.ToString(),
        };

        /// <summary>Whether a slot moves the avatar along (its speed is m/s), turns it (degrees/s), or neither.</summary>
        public static bool Travels(Slot slot) => slot is Slot.Walk or Slot.Jog or Slot.Run or Slot.WalkBack or Slot.StrafeWalkLeft
            or Slot.StrafeWalkRight or Slot.StrafeRunLeft or Slot.StrafeRunRight or Slot.CrouchWalk;

        public static bool Turns(Slot slot) => slot is Slot.TurnLeft or Slot.TurnRight;

        /// <summary>The avatar's own clip for <paramref name="slot"/>; null: the style's.</summary>
        public AnimationClip For(Slot slot)
        {
            if (clips == null) return null;
            foreach (var entry in clips)
                if (entry.slot == slot && entry.clip != null) return entry.clip;
            return null;
        }

        /// <summary>The measured speed of the avatar's own clip for <paramref name="slot"/>; 0: none, or the style's.</summary>
        public float SpeedOf(Slot slot)
        {
            if (clips == null) return 0f;
            foreach (var entry in clips)
                if (entry.slot == slot && entry.clip != null) return entry.speed;
            return 0f;
        }

        /// <summary>What keeps this from working, in plain words; null when nothing does. Checked on the prefab and before it loads.</summary>
        public string Problem()
        {
            if (!Enum.IsDefined(typeof(Style), style)) return "Its locomotion has no style.";
            if (clips == null) return null;
            if (clips.Length > SlotCount) return $"Its locomotion has {clips.Length} clips; there are {SlotCount} slots.";
            var seen = new bool[SlotCount];
            foreach (var entry in clips)
            {
                if (!Enum.IsDefined(typeof(Slot), entry.slot)) return "Its locomotion has a clip in a slot that doesn't exist.";
                var label = "The " + ObjectName(entry.slot) + " slot";
                if (seen[(int)entry.slot]) return label + " has two clips.";
                seen[(int)entry.slot] = true;
                if (entry.clip == null) continue;
                if (!entry.clip.humanMotion) return label + "'s clip \"" + entry.clip.name + "\" isn't humanoid: set its model's Rig to Humanoid.";
                if (!(entry.clip.length > 0f) || entry.clip.length > MaxSeconds)
                    return label + "'s clip is " + entry.clip.length.ToString("0.#") + " s long; a locomotion clip may be up to " + MaxSeconds.ToString("0") + " s.";
                if (entry.clip.events != null && entry.clip.events.Length > 0) return label + "'s clip has events; a locomotion clip only moves the body.";
                var most = Turns(entry.slot) ? MaxTurnRate : MaxSpeed;
                if (float.IsNaN(entry.speed) || entry.speed < 0f || entry.speed > most) return label + "'s speed is out of range: measure it again in the Avatar Creator.";
            }
            return null;
        }

        /// <summary>"strafe walk left" for <see cref="Slot.StrafeWalkLeft"/>.</summary>
        public static string ObjectName(Slot slot)
        {
            var name = slot.ToString();
            var spaced = new System.Text.StringBuilder(name.Length + 4);
            for (int i = 0; i < name.Length; i++)
            {
                if (i > 0 && char.IsUpper(name[i])) spaced.Append(' ');
                spaced.Append(char.ToLowerInvariant(name[i]));
            }
            return spaced.ToString();
        }
    }
}
