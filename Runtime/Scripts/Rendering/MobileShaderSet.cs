using UnityEngine;

namespace BS
{
    /// <summary>
    /// The app's own copies of the BS/Mobile shaders, referenced directly so they can't be confused with a shader of
    /// the same name that a player's bundle carries (<c>Shader.Find</c> can return either). One asset,
    /// <c>Resources/BSMobileShaderSet</c>, read through <see cref="MobileShaders.AppShader"/>.
    /// </summary>
    public class MobileShaderSet : ScriptableObject
    {
        /// <summary>Every BS/Mobile shader, and nothing else.</summary>
        public Shader[] shaders;
    }
}
