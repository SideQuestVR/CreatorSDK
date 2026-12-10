using System;
using System.Collections.Generic;
using UnityEngine;

namespace BS.AvatarCreator
{
    /// <summary>What a VRM import keeps beyond the model: its licence and its spring bones (for the Avatar Creator's jiggle).</summary>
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

        public string Version, Title, Author, Licence, Allowed;
        public List<Spring> Springs = new List<Spring>();
    }
}
