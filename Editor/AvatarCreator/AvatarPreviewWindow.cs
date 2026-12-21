using UnityEditor;
using UnityEngine;

namespace BS.AvatarCreator
{
    /// <summary>
    /// The Avatar Creator's 3D view popped out of the Builder's Avatars tab into a window of its own: the avatar as players
    /// see it, with the eye, sole and hand handles, jiggle picking and the Moves playback. Closing it puts the view back.
    /// </summary>
    public sealed class AvatarPreviewWindow : EditorWindow
    {
        [MenuItem("Window/Banter/Avatar Preview")]
        internal static void Open()
        {
            var window = GetWindow<AvatarPreviewWindow>("Avatar Preview", false);
            window.minSize = new Vector2(320, 320);
        }

        void CreateGUI() => AvatarCreatorView.Instance.BuildPreview(rootVisualElement);

        void OnDisable() => AvatarCreatorView.Instance.PreviewClosed();
    }
}
