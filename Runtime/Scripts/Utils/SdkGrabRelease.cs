#if !GREENFIELD_PROJECT
using UnityEngine;

namespace BS
{
    /// <summary>
    /// <see cref="DataBridge.ReleaseGrab"/> for the SDK: a script lets go through the SDK player's FlexaBody hands
    /// (<see cref="BSFlexaPlayer.Release"/>), as the app's grab bridge does through its player's. The release raises the
    /// same held events and page release event as letting go by hand, and the local multiplayer host drops a synced
    /// object from there as for any release.
    /// </summary>
    static class SdkGrabRelease
    {
        public static void Install(BSScene scene)
        {
            scene.data.ReleaseGrab = Release;
        }

        static bool Release(GameObject target, int side)
        {
            var player = BSFlexaPlayer.Instance;
            return player != null && player.Release(target, side);
        }
    }
}
#endif
