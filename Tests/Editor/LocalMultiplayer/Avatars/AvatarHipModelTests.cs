using BS.LocalMultiplayer.Avatars;
using NUnit.Framework;
using SideQuest.FlexaBody;
using UnityEngine;

namespace BS.LocalMultiplayer.Tests
{
    /// <summary>The orb's standing proportions: the hip 0.65 m under FlexaBody's standing eye.</summary>
    public class AvatarHipModelTests
    {
        [Test]
        public void Standing_TheHipIsAt0_95()
        {
            Assert.That(OrbHipModel.StandingHipHeight, Is.EqualTo(0.95f).Within(1e-5f));
        }

        [Test]
        public void TheStandingEye_IsFlexaBodys()
        {
            var go = new GameObject("AvatarHipModelTests");
            try
            {
                Assert.That(OrbHipModel.StandingEyeHeight, Is.EqualTo(go.AddComponent<TruePoseData>().StandHeightAbsolute));
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }
    }
}
