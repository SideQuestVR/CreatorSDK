// <mirror source="Assets/Tests/SceneEvents/Editor/SpawnPointRecordingTests.cs" sha256="15131627874e418e1fdf06e81585d2f814e863e52b778cc5e963c35785f88e32" mode="port" />
// The app's SpawnPointRecordingTests against its port on the SDK's Play-mode player (BSFlexaPlayer.Scene.cs).
#if !GREENFIELD_PROJECT
using NUnit.Framework;

namespace BS.SDKEditor.Tests
{
    /// <summary>
    /// Which teleports become the spawn point of a world that has none. Standing up from a seat teleports the player to
    /// the seat's exit after the world has loaded; that was recorded as the spawn, so Respawn put them back at the seat.
    /// </summary>
    public class FlexaPlayerSpawnPointTests
    {
        [Test]
        public void SeatExitAfterLoad_IsNotTheSpawn()
        {
            // BSSeat's exit: OnTeleport(exit, rotation, stopVelocity: true, isSpawn: false), the world loaded.
            Assert.IsFalse(BSFlexaPlayer.RecordsAsSpawnPoint(SceneState.UNITY_READY, isSpawn: false, hasSpawnPoint: false));
        }

        [Test]
        public void MarkedSpawnAfterLoad_IsTheSpawn()
        {
            // A BS Spawn arriving (isSpawn true) still sets a world's spawn.
            Assert.IsTrue(BSFlexaPlayer.RecordsAsSpawnPoint(SceneState.UNITY_READY, isSpawn: true, hasSpawnPoint: false));
        }

        [TestCase(SceneState.NONE)]
        [TestCase(SceneState.SCENE_START)]
        [TestCase(SceneState.SCENE_READY)]
        public void TeleportWhileLoading_IsTheSpawn(SceneState state)
        {
            // A page placing the player as it starts: the old intent of the check.
            Assert.IsTrue(BSFlexaPlayer.RecordsAsSpawnPoint(state, isSpawn: false, hasSpawnPoint: false));
        }

        [Test]
        public void RespawningInAWorldWithNone_ChoosesNothing()
        {
            // The menu's Respawn teleports to the spawn point as it is, marked as a spawn. After an origin shift a world's
            // zero is no longer (0,0,0): recorded, it would count as chosen and no later spawn could set it.
            Assert.IsFalse(BSFlexaPlayer.RecordsAsSpawnPoint(SceneState.UNITY_READY, isSpawn: true, hasSpawnPoint: false, alreadyThere: true));
        }

        [TestCase(SceneState.SCENE_READY, false)]
        [TestCase(SceneState.UNITY_READY, true)]
        public void WorldWithASpawnPoint_KeepsIt(SceneState state, bool isSpawn)
        {
            Assert.IsFalse(BSFlexaPlayer.RecordsAsSpawnPoint(state, isSpawn, hasSpawnPoint: true));
        }
    }
}
#endif
