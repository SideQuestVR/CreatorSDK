using UnityEngine;

namespace BS
{
    public class Portal : MonoBehaviour
    {
        bool CanActivate = false;
        public string url;

        /// <summary>
        /// When this says true for a portal, walking into it goes nowhere: set by an in-world editor, for the portals it
        /// is building while it is open, so building one (or dragging one through yourself) does not take the builder
        /// out of the world mid-edit. Every other portal works as ever.
        /// </summary>
        public static System.Func<Portal, bool> Held;
        BSSceneEvents sceneEvents;
        async void Start()
        {
            sceneEvents = BSScene.Instance().events;
            await new WaitForSeconds(0.5f);
            CanActivate = true;
        }

        private void OnTriggerEnter(Collider other)
        {
            if (other.CompareTag("BSLocalCharacter") && CanActivate && !IsHeld())
            {
#if UNITY_EDITOR && !GREENFIELD_PROJECT
                // SDK Play Mode tests the creator's own world, so a portal never leaves it; only the client follows one.
                Debug.Log($"[BSPortal] In the client, this portal takes the player to {(string.IsNullOrEmpty(url) ? "(no URL set)" : url)}. SDK Play Mode stays in your world.");
#else
                CanActivate = false;
                GetComponent<FaceTarget>().enabled = false;
                sceneEvents.OnPortalEnter.Invoke(url);
#endif
            }
        }

        bool IsHeld()
        {
            try { return Held != null && Held(this); }
            catch (System.Exception) { return false; }
        }
    }

}
