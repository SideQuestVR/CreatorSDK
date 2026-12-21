using System.Collections.Generic;
using Unity.VisualScripting;

namespace BS.VisualScripting
{
    /// <summary>
    /// The other objects in this room that the player who spawned this one spawned with this link tag (set in the Builder), in
    /// a fixed order; each device lists only the ones it has loaded. Never another player's objects, and never this one. Read
    /// them with Linked Object Pose and Read Linked Synced Value.
    /// </summary>
    [UnitTitle("Find Linked Objects")]
    [UnitShortTitle("Find Linked Objects")]
    [UnitCategory("BS\\Content")]
    [TypeIcon(typeof(BSObjectId))]
    public class FindLinkedObjects : Unit
    {
        [DoNotSerialize]
        public ValueInput linkTag;

        [DoNotSerialize]
        public ValueOutput objects;

        [DoNotSerialize]
        public ValueOutput count;

        protected override void Definition()
        {
            linkTag = ValueInput<string>("Link Tag", "");
            objects = ValueOutput<List<LinkedObject>>("Objects", flow => ContentLinks.Find(flow, flow.GetValue<string>(linkTag)));
            count = ValueOutput<int>("Count", flow => ContentLinks.Find(flow, flow.GetValue<string>(linkTag)).Count);
            Requirement(linkTag, objects);
            Requirement(linkTag, count);
        }
    }
}
