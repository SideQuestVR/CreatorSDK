using System;
using System.Collections.Generic;
using UnityEngine;

namespace BS
{
    /// <summary>
    /// Lines a humanoid avatar's bones up with the SDK's robot in a T-pose, by direction only, so the two models' sizes and
    /// proportions don't matter. The robot is put in the T-pose first (<see cref="PoseRobot"/>); its bones' directions are then
    /// read (<see cref="Measure"/>) and the avatar's bones turned, parents first, until each points the robot's way
    /// (<see cref="Align"/>). Each bone's direction is from it to the next bone of its chain (a hand's to its middle finger; a
    /// fingertip's continues the bone before it, which has no bone after it to point at).
    /// <para>
    /// What it turns: the arms, hands and fingers, the legs and the feet. Upper arms, forearms, legs and fingers are swung,
    /// keeping their own twist; a hand also turns about its length until its palm faces the robot's way (palm down); a foot keeps
    /// how it lay against the ground (its pitch and roll) and only turns to point forward. The spine, neck, head, collarbones
    /// and toes are left as the model has them: FlexaBody reads them as the avatar's natural posture.
    /// </para>
    /// <para>
    /// The T-pose: arms straight out to the sides, level, with the elbows bent <see cref="ElbowBend"/> degrees backwards (a dead
    /// straight arm gives FlexaBody no plane to bend it in, and an arbitrary twist), palms down, the fingers straight along the
    /// hand, the thumbs as the robot has them, the legs straight down and the feet pointing forward.
    /// </para>
    /// </summary>
    internal static class AvatarAlignment
    {
        /// <summary>How a bone is turned onto its aim.</summary>
        internal enum Fit
        {
            /// <summary>The shortest turn that points it the aim's way: its twist stays.</summary>
            Swing,
            /// <summary>Points it the aim's way and turns it about its length to match the aim's second direction (a palm).</summary>
            Frame,
            /// <summary>Keeps how it lay against the root before anything moved (a foot on the ground) and turns it about the root's up only.</summary>
            Yaw,
        }

        /// <summary>Where one bone points, in its root's space: to the next bone, and (for a hand) across the palm.</summary>
        internal struct Aim
        {
            internal bool Valid;
            internal Vector3 Primary;
            internal bool HasSecondary;
            internal Vector3 Secondary;
        }

        /// <summary>The bend of each elbow in the T-pose, in degrees: the arm is level and straight out, the elbow a little behind.</summary>
        internal const float ElbowBend = 10f;

        static readonly HumanBodyBones[][] LeftFingers =
        {
            new[] { HumanBodyBones.LeftThumbProximal, HumanBodyBones.LeftThumbIntermediate, HumanBodyBones.LeftThumbDistal },
            new[] { HumanBodyBones.LeftIndexProximal, HumanBodyBones.LeftIndexIntermediate, HumanBodyBones.LeftIndexDistal },
            new[] { HumanBodyBones.LeftMiddleProximal, HumanBodyBones.LeftMiddleIntermediate, HumanBodyBones.LeftMiddleDistal },
            new[] { HumanBodyBones.LeftRingProximal, HumanBodyBones.LeftRingIntermediate, HumanBodyBones.LeftRingDistal },
            new[] { HumanBodyBones.LeftLittleProximal, HumanBodyBones.LeftLittleIntermediate, HumanBodyBones.LeftLittleDistal },
        };

        static readonly HumanBodyBones[][] RightFingers =
        {
            new[] { HumanBodyBones.RightThumbProximal, HumanBodyBones.RightThumbIntermediate, HumanBodyBones.RightThumbDistal },
            new[] { HumanBodyBones.RightIndexProximal, HumanBodyBones.RightIndexIntermediate, HumanBodyBones.RightIndexDistal },
            new[] { HumanBodyBones.RightMiddleProximal, HumanBodyBones.RightMiddleIntermediate, HumanBodyBones.RightMiddleDistal },
            new[] { HumanBodyBones.RightRingProximal, HumanBodyBones.RightRingIntermediate, HumanBodyBones.RightRingDistal },
            new[] { HumanBodyBones.RightLittleProximal, HumanBodyBones.RightLittleIntermediate, HumanBodyBones.RightLittleDistal },
        };

        /// <summary>The bones it turns, parents first, and how.</summary>
        internal static readonly IReadOnlyList<(HumanBodyBones Bone, Fit Fit)> Order = BuildOrder();

        /// <summary>For each bone: the bones its direction points at, the first that exists (a hand: its middle finger).</summary>
        static readonly Dictionary<HumanBodyBones, HumanBodyBones> Next = new Dictionary<HumanBodyBones, HumanBodyBones>();

        /// <summary>For a bone with nothing after it (a fingertip): the bone before it, whose way of pointing at it it continues.</summary>
        static readonly Dictionary<HumanBodyBones, HumanBodyBones> Before = new Dictionary<HumanBodyBones, HumanBodyBones>();

        static AvatarAlignment()
        {
            foreach (var left in new[] { true, false })
            {
                Next[Side(left, "UpperArm")] = Side(left, "LowerArm");
                Next[Side(left, "LowerArm")] = Side(left, "Hand");
                Before[Side(left, "Hand")] = Side(left, "LowerArm");
                Next[Side(left, "UpperLeg")] = Side(left, "LowerLeg");
                Next[Side(left, "LowerLeg")] = Side(left, "Foot");
                Next[Side(left, "Foot")] = Side(left, "Toes");
                Before[Side(left, "Foot")] = Side(left, "LowerLeg");
                Before[Side(left, "Toes")] = Side(left, "Foot");
                foreach (var finger in left ? LeftFingers : RightFingers)
                {
                    Next[finger[0]] = finger[1];
                    Next[finger[1]] = finger[2];
                    Before[finger[2]] = finger[1];
                }
            }
        }

        static List<(HumanBodyBones, Fit)> BuildOrder()
        {
            var order = new List<(HumanBodyBones, Fit)>();
            foreach (var left in new[] { true, false })
            {
                order.Add((Side(left, "UpperArm"), Fit.Swing));
                order.Add((Side(left, "LowerArm"), Fit.Swing));
                order.Add((Side(left, "Hand"), Fit.Frame));
                foreach (var finger in left ? LeftFingers : RightFingers)
                {
                    foreach (var bone in finger) order.Add((bone, Fit.Swing));
                }
            }
            foreach (var left in new[] { true, false })
            {
                order.Add((Side(left, "UpperLeg"), Fit.Swing));
                order.Add((Side(left, "LowerLeg"), Fit.Swing));
                order.Add((Side(left, "Foot"), Fit.Yaw));
            }
            return order;
        }

        static HumanBodyBones Side(bool left, string part) => (HumanBodyBones)Enum.Parse(typeof(HumanBodyBones), (left ? "Left" : "Right") + part);

        // ------------------------------------------------------------------------------------------------------ the T-pose

        /// <summary>The T-pose's aims, in the root's space (+Z forward, +Y up, the model's left at -X). Thumbs have none: they stay as they are.</summary>
        internal static Aim[] TPose()
        {
            var aims = new Aim[(int)HumanBodyBones.LastBone];
            var half = ElbowBend * 0.5f * Mathf.Deg2Rad;
            foreach (var left in new[] { true, false })
            {
                var outward = left ? -1f : 1f;
                var along = new Vector3(outward, 0f, 0f);
                // The elbow behind the line from shoulder to wrist: the upper arm a little back, the forearm as much forward.
                aims[(int)Side(left, "UpperArm")] = Aiming(new Vector3(outward * Mathf.Cos(half), 0f, -Mathf.Sin(half)));
                aims[(int)Side(left, "LowerArm")] = Aiming(new Vector3(outward * Mathf.Cos(half), 0f, Mathf.Sin(half)));
                // Palm down: across the palm, from the little finger to the index finger, is forward.
                aims[(int)Side(left, "Hand")] = new Aim { Valid = true, Primary = along, HasSecondary = true, Secondary = Vector3.forward };
                var fingers = left ? LeftFingers : RightFingers;
                for (var finger = 1; finger < fingers.Length; finger++)
                {
                    foreach (var bone in fingers[finger]) aims[(int)bone] = Aiming(along);
                }
                aims[(int)Side(left, "UpperLeg")] = Aiming(Vector3.down);
                aims[(int)Side(left, "LowerLeg")] = Aiming(Vector3.down);
                aims[(int)Side(left, "Foot")] = Aiming(Vector3.forward);
            }
            return aims;
        }

        static Aim Aiming(Vector3 direction) => new Aim { Valid = true, Primary = direction.normalized };

        /// <summary>Puts the SDK's robot (its root and humanoid bones) in the T-pose. Returns how many bones it turned.</summary>
        internal static int PoseRobot(Transform root, Transform[] bones) => Align(root, bones, TPose());

        // ------------------------------------------------------------------------------------------------- read and turn

        /// <summary>Where each of the bones it turns points now, in <paramref name="root"/>'s space: the aims another avatar is lined up to.</summary>
        internal static Aim[] Measure(Transform root, Transform[] bones)
        {
            var aims = new Aim[(int)HumanBodyBones.LastBone];
            if (root == null || bones == null) return aims;
            var toRoot = Quaternion.Inverse(root.rotation);
            foreach (var (bone, fit) in Order)
            {
                if (!TryPrimary(bones, bone, out var primary)) continue;
                var aim = new Aim { Valid = true, Primary = toRoot * primary };
                if (fit == Fit.Frame && TrySecondary(bones, bone, out var secondary))
                {
                    aim.HasSecondary = true;
                    aim.Secondary = toRoot * secondary;
                }
                aims[(int)bone] = aim;
            }
            return aims;
        }

        /// <summary>
        /// Turns the bones of the avatar at <paramref name="root"/> onto <paramref name="aims"/> (in the root's space), parents
        /// first. A bone, or the bone it points at, that the avatar doesn't have is left as it is. Doing it twice changes nothing
        /// more. Returns how many bones it turned.
        /// </summary>
        internal static int Align(Transform root, Transform[] bones, Aim[] aims)
        {
            if (root == null || bones == null || aims == null) return 0;
            var count = Math.Min(bones.Length, aims.Length);
            // Each foot as it lay against the root before the legs above it moved.
            var lay = new Dictionary<HumanBodyBones, Quaternion>();
            foreach (var (bone, fit) in Order)
            {
                if (fit == Fit.Yaw && (int)bone < count && bones[(int)bone] != null) lay[bone] = Quaternion.Inverse(root.rotation) * bones[(int)bone].rotation;
            }

            var turned = 0;
            foreach (var (bone, fit) in Order)
            {
                var index = (int)bone;
                if (index >= count) continue;
                var transform = bones[index];
                var aim = aims[index];
                if (transform == null || transform == root || !aim.Valid) continue;
                var want = root.rotation * aim.Primary;
                switch (fit)
                {
                    case Fit.Swing:
                    {
                        if (!TryPrimary(bones, bone, out var have)) continue;
                        transform.rotation = Quaternion.FromToRotation(have, want) * transform.rotation;
                        break;
                    }
                    case Fit.Frame:
                    {
                        if (!TryPrimary(bones, bone, out var have)) continue;
                        if (aim.HasSecondary && TrySecondary(bones, bone, out var across)
                            && TryFrame(have, across, out var from) && TryFrame(want, root.rotation * aim.Secondary, out var to))
                            transform.rotation = to * Quaternion.Inverse(from) * transform.rotation;
                        else
                            transform.rotation = Quaternion.FromToRotation(have, want) * transform.rotation;
                        break;
                    }
                    case Fit.Yaw:
                    {
                        if (lay.TryGetValue(bone, out var lain)) transform.rotation = root.rotation * lain;
                        if (!TryPrimary(bones, bone, out var have)) continue;
                        var up = root.rotation * Vector3.up;
                        var flatHave = Vector3.ProjectOnPlane(have, up);
                        var flatWant = Vector3.ProjectOnPlane(want, up);
                        if (flatHave.sqrMagnitude < 1e-6f || flatWant.sqrMagnitude < 1e-6f) continue;
                        transform.rotation = Quaternion.AngleAxis(Vector3.SignedAngle(flatHave, flatWant, up), up) * transform.rotation;
                        break;
                    }
                }
                turned++;
            }
            return turned;
        }

        /// <summary>The world direction <paramref name="bone"/> points: to the next bone of its chain, or continuing the bone before it.</summary>
        internal static bool TryPrimary(Transform[] bones, HumanBodyBones bone, out Vector3 direction)
        {
            direction = default;
            var transform = At(bones, bone);
            if (transform == null || !TryTip(bones, bone, out var tip)) return false;
            var towards = tip - transform.position;
            if (towards.sqrMagnitude < 1e-12f) return false;
            direction = towards.normalized;
            return true;
        }

        /// <summary>A hand's second direction: across its palm, from the little finger's side to the index finger's (world).</summary>
        internal static bool TrySecondary(Transform[] bones, HumanBodyBones bone, out Vector3 direction)
        {
            direction = default;
            HumanBodyBones[][] fingers;
            if (bone == HumanBodyBones.LeftHand) fingers = LeftFingers;
            else if (bone == HumanBodyBones.RightHand) fingers = RightFingers;
            else return false;
            // Thumb side first: index, middle, ring, little.
            var pairs = new[] { (1, 4), (1, 3), (2, 4), (1, 2), (2, 3), (3, 4) };
            foreach (var (thumbSide, littleSide) in pairs)
            {
                var a = At(bones, fingers[thumbSide][0]);
                var b = At(bones, fingers[littleSide][0]);
                if (a == null || b == null) continue;
                var across = a.position - b.position;
                if (across.sqrMagnitude < 1e-12f) continue;
                direction = across.normalized;
                return true;
            }
            return false;
        }

        static bool TryTip(Transform[] bones, HumanBodyBones bone, out Vector3 tip)
        {
            tip = default;
            if (bone == HumanBodyBones.LeftHand || bone == HumanBodyBones.RightHand)
            {
                var fingers = bone == HumanBodyBones.LeftHand ? LeftFingers : RightFingers;
                var middle = At(bones, fingers[2][0]);
                if (middle != null)
                {
                    tip = middle.position;
                    return true;
                }
                // The other fingers' middle.
                var sum = Vector3.zero;
                var found = 0;
                foreach (var finger in new[] { 1, 3, 4 })
                {
                    var proximal = At(bones, fingers[finger][0]);
                    if (proximal == null) continue;
                    sum += proximal.position;
                    found++;
                }
                if (found > 0)
                {
                    tip = sum / found;
                    return true;
                }
            }
            else if (Next.TryGetValue(bone, out var next))
            {
                var after = At(bones, next);
                if (after != null)
                {
                    tip = after.position;
                    return true;
                }
            }
            return TryContinued(bones, bone, out tip);
        }

        /// <summary>
        /// Where a bone with no next bone would point: the bone before it points at it along some axis of its own (a model's bones
        /// point the same way along their own axes); the same axis of this bone, as long.
        /// </summary>
        static bool TryContinued(Transform[] bones, HumanBodyBones bone, out Vector3 tip)
        {
            tip = default;
            var transform = At(bones, bone);
            if (transform == null || !Before.TryGetValue(bone, out var before)) return false;
            var previous = At(bones, before);
            if (previous == null) return false;
            var offset = transform.position - previous.position;
            if (offset.sqrMagnitude < 1e-12f) return false;
            tip = transform.position + transform.rotation * (Quaternion.Inverse(previous.rotation) * offset);
            return true;
        }

        static bool TryFrame(Vector3 primary, Vector3 secondary, out Quaternion frame)
        {
            frame = Quaternion.identity;
            var across = Vector3.ProjectOnPlane(secondary, primary);
            if (primary.sqrMagnitude < 1e-12f || across.sqrMagnitude < 1e-6f * secondary.sqrMagnitude) return false;
            frame = Quaternion.LookRotation(primary, across);
            return true;
        }

        static Transform At(Transform[] bones, HumanBodyBones bone)
        {
            var index = (int)bone;
            return bones != null && index >= 0 && index < bones.Length ? bones[index] : null;
        }

        // ------------------------------------------------------------------------------------------------------- mirror

        /// <summary>A turn in the root's space, mirrored left for right (across the root's YZ plane).</summary>
        internal static Quaternion Mirrored(Quaternion turn) => new Quaternion(turn.x, -turn.y, -turn.z, turn.w);

        /// <summary>The same bone on the other side (LeftHand and RightHand); false for one in the middle.</summary>
        internal static bool TryOpposite(HumanBodyBones bone, out HumanBodyBones opposite)
        {
            opposite = bone;
            var name = bone.ToString();
            string other;
            if (name.StartsWith("Left", StringComparison.Ordinal)) other = "Right" + name.Substring(4);
            else if (name.StartsWith("Right", StringComparison.Ordinal)) other = "Left" + name.Substring(5);
            else return false;
            return Enum.TryParse(other, out opposite);
        }
    }
}
