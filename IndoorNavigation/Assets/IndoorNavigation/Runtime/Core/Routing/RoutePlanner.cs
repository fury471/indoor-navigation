using System.Collections.Generic;
using IndoorNavigation.Core.Ports;
using IndoorNavigation.Core.Venue;

namespace IndoorNavigation.Core.Routing
{
    /// <summary>The route requirements a user can set on screen 5.</summary>
    public sealed class RouteOptions
    {
        /// <param name="onlyFloorLinks">
        /// When set, floors may only be changed by these stairs or lift edges (build 26: the best route
        /// by one staircase or lift, <see cref="RouteAlternatives"/>); null allows every floor link.
        /// </param>
        public RouteOptions(bool avoidStairs = false, bool allowStaffOnly = false, ISet<GraphEdge> onlyFloorLinks = null)
        {
            AvoidStairs = avoidStairs;
            AllowStaffOnly = allowStaffOnly;
            OnlyFloorLinks = onlyFloorLinks;
        }

        public bool AvoidStairs { get; }
        public bool AllowStaffOnly { get; }
        public ISet<GraphEdge> OnlyFloorLinks { get; }

        public bool Allows(GraphEdge edge) =>
            (!AvoidStairs || edge.StepFree) && (AllowStaffOnly || !edge.StaffOnly)
            && (OnlyFloorLinks == null || !edge.IsFloorLink || OnlyFloorLinks.Contains(edge));

        /// <summary>The same options, changing floor only by <paramref name="floorLinks"/>.</summary>
        public RouteOptions Via(ISet<GraphEdge> floorLinks) => new RouteOptions(AvoidStairs, AllowStaffOnly, floorLinks);

        /// <summary>The same options with Avoid stairs set as given.</summary>
        public RouteOptions WithAvoidStairs(bool avoid) => new RouteOptions(avoid, AllowStaffOnly, OnlyFloorLinks);
    }

    /// <summary>A planned route: the nodes to walk through, in order.</summary>
    public sealed class Route
    {
        public Route(IReadOnlyList<GraphNode> nodes, double lengthMetres, bool usesStairs, bool usesLift)
        {
            Nodes = nodes;
            LengthMetres = lengthMetres;
            UsesStairs = usesStairs;
            UsesLift = usesLift;
        }

        public IReadOnlyList<GraphNode> Nodes { get; }

        /// <summary>Metres walked on the floor plans; the ride on stairs or lift is not counted.</summary>
        public double LengthMetres { get; }

        public bool UsesStairs { get; }
        public bool UsesLift { get; }
        public GraphNode Start => Nodes[0];
        public GraphNode End => Nodes[Nodes.Count - 1];

        /// <summary>The id of the first node when the route starts where the user stood (<see cref="FromUser"/>).</summary>
        public const string UserNodeId = "you";

        /// <summary>
        /// The same route, starting where the user stands (build 22): the walk to the first graph node
        /// becomes the first leg, so the route, the progress along it and the off-route check all begin
        /// at the user instead of at a node up to several metres away. Unchanged when the user stands
        /// within <paramref name="withinMetres"/> of the first node or on another floor.
        /// </summary>
        public static Route FromUser(Route route, PlanPose pose, double withinMetres)
        {
            if (route == null || route.Nodes.Count == 0) return route;
            GraphNode first = route.Nodes[0];
            double reach = pose.DistanceTo(first.Floor, first.X, first.Z);
            if (double.IsInfinity(reach) || reach <= withinMetres) return route;
            var nodes = new List<GraphNode>(route.Nodes.Count + 1) { new GraphNode(UserNodeId, NodeKind.Junction, pose.Floor, pose.X, pose.Z) };
            nodes.AddRange(route.Nodes);
            return new Route(nodes, route.LengthMetres + reach, route.UsesStairs, route.UsesLift);
        }
    }

    /// <summary>
    /// Shortest routes with Dijkstra's algorithm (Dijkstra 1959). On a correct graph it always
    /// returns the shortest route, so routing needs no AI. With a few dozen nodes, picking the
    /// closest unvisited node by a simple scan is fast enough and easier to read than a heap.
    /// </summary>
    public static class RoutePlanner
    {
        /// <summary>
        /// Extra cost, in metres, for each floor a route climbs or descends. It stops a route
        /// from changing floor just to save a few metres, and breaks ties between floor links.
        /// </summary>
        public const double FloorChangeCost = 5.0;

        /// <summary>The shortest allowed route, or null if no route meets the options.</summary>
        public static Route FindRoute(RouteGraph graph, string fromId, string toId, RouteOptions options) =>
            FindRoute(graph, fromId, toId, options, null);

        /// <summary>
        /// The shortest allowed route when each edge also costs <paramref name="extraCost"/> (build 26:
        /// the penalty method's penalties, <see cref="RouteAlternatives"/>). The route's length is still
        /// the metres walked; only the choice of route sees the extra cost.
        /// </summary>
        public static Route FindRoute(RouteGraph graph, string fromId, string toId, RouteOptions options, System.Func<GraphEdge, double> extraCost)
        {
            options = options ?? new RouteOptions();
            if (graph.Node(fromId) == null || graph.Node(toId) == null)
            {
                return null;
            }

            var cost = new Dictionary<string, double>();
            var previous = new Dictionary<string, (string NodeId, GraphEdge Edge)>();
            var done = new HashSet<string>();
            foreach (GraphNode node in graph.Nodes)
            {
                cost[node.Id] = double.PositiveInfinity;
            }

            cost[fromId] = 0;

            while (true)
            {
                string current = ClosestUnvisited(cost, done);
                if (current == null || current == toId)
                {
                    break; // reached the target, or everything left is unreachable
                }

                done.Add(current);
                foreach ((GraphEdge edge, string other) in graph.EdgesFrom(current))
                {
                    if (done.Contains(other) || !options.Allows(edge))
                    {
                        continue;
                    }

                    double candidate = cost[current] + EdgeCost(graph, edge) + (extraCost?.Invoke(edge) ?? 0);
                    if (candidate < cost[other])
                    {
                        cost[other] = candidate;
                        previous[other] = (current, edge);
                    }
                }
            }

            return double.IsPositiveInfinity(cost[toId]) ? null : BuildRoute(graph, fromId, toId, previous);
        }

        public static double EdgeCost(RouteGraph graph, GraphEdge edge)
        {
            GraphNode a = graph.Node(edge.FromId);
            GraphNode b = graph.Node(edge.ToId);
            double walked = edge.IsFloorLink ? 0 : RouteGraph.PlanDistance(a.X, a.Z, b.X, b.Z);
            return walked + FloorChangeCost * System.Math.Abs(a.Floor - b.Floor);
        }

        private static string ClosestUnvisited(Dictionary<string, double> cost, HashSet<string> done)
        {
            string best = null;
            double bestCost = double.PositiveInfinity;
            foreach (KeyValuePair<string, double> entry in cost)
            {
                if (!done.Contains(entry.Key) && entry.Value < bestCost)
                {
                    best = entry.Key;
                    bestCost = entry.Value;
                }
            }

            return best;
        }

        private static Route BuildRoute(
            RouteGraph graph, string fromId, string toId, Dictionary<string, (string NodeId, GraphEdge Edge)> previous)
        {
            var nodes = new List<GraphNode>();
            double length = 0;
            bool stairs = false;
            bool lift = false;

            for (string id = toId; id != fromId; id = previous[id].NodeId)
            {
                GraphEdge edge = previous[id].Edge;
                GraphNode a = graph.Node(edge.FromId);
                GraphNode b = graph.Node(edge.ToId);
                stairs |= edge.Kind == EdgeKind.Stairs;
                lift |= edge.Kind == EdgeKind.Lift;
                if (!edge.IsFloorLink)
                {
                    length += RouteGraph.PlanDistance(a.X, a.Z, b.X, b.Z);
                }

                nodes.Add(graph.Node(id));
            }

            nodes.Add(graph.Node(fromId));
            nodes.Reverse();
            return new Route(nodes, length, stairs, lift);
        }
    }
}
