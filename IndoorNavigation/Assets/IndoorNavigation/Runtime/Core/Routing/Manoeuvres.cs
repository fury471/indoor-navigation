using System;
using System.Collections.Generic;
using IndoorNavigation.Core.Ports;
using IndoorNavigation.Core.Venue;

namespace IndoorNavigation.Core.Routing
{
    /// <summary>What the walker does at one point of the route.</summary>
    public enum ManoeuvreKind
    {
        SlightLeft,
        SlightRight,
        Left,
        Right,
        SharpLeft,
        SharpRight,
        TurnAround,
        Door,
        StairsUp,
        StairsDown,
        LiftUp,
        LiftDown,
        Arrive,
    }

    /// <summary>One instruction of the route: a turn, a door, a floor change or the arrival, at a route node.</summary>
    public sealed class Manoeuvre
    {
        public Manoeuvre(ManoeuvreKind kind, int nodeIndex, double atMetres, int floor, int toFloor = 0, string landmark = null, bool throughDoor = false)
        {
            Kind = kind;
            NodeIndex = nodeIndex;
            AtMetres = atMetres;
            Floor = floor;
            ToFloor = toFloor;
            Landmark = string.IsNullOrWhiteSpace(landmark) ? null : landmark;
            ThroughDoor = throughDoor;
        }

        /// <summary>True when a door follows within a few metres and belongs to this step: "Turn right, then through the door".</summary>
        public bool ThroughDoor { get; }

        internal Manoeuvre WithDoor() => new Manoeuvre(Kind, NodeIndex, AtMetres, Floor, ToFloor, Landmark, true);

        public ManoeuvreKind Kind { get; }

        /// <summary>The route node where it happens (for a floor change, the stairs or lift on the floor left).</summary>
        public int NodeIndex { get; }

        /// <summary>Metres walked from the route's start to this point (rides count 0, as in <see cref="Route.LengthMetres"/>).</summary>
        public double AtMetres { get; }

        public int Floor { get; }

        /// <summary>For stairs and lifts: the floor the ride ends on.</summary>
        public int ToFloor { get; }

        /// <summary>A named thing at the spot, from the floor plan's doors ("Wide Lift"), or null.</summary>
        public string Landmark { get; }

        public bool IsTurn => Kind <= ManoeuvreKind.TurnAround;
        public bool IsFloorChange => Kind >= ManoeuvreKind.StairsUp && Kind <= ManoeuvreKind.LiftDown;
    }

    /// <summary>
    /// Turns a route into instructions (build 23): the instruction card's title, its distance line and
    /// icon, and the text steps (5c), all from one list. Route directions name the decision points
    /// and what to do at each (Allen 2000; Daniel and Denis 2004), so only the nodes where the walker
    /// has to act become steps: a change of direction, a door, a floor change and the arrival.
    /// Junctions where the route runs on are left out. Directions use the categories people use for
    /// turns, with "slight" and "sharp" beside left and right (Klippel et al. 2004); the angle
    /// limits between them are chosen values, kept here as constants.
    /// </summary>
    public static class Manoeuvres
    {
        /// <summary>A change of direction smaller than this is "straight on" and gives no step.</summary>
        public const double StraightDegrees = 25;

        /// <summary>Up to here a turn is "slight".</summary>
        public const double SlightDegrees = 60;

        /// <summary>Up to here it is a plain left or right; above, "sharp", and from <see cref="TurnAroundDegrees"/> "turn around".</summary>
        public const double TurnDegrees = 135;

        public const double TurnAroundDegrees = 165;

        /// <summary>A named door of the plan this close to a step is mentioned as a landmark.</summary>
        public const double LandmarkMetres = 2.5;

        /// <summary>A door this close after a turn, or before the arrival, joins that step.</summary>
        public const double CombineMetres = 3.0;

        /// <summary>Legs shorter than this give no reliable direction (a door's approach is about 0.8 m).</summary>
        private const double ShortLegMetres = 0.3;

        /// <summary>The steps of the route, in order; the last one is the arrival.</summary>
        public static List<Manoeuvre> Of(Route route, Func<int, FloorPlan> planOf = null)
        {
            var steps = new List<Manoeuvre>();
            if (route == null || route.Nodes.Count == 0) return steps;
            IReadOnlyList<GraphNode> nodes = route.Nodes;
            double along = 0;
            for (int i = 1; i < nodes.Count; i++)
            {
                GraphNode prev = nodes[i - 1], node = nodes[i];
                if (prev.Floor == node.Floor) along += RouteGraph.PlanDistance(prev.X, prev.Z, node.X, node.Z);
                if (i == nodes.Count - 1) break;
                GraphNode next = nodes[i + 1];

                if (next.Floor != node.Floor)
                {
                    if (prev.Floor != node.Floor) continue; // a ride through a middle floor: one step for the whole ride
                    int to = node.Floor, k = i + 1;
                    while (k < nodes.Count && (nodes[k].Kind == NodeKind.Lift || nodes[k].Kind == NodeKind.Stairs) && nodes[k].Floor != nodes[k - 1].Floor)
                    {
                        to = nodes[k].Floor;
                        k++;
                    }

                    bool lift = node.Kind == NodeKind.Lift;
                    ManoeuvreKind kind = to > node.Floor
                        ? lift ? ManoeuvreKind.LiftUp : ManoeuvreKind.StairsUp
                        : lift ? ManoeuvreKind.LiftDown : ManoeuvreKind.StairsDown;
                    steps.Add(new Manoeuvre(kind, i, along, node.Floor, to, Landmark(planOf, node)));
                    continue;
                }

                if (prev.Floor != node.Floor) continue; // stepping out of the lift or off the stairs: the next leg starts the walk

                if (node.Kind == NodeKind.Door)
                {
                    steps.Add(new Manoeuvre(ManoeuvreKind.Door, i, along, node.Floor, 0, Landmark(planOf, node)));
                    continue;
                }

                if (!TryTurn(nodes, i, out ManoeuvreKind turn)) continue;
                steps.Add(new Manoeuvre(turn, i, along, node.Floor, 0, Landmark(planOf, node)));
            }

            GraphNode end = nodes[nodes.Count - 1];
            steps.Add(new Manoeuvre(ManoeuvreKind.Arrive, nodes.Count - 1, along, end.Floor));

            // A door right after a turn or right before the arrival is part of that step, not a step of
            // its own: one instruction per decision point (Allen 2000), as in the blueprint's
            // "Turn right · In 20 m, through the open door".
            for (int i = steps.Count - 1; i > 0; i--)
            {
                Manoeuvre door = steps[i], before = steps[i - 1];
                if (door.Kind == ManoeuvreKind.Door && before.IsTurn && door.AtMetres - before.AtMetres <= CombineMetres)
                {
                    steps[i - 1] = before.WithDoor();
                    steps.RemoveAt(i);
                }
            }

            for (int i = steps.Count - 1; i > 0; i--)
            {
                Manoeuvre door = steps[i], before = steps[i - 1];
                if (before.Kind != ManoeuvreKind.Door) continue;
                if (door.Kind == ManoeuvreKind.Arrive && door.AtMetres - before.AtMetres <= CombineMetres)
                {
                    steps[i] = door.WithDoor();
                    steps.RemoveAt(i - 1);
                }
            }

            return steps;
        }

        /// <summary>
        /// The direction change at node <paramref name="i"/>, from the leg into it to the leg out of it.
        /// Very short legs (such as a user start node right before a junction, or a door's approach) look
        /// further along the same floor so a real turn is not dropped and a tiny jog does not read as a sharp turn.
        /// </summary>
        public static bool TryTurn(IReadOnlyList<GraphNode> nodes, int i, out ManoeuvreKind kind)
        {
            kind = ManoeuvreKind.Left;
            if (i <= 0 || i >= nodes.Count - 1) return false;
            GraphNode b = nodes[i];
            int ai = i - 1;
            while (ai > 0 && nodes[ai].Floor == b.Floor && RouteGraph.PlanDistance(nodes[ai].X, nodes[ai].Z, b.X, b.Z) < ShortLegMetres
                && nodes[ai - 1].Floor == b.Floor)
            {
                ai--;
            }

            GraphNode a = nodes[ai], c = nodes[i + 1];
            if (a.Floor != b.Floor || c.Floor != b.Floor) return false;
            double ux = b.X - a.X, uz = b.Z - a.Z, vx = c.X - b.X, vz = c.Z - b.Z;
            double lu = Math.Sqrt((ux * ux) + (uz * uz)), lv = Math.Sqrt((vx * vx) + (vz * vz));
            if (lu < ShortLegMetres || lv < ShortLegMetres) return false;
            double degrees = SignedDegrees(ux, uz, vx, vz);
            double size = Math.Abs(degrees);
            if (size < StraightDegrees) return false;
            bool right = degrees > 0;
            kind = size >= TurnAroundDegrees ? ManoeuvreKind.TurnAround
                : size > TurnDegrees ? (right ? ManoeuvreKind.SharpRight : ManoeuvreKind.SharpLeft)
                : size > SlightDegrees ? (right ? ManoeuvreKind.Right : ManoeuvreKind.Left)
                : right ? ManoeuvreKind.SlightRight : ManoeuvreKind.SlightLeft;
            return true;
        }

        /// <summary>
        /// The turn from direction u to direction v in plan coordinates, in degrees, positive to the
        /// right. The plan's x runs right and z down the page (north up), so a clockwise turn on the
        /// page is a right turn for the walker.
        /// </summary>
        public static double SignedDegrees(double ux, double uz, double vx, double vz) =>
            Math.Atan2((ux * vz) - (uz * vx), (ux * vx) + (uz * vz)) * 180.0 / Math.PI;

        /// <summary>
        /// The next step still ahead of a user whose next route node is <paramref name="nextNodeIndex"/>,
        /// and the metres to it along the route from the user's place on it; null at the end.
        /// </summary>
        public static Manoeuvre Upcoming(IReadOnlyList<Manoeuvre> steps, Route route, int nextNodeIndex, PlanPose pose, out double metres, NavigationTuning tuning = null)
        {
            metres = 0;
            if (steps == null || route == null || steps.Count == 0 || nextNodeIndex >= route.Nodes.Count) return null;
            RouteSnap snap = RouteProgress.Snap(route, nextNodeIndex, pose, tuning);
            int from = snap.OnRoute ? snap.NextIndex : Math.Max(0, nextNodeIndex);
            Manoeuvre step = null;
            foreach (Manoeuvre m in steps)
            {
                if (m.NodeIndex >= from)
                {
                    step = m;
                    break;
                }
            }

            if (step == null) return null;
            GraphNode first = route.Nodes[from];
            double sx = snap.OnRoute ? snap.X : pose.X, sz = snap.OnRoute ? snap.Z : pose.Z;
            metres = first.Floor == pose.Floor ? RouteGraph.PlanDistance(sx, sz, first.X, first.Z) : 0;
            for (int i = from; i < step.NodeIndex; i++)
            {
                GraphNode a = route.Nodes[i], b = route.Nodes[i + 1];
                if (a.Floor == b.Floor) metres += RouteGraph.PlanDistance(a.X, a.Z, b.X, b.Z);
            }

            return step;
        }

        /// <summary>The name of the nearest named door of the plan within <see cref="LandmarkMetres"/> of the node, or null.</summary>
        private static string Landmark(Func<int, FloorPlan> planOf, GraphNode node)
        {
            FloorPlan plan = planOf?.Invoke(node.Floor);
            if (plan == null) return null;
            string best = null;
            double nearest = LandmarkMetres;
            foreach (PlanDoor door in plan.Doors)
            {
                if (string.IsNullOrWhiteSpace(door.Name)) continue;
                double d = Segments.DistanceToSegment(node.X, node.Z, door.Corners.A.X, door.Corners.A.Z, door.Corners.B.X, door.Corners.B.Z);
                if (d <= nearest)
                {
                    nearest = d;
                    best = door.Name.Trim();
                }
            }

            return best;
        }
    }
}
