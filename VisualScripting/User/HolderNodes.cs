using Unity.VisualScripting;
using UnityEngine;

namespace BS.VisualScripting
{
    /// <summary>
    /// Whether the player on this device holds this object, and in which hand. On every copy: each player's copy answers for
    /// them. Nothing is held in a world's graph unless the app says so.
    /// </summary>
    [UnitTitle("Is Held By Me")]
    [UnitShortTitle("Held By Me")]
    [UnitCategory("BS\\Holder")]
    [TypeIcon(typeof(BSObjectId))]
    public class IsHeldByMe : Unit
    {
        [DoNotSerialize]
        public ValueOutput held;

        [DoNotSerialize]
        public ValueOutput left;

        [DoNotSerialize]
        public ValueOutput right;

        protected override void Definition()
        {
            held = ValueOutput("Held By Me", flow => ContentHolder.IsHeldByMe(flow));
            left = ValueOutput("Left Hand", flow => (ContentHolder.HandsHolding(flow) & HeldHands.Left) != 0);
            right = ValueOutput("Right Hand", flow => (ContentHolder.HandsHolding(flow) & HeldHands.Right) != 0);
        }
    }

    /// <summary>
    /// Who holds this object, as a token that is the same on every device in this room and says nothing about who they are:
    /// compare it with one you kept to tell whether the same person picked it up again. Empty when nobody holds it.
    /// </summary>
    [UnitTitle("Holder Id")]
    [UnitShortTitle("Holder Id")]
    [UnitCategory("BS\\Holder")]
    [TypeIcon(typeof(BSObjectId))]
    public class HolderId : Unit
    {
        [DoNotSerialize]
        public ValueOutput id;

        [DoNotSerialize]
        public ValueOutput isHeld;

        protected override void Definition()
        {
            id = ValueOutput("Holder Id", flow => ContentHolder.HolderId(flow));
            isHeld = ValueOutput("Is Held", flow => ContentHolder.HolderId(flow).Length > 0);
        }
    }

    /// <summary>
    /// Where the head and hands of the player on this device are, in world space, while they hold this object. Has Pose is false,
    /// and everything else zero, when they don't. It never says where anyone else is.
    /// </summary>
    [UnitTitle("Holder Pose")]
    [UnitShortTitle("Holder Pose")]
    [UnitCategory("BS\\Holder")]
    [TypeIcon(typeof(BSObjectId))]
    public class HolderPose : Unit
    {
        [DoNotSerialize]
        public ValueOutput hasPose;

        [DoNotSerialize]
        public ValueOutput headPosition;

        [DoNotSerialize]
        public ValueOutput headRotation;

        [DoNotSerialize]
        public ValueOutput leftHandPosition;

        [DoNotSerialize]
        public ValueOutput leftHandRotation;

        [DoNotSerialize]
        public ValueOutput rightHandPosition;

        [DoNotSerialize]
        public ValueOutput rightHandRotation;

        protected override void Definition()
        {
            hasPose = ValueOutput("Has Pose", flow => ContentHolder.IsHeldByMe(flow));
            headPosition = ValueOutput("Head Position", flow => Position(flow, HolderPart.Head));
            headRotation = ValueOutput("Head Rotation", flow => Rotation(flow, HolderPart.Head));
            leftHandPosition = ValueOutput("Left Hand Position", flow => Position(flow, HolderPart.LeftHand));
            leftHandRotation = ValueOutput("Left Hand Rotation", flow => Rotation(flow, HolderPart.LeftHand));
            rightHandPosition = ValueOutput("Right Hand Position", flow => Position(flow, HolderPart.RightHand));
            rightHandRotation = ValueOutput("Right Hand Rotation", flow => Rotation(flow, HolderPart.RightHand));
        }

        static Vector3 Position(Flow flow, HolderPart part) =>
            ContentHolder.TryGetPose(flow, part, out var position, out _) ? position : Vector3.zero;

        static Quaternion Rotation(Flow flow, HolderPart part) =>
            ContentHolder.TryGetPose(flow, part, out _, out var rotation) ? rotation : Quaternion.identity;
    }

    /// <summary>
    /// A buzz in the hand that holds this object, on this device only: amplitude up to 0.5, up to half a second, up to ten a
    /// second. Played is false when nothing played (not held here, or too often).
    /// </summary>
    [UnitTitle("Holder Haptics")]
    [UnitShortTitle("Holder Haptics")]
    [UnitCategory("BS\\Holder")]
    [TypeIcon(typeof(BSObjectId))]
    public class HolderHaptics : Unit
    {
        [DoNotSerialize]
        public ControlInput inputTrigger;

        [DoNotSerialize]
        public ControlOutput outputTrigger;

        [DoNotSerialize]
        public ValueInput amplitude;

        [DoNotSerialize]
        public ValueInput duration;

        [DoNotSerialize]
        public ValueOutput played;

        protected override void Definition()
        {
            inputTrigger = ControlInput("", flow =>
            {
                flow.SetValue(played, ContentHolder.Haptic(flow, flow.GetValue<float>(amplitude), flow.GetValue<float>(duration)));
                return outputTrigger;
            });
            outputTrigger = ControlOutput("");
            amplitude = ValueInput("Amplitude", 0.3f);
            duration = ValueInput("Duration", 0.1f);
            played = ValueOutput<bool>("Played");

            Requirement(amplitude, inputTrigger);
            Requirement(duration, inputTrigger);
            Assignment(inputTrigger, played);
            Succession(inputTrigger, outputTrigger);
        }
    }
}
