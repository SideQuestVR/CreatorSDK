using UnityEngine;
using UnityEngine.UIElements;

namespace BS
{
    /// <summary>
    /// Connects a UI Panel's page to a mirror through one choice, the element named <see cref="viewElement"/> (a pill
    /// KitTabs): "everything", "people" (only avatars), "me" (only your own avatar) or "world" (no avatars). Each
    /// player's choice is their own.
    /// </summary>
    [AddComponentMenu("BS/Mirror Controls")]
    [RequireComponent(typeof(UIDocument))]
    public class BSMirrorControls : MonoBehaviour
    {
        [Tooltip("The mirror these controls change.")]
        public BSMirror mirror;
        [Tooltip("Name of the element that picks the view. Its keys: everything, people, me, world.")]
        public string viewElement = "view";

        UIDocument document;
        VisualElement bound;
        VisualElement view;
        string shown;

        void Awake() => document = GetComponent<UIDocument>();

        void OnDisable() => Unbind();

        // The document's root comes and goes with the panel, so binding follows it.
        void LateUpdate()
        {
            var root = document ? document.rootVisualElement : null;
            if (root != bound) Bind(root);
            if (!mirror || !(view is INotifyValueChanged<string> v)) return;
            var key = KeyOf(mirror.Display, mirror.Avatars);
            if (key == shown) return;
            shown = key;
            v.SetValueWithoutNotify(key);
        }

        // A mix the panel doesn't offer (set from a script) shows no choice selected.
        static string KeyOf(int display, int avatars)
        {
            bool me = avatars == (int)MirrorAvatarScope.LocalOnly;
            if (display == (int)MirrorDisplay.Everything) return me ? "" : "everything";
            if (display == (int)MirrorDisplay.AvatarsOnly) return me ? "me" : "people";
            if (display == (int)MirrorDisplay.WorldOnly) return "world";
            return "";
        }

        void Bind(VisualElement root)
        {
            Unbind();
            bound = root;
            if (root == null) return;
            view = root.Q(viewElement);
            view?.RegisterCallback<ChangeEvent<string>>(OnView);
            shown = null;
        }

        void Unbind()
        {
            view?.UnregisterCallback<ChangeEvent<string>>(OnView);
            view = bound = null;
        }

        void OnView(ChangeEvent<string> e)
        {
            if (e.target != view || !mirror) return;
            switch (e.newValue)
            {
                case "everything": Set(MirrorDisplay.Everything, MirrorAvatarScope.All); break;
                case "people": Set(MirrorDisplay.AvatarsOnly, MirrorAvatarScope.All); break;
                case "me": Set(MirrorDisplay.AvatarsOnly, MirrorAvatarScope.LocalOnly); break;
                case "world": Set(MirrorDisplay.WorldOnly, MirrorAvatarScope.All); break;
            }
        }

        void Set(MirrorDisplay display, MirrorAvatarScope avatars)
        {
            mirror.Display = (int)display;
            mirror.Avatars = (int)avatars;
            shown = KeyOf(mirror.Display, mirror.Avatars);
        }
    }
}
