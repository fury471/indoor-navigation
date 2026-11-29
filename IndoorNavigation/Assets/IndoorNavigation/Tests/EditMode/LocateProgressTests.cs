using IndoorNavigation.Core.Ports;
using NUnit.Framework;

namespace IndoorNavigation.Core.Tests
{
    /// <summary>Screen 1's bar follows the search through the floor's saved maps (build 24).</summary>
    public sealed class LocateProgressTests
    {
        [Test]
        public void Idle_IsEmpty_AndAMatchBeingChecked_IsAlmostFull()
        {
            Assert.AreEqual(0, LocateProgress.Idle.Fraction);
            var checking = new LocateProgress(LocateStage.Checking, "a", 0, 3, 0, 4, 10);
            Assert.AreEqual(0.95, checking.Fraction, 1e-9);
        }

        [Test]
        public void TheBar_MovesThroughTheMaps_ByTimeOnEach()
        {
            // Three maps, 10 s each: halfway through the second is half of the pass.
            var p = new LocateProgress(LocateStage.Matching, "b", 1, 3, 0, 5, 10);
            Assert.AreEqual(0.5, p.Fraction, 1e-9);

            var start = new LocateProgress(LocateStage.LoadingMap, "a", 0, 3, 0, 0, 10);
            Assert.AreEqual(0.04, start.Fraction, 1e-9, "A sliver shows at once, so the bar is seen to start.");

            var last = new LocateProgress(LocateStage.Matching, "c", 2, 3, 1, 30, 10);
            Assert.AreEqual(0.9, last.Fraction, 1e-9, "Never full before a match.");
        }

        [Test]
        public void OneMapThatStays_FillsAlongTwentySeconds_ThenHolds()
        {
            var p = new LocateProgress(LocateStage.Matching, "a", 0, 1, 0, 10, 0);
            Assert.AreEqual(0.5, p.Fraction, 1e-9);
            var later = new LocateProgress(LocateStage.Matching, "a", 0, 1, 0, 120, 0);
            Assert.AreEqual(0.9, later.Fraction, 1e-9);
        }
    }
}
