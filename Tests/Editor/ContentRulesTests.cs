using System;
using System.Linq;
using System.Reflection;
using BS.Security;
using NUnit.Framework;

namespace BS.SDKEditor.Tests
{
    /// <summary>
    /// The table of what player content may carry (Bridge~/content-components.txt, via ContentRules.g.cs) and the profiles
    /// that judge by it: every type is real, the owner role is where the rules say, and nothing that loads an address or acts
    /// on other players can be allowed.
    /// </summary>
    public class ContentRulesTests
    {
        static bool TypeExists(string name) => AppDomain.CurrentDomain.GetAssemblies().Any(assembly => assembly.GetType(name, false) != null);

        [Test]
        public void EveryTypeInTheTableExists()
        {
            foreach (var name in ContentRules.ObjectComponents.Keys.Concat(ContentRules.AvatarComponents.Keys)
                         .Concat(ContentRules.ObjectAssets).Concat(ContentRules.AvatarAssets).Distinct())
                Assert.IsTrue(TypeExists(name), name + " is not a type");
        }

        [Test]
        public void AnObjectAttachesOnlyOnItsOwnersCopy_AndAnAvatarNever()
        {
            Assert.AreEqual(ContentRole.Owner, BundleObjectRules.RoleOf("BS.BSAttachedObject"));
            Assert.AreEqual(ContentRole.Refused, BundleAvatarRules.RoleOf("BS.BSAttachedObject"));
        }

        [TestCase("BS.BSBrowser")]
        [TestCase("BS.BSVideoPlayer")]
        [TestCase("BS.BSAudioSource")]
        [TestCase("BS.BSMaterial")]
        [TestCase("BS.BSGLTF")]
        [TestCase("BS.BSAssetBundle")]
        [TestCase("BS.BSKitItem")]
        [TestCase("BS.BSPlayerPhysics")]
        [TestCase("BS.BSSettings")]
        [TestCase("BS.BSGrantXP")]
        [TestCase("BS.BSPortal")]
        [TestCase("BS.BSMirror")]
        [TestCase("BS.BSSeat")]
        [TestCase("UnityEngine.Camera")]
        [TestCase("UnityEngine.Video.VideoPlayer")]
        [TestCase("UnityEngine.HingeJoint")]
        public void NeverAllowed(string type)
        {
            Assert.AreEqual(ContentRole.Refused, BundleObjectRules.RoleOf(type), "object");
            Assert.AreEqual(ContentRole.Refused, BundleAvatarRules.RoleOf(type), "avatar");
        }

        [TestCase("UnityEngine.Rigidbody")]
        [TestCase("UnityEngine.BoxCollider")]
        [TestCase("BS.BSGrababble")]
        [TestCase("BS.BSHeldEvents")]
        public void AvatarsHaveNoPhysicsOrHolding(string type)
        {
            Assert.AreNotEqual(ContentRole.Refused, BundleObjectRules.RoleOf(type), "objects may");
            Assert.AreEqual(ContentRole.Refused, BundleAvatarRules.RoleOf(type), "avatars may not");
        }

        [Test]
        public void ConstraintClassIdsAreUnitysOwn()
        {
            var unityType = typeof(UnityEditor.Editor).Assembly.GetType("UnityEditor.UnityType");
            var find = unityType?.GetMethod("FindTypeByName", BindingFlags.Public | BindingFlags.Static);
            var id = unityType?.GetProperty("persistentTypeID", BindingFlags.Public | BindingFlags.Instance);
            Assume.That(find != null && id != null, "UnityEditor.UnityType isn't there to ask");
            int IdOf(string name) => (int)id.GetValue(find.Invoke(null, new object[] { name }));
            Assert.AreEqual(IdOf("AimConstraint"), BundleObjectRules.ConstraintClasses.Aim);
            Assert.AreEqual(IdOf("LookAtConstraint"), BundleObjectRules.ConstraintClasses.LookAt);
            Assert.AreEqual(IdOf("ParentConstraint"), BundleObjectRules.ConstraintClasses.Parent);
            Assert.AreEqual(IdOf("PositionConstraint"), BundleObjectRules.ConstraintClasses.Position);
            Assert.AreEqual(IdOf("RotationConstraint"), BundleObjectRules.ConstraintClasses.Rotation);
            Assert.AreEqual(IdOf("ScaleConstraint"), BundleObjectRules.ConstraintClasses.Scale);
        }

        [Test]
        public void EachKindIsCheckedByItsOwnProfile()
        {
            Assert.AreEqual("Object", BundleCheckOptions.Object().KindName);
            Assert.AreEqual("Avatar", BundleCheckOptions.Avatar().KindName);
            Assert.IsTrue(BundleCheckOptions.Avatar().ObjectRules && BundleCheckOptions.Avatar().EnforceAllowList);
            Assert.AreNotEqual(BundleObjectRules.ListHash, BundleAvatarRules.ListHash);
            Assert.IsFalse(BundleAvatarRules.Classes.Contains(54), "no Rigidbody class in an avatar");
            Assert.IsTrue(BundleObjectRules.Classes.Contains(54));
        }
    }
}
