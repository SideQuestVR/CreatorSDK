using BS.LocalMultiplayer.Objects;
using NUnit.Framework;

namespace BS.LocalMultiplayer.Tests
{
    /// <summary>
    /// The clock a synced copy is posed on once per physics step (PacketPartySynchronizedTransform's step clock): each
    /// step advances by its own length, eased towards the wall clock, so the two steps of one frame get two poses, not
    /// the same one twice; after a hitch, or a new run whose physics time starts again, it is the wall clock.
    /// </summary>
    public class StepClockTests
    {
        const double Step = 0.02; // 50 Hz

        [SetUp]
        public void SetUp() => LocalSyncedTransform.ResetStepClock();

        [TearDown]
        public void TearDown() => LocalSyncedTransform.ResetStepClock();

        [Test]
        public void TheFirstStep_IsTheWallClock()
        {
            Assert.AreEqual(1000.0, LocalSyncedTransform.StepClockMs(10.0, 1000.0));
        }

        [Test]
        public void TwoStepsInOneFrame_AreAStepApart()
        {
            LocalSyncedTransform.StepClockMs(10.0, 1000.0);
            // A frame's steps all run at its start, at one wall time: the second is still 20 ms on, less a two-hundredth
            // of the 20 ms it is ahead of the wall.
            double second = LocalSyncedTransform.StepClockMs(10.0 + Step, 1000.0);
            Assert.AreEqual(1020.0 - 20.0 * 0.005, second, 1e-9);
        }

        [Test]
        public void EveryObjectOnTheSameStep_GetsTheSameTime()
        {
            LocalSyncedTransform.StepClockMs(10.0, 1000.0);
            double first = LocalSyncedTransform.StepClockMs(10.0 + Step, 1003.0);
            Assert.AreEqual(first, LocalSyncedTransform.StepClockMs(10.0 + Step, 1017.0));
        }

        [Test]
        public void StepsThatKeepUpWithTheWall_StayOnIt()
        {
            double wall = 1000.0, fixedTime = 10.0;
            LocalSyncedTransform.StepClockMs(fixedTime, wall);
            for (int i = 0; i < 50; i++)
            {
                fixedTime += Step;
                wall += 20.0;
                Assert.AreEqual(wall, LocalSyncedTransform.StepClockMs(fixedTime, wall), 1e-6);
            }
        }

        [Test]
        public void AHitch_SetsItToTheWall()
        {
            LocalSyncedTransform.StepClockMs(10.0, 1000.0);
            // One step of physics time, but 400 ms of wall time: over the 250 ms it eases across.
            Assert.AreEqual(1400.0, LocalSyncedTransform.StepClockMs(10.0 + Step, 1400.0));
        }

        [Test]
        public void PhysicsTimeStartingAgain_SetsItToTheWall()
        {
            LocalSyncedTransform.StepClockMs(10.0, 1000.0);
            Assert.AreEqual(5000.0, LocalSyncedTransform.StepClockMs(Step, 5000.0));
        }
    }
}
