using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using IndoorNavigation.Core.Venue;

namespace IndoorNavigation.Core.Routing
{
    /// <summary>
    /// How many route options screen 5 offers and how different they must be (build 26). Kept together
    /// so they are set, logged and tested in one place, as <see cref="NavigationTuning"/> is.
    /// </summary>
    public sealed class RouteChoiceSettings
    {
        public static readonly RouteChoiceSettings Default = new RouteChoiceSettings();

        /// <param name="maxRoutes">At most this many options, the fastest included (Google Maps shows up to three).</param>
        /// <param name="maxStretch">
        /// An option may cost at most this many times the fastest (Abraham et al. 2013, "bounded stretch",
        /// 1 + ε). Their road tests used ε = 25 % on the detour; indoor routes are tens of metres, where
        /// 50 % on the whole route is a few metres, so 1.5 is the starting value, to check in the pilot.
        /// </param>
        /// <param name="maxSharing">
        /// Two options may share at most this part of the shorter one's walked metres (Abraham et al. 2013,
        /// "limited sharing", γ = 80 % in their tests).
        /// </param>
        /// <param name="penalty">
        /// The penalty method (Bader et al. 2011): after each route, every edge on it costs this fraction of
        /// its cost more, and the shortest route is found again. Their road networks used a few percent per
        /// round over many rounds; a building's graph has a few dozen edges, so one strong round does the same.
        /// </param>
        /// <param name="penaltyRounds">How many penalised routes are tried.</param>
        /// <param name="connectorBankMetres">
        /// Lifts (or stairs) of one kind this close on a floor they share are one choice for the visitor:
        /// two lift cars in one lobby, or one stairwell's flights, entered at either end of the landing
        /// (build 28: package 1.7.1 enters each flight where Fury labelled it, about 6 m apart on floor 2).
        /// </param>
        public RouteChoiceSettings(int maxRoutes = 3, double maxStretch = 1.5, double maxSharing = 0.8,
            double penalty = 1.0, int penaltyRounds = 2, double connectorBankMetres = 8.0)
        {
            if (maxRoutes < 1) throw new ArgumentOutOfRangeException(nameof(maxRoutes));
            if (maxStretch < 1) throw new ArgumentOutOfRangeException(nameof(maxStretch));
            if (maxSharing <= 0 || maxSharing > 1) throw new ArgumentOutOfRangeException(nameof(maxSharing));
            if (penalty < 0) throw new ArgumentOutOfRangeException(nameof(penalty));
            if (penaltyRounds < 0) throw new ArgumentOutOfRangeException(nameof(penaltyRounds));
            if (connectorBankMetres < 0) throw new ArgumentOutOfRangeException(nameof(connectorBankMetres));
            MaxRoutes = maxRoutes;
            MaxStretch = maxStretch;
            MaxSharing = maxSharing;
            Penalty = penalty;
            PenaltyRounds = penaltyRounds;
            ConnectorBankMetres = connectorBankMetres;
        }

        public int MaxRoutes { get; }
        public double MaxStretch { get; }
        public double MaxSharing { get; }
        public double Penalty { get; }
        public int PenaltyRounds { get; }
        public double ConnectorBankMetres { get; }

        public override string ToString() => string.Format(CultureInfo.InvariantCulture,
            "up to {0} routes, stretch {1:0.##}, sharing {2:0.##}, penalty {3:0.##} x {4}, banks {5:0.#} m",
            MaxRoutes, MaxStretch, MaxSharing, Penalty, PenaltyRounds, ConnectorBankMetres);
    }

    /// <summary>
    /// One way between floors as the visitor sees it: a staircase, or a lift bank (lifts side by side are
    /// one choice). Read from the graph: the stairs or lift edges that join up, merged with others of the
    /// same kind whose nodes are within <see cref="RouteChoiceSettings.ConnectorBankMetres"/>.
    /// </summary>
    public sealed class ConnectorGroup
    {
        private readonly HashSet<string> nodeIds;

        private ConnectorGroup(EdgeKind kind, List<GraphNode> nodes, HashSet<GraphEdge> edges)
        {
            Kind = kind;
            Nodes = nodes;
            Edges = edges;
            nodeIds = new HashSet<string>(nodes.Select(n => n.Id), StringComparer.Ordinal);
            Id = nodes.Select(n => n.Id).OrderBy(id => id, StringComparer.Ordinal).First();
        }

        /// <summary>The first of its node ids in ordinal order: stable from one package load to the next.</summary>
        public string Id { get; }

        public EdgeKind Kind { get; }
        public IReadOnlyList<GraphNode> Nodes { get; }

        /// <summary>Its stairs or lift edges, for <see cref="RouteOptions.Via"/>.</summary>
        public HashSet<GraphEdge> Edges { get; }

        public bool Contains(string nodeId) => nodeId != null && nodeIds.Contains(nodeId);

        /// <summary>Its node on <paramref name="floor"/>, or null.</summary>
        public GraphNode NodeOn(int floor) => Nodes.FirstOrDefault(n => n.Floor == floor);

        public static IReadOnlyList<ConnectorGroup> Of(RouteGraph graph, double bankMetres)
        {
            // Join floor-link edges that share a node (a staircase over three floors is one group).
            var parent = new Dictionary<string, string>(StringComparer.Ordinal);
            string Find(string id)
            {
                while (parent[id] != id) id = parent[id] = parent[parent[id]];
                return id;
            }

            void Join(string a, string b)
            {
                string ra = Find(a), rb = Find(b);
                if (ra != rb) parent[ra] = rb;
            }

            var links = graph.Edges.Where(e => e.IsFloorLink).ToList();
            foreach (GraphEdge e in links)
            {
                if (!parent.ContainsKey(e.FromId)) parent[e.FromId] = e.FromId;
                if (!parent.ContainsKey(e.ToId)) parent[e.ToId] = e.ToId;
                Join(e.FromId, e.ToId);
            }

            // Lifts or stairs of one kind side by side on a floor are one bank.
            var linked = parent.Keys.Select(graph.Node).Where(n => n != null).ToList();
            var kindOf = new Dictionary<string, EdgeKind>(StringComparer.Ordinal);
            foreach (GraphEdge e in links) { kindOf[e.FromId] = e.Kind; kindOf[e.ToId] = e.Kind; }
            for (int i = 0; i < linked.Count; i++)
                for (int j = i + 1; j < linked.Count; j++)
                {
                    GraphNode a = linked[i], b = linked[j];
                    if (a.Floor == b.Floor && kindOf[a.Id] == kindOf[b.Id]
                        && RouteGraph.PlanDistance(a.X, a.Z, b.X, b.Z) <= bankMetres) Join(a.Id, b.Id);
                }

            var groups = new Dictionary<string, (List<GraphNode> Nodes, HashSet<GraphEdge> Edges, EdgeKind Kind)>(StringComparer.Ordinal);
            foreach (GraphEdge e in links)
            {
                string root = Find(e.FromId);
                if (!groups.TryGetValue(root, out var g)) groups[root] = g = (new List<GraphNode>(), new HashSet<GraphEdge>(), e.Kind);
                g.Edges.Add(e);
            }

            foreach (GraphNode n in linked) groups[Find(n.Id)].Nodes.Add(n);
            return groups.Values
                .Select(g => new ConnectorGroup(g.Kind, g.Nodes.OrderBy(n => n.Floor).ThenBy(n => n.Id, StringComparer.Ordinal).ToList(), g.Edges))
                .OrderBy(g => g.Id, StringComparer.Ordinal)
                .ToList();
        }

        /// <summary>
        /// What the catalogue calls it on <paramref name="floor"/> ("Stairs S1", "Lifts"): a place whose
        /// approach node is one of its nodes, preferring one on that floor, else a place of its type
        /// (stairs or lift) within <paramref name="nearMetres"/> of its node there. The package names
        /// connectors per floor ("Stairs S1, floor 2"); the floor is left out, as the screen already says
        /// which floor. Null when the catalogue has no name for it.
        /// </summary>
        public string NameIn(VenuePackage venue, int floor, double nearMetres = 10.0)
        {
            if (venue == null) return null;
            Place onFloor = null, anyFloor = null, near = null;
            double nearest = nearMetres;
            string type = Kind == EdgeKind.Lift ? "lift" : "stairs";
            GraphNode here = NodeOn(floor);
            foreach (Place place in venue.Places)
            {
                string approach = venue.ApproachNodeOf(place);
                if (Contains(approach))
                {
                    if (venue.FloorOf(place) == floor) onFloor = onFloor ?? place;
                    anyFloor = anyFloor ?? place;
                    continue;
                }

                if (here == null || !string.Equals(place.Type, type, StringComparison.OrdinalIgnoreCase)) continue;
                GraphNode at = venue.Graph.Node(approach);
                if (at == null || at.Floor != floor) continue;
                double d = RouteGraph.PlanDistance(at.X, at.Z, here.X, here.Z);
                if (d <= nearest) { nearest = d; near = place; }
            }

            Place named = onFloor ?? near ?? anyFloor;
            return named == null ? null : WithoutFloor(named.Name);
        }

        /// <summary>"Stairs S1, floor 2" → "Stairs S1"; other names unchanged.</summary>
        public static string WithoutFloor(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return name;
            string t = name.Trim();
            int comma = t.LastIndexOf(", floor ", StringComparison.OrdinalIgnoreCase);
            if (comma > 0 && t.Substring(comma + 8).All(char.IsDigit) && t.Length > comma + 8) return t.Substring(0, comma);
            return t;
        }
    }

    /// <summary>Why an option is offered: the screen's tag and the log's word.</summary>
    public enum RouteChoiceKind
    {
        /// <summary>The shortest route that meets the options.</summary>
        Fastest,

        /// <summary>The shortest route without stairs, offered whenever the fastest uses stairs.</summary>
        StepFree,

        /// <summary>The shortest route by another staircase or lift bank.</summary>
        Via,

        /// <summary>Another way on the floor, found by the penalty method.</summary>
        Other,
    }

    /// <summary>One option on screen 5: a route, what it costs, and the staircase or lift it takes.</summary>
    public sealed class RouteChoice
    {
        public RouteChoice(Route route, double cost, ConnectorGroup connector, RouteChoiceKind kind, Route planned = null)
        {
            Route = route ?? throw new ArgumentNullException(nameof(route));
            Cost = cost;
            Connector = connector;
            Kind = kind;
            Planned = planned ?? route;
        }

        /// <summary>The route to show and follow.</summary>
        public Route Route { get; }

        /// <summary>The route as planned on the graph, before straightening: compared with others, node by node.</summary>
        public Route Planned { get; }

        /// <summary>What the planner minimises (<see cref="RouteAlternatives.Cost"/>).</summary>
        public double Cost { get; }

        /// <summary>The first staircase or lift bank it takes; null when it stays on one floor.</summary>
        public ConnectorGroup Connector { get; }

        public RouteChoiceKind Kind { get; }

        public bool StepFree => !Route.UsesStairs;

        /// <summary>The same option, shown as <paramref name="shown"/> (the straightened route).</summary>
        public RouteChoice Showing(Route shown) => new RouteChoice(shown, Cost, Connector, Kind, Planned);
    }

    /// <summary>
    /// Route options for screen 5 (build 26), as map apps offer them: the fastest route, and up to two
    /// others that are really different and not much longer.
    /// - Indoors the real choice is often which stairs or lift: the best route by each staircase or
    ///   lift bank is a candidate.
    /// - The step-free route is always offered when the fastest uses stairs, whatever its length, so
    ///   Avoid stairs never hides the only way a visitor can take; with Avoid stairs on, every option
    ///   is step-free.
    /// - Other ways on a floor come from the penalty method (Bader et al. 2011).
    /// - A candidate is kept only with bounded stretch and limited sharing (Abraham et al. 2013):
    ///   at most <see cref="RouteChoiceSettings.MaxStretch"/> times the fastest's cost, and sharing at
    ///   most <see cref="RouteChoiceSettings.MaxSharing"/> of its walked metres with any option kept.
    ///   Their third condition, local optimality, is left out: each candidate is a shortest route under
    ///   its own rule, and the graph is small enough to check by eye in the tests.
    /// - Between floors, at most one option per staircase or lift bank: two lift cars a few metres apart
    ///   walk on different edges, so sharing alone would count them as different, but for the visitor
    ///   they are the same choice.
    /// The planner is passed in, so the session can choose the start node as it always has (build 20).
    /// </summary>
    public static class RouteAlternatives
    {
        /// <summary>The best route under <paramref name="options"/>, with each edge also costing <paramref name="extraCost"/> (may be null).</summary>
        public delegate Route Planner(RouteOptions options, Func<GraphEdge, double> extraCost);

        public static IReadOnlyList<RouteChoice> Find(RouteGraph graph, RouteOptions options, Planner plan, RouteChoiceSettings settings = null)
        {
            if (graph == null) throw new ArgumentNullException(nameof(graph));
            if (plan == null) throw new ArgumentNullException(nameof(plan));
            options = options ?? new RouteOptions();
            settings = settings ?? RouteChoiceSettings.Default;

            Route fastest = plan(options, null);
            if (fastest == null) return Array.Empty<RouteChoice>();
            IReadOnlyList<ConnectorGroup> groups = ConnectorGroup.Of(graph, settings.ConnectorBankMetres);
            var chosen = new List<RouteChoice> { new RouteChoice(fastest, Cost(fastest), ConnectorOf(fastest, groups), RouteChoiceKind.Fastest) };
            if (settings.MaxRoutes == 1) return chosen;

            if (!options.AvoidStairs && fastest.UsesStairs)
            {
                Route stepFree = plan(options.WithAvoidStairs(true), null);
                if (stepFree != null) chosen.Add(new RouteChoice(stepFree, Cost(stepFree), ConnectorOf(stepFree, groups), RouteChoiceKind.StepFree));
            }

            var candidates = new List<RouteChoice>();
            if (fastest.UsesStairs || fastest.UsesLift)
            {
                foreach (ConnectorGroup group in groups)
                {
                    if (options.AvoidStairs && group.Kind == EdgeKind.Stairs) continue;
                    Route via = plan(options.Via(group.Edges), null);
                    if (via != null) candidates.Add(new RouteChoice(via, Cost(via), group, RouteChoiceKind.Via));
                }
            }

            var penalties = new Dictionary<GraphEdge, double>();
            Route last = fastest;
            for (int round = 0; round < settings.PenaltyRounds && settings.Penalty > 0; round++)
            {
                foreach (GraphEdge edge in EdgesOf(graph, last))
                {
                    penalties.TryGetValue(edge, out double p);
                    penalties[edge] = p + settings.Penalty * RoutePlanner.EdgeCost(graph, edge);
                }

                Route other = plan(options, e => penalties.TryGetValue(e, out double p) ? p : 0);
                if (other == null) break;
                candidates.Add(new RouteChoice(other, Cost(other), ConnectorOf(other, groups), RouteChoiceKind.Other));
                last = other;
            }

            double limit = settings.MaxStretch * chosen[0].Cost + 1e-6;
            foreach (RouteChoice candidate in candidates.OrderBy(c => c.Cost))
            {
                if (chosen.Count >= settings.MaxRoutes) break;
                if (candidate.Cost > limit) continue;
                if (candidate.Connector != null && chosen.Any(c => c.Connector == candidate.Connector)) continue; // one option per stairs or lift bank
                if (chosen.Any(c => Overlap(c.Planned, candidate.Planned) > settings.MaxSharing)) continue;
                chosen.Add(candidate);
            }

            // Fastest first, then by cost (a stable sort keeps the fastest ahead of an equal step-free route).
            return chosen.Select((c, i) => (c, i)).OrderBy(x => x.c.Kind == RouteChoiceKind.Fastest ? 0 : 1)
                .ThenBy(x => x.c.Cost).ThenBy(x => x.i).Select(x => x.c).ToList();
        }

        /// <summary>What the planner minimises: metres walked, plus <see cref="RoutePlanner.FloorChangeCost"/> per floor.</summary>
        public static double Cost(Route route)
        {
            double cost = route.LengthMetres;
            for (int i = 0; i + 1 < route.Nodes.Count; i++)
                cost += RoutePlanner.FloorChangeCost * Math.Abs(route.Nodes[i + 1].Floor - route.Nodes[i].Floor);
            return cost;
        }

        /// <summary>Metres walked on the floors (stairs and lift rides not counted).</summary>
        public static double WalkedMetres(Route route)
        {
            double metres = 0;
            for (int i = 0; i + 1 < route.Nodes.Count; i++) metres += LegMetres(route.Nodes[i], route.Nodes[i + 1]);
            return metres;
        }

        /// <summary>The walked metres the two routes have in common: the legs between the same two nodes.</summary>
        public static double SharedMetres(Route a, Route b)
        {
            if (a == null || b == null) return 0;
            var legs = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i + 1 < a.Nodes.Count; i++) legs.Add(LegKey(a.Nodes[i], a.Nodes[i + 1]));
            double shared = 0;
            for (int i = 0; i + 1 < b.Nodes.Count; i++)
                if (legs.Contains(LegKey(b.Nodes[i], b.Nodes[i + 1]))) shared += LegMetres(b.Nodes[i], b.Nodes[i + 1]);
            return shared;
        }

        /// <summary>The part of the shorter route's walked metres that the other also walks, 0 to 1.</summary>
        public static double Overlap(Route a, Route b)
        {
            if (a == null || b == null) return 0;
            double shorter = Math.Min(WalkedMetres(a), WalkedMetres(b));
            if (shorter <= 1e-6) return SameNodes(a, b) ? 1 : 0;
            return Math.Min(1, SharedMetres(a, b) / shorter);
        }

        /// <summary>
        /// The option most like <paramref name="previous"/>, so a chosen route stays chosen when the route
        /// is planned again from a new position; 0 (the fastest) when none shares any of it.
        /// </summary>
        public static int MostLike(IReadOnlyList<RouteChoice> choices, Route previous)
        {
            if (choices == null || choices.Count == 0 || previous == null) return 0;
            // The same stairs or lift first, then the most metres in common.
            HashSet<string> taken = ConnectorsOf(previous);
            int best = 0;
            (bool Same, double Shared) bestScore = (false, 0);
            for (int i = 0; i < choices.Count; i++)
            {
                (bool Same, double Shared) score = (taken.Count > 0 && taken.Overlaps(ConnectorsOf(choices[i].Planned)), SharedMetres(previous, choices[i].Planned));
                bool better = score.Same != bestScore.Same ? score.Same : score.Shared > bestScore.Shared + 1e-6;
                if (better) { bestScore = score; best = i; }
            }

            return best;
        }

        /// <summary>The first staircase or lift bank the route takes, or null.</summary>
        public static ConnectorGroup ConnectorOf(Route route, IReadOnlyList<ConnectorGroup> groups)
        {
            for (int i = 0; i + 1 < route.Nodes.Count; i++)
            {
                if (route.Nodes[i].Floor == route.Nodes[i + 1].Floor) continue;
                string id = route.Nodes[i].Id;
                foreach (ConnectorGroup g in groups) if (g.Contains(id)) return g;
            }

            return null;
        }

        private static HashSet<string> ConnectorsOf(Route route)
        {
            var ids = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i + 1 < route.Nodes.Count; i++)
                if (route.Nodes[i].Floor != route.Nodes[i + 1].Floor) { ids.Add(route.Nodes[i].Id); ids.Add(route.Nodes[i + 1].Id); }
            return ids;
        }

        private static IEnumerable<GraphEdge> EdgesOf(RouteGraph graph, Route route)
        {
            for (int i = 0; i + 1 < route.Nodes.Count; i++)
            {
                string a = route.Nodes[i].Id, b = route.Nodes[i + 1].Id;
                if (graph.Node(a) == null || graph.Node(b) == null) continue; // the leg from where the user stands
                foreach ((GraphEdge edge, string other) in graph.EdgesFrom(a))
                    if (other == b) { yield return edge; break; }
            }
        }

        private static bool SameNodes(Route a, Route b) =>
            a.Nodes.Count == b.Nodes.Count && a.Nodes.Select(n => n.Id).SequenceEqual(b.Nodes.Select(n => n.Id), StringComparer.Ordinal);

        private static double LegMetres(GraphNode a, GraphNode b) =>
            a.Floor != b.Floor ? 0 : RouteGraph.PlanDistance(a.X, a.Z, b.X, b.Z);

        private static string LegKey(GraphNode a, GraphNode b) =>
            string.CompareOrdinal(a.Id, b.Id) < 0 ? a.Id + "|" + b.Id : b.Id + "|" + a.Id;
    }
}
