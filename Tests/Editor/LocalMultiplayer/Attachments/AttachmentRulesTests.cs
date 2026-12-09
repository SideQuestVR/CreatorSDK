using System;
using BS.LocalMultiplayer.Attachments;
using NUnit.Framework;

namespace BS.LocalMultiplayer.Tests
{
    /// <summary>
    /// What an attachment is told as, and by whom (the client's AttachmentRules): a key of one segment the room accepts,
    /// or nothing at all, and a wearer anyone may be unless MayWear says otherwise.
    /// </summary>
    public class AttachmentRulesTests
    {
        Func<string, string, bool> _savedMayWear;

        [SetUp]
        public void SetUp() => _savedMayWear = AttachmentRules.MayWear;

        [TearDown]
        public void TearDown() => AttachmentRules.MayWear = _savedMayWear;

        [TestCase("-25810")]                 // instance-id style
        [TestCase("kQx3vM0aRmS8oW1cZ2dXyA")] // BSObjectId.ForceGenerateId (base64url)
        [TestCase("Az09_-:@")]
        public void APlainId_MakesItsKey(string id)
        {
            Assert.IsTrue(AttachmentRules.TryKey(id, out var key));
            Assert.AreEqual("attachment_" + id, key);
            Assert.AreEqual(AttachmentWireCodec.KeyPrefix, AttachmentRules.KeyPrefix);
        }

        [TestCase("hat.blue")] // a nested path, which the room accepts but which can collide with another key
        [TestCase("hat blue")]
        [TestCase("hat/blue")]
        [TestCase("chapeau-é")]
        public void AnIdTheRoomWouldNotTakeAsOneSegment_MakesNoKey(string id)
        {
            Assert.IsFalse(AttachmentRules.TryKey(id, out _));
        }

        [Test]
        public void NoId_MakesNoKey()
        {
            Assert.IsFalse(AttachmentRules.TryKey(null, out var key));
            Assert.IsNull(key);
            Assert.IsFalse(AttachmentRules.TryKey(string.Empty, out key));
            Assert.IsNull(key);
        }

        [Test]
        public void AKeyIsAtMost64Characters()
        {
            // "attachment_" is 11 of them.
            Assert.IsTrue(AttachmentRules.TryKey(new string('a', 53), out _));
            Assert.IsFalse(AttachmentRules.TryKey(new string('a', 54), out _));
        }

        [TestCase("attachment_hat", true)]
        [TestCase("pilot", true)]
        [TestCase("attachment_hat.blue", false)]
        [TestCase("", false)]
        [TestCase(null, false)]
        public void IsValidKey_IsOneSegmentTheRoomAccepts(string key, bool valid)
        {
            Assert.AreEqual(valid, AttachmentRules.IsValidKey(key));
        }

        [Test]
        public void WithNoRule_AnyoneMayWearAnything()
        {
            AttachmentRules.MayWear = null;
            Assert.IsTrue(AttachmentRules.Allows("hat", "rsess_other"));
        }

        [Test]
        public void TheRuleDecides_AndARuleThatThrowsRefuses()
        {
            AttachmentRules.MayWear = (objectId, roomSessionId) => objectId == "hat" && roomSessionId == "rsess_owner";
            Assert.IsTrue(AttachmentRules.Allows("hat", "rsess_owner"));
            Assert.IsFalse(AttachmentRules.Allows("hat", "rsess_other"));

            AttachmentRules.MayWear = (_, __) => throw new InvalidOperationException("broken rule");
            Assert.IsFalse(AttachmentRules.Allows("hat", "rsess_owner"));
        }
    }
}
