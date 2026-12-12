using System;
using BS.Security;
using UnityEngine;

namespace BS
{
    /// <summary>
    /// On the root of a built inventory object or custom avatar: which child is its Safe, Balanced and Full Trust version (any
    /// may be missing; several may be the same child), and the built-in shader the creator chose for each other shader the Safe
    /// version uses. The Builder adds it; creators don't. A viewer gets the version for their safety level, or the next safer one
    /// there is (<see cref="ContentSafety.Choose"/>); the owner's own copy is the most trusting one.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("")]
    public sealed class BSContentVariants : MonoBehaviour
    {
        [Serializable]
        public struct ShaderChoice
        {
            /// <summary>A shader the Safe version uses that isn't one of the 15 built-in ones.</summary>
            public string shader;
            /// <summary>The BS/Mobile shader drawing it on other players' Safe copies.</summary>
            public string mobileShader;
        }

        public GameObject safe;
        public GameObject balanced;
        public GameObject fullTrust;
        public ShaderChoice[] safeShaders = Array.Empty<ShaderChoice>();

        /// <summary>
        /// An inventory object's link tag (<see cref="ContentLinks"/>): other objects its spawner spawned find it by this. Empty
        /// for none; the app ignores one that isn't valid (<see cref="ContentLinks.IsValidTag"/>). Never on an avatar.
        /// </summary>
        public string linkTag = "";

        /// <summary>The version made for this level; null when there is none, or it isn't one of this root's children.</summary>
        public GameObject For(SafetyLevel level)
        {
            var version = level == SafetyLevel.Safe ? safe : level == SafetyLevel.Balanced ? balanced : fullTrust;
            // Only its own children: a version anywhere else is no version (a reference can't reach out of a bundle anyway).
            return version != null && version.transform.parent == transform ? version : null;
        }

        /// <summary>The creator's built-in shader for <paramref name="shaderName"/>; null when they chose none.</summary>
        public string SafeShaderFor(string shaderName)
        {
            if (string.IsNullOrEmpty(shaderName) || safeShaders == null) return null;
            foreach (var choice in safeShaders)
            {
                if (string.Equals(choice.shader, shaderName, StringComparison.Ordinal) && MobileShaders.IsMobile(choice.mobileShader))
                    return choice.mobileShader;
            }
            return null;
        }
    }
}
