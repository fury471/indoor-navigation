using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using IndoorNavigation.Adapters.Data;
using IndoorNavigation.Adapters.Placeholders;
using IndoorNavigation.Core.Miniature;
using IndoorNavigation.Core.Positioning;
using IndoorNavigation.Core.Ports;
using IndoorNavigation.Core.Routing;
using IndoorNavigation.Core.Venue;
using NUnit.Framework;
using UnityEngine;

namespace IndoorNavigation.Adapters.Tests
{
    /// <summary>
    /// The IKDC package built into the app (floor 1 demo zone, 31 Oct; floors 2 and 3 from lab visit 2,
    /// package 1.6.2), read as the app reads it.
    /// Skipped where the package is absent, as in a fresh clone: building data stays out of git.
    /// </summary>
    public sealed class IkdcPackageTests
    {
        private static VenuePackage Load()
        {
            string folder = Path.Combine(Application.streamingAssetsPath, "IKDC");
            if (!File.Exists(Path.Combine(folder, "manifest.json")))
            {
                Assert.Ignore("The IKDC package is not in StreamingAssets on this machine: it stays out of the repository.");
            }

            var plans = new List<FloorPlan>();
            foreach (string file in Directory.GetFiles(folder, "*.json"))
            {
                if (VenueJsonReader.IsFloorPlanFile(file)) plans.Add(VenueJsonReader.ReadFloorPlan(File.ReadAllText(file), Path.GetFileName(file)));
            }

            return VenueJsonReader.ReadPackage(
                File.ReadAllText(Path.Combine(folder, "manifest.json")),
                File.ReadAllText(Path.Combine(folder, "catalogue.json")),
                File.ReadAllText(Path.Combine(folder, "graph.json")),
                plans);
        }

        private static string[] Find(VenuePackage venue, string text) =>
            PlaceholderPlaceSearch.SearchCatalogue(venue, new SearchRequest(venue.Id, "1.1.0", text, null, false))
                .Suggestions.Select(s => s.PlaceId).ToArray();

        [Test]
        public void Package_IsValid_WithThePlanOfFloor1()
        {
            VenuePackage venue = Load();
            Assert.IsEmpty(VenueValidator.Validate(venue));
            FloorPlan plan = venue.PlanOf(1);
            Assert.IsNotNull(plan);
            Assert.Greater(plan.Spaces.Count(s => s.InDemo), 0);
            Assert.Greater(plan.Walls.Count, 100);
        }

        [Test]
        public void Routes_FromTheVrLab_ReachTheToiletAndClimbStairsS1()
        {
            VenuePackage venue = Load();
            Route toilet = RoutePlanner.FindRoute(venue.Graph, "n-vr-lab", "d-toilet-1", new RouteOptions());
            Assert.IsNotNull(toilet);
            Assert.AreEqual(24.1, toilet.LengthMetres, 0.5, "Along the corridor's middle and through the toilet lobby's doorway (build 17).");

            // Package 1.7.1: Stairs S1 and the lifts stand side by side, so the shortest way up may be either;
            // the way by Stairs S1 is the route through its flights (build 26's route options offer both).
            ConnectorGroup s1 = ConnectorGroup.Of(venue.Graph, RouteChoiceSettings.Default.ConnectorBankMetres)
                .First(g => g.Kind == EdgeKind.Stairs && g.Nodes.Any(n => n.Floor == 1));
            Route up = RoutePlanner.FindRoute(venue.Graph, "n-vr-lab", "stairs-3", new RouteOptions().Via(s1.Edges));
            Assert.IsNotNull(up);
            Assert.IsTrue(up.UsesStairs);
            Route stepFree = RoutePlanner.FindRoute(venue.Graph, "n-vr-lab", "stairs-3", new RouteOptions(true));
            Assert.IsNotNull(stepFree, "Step-free, the lifts lead up (package 1.5.0).");
            Assert.IsTrue(stepFree.UsesLift);
            Assert.IsFalse(stepFree.UsesStairs);

            MiniatureModel model = MiniatureBuilder.Build(venue, up, new PlanPose(1, 42.94, 61.96, 0), 1);
            // Package 1.7.1 (build 28): Fury's stairs entries put each flight where it is entered, so the way up
            // leaves the first flight on floor 2 and walks round the landing to the next: floor 2 is walked on.
            CollectionAssert.AreEqual(new[] { 1, 2, 3 }, model.Floors.Select(f => f.Floor).ToList(),
                "The exploded view stacks the floors walked on (build 21); with stairs entries that includes floor 2's landing.");
            Assert.IsTrue(venue.Graph.Edges.Any(e => e.IsFloorLink && e.FromId.StartsWith("se-") && e.ToId.StartsWith("se-")),
                "Stairs S1's flights run from a floor's way up to the next floor's way down (package 1.7.1).");
        }

        [Test]
        public void CorridorCentring_MovesJunctionsALittle_AndPutsNoWallOnALeg()
        {
            // Build 22. Checked offline on package 1.6.1: 23 of 40 junctions move, at most 1.37 m.
            VenuePackage venue = Load();
            VenuePackage centred = CorridorCentring.Apply(venue, NavigationTuning.Default, out CentringResult result);

            Assert.Greater(result.Moved, 0);
            Assert.LessOrEqual(result.LargestMetres, NavigationTuning.Default.CorridorMaxShiftMetres);
            foreach (GraphEdge edge in venue.Graph.Edges)
            {
                GraphNode a = venue.Graph.Node(edge.FromId), b = venue.Graph.Node(edge.ToId);
                if (a.Floor != b.Floor) continue;
                GraphNode a2 = centred.Graph.Node(a.Id), b2 = centred.Graph.Node(b.Id);
                FloorPlan plan = venue.PlanOf(a.Floor);
                bool before = plan.Walls.Concat(plan.GlassWalls).Any(w => Segments.Crossing(a.X, a.Z, b.X, b.Z, w.A.X, w.A.Z, w.B.X, w.B.Z) >= 0);
                bool after = plan.Walls.Concat(plan.GlassWalls).Any(w => Segments.Crossing(a2.X, a2.Z, b2.X, b2.Z, w.A.X, w.A.Z, w.B.X, w.B.Z) >= 0);
                Assert.IsFalse(after && !before, edge.FromId + " - " + edge.ToId + " now crosses a wall.");
            }
        }

        [Test]
        public void ArGuidance_FromTheVrLab_HidesTheToiletUntilItIsInSight()
        {
            VenuePackage venue = Load();
            Route route = RoutePlanner.FindRoute(venue.Graph, "n-vr-lab", "d-toilet-1", new RouteOptions());
            GraphNode start = venue.Graph.Node("n-vr-lab");
            ArGuidanceFrame inLab = ArGuidance.Plan(route, 1, new PlanPose(1, start.X, start.Z, 270), venue.PlanOf(1));
            Assert.IsNull(inLab.PinAt, "Toilet 1 lies behind the VR lab's walls.");
            Assert.GreaterOrEqual(inLab.Points.Count, 2, "The way to the door is in sight.");
            Assert.IsFalse(inLab.ReachesDestination);

            GraphNode lobby = venue.Graph.Node("j-toilet-lobby");
            int next = route.Nodes.ToList().FindIndex(n => n.Id == "d-toilet-1");
            ArGuidanceFrame atLobby = ArGuidance.Plan(route, next, new PlanPose(1, lobby.X, lobby.Z, 90), venue.PlanOf(1));
            Assert.IsNotNull(atLobby.PinAt, "In front of the toilets the destination shows.");
            Assert.IsTrue(atLobby.ReachesDestination);
        }

        [Test]
        public void Plan_HasTheLabelledDoorsStairsAndGlass()
        {
            FloorPlan plan = Load().PlanOf(1);
            Assert.Greater(plan.DoorSymbols.Count, 40, "Fury's labelled doors (4 Nov).");
            Assert.Greater(plan.StairLines.Count, 10);
            Assert.AreEqual(1, plan.GlassWalls.Count);
            foreach (PlanDoorSymbol door in plan.DoorSymbols) Assert.That(door.Width, Is.InRange(0.3, 2.0), "A door leaf is between 0.3 and 2 m.");
        }

        [Test]
        public void Plan_LeavesEveryRecordedDoorwayOpen([Values(1, 2, 3)] int floor)
        {
            FloorPlan plan = Load().PlanOf(floor);
            foreach (PlanDoor door in plan.Doors)
            {
                // Package 1.6.2 (decision record 18): floor 2's lift doors stay stacked with floors 1 and 3,
                // while the floor 2 booking-screen drawing places the lift fronts 0.5-0.8 m north (site check open).
                if (floor == 2 && (door.Id == "lift-wide" || door.Id == "lift-narrow")) continue;

                // Walk through the middle of the doorway, 0.6 m each side: no wall may stand in the way.
                PlanPoint a = door.Corners.A, b = door.Corners.B;
                double mx = (a.X + b.X) / 2, mz = (a.Z + b.Z) / 2, len = door.Corners.Length;
                double nx = -(b.Z - a.Z) / len * 0.6, nz = (b.X - a.X) / len * 0.6;
                foreach (PlanSegment wall in plan.Walls)
                {
                    Assert.Less(Segments.Crossing(mx - nx, mz - nz, mx + nx, mz + nz, wall.A.X, wall.A.Z, wall.B.X, wall.B.Z), 0, door.Id + " is blocked by a wall.");
                }
            }
        }

        [Test]
        public void Route_KeepsHalfAMetreFromWalls_AwayFromDoorways()
        {
            // The scans and the drawing disagree by 0.1-0.3 m (decision record 14), so the route keeps
            // 0.5 m from every wall, except within 0.6 m of a doorway, which it crosses square-on.
            VenuePackage venue = Load();
            FloorPlan plan = venue.PlanOf(1);
            foreach (GraphEdge edge in venue.Graph.Edges)
            {
                GraphNode a = venue.Graph.Node(edge.FromId), b = venue.Graph.Node(edge.ToId);
                if (a.Floor != 1 || b.Floor != 1) continue;
                double length = Math.Sqrt(((b.X - a.X) * (b.X - a.X)) + ((b.Z - a.Z) * (b.Z - a.Z)));
                for (double t = 0; t <= length; t += 0.1)
                {
                    double x = a.X + (b.X - a.X) * t / Math.Max(length, 1e-9), z = a.Z + (b.Z - a.Z) * t / Math.Max(length, 1e-9);
                    if ((IsDoorway(a) && t < 0.6) || (IsDoorway(b) && length - t < 0.6)) continue;
                    foreach (PlanSegment wall in plan.Walls)
                    {
                        Assert.GreaterOrEqual(Segments.DistanceToSegment(x, z, wall.A.X, wall.A.Z, wall.B.X, wall.B.Z), 0.5, edge.FromId + " - " + edge.ToId);
                    }
                }
            }
        }

        [Test]
        public void Floors2And3_HaveTheirPlans_WithRoomNumbersAndTheRecordedDoors()
        {
            VenuePackage venue = Load();
            FloorPlan two = venue.PlanOf(2), three = venue.PlanOf(3);
            Assert.IsNotNull(two);
            Assert.IsNotNull(three);
            Assert.IsTrue(two.Spaces.Any(s => s.Label == "211" && s.Name.StartsWith("211 ", StringComparison.Ordinal)), "Room numbers from the floor 2 screen plan.");
            Assert.AreEqual(4, two.Spaces.Count(s => s.Kind == PlanSpaceKind.Toilet && s.Label == "WC"), "The four WCs the screen plan marks.");
            Assert.AreEqual(2, venue.FindPlace("restaurant")?.Floor, "The restaurant is on the entrance floor, plan 2 (design.lth.se).");
            Assert.Greater(two.Walls.Count, 100);
            Assert.Greater(three.Walls.Count, 100);
            CollectionAssert.IsSupersetOf(three.Doors.Select(d => d.Id).ToList(), new[] { "lift-wide", "lift-narrow", "room-308", "room-310" });
            Assert.Greater(two.Zones.Count, 0, "The lift lobby map's zone.");
            Assert.Greater(three.Zones.Count, 1, "The lift lobby and the printer zone.");
        }

        [Test]
        public void EveryFloor_HasItsFootprintFirst_AndFloor3HasRooms308And310([Values(1, 2, 3)] int floor)
        {
            VenuePackage venue = Load();
            FloorPlan plan = venue.PlanOf(floor);
            PlanSpace building = plan.Spaces[0];
            Assert.AreEqual("building", building.Id, "The footprint is drawn first, under the rooms (package 1.6.0).");
            Assert.AreEqual(PlanSpaceKind.Other, building.Kind);
            GraphNode lift = venue.Graph.Node("lift-wide-" + floor);
            Assert.IsTrue(Polygons.Contains(building.Outline, lift.X - 1.5, lift.Z), "The lift lobby lies inside the footprint.");
            if (floor == 3)
            {
                foreach (string room in new[] { "room-308", "room-310" })
                {
                    PlanSpace space = plan.Spaces.FirstOrDefault(s => s.Id == room);
                    Assert.IsNotNull(space, room);
                    GraphNode inside = venue.Graph.Node("n-" + room);
                    Assert.IsTrue(Polygons.Contains(space.Outline, inside.X, inside.Z), room + " holds its approach point.");
                }
            }
        }

        [Test]
        public void FurysLabels_PutStairsS1InItsSpace_AndRouteToTheNewPlaces()
        {
            // Package 1.6.1: Fury's pins from the plan labelling page (21 Nov 2026). Package 1.6.2: on floors 2
            // and 3 the stairwell is ringed by the guard rails Fury drew (28 Nov), so the stairs are reached
            // at the rail's outside, beside the space.
            VenuePackage venue = Load();
            for (int floor = 1; floor <= 3; floor++)
            {
                GraphNode stairs = venue.Graph.Node("stairs-" + floor);
                PlanSpace s1 = venue.PlanOf(floor).Spaces.First(s => s.Kind == PlanSpaceKind.Stairs && s.Name == "Stairs S1");
                bool inside = Polygons.Contains(s1.Outline, stairs.X, stairs.Z);
                Assert.IsTrue(inside || Polygons.DistanceToOutline(s1.Outline, stairs.X, stairs.Z) < 2.5, "Stairs S1's node is at its space on floor " + floor);
            }

            // The west-wing stairs (floors 2 and 3 only): the shortest way from room 216 up to 310; step-free goes by lift.
            Route up = RoutePlanner.FindRoute(venue.Graph, "n-room-216", "n-room-310", new RouteOptions());
            Assert.IsTrue(up.UsesStairs && !up.UsesLift, "Stairs when they are shorter (Fury, build 20 test).");
            Route level = RoutePlanner.FindRoute(venue.Graph, "n-room-216", "n-room-310", new RouteOptions(true));
            Assert.IsTrue(level.UsesLift && !level.UsesStairs, "Avoid stairs: the lift.");

            foreach (string place in new[] { "dining-hall", "restaurant-reception", "wc-north-2", "wc-west-2", "stairs-west-2", "stairs-west-3" })
            {
                Place p = venue.FindPlace(place);
                Assert.IsNotNull(p, place);
                Assert.IsNotNull(RoutePlanner.FindRoute(venue.Graph, "n-vr-lab", venue.ApproachNodeOf(p), new RouteOptions(true)), place + " has a step-free route.");
            }
        }

        [Test]
        public void DoorNames_FromThePackage_OfferEachDoorwayOnce()
        {
            // Package 1.6.2: Fury named the doors Fix position offers (28 Nov 2026).
            VenuePackage venue = Load();
            var doors = new List<DoorInfo>();
            foreach (AreaInfo area in venue.Manifest.Areas) doors.AddRange(DoorList.FromArea(area));
            List<DoorInfo> offered = DoorList.Distinct(doors);

            Assert.Less(offered.Count, doors.Count, "The VR lab door and the lift doors are in several maps.");
            Assert.AreEqual(1, offered.Count(d => d.Label == "VR Lab" && !d.Inside), "Once from the corridor ...");
            Assert.AreEqual(1, offered.Count(d => d.Label == "VR Lab" && d.Inside), "... and once from inside.");
            Assert.IsTrue(offered.All(d => d.Label != null), "Every offered door has a name.");
        }

        [Test]
        public void VisitorFacts_CarryNoAuthoringNotes()
        {
            // Package 1.7.0 (decision record 21): screen 4 shows catalogue words as the reasons for a
            // suggestion, so who recorded a place, when, and from which drawing stay in "note".
            VenuePackage venue = Load();
            var notes = new System.Text.RegularExpressions.Regex(@"Fury|screen plan|zone map|\b20\d\d\b");
            foreach (Place place in venue.Places)
                foreach (string text in new[] { place.Description, place.Hint, place.Rules })
                    Assert.IsFalse(text != null && notes.IsMatch(text), place.Id + ": \"" + text + "\"");
            Assert.IsNotNull(venue.FindPlace("printer-3").Description, "The printer keeps a visitor-facing description.");
        }

        [Test]
        public void ThePrinterRequest_HasFactsToMatch()
        {
            // RQ2's printer case (decision record 20): the floor 3 printer is a place search can offer.
            VenuePackage venue = Load();
            var facts = new IndoorNavigation.Core.Search.CatalogueFacts(venue);
            Assert.IsTrue(facts.HasPlace("printer-3"));
            Assert.IsNotEmpty(facts.FactsOf("printer-3"));
        }

        [Test]
        public void Lifts_StackOnAllThreeFloors()
        {
            VenuePackage venue = Load();
            foreach (string lift in new[] { "lift-wide", "lift-narrow" })
            {
                GraphNode one = venue.Graph.Node(lift + "-1");
                PlanDoor door1 = venue.PlanOf(1).Doors.First(d => d.Id == lift);
                for (int floor = 2; floor <= 3; floor++)
                {
                    GraphNode up = venue.Graph.Node(lift + "-" + floor);
                    Assert.AreEqual(one.X, up.X, 1e-9, lift + " on floor " + floor);
                    Assert.AreEqual(one.Z, up.Z, 1e-9, lift + " on floor " + floor);
                    PlanDoor door = venue.PlanOf(floor).Doors.First(d => d.Id == lift);
                    Assert.AreEqual(door1.Corners.A.X, door.Corners.A.X, 1e-9);
                    Assert.AreEqual(door1.Corners.B.Z, door.Corners.B.Z, 1e-9);
                }
            }
        }

        [Test]
        public void Route_FromTheVrLabToRoom310_TakesTheLift_AndIsStepFree()
        {
            VenuePackage venue = Load();
            Route route = RoutePlanner.FindRoute(venue.Graph, "n-vr-lab", "n-room-310", new RouteOptions());
            Assert.IsNotNull(route);
            Assert.IsTrue(route.UsesLift, "Floor changes go by lift, as Fury noted in the report draft.");
            Assert.IsNotNull(RoutePlanner.FindRoute(venue.Graph, "n-vr-lab", "n-room-310", new RouteOptions(true)));
            Assert.AreEqual(3, venue.FloorOf(venue.FindPlace("room-310")));
        }

        [Test]
        public void EveryMapsMarkers_AreItsDoorsOnThePlan()
        {
            // The positioning fits each world map to these markers; the plan draws the same doors, so the dot,
            // the drawing and the route agree (lab visit 2 check).
            VenuePackage venue = Load();
            var doorOf = new Dictionary<string, string[]>
            {
                { "stairs-elevator-zone01", new[] { "lift-wide", "lift-narrow" } },
                { "stairs-elevator-zone02", new[] { "lift-wide", "lift-narrow" } },
                { "printer-zone", new[] { "room-308", "room-310" } },
            };
            foreach (KeyValuePair<string, string[]> pair in doorOf)
            {
                AreaInfo area = venue.Area(pair.Key);
                Assert.IsNotNull(area, pair.Key);
                FloorPlan plan = venue.PlanOf(area.Floor);
                for (int i = 0; i < pair.Value.Length; i++)
                {
                    PlanDoor door = plan.Doors.First(d => d.Id == pair.Value[i]);
                    var left = area.Markers.First(m => m.Id == "d" + (i + 1) + "-left");
                    var right = area.Markers.First(m => m.Id == "d" + (i + 1) + "-right");
                    Assert.AreEqual(door.Corners.A.X, left.X, 0.01, pair.Key);
                    Assert.AreEqual(door.Corners.A.Z, left.Z, 0.01, pair.Key);
                    Assert.AreEqual(door.Corners.B.X, right.X, 0.01, pair.Key);
                    Assert.AreEqual(door.Corners.B.Z, right.Z, 0.01, pair.Key);
                }
            }
        }

        private static bool IsDoorway(GraphNode node) =>
            node.Kind == NodeKind.Door || node.Kind == NodeKind.Lift || node.Kind == NodeKind.Stairs;

        [Test]
        public void Search_FindsPlacesByWordAndFloorNumber()
        {
            VenuePackage venue = Load();
            Assert.Contains("toilets-1", Find(venue, "where is the toilet"));
            Assert.AreEqual("stairs-s1", Find(venue, "stairs")[0], "The shorter name is the closer match.");
            Assert.AreEqual(3, venue.FindPlace(Find(venue, "floor 3")[0]).Floor, "A single digit counts.");
            Assert.AreEqual("lifts-1", Find(venue, "elevator")[0]);
        }

        [Test]
        public void Search_WithAvoidStairs_ExcludesPlacesWithoutStepFreeAccess()
        {
            var manifest = new VenueManifest(
                "sample-venue", "Sample", "1.0.0", "1.0.0",
                new[] { new FloorInfo(1, "Floor 1") },
                new[] { new AreaInfo("a1", 1, "Floor 1") },
                "a1",
                new[] { new PackageFile("catalogue.json", 1, "x"), new PackageFile("graph.json", 1, "x") });
            var places = new[]
            {
                new Place("printer", PlaceKind.Object, "Black-and-white printer", "printer", floor: 1, approachNodeId: "n-printer"),
                new Place("colour-printer", PlaceKind.Object, "Colour printer", "printer", floor: 1, approachNodeId: "n-colour"),
            };
            var nodes = new[]
            {
                new GraphNode("a1", NodeKind.Junction, 1, 0, 0),
                new GraphNode("n-printer", NodeKind.Approach, 1, 5, 0),
                new GraphNode("n-colour", NodeKind.Approach, 1, 0, 5),
            };
            var edges = new[]
            {
                new GraphEdge("a1", "n-printer", EdgeKind.Corridor, stepFree: true),
                new GraphEdge("a1", "n-colour", EdgeKind.Door, stepFree: false),
            };
            var venue = new VenuePackage(manifest, places, new RouteGraph(nodes, edges));

            SearchAnswer all = PlaceholderPlaceSearch.SearchCatalogue(venue, new SearchRequest("sample-venue", "1.0.0", "printer", null, false));
            CollectionAssert.AreEquivalent(new[] { "printer", "colour-printer" }, all.Suggestions.Select(s => s.PlaceId).ToArray());

            SearchAnswer stepFree = PlaceholderPlaceSearch.SearchCatalogue(venue, new SearchRequest("sample-venue", "1.0.0", "printer", null, true));
            CollectionAssert.AreEqual(new[] { "printer" }, stepFree.Suggestions.Select(s => s.PlaceId).ToArray(),
                "AvoidStairs filters out places whose only route has steps.");
        }
    }
}
