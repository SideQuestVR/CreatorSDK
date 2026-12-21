using System;
using System.Collections.Generic;
using UnityEngine;

namespace BS.AvatarCreator
{
    /// <summary>
    /// What a VRM import keeps beyond the model: its licence, its spring bones (for the Avatar Creator's jiggle) and its mouth and
    /// blink expressions (for the Face tab).
    /// </summary>
    internal sealed class VrmInfo : ScriptableObject
    {
        [Serializable]
        internal sealed class Spring
        {
            public string Name;
            /// <summary>The chain's first bone, as a path from the model's root.</summary>
            public string Bone;
            /// <summary>Springs of one VRM group (or a left/right pair) jiggle together or not at all.</summary>
            public string Group;
            /// <summary>VRM stiffness (0 loose, about 4 stiff).</summary>
            public float Stiffness;
        }

        /// <summary>One shape an expression moves.</summary>
        [Serializable]
        internal sealed class Face
        {
            /// <summary>VRM's preset, lower case and as 1.0 spells it: aa, ih, ou, ee, oh, blink, blinkleft, blinkright.</summary>
            public string Preset;
            /// <summary>The skinned mesh's path from the model's root.</summary>
            public string Renderer;
            public string Shape;
            /// <summary>0-1.</summary>
            public float Weight;
        }

        public string Version, Title, Author, Licence, Allowed;
        public List<Spring> Springs = new List<Spring>();
        public List<Face> Faces = new List<Face>();
    }
}
