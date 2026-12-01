using System.Collections.Generic;
using System.Linq;
using IndoorNavigation.Core.Routing;
using IndoorNavigation.Core.Venue;
using NUnit.Framework;

namespace IndoorNavigation.Core.Tests
{
    /// <summary>Build 26: screen 5's route options (decision record 21).</summary>
    public sealed class RouteAlternativesTests
    {
        private static GraphNode N(string id, int floor, double x, double z, NodeKind kind = NodeKind.Junction) => new GraphNode(id, kind, floor, x, z);
        private static GraphEdge E(string a, string b, EdgeKind kind = EdgeKind.Corridor, bool stepFree = true) => new GraphEdge(a, b, kind, stepFree);

        /// <summary>A planner from one fixed node, as the session's but without choosing the start.</summary>
        private static RouteAlternatives.Planner From(RouteGraph graph, string from, string to) =>
            (options, extra) => RoutePlanner.FindRoute(graph, from, to, options, extra);

        // Floor 1: you at a; stairs s 10 m east, a lift bank (two cars side by side) 30 m east.
        // Floor 2: the destination t, 2 m from the stairs and 18 m from the lifts.
        private static RouteGraph TwoFloors() => new RouteGraph(
            new[]
            {
                N("a", 1, 0, 0), N("s1", 1, 10, 0, NodeKind.Stairs), N("lw1", 1, 30, 0, NodeKind.Lift), N("ln1", 1, 30, 2, NodeKind.Lift),
                N("s2", 2, 10, 0, NodeKind.Stairs), N("lw2", 2, 30, 0, NodeKind.Lift), N("ln2", 2, 30, 2, NodeKind.Lift), N("t", 2, 12, 0),
            },
            new[]
            {
                E("a", "s1"), E("a", "lw1"), E("a", "ln1"),
                E("s1", "s2", EdgeKind.Stairs, false), E("lw1", "lw2", EdgeKind.Lift), E("ln1", "ln2", EdgeKind.Lift),
                E("s2", "t"), E("lw2", "t"), E("ln2", "t"),
            });

        [Test]
        public void AcrossFloors_TheFastestUsesTheStairs_AndTheStepFreeRouteIsAlwaysOffered()
        {
            RouteGraph graph = TwoFloors();
            IReadOnlyList<RouteChoice> choices = RouteAlternatives.Find(graph, new RouteOptions(), From(graph, "a", "t"));

            Assert.AreEqual(2, choices.Count, "The two lift cars are one choice; nothing else is different enough.");
            Assert.AreEqual(RouteChoiceKind.Fastest, choices[0].Kind);
            Assert.IsTrue(choices[0].Route.UsesStairs);
            Assert.AreEqual(RouteChoiceKind.StepFree, choices[1].Kind);
            Assert.IsTrue(choices[1].StepFree && choices[1].Route.UsesLift);
            Assert.Greater(choices[1].Cost, 1.5 * choices[0].Cost, "Offered although far longer: Avoid stairs must have a way.");
        }

        [Test]
        public void AvoidStairs_RemovesEveryOptionWithStairs()
        {
            RouteGraph graph = TwoFloors();
            IReadOnlyList<RouteChoice> choices = RouteAlternatives.Find(graph, new RouteOptions(avoidStairs: true), From(graph, "a", "t"));
            Assert.IsTrue(choices.Count >= 1);
            Assert.IsTrue(choices.All(c => c.StepFree), "With Avoid stairs on, only step-free options.");
            Assert.AreEqual(RouteChoiceKind.Fastest, choices[0].Kind);
        }

        [Test]
        public void NoRoute_NoOptions()
        {
            RouteGraph graph = new RouteGraph(new[] { N("a", 1, 0, 0), N("b", 2, 0, 0) }, new[] { E("a", "b", EdgeKind.Stairs, false) });
            Assert.AreEqual(0, RouteAlternatives.Find(graph, new RouteOptions(avoidStairs: true), From(graph, "a", "b")).Count, "5b: no step-free route.");
        }

        [Test]
        public void OnOneFloor_TheOtherWayRoundTheBlock_IsOffered_AndALongDetourIsNot()
        {
            // A square block: a to t by b or by c, 20 m each; a far loop by d is 30 + 41 m.
            var graph = new RouteGraph(
                new[] { N("a", 1, 0, 0), N("b", 1, 10, 0), N("c", 1, 0, 10), N("t", 1, 10, 10), N("d", 1, -30, 0) },
                new[] { E("a", "b"), E("b", "t"), E("a", "c"), E("c", "t"), E("a", "d"), E("d", "t") });

            IReadOnlyList<RouteChoice> choices = RouteAlternatives.Find(graph, new RouteOptions(), From(graph, "a", "t"));
            Assert.AreEqual(2, choices.Count);
            Assert.AreEqual(RouteChoiceKind.Other, choices[1].Kind);
            Assert.AreEqual(0, RouteAlternatives.SharedMetres(choices[0].Route, choices[1].Route), 1e-9, "Really different.");
            Assert.IsFalse(choices.Any(c => c.Route.Nodes.Any(n => n.Id == "d")), "Bounded stretch: 71 m against 20 m is not offered.");
        }

        [Test]
        public void ARouteSharingMostOfTheFastest_IsNotOffered()
        {
            // a–m is 30 m, then two ways of 3 m and 4 m to t: the second shares 30 of its 34 m.
            var graph = new RouteGraph(
                new[] { N("a", 1, 0, 0), N("m", 1, 30, 0), N("t", 1, 33, 0), N("k", 1, 31, 2) },
                new[] { E("a", "m"), E("m", "t"), E("m", "k"), E("k", "t") });
            IReadOnlyList<RouteChoice> choices = RouteAlternatives.Find(graph, new RouteOptions(), From(graph, "a", "t"));
            Assert.AreEqual(1, choices.Count, "Limited sharing (Abraham et al. 2013).");
        }

        [Test]
        public void AtMostTheSettingsNumberOfOptions()
        {
            var graph = new RouteGraph(
                new[] { N("a", 1, 0, 0), N("b", 1, 10, 0), N("c", 1, 0, 10), N("t", 1, 10, 10) },
                new[] { E("a", "b"), E("b", "t"), E("a", "c"), E("c", "t") });
            Assert.AreEqual(1, RouteAlternatives.Find(graph, new RouteOptions(), From(graph, "a", "t"), new RouteChoiceSettings(maxRoutes: 1)).Count);
        }

        [Test]
        public void Connectors_AStaircaseOverThreeFloorsIsOne_AndLiftsSideBySideAreOneBank()
        {
            var graph = new RouteGraph(
                new[]
                {
                    N("s1", 1, 0, 0), N("s2", 2, 0, 0), N("s3", 3, 0, 0),
                    N("lw1", 1, 20, 0), N("lw2", 2, 20, 0), N("ln1", 1, 20, 2), N("ln2", 2, 20, 2),
                    N("w2", 2, 60, 0), N("w3", 3, 60, 0),
                },
                new[]
                {
                    E("s1", "s2", EdgeKind.Stairs, false), E("s2", "s3", EdgeKind.Stairs, false),
                    E("lw1", "lw2", EdgeKind.Lift), E("ln1", "ln2", EdgeKind.Lift),
                    E("w2", "w3", EdgeKind.Stairs, false),
                });
            IReadOnlyList<ConnectorGroup> groups = ConnectorGroup.Of(graph, 4.0);
            Assert.AreEqual(3, groups.Count);
            ConnectorGroup lifts = groups.Single(g => g.Kind == EdgeKind.Lift);
            Assert.AreEqual(2, lifts.Edges.Count);
            Assert.AreEqual(4, lifts.Nodes.Count);
            Assert.AreEqual(3, groups.Single(g => g.Contains("s1")).Nodes.Count);
            Assert.AreEqual(4, ConnectorGroup.Of(graph, 1.0).Count, "Farther apart than the bank distance: two choices.");
        }

        [Test]
        public void ConnectorNames_LeaveOutTheFloor()
        {
            Assert.AreEqual("Stairs S1", ConnectorGroup.WithoutFloor("Stairs S1, floor 2"));
            Assert.AreEqual("Stairs, west wing", ConnectorGroup.WithoutFloor("Stairs, west wing, floor 3"));
            Assert.AreEqual("Lifts", ConnectorGroup.WithoutFloor("Lifts"));
            Assert.AreEqual("Lab, floor plan", ConnectorGroup.WithoutFloor("Lab, floor plan"));
        }

        [Test]
        public void TheChosenOption_StaysChosen_WhenPlannedAgain()
        {
            RouteGraph graph = TwoFloors();
            IReadOnlyList<RouteChoice> first = RouteAlternatives.Find(graph, new RouteOptions(), From(graph, "a", "t"));
            Route chosen = first[1].Planned; // the lift

            IReadOnlyList<RouteChoice> again = RouteAlternatives.Find(graph, new RouteOptions(), From(graph, "a", "t"));
            Assert.AreEqual(1, RouteAlternatives.MostLike(again, chosen));
            Assert.AreEqual(0, RouteAlternatives.MostLike(again, null), "Nothing chosen: the fastest.");
        }

        [Test]
        public void Overlap_IsThePartOfTheShorterRouteWalkedByBoth()
        {
            var graph = new RouteGraph(
                new[] { N("a", 1, 0, 0), N("b", 1, 10, 0), N("c", 1, 20, 0) },
                new[] { E("a", "b"), E("b", "c") });
            Route ab = RoutePlanner.FindRoute(graph, "a", "b", null);
            Route ac = RoutePlanner.FindRoute(graph, "a", "c", null);
            Assert.AreEqual(1.0, RouteAlternatives.Overlap(ab, ac), 1e-9);
            Assert.AreEqual(10.0, RouteAlternatives.SharedMetres(ab, ac), 1e-9);
        }
    }
}
