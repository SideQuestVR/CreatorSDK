using UnityEngine;
using Slot = BS.BSAvatarLocomotion.Slot;
using Style = BS.BSAvatarLocomotion.Style;

namespace BS.AvatarCreator
{
    /// <summary>The Creator's helpers under their old name, for the app's avatar suite and recorder until they move to <see cref="AvatarCreatorView"/>.</summary>
    internal static class AvatarCreatorWindow
    {
        internal static string Prepare(GameObject source) => AvatarCreatorView.Prepare(source);
        internal static bool SaveAvatarPrefab(GameObject source, string path) => AvatarCreatorView.SaveAvatarPrefab(source, path);
        static Pose? GesturePose(string gesture, int side, float eye) => AvatarCreatorView.GesturePose(gesture, side, eye);
        static AnimationClip StyleClip(Style style, Slot slot) => AvatarCreatorView.StyleClip(style, slot);
    }
}
