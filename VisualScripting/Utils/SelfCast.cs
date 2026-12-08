using Unity.VisualScripting;
using UnityEngine;

namespace BS.VisualScripting
{
    /// <summary>
    /// A ray from one of this object's own parts, up to 10 metres: where it meets the world, which way that surface faces, and how
    /// far it is. It starts inside the object's bounds, passes through the object itself and through triggers, and never sees
    /// players. Up to 4 a frame and 40 a second for one object; past that, Hit is false.
    /// </summary>
    [UnitTitle("Self Cast")]
    [UnitShortTitle("Self Cast")]
    [UnitCategory("BS\\Physics")]
    [TypeIcon(typeof(BSObjectId))]
    public class SelfCast : Unit
    {
        [DoNotSerialize]
        public ControlInput inputTrigger;

        [DoNotSerialize]
        public ControlOutput outputTrigger;

        /// <summary>The part it starts from. Null means this one.</summary>
        [DoNotSerialize]
        [NullMeansSelf]
        public ValueInput from;

        /// <summary>World space. Zero means the part's forward.</summary>
        [DoNotSerialize]
        public ValueInput direction;

        [DoNotSerialize]
        public ValueInput distance;

        [DoNotSerialize]
        public ValueOutput hit;

        [DoNotSerialize]
        public ValueOutput point;

        [DoNotSerialize]
        public ValueOutput normal;

        [DoNotSerialize]
        public ValueOutput hitDistance;

        protected override void Definition()
        {
            inputTrigger = ControlInput("", flow =>
            {
                var part = flow.GetValue<GameObject>(from);
                var way = flow.GetValue<Vector3>(direction);
                var result = new SelfCastHit();
                if (part != null)
                {
                    if (way == Vector3.zero) way = part.transform.forward;
                    result = ContentHolder.Cast(flow, part.transform.position, way, flow.GetValue<float>(distance));
                }
                flow.SetValue(hit, result.Hit);
                flow.SetValue(point, result.Point);
                flow.SetValue(normal, result.Normal);
                flow.SetValue(hitDistance, result.Distance);
                return outputTrigger;
            });
            outputTrigger = ControlOutput("");
            from = ValueInput<GameObject>("From", null).NullMeansSelf();
            direction = ValueInput("Direction", Vector3.zero);
            distance = ValueInput("Distance", ContentHolder.MaxCastDistance);
            hit = ValueOutput<bool>("Hit");
            point = ValueOutput<Vector3>("Point");
            normal = ValueOutput<Vector3>("Normal");
            hitDistance = ValueOutput<float>("Hit Distance");

            Requirement(from, inputTrigger);
            Requirement(direction, inputTrigger);
            Requirement(distance, inputTrigger);
            Assignment(inputTrigger, hit);
            Assignment(inputTrigger, point);
            Assignment(inputTrigger, normal);
            Assignment(inputTrigger, hitDistance);
            Succession(inputTrigger, outputTrigger);
        }
    }
}
