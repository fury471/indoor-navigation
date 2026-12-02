using IndoorNavigation.Core.Session;
using NUnit.Framework;

namespace IndoorNavigation.Core.Tests
{
    /// <summary>Build 29: drawing slows down only after a quiet spell, and speeds up at once.</summary>
    public sealed class IdleRenderPolicyTests
    {
        [Test]
        public void DrawsEveryFrame_UntilQuietForTheIdleTime()
        {
            var policy = new IdleRenderPolicy(2, 2);
            Assert.AreEqual(1, policy.Interval(0, busy: false), "The first frame counts as activity.");
            Assert.AreEqual(1, policy.Interval(1.9, busy: false));
            Assert.AreEqual(2, policy.Interval(2.0, busy: false));
        }

        [Test]
        public void ATouch_OrBusyFrame_DrawsEveryFrameAgain()
        {
            var policy = new IdleRenderPolicy(2, 3);
            policy.MarkActive(0);
            Assert.AreEqual(3, policy.Interval(5, busy: false));
            policy.MarkActive(5);
            Assert.AreEqual(1, policy.Interval(5.1, busy: false));
            Assert.AreEqual(1, policy.Interval(8, busy: true), "The camera, a gesture or a motion keeps every frame.");
            Assert.AreEqual(1, policy.Interval(9.9, busy: false), "Quiet time counts from the last busy frame.");
            Assert.AreEqual(3, policy.Interval(10, busy: false));
        }

        [Test]
        public void AnIntervalOfOne_NeverSlowsDown()
        {
            var policy = new IdleRenderPolicy(1, 1);
            policy.MarkActive(0);
            Assert.AreEqual(1, policy.Interval(100, busy: false));
        }
    }
}
