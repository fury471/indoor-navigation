using System;
using IndoorNavigation.Core.Ports;
using IndoorNavigation.Core.Routing;
using IndoorNavigation.Core.Venue;
using NUnit.Framework;

namespace IndoorNavigation.Core.Tests
{
    /// <summary>B4 (build 24): whether the user faces away from the way the route leaves them.</summary>
    public sealed class FacingCheckTests
    {
        private static GraphNode J(string id, double x, double z) => new GraphNode(id, NodeKind.Junction, 1, x, z);

        /// <summary>A straight corridor east along z = 0; a plan heading of 90 degrees faces east.</summary>
        private static Route East() => new Route(new[] { J("a", 0, 0), J("b", 6, 0), J("c", 12, 0) }, 12, false, false);

        private static readonly DateTime T0 = new DateTime(2026, 11, 29, 12, 0, 0, DateTimeKind.Utc);

        [Test]
        public void DegreesOff_ComparesTheHeading_WithTheWayAhead()
        {
            Assert.AreEqual(0, FacingCheck.DegreesOff(East(), 1, new PlanPose(1, 1, 0, 90), null).Value, 1e-6);
            Assert.AreEqual(180, FacingCheck.DegreesOff(East(), 1, new PlanPose(1, 1, 0, 270), null).Value, 1e-6);
            Assert.AreEqual(90, FacingCheck.DegreesOff(East(), 1, new PlanPose(1, 1, 0, 0), null).Value, 1e-6);
        }

        [Test]
        public void DegreesOff_LooksPastANodeTheUserStandsOn_AndIsNullAtTheEnd()
        {
            var bend = new Route(new[] { J("a", 0, 0), J("b", 6, 0), J("c", 6, 6) }, 12, false, false);
            // On the bend, facing south (+z, heading 180): the way on is south, not the node underfoot.
            Assert.AreEqual(0, FacingCheck.DegreesOff(bend, 1, new PlanPose(1, 6, 0.2, 180), null).Value, 1.0);
            Assert.IsNull(FacingCheck.DegreesOff(bend, 3, new PlanPose(1, 6, 6, 180), null));
        }

        [Test]
        public void FacingAway_NeedsASecond_AndEndsOnlyBelowAPlainTurn()
        {
            var check = new FacingCheck();
            Assert.IsFalse(check.Update(170, T0));
            Assert.IsFalse(check.Update(170, T0.AddSeconds(0.5)), "A glance back.");
            Assert.IsTrue(check.Update(170, T0.AddSeconds(1.0)));
            Assert.IsTrue(check.IsAway);
            Assert.IsFalse(check.Update(100, T0.AddSeconds(1.5)), "Between the limits: no flip.");
            Assert.IsTrue(check.IsAway);
            Assert.IsTrue(check.Update(80, T0.AddSeconds(2.0)));
            Assert.IsFalse(check.IsAway);

            Assert.IsFalse(check.Update(170, T0.AddSeconds(3.0)), "The wait starts again.");
            Assert.IsFalse(check.Update(120, T0.AddSeconds(3.5)));
            Assert.IsFalse(check.Update(170, T0.AddSeconds(4.2)), "Facing away was broken off at 3.5 s.");
        }

        [Test]
        public void RightAfterNewDirections_ItCountsAtOnce_AndNoWayMeansNotAway()
        {
            var check = new FacingCheck();
            Assert.IsTrue(check.Update(160, T0, atOnce: true));
            Assert.IsTrue(check.Update(null, T0.AddSeconds(0.1)));
            Assert.IsFalse(check.IsAway);
        }
    }
}
