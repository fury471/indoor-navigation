using System;
using System.Collections.Generic;
using IndoorNavigation.Core.Venue;

namespace IndoorNavigation.Core.Routing
{
    /// <summary>
    /// Takes the kinks out of a planned route (build 23). A route through a graph bends at every
    /// junction it passes, and hand-placed junctions are rarely in line: on the IKDC plans the route
    /// jogged a metre sideways in the floor 3 lift lobby and wove across the corridor to room 308
    /// (build 22 test). Path post-smoothing removes such bends by replacing a run of nodes with one
    /// straight line wherever the line is free (Botea, Müller and Schaeffer 2004; Daniel et al. 2010
    /// compare it with any-angle planning). Here a shortcut must also stay as far from the walls as
    /// the legs it replaces, up to <see cref="NavigationTuning.SmoothingClearanceMetres"/>, so a route
    /// in the middle of a corridor stays there (decision record 17) and corners are not cut close.
    /// Only plain junctions are dropped: doors, stairs, lifts, places and the user's own start stay.
    /// </summary>
    public static class RouteSmoothing
    {
        /// <summary>A shortcut may come this much closer to a wall than the legs it replaces (the plan errs by more).</summary>
        private const double SlackMetres = 0.05;

        /// <summary>The route with every junction dropped that a clear, no less roomy straight line can skip.</summary>
        public static Route Straighten(Route route, Func<int, FloorPlan> planOf, NavigationTuning tuning = null)
        {
            if (route == null || route.Nodes.Count < 3 || planOf == null) return route;
            tuning = tuning ?? NavigationTuning.Default;
            IReadOnlyList<GraphNode> nodes = route.Nodes;
            var kept = new List<GraphNode> { nodes[0] };
            int i = 0;
            while (i < nodes.Count - 1)
            {
                int j = i + 1;
                FloorPlan plan = planOf(nodes[i].Floor);
                for (int k = i + 2; k < nodes.Count && Skippable(nodes[k - 1], nodes[i].Floor); k++)
                {
                    if (nodes[k].Floor != nodes[i].Floor) break;
                    if (Shortcut(plan, nodes, i, k, tuning, ignoreNearStart: i == 0 && nodes[0].Id == Route.UserNodeId)) j = k;
                }

                kept.Add(nodes[j]);
                i = j;
            }

            if (kept.Count == nodes.Count) return route;
            double length = 0;
            for (int n = 0; n + 1 < kept.Count; n++)
            {
                if (kept[n].Floor == kept[n + 1].Floor) length += RouteGraph.PlanDistance(kept[n].X, kept[n].Z, kept[n + 1].X, kept[n + 1].Z);
            }

            return new Route(kept, length, route.UsesStairs, route.UsesLift);
        }

        /// <summary>A node a straight line may skip: a plain junction on the floor the line runs on.</summary>
        public static bool Skippable(GraphNode node, int floor) =>
            node.Kind == NodeKind.Junction && node.Floor == floor && node.Id != Route.UserNodeId;

        /// <summary>
        /// True when the straight line from node <paramref name="from"/> to node <paramref name="to"/>
        /// crosses no wall and keeps at least as far from the walls as the legs between them do (capped
        /// at <see cref="NavigationTuning.SmoothingClearanceMetres"/>).
        /// </summary>
        private static bool Shortcut(FloorPlan plan, IReadOnlyList<GraphNode> nodes, int from, int to, NavigationTuning tuning, bool ignoreNearStart)
        {
            if (plan == null) return false; // no walls to keep clear of: the graph's own legs are the only evidence
            var via = new List<(double X, double Z)>();
            for (int n = from; n <= to; n++) via.Add((nodes[n].X, nodes[n].Z));
            return ShortcutClear(plan, via, tuning, ignoreNearStart);
        }

        /// <summary>
        /// True when the straight line from the first to the last point crosses no wall and keeps at
        /// least as far from walls as the polyline through <paramref name="points"/> does, up to the
        /// cap. With <paramref name="ignoreNearStart"/>, walls right next to the first point (the user's
        /// position, which errs by decimetres) do not count, as in <see cref="LineOfSight.Clear"/>.
        /// </summary>
        public static bool ShortcutClear(FloorPlan plan, IReadOnlyList<(double X, double Z)> points, NavigationTuning tuning, bool ignoreNearStart)
        {
            if (plan == null || points == null || points.Count < 2) return false;
            tuning = tuning ?? NavigationTuning.Default;
            (double ax, double az) = points[0];
            (double bx, double bz) = points[points.Count - 1];
            double ignore = ignoreNearStart ? LineOfSight.IgnoreNearMetres : -1;
            double line = Clearance(plan, ax, az, bx, bz, ignore, ax, az);
            if (line <= 0) return false;
            double old = double.PositiveInfinity;
            for (int n = 0; n + 1 < points.Count && old > tuning.SmoothingClearanceMetres; n++)
            {
                old = Math.Min(old, Clearance(plan, points[n].X, points[n].Z, points[n + 1].X, points[n + 1].Z, ignore, ax, az));
            }

            return line >= Math.Min(old, tuning.SmoothingClearanceMetres) - SlackMetres;
        }

        /// <summary>
        /// The least distance from the segment to any wall or glass wall; 0 when one crosses it. Walls
        /// within <paramref name="ignoreNear"/> of (<paramref name="ux"/>, <paramref name="uz"/>) are skipped.
        /// </summary>
        public static double Clearance(FloorPlan plan, double ax, double az, double bx, double bz, double ignoreNear, double ux, double uz)
        {
            double least = double.PositiveInfinity;
            Least(plan.Walls, ax, az, bx, bz, ignoreNear, ux, uz, ref least);
            Least(plan.GlassWalls, ax, az, bx, bz, ignoreNear, ux, uz, ref least);
            return least;
        }

        private static void Least(
            IReadOnlyList<PlanSegment> walls, double ax, double az, double bx, double bz, double ignoreNear, double ux, double uz, ref double least)
        {
            for (int i = 0; i < walls.Count && least > 0; i++)
            {
                PlanSegment w = walls[i];
                if (ignoreNear > 0 && Segments.DistanceToSegment(ux, uz, w.A.X, w.A.Z, w.B.X, w.B.Z) < ignoreNear) continue;
                if (Segments.Crossing(ax, az, bx, bz, w.A.X, w.A.Z, w.B.X, w.B.Z) >= 0)
                {
                    least = 0;
                    return;
                }

                double d = Math.Min(
                    Math.Min(Segments.DistanceToSegment(ax, az, w.A.X, w.A.Z, w.B.X, w.B.Z), Segments.DistanceToSegment(bx, bz, w.A.X, w.A.Z, w.B.X, w.B.Z)),
                    Math.Min(Segments.DistanceToSegment(w.A.X, w.A.Z, ax, az, bx, bz), Segments.DistanceToSegment(w.B.X, w.B.Z, ax, az, bx, bz)));
                if (d < least) least = d;
            }
        }
    }
}
