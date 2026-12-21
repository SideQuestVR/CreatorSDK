using Unity.VisualScripting;
using UnityEngine;

namespace BS.VisualScripting
{
    /// <summary>
    /// Where a linked object (from Find Linked Objects) is, in world space. Found is false, and the rest zero, once it is gone.
    /// It can't be moved or changed from here.
    /// </summary>
    [UnitTitle("Linked Object Pose")]
    [UnitShortTitle("Linked Object Pose")]
    [UnitCategory("BS\\Content")]
    [TypeIcon(typeof(BSObjectId))]
    public class LinkedObjectPose : Unit
    {
        [DoNotSerialize]
        public ValueInput linked;

        [DoNotSerialize]
        public ValueOutput found;

        [DoNotSerialize]
        public ValueOutput linkedPosition;

        [DoNotSerialize]
        public ValueOutput linkedRotation;

        protected override void Definition()
        {
            linked = ValueInput<LinkedObject>("Object");
            found = ValueOutput("Found", flow => ContentLinks.TryGetPose(flow, flow.GetValue<LinkedObject>(linked), out _, out _));
            linkedPosition = ValueOutput("Position", flow =>
                ContentLinks.TryGetPose(flow, flow.GetValue<LinkedObject>(linked), out var where, out _) ? where : Vector3.zero);
            linkedRotation = ValueOutput("Rotation", flow =>
                ContentLinks.TryGetPose(flow, flow.GetValue<LinkedObject>(linked), out _, out var turn) ? turn : Quaternion.identity);
            Requirement(linked, found);
            Requirement(linked, linkedPosition);
            Requirement(linked, linkedRotation);
        }
    }
}
