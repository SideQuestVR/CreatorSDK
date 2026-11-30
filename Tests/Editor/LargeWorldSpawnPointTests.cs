using System.Reflection;
using System.Runtime.Serialization;
using BS;
using NUnit.Framework;
using UnityEngine;

namespace BS.SDKEditor.Tests
{
    /// <summary>
    /// Large worlds: the space's spawn point (where the menu's Respawn goes) keeps its place in the world through origin
    /// shifts. It used to stay at its Unity position, so Respawn landed near wherever the player had got to.
    /// </summary>
    public class LargeWorldSpawnPointTests
    {
        static readonly Vector4 Home = new Vector4(10f, 2f, -5f, 90f);
        static readonly Vector3 Shift = new Vector3(-640f, 64f, 128f);

        BSSceneSettings _settings;

        [SetUp]
        public void SetUp()
        {
            WorldOrigin.ResetForNewWorld();
            // Its constructor makes objects; only the spawn point matters here.
            _settings = (BSSceneSettings)FormatterServices.GetUninitializedObject(typeof(BSSceneSettings));
            typeof(BSSceneSettings).GetField("scene", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(_settings, BSScene.Instance());
            _settings.SpawnPoint = Vector4.zero;
        }

        [TearDown]
        public void TearDown() => WorldOrigin.ResetForNewWorld();

        static Vector4 Moved(Vector4 point, Vector3 by) => point + new Vector4(by.x, by.y, by.z, 0f);

        [Test]
        public void AShift_MovesTheSpawnPointWithTheWorld_AndKeepsItsFacing()
        {
            _settings.SpawnPoint = Home;
            WorldOrigin.CompleteShift(Shift);
            WorldOrigin.CompleteShift(Shift);
            Assert.AreEqual(Moved(Home, Shift * 2f), _settings.SpawnPoint);
            Assert.IsTrue(_settings.HasSpawnPoint);
        }

        [Test]
        public void ShiftedAwayAndBack_ItIsExactlyWhereItWas()
        {
            _settings.SpawnPoint = Home;
            for (int i = 0; i < 1000; i++) WorldOrigin.CompleteShift(Shift);
            for (int i = 0; i < 1000; i++) WorldOrigin.CompleteShift(-Shift);
            Assert.AreEqual(Home, _settings.SpawnPoint);
        }

        [Test]
        public void APageResendingTheSameNumbers_LeavesItWhereTheShiftsTookIt()
        {
            _settings.SetPageSpawnPoint(Home);
            WorldOrigin.CompleteShift(Shift);
            _settings.SetPageSpawnPoint(Home); // SetSettings sends every field
            Assert.AreEqual(Moved(Home, Shift), _settings.SpawnPoint);
        }

        [Test]
        public void APageKeepingItInStepItself_AgreesWithTheApp()
        {
            _settings.SetPageSpawnPoint(Home);
            WorldOrigin.CompleteShift(Shift);
            _settings.SetPageSpawnPoint(Moved(Home, Shift)); // GlobalToLocal in origin-shifted, as the docs say
            Assert.AreEqual(Moved(Home, Shift), _settings.SpawnPoint, "once");
            WorldOrigin.CompleteShift(-Shift);
            _settings.SetPageSpawnPoint(Home);
            Assert.AreEqual(Home, _settings.SpawnPoint, "and back");
        }

        [Test]
        public void APageKeepingItInStep_IsHeardWhenTheNumbersHappenToRepeat()
        {
            var by = new Vector3(-128f, 0f, 0f);
            _settings.SetPageSpawnPoint(Home);
            WorldOrigin.CompleteShift(by);
            _settings.SetPageSpawnPoint(Moved(Home, by));
            WorldOrigin.SetOrigin(default); // nothing moves, so no origin-shifted: the page doesn't send
            WorldOrigin.CompleteShift(by);
            _settings.SetPageSpawnPoint(Moved(Home, by)); // GlobalToLocal gives the last numbers again
            Assert.AreEqual(Moved(Home, by), _settings.SpawnPoint);
        }

        [Test]
        public void ANewPoint_IsTakenInTheUnityPositionsOfNow()
        {
            _settings.SpawnPoint = Home;
            WorldOrigin.CompleteShift(Shift);
            var there = new Vector4(1f, 2f, 3f, 4f);
            _settings.SetPageSpawnPoint(there);
            Assert.AreEqual(there, _settings.SpawnPoint);
        }

        [Test]
        public void WithNoneChosen_ItIsTheWorldsZero_AndStillNotChosen()
        {
            WorldOrigin.CompleteShift(Shift);
            Assert.AreEqual(Moved(Vector4.zero, Shift), _settings.SpawnPoint);
            Assert.IsFalse(_settings.HasSpawnPoint);
        }

        [Test]
        public void SettingTheOrigin_MovesNothing()
        {
            _settings.SpawnPoint = Home;
            WorldOrigin.SetOrigin(new GlobalPosition(1e6, 0, -1e6));
            Assert.AreEqual(Home, _settings.SpawnPoint);
        }

        [Test]
        public void SentBeforeItsWorldLoaded_TheLastWorldsShiftsDoNotCount_AndItsOwnDo()
        {
            WorldOrigin.CompleteShift(Shift);
            _settings.SetPageSpawnPoint(Home); // the new page, while the last world is still there
            WorldOrigin.CompleteShift(Shift);
            WorldOrigin.ResetForNewWorld();
            Assert.AreEqual(Home, _settings.SpawnPoint);
            WorldOrigin.CompleteShift(Shift);
            Assert.AreEqual(Moved(Home, Shift), _settings.SpawnPoint);
        }
    }
}
