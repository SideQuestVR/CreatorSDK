using Unity.VisualScripting;

namespace BS.VisualScripting
{
    /// <summary>
    /// Whether this graph runs on its owner's copy: the one on the device of who spawned the object, or who wears the avatar.
    /// True in a world's graphs. Branch on it to keep what only the owner should do (attach, haptics, setting synced values)
    /// apart from what every copy shows.
    /// </summary>
    [UnitTitle("Is Owner")]
    [UnitShortTitle("Is Owner")]
    [UnitCategory("BS\\Content")]
    [TypeIcon(typeof(BSObjectId))]
    public class IsOwner : Unit
    {
        [DoNotSerialize]
        public ValueOutput isOwner;

        protected override void Definition()
        {
            isOwner = ValueOutput("Is Owner", flow => ContentSync.IsOwner(flow));
        }
    }
}
