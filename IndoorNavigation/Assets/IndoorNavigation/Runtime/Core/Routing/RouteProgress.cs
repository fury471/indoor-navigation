using System;
using System.Collections.Generic;
using IndoorNavigation.Core.Ports;
using IndoorNavigation.Core.Venue;

namespace IndoorNavigation.Core.Routing
{
    /// <summary>How much of a route is left, for the destination sheet on screens B and A.</summary>
    public static class RouteProgress
    {
        /// <summary>
        /// Metres from the current pose to the next node, then along the rest of the route.
        /// Stairs and lift rides count as 0 m, as in <see cref="Route.LengthMetres"/>.
        /// </summary>
        public static double RemainingMetres(Route route, int nextNodeIndex, PlanPose pose, NavigationTuning tuning = null)
        {
            if (route == null || nextNodeIndex >= route.Nodes.Count)
            {
                return 0;
            }

            // Measured from where the user is on the route (see Snap), not through walls to the next node.
            RouteSnap snap = Snap(route, nextNodeIndex, pose, tuning);
            int from = snap.OnRoute ? snap.NextIndex : nextNodeIndex;
            GraphNode next = route.Nodes[from];
            double sx = snap.OnRoute ? snap.X : pose.X, sz = snap.OnRoute ? snap.Z : pose.Z;
            double metres = next.Floor == pose.Floor ? RouteGraph.PlanDistance(sx, sz, next.X, next.Z) : 0;
            for (int i = from; i < route.Nodes.Count - 1; i++)
            {
                GraphNode a = route.Nodes[i];
                GraphNode b = route.Nodes[i + 1];
                if (a.Floor == b.Floor)
                {
                    metres += RouteGraph.PlanDistance(a.X, a.Z, b.X, b.Z);
                }
            }

            return metres;
        }

        /// <summary>
        /// Where the user is on the route: map matching, which finds the link a traveller is on and their
        /// place along it (Quddus et al. 2007), here on the legs still ahead on the user's floor, from the
        /// leg just walked to where the route leaves the floor. Build 22: the whole stretch is searched, not only the legs next to the next node, so a
        /// new fix further along the route, or a walk past several short legs, moves the progress on
        /// instead of leaving it behind (build 21 test, screenshot 4). Each metre a candidate lies further
        /// along counts as <see cref="NavigationTuning.AheadPenaltyPerMetre"/> metres, so of two legs at
        /// the same distance the earlier one wins. The route ahead is drawn from this point.
        /// <see cref="RouteSnap.OnRoute"/> is false when no leg ahead lies on the user's floor.
        /// </summary>
        public static RouteSnap Snap(Route route, int nextNodeIndex, PlanPose pose, NavigationTuning tuning = null)
        {
            if (route == null || route.Nodes.Count == 0) return default;
            int count = route.Nodes.Count;
            int next = Math.Max(0, Math.Min(nextNodeIndex, count - 1));
            if (count == 1)
            {
                GraphNode only = route.Nodes[0];
                return only.Floor == pose.Floor
                    ? new RouteSnap(true, only.X, only.Z, 0, RouteGraph.PlanDistance(pose.X, pose.Z, only.X, only.Z))
                    : default;
            }

            double penalty = (tuning ?? NavigationTuning.Default).AheadPenaltyPerMetre;
            RouteSnap best = default;
            double bestScore = double.MaxValue;
            double along = 0; // route metres from the start of the search to the start of leg i
            bool onFloor = false;
            for (int i = Math.Max(0, next - 1); i <= count - 2; i++)
            {
                GraphNode a = route.Nodes[i], b = route.Nodes[i + 1];
                if (a.Floor != pose.Floor || b.Floor != pose.Floor)
                {
                    if (onFloor) break; // the stretch on this floor ends at a floor link
                    continue;
                }

                onFloor = true;
                double dx = b.X - a.X, dz = b.Z - a.Z, length2 = (dx * dx) + (dz * dz);
                double t = length2 < 1e-12 ? 1 : Math.Max(0, Math.Min(1, (((pose.X - a.X) * dx) + ((pose.Z - a.Z) * dz)) / length2));
                double x = a.X + (t * dx), z = a.Z + (t * dz);
                double distance = RouteGraph.PlanDistance(pose.X, pose.Z, x, z);
                double length = Math.Sqrt(length2);
                double score = distance + (penalty * (along + (t * length)));
                if (score < bestScore - 1e-9)
                {
                    bestScore = score;
                    best = new RouteSnap(true, x, z, t >= 1 - 1e-9 ? Math.Min(i + 2, count - 1) : i + 1, distance);
                }

                along += length;
            }

            return best;
        }

        /// <summary>
        /// True when the route should be joined to the user by a short straight line: they stand off the
        /// line, and no wall stands between them and their place on it (as map apps join the dot to the
        /// route). The 2D map and the camera view use the same rule, so both start at the user.
        /// </summary>
        public static bool JoinsUser(FloorPlan plan, PlanPose pose, RouteSnap snap, NavigationTuning tuning = null)
        {
            if (!snap.OnRoute || snap.OffRouteMetres <= (tuning ?? NavigationTuning.Default).LeadInMinMetres) return false;
            return LineOfSight.Clear(plan, pose.X, pose.Z, snap.X, snap.Z);
        }

        /// <summary>
        /// How the drawn route meets the user (build 23), the same for the 2D map and the camera view.
        /// When the user can see the next node, the route is drawn straight from their feet to the
        /// farthest node ahead that they can walk to in a line, skipping the junctions in between
        /// (<see cref="RouteSmoothing.ShortcutClear"/>: no wall in the way, and no closer to the walls
        /// than the route there): so the track points where to go instead of first stepping sideways
        /// onto the route line and then turning (build 22 test, VR lab). Doors, stairs, lifts and the
        /// destination are never skipped. Otherwise, as in build 22, a short line joins the user to
        /// their place on the route when no wall is between, and through a wall the drawing starts on the route.
        /// </summary>
        public static RouteJoin Join(Route route, int nextNodeIndex, PlanPose pose, FloorPlan plan, NavigationTuning tuning = null)
        {
            tuning = tuning ?? NavigationTuning.Default;
            RouteSnap snap = Snap(route, nextNodeIndex, pose, tuning);
            if (!snap.OnRoute) return new RouteJoin(RouteJoinKind.None, snap, snap.NextIndex, 0);
            int next = snap.NextIndex;
            GraphNode first = route.Nodes[next];
            if (first.Floor == pose.Floor && LineOfSight.Clear(plan, pose.X, pose.Z, first.X, first.Z)
                && (plan == null || RouteSmoothing.Clearance(plan, pose.X, pose.Z, first.X, first.Z, LineOfSight.IgnoreNearMetres, pose.X, pose.Z) > 0))
            {
                int aim = next;
                var points = new List<(double X, double Z)> { (pose.X, pose.Z), (snap.X, snap.Z), (first.X, first.Z) };
                for (int k = next + 1; k < route.Nodes.Count && RouteSmoothing.Skippable(route.Nodes[k - 1], pose.Floor); k++)
                {
                    GraphNode node = route.Nodes[k];
                    if (node.Floor != pose.Floor) break;
                    points.Add((node.X, node.Z));
                    if (plan != null && RouteSmoothing.ShortcutClear(plan, points, tuning, ignoreNearStart: true)) aim = k;
                }

                GraphNode target = route.Nodes[aim];
                return new RouteJoin(RouteJoinKind.Direct, snap, aim, RouteGraph.PlanDistance(pose.X, pose.Z, target.X, target.Z));
            }

            return JoinsUser(plan, pose, snap, tuning)
                ? new RouteJoin(RouteJoinKind.LeadIn, snap, next, snap.OffRouteMetres)
                : new RouteJoin(RouteJoinKind.None, snap, next, 0);
        }

        /// <summary>Metres along the route from node <paramref name="index"/> to the end; stairs and lift rides count 0.</summary>
        public static double MetresFrom(Route route, int index)
        {
            double metres = 0;
            if (route == null) return metres;
            for (int i = Math.Max(0, index); i < route.Nodes.Count - 1; i++)
            {
                GraphNode a = route.Nodes[i], b = route.Nodes[i + 1];
                if (a.Floor == b.Floor) metres += RouteGraph.PlanDistance(a.X, a.Z, b.X, b.Z);
            }

            return metres;
        }

        /// <summary>
        /// True when the user is off the route: no leg ahead on their floor, farther than
        /// <see cref="NavigationTuning.RerouteMetres"/> from it, or with a wall between them and the route
        /// (a parallel corridor is off the route however close it is).
        /// </summary>
        public static bool IsOff(FloorPlan plan, PlanPose pose, RouteSnap snap, NavigationTuning tuning = null)
        {
            if (!snap.OnRoute) return true;
            if (snap.OffRouteMetres > (tuning ?? NavigationTuning.Default).RerouteMetres) return true;
            return snap.OffRouteMetres > LineOfSight.IgnoreNearMetres && !LineOfSight.Clear(plan, pose.X, pose.Z, snap.X, snap.Z);
        }
    }

    /// <summary>The user's place on the route: a point on a leg, and the index of the next node after it.</summary>
    public readonly struct RouteSnap
    {
        public RouteSnap(bool onRoute, double x, double z, int nextIndex, double offRouteMetres)
        {
            OnRoute = onRoute;
            X = x;
            Z = z;
            NextIndex = nextIndex;
            OffRouteMetres = offRouteMetres;
        }

        public bool OnRoute { get; }
        public double X { get; }
        public double Z { get; }
        public int NextIndex { get; }

        /// <summary>How far the user stands from the route line.</summary>
        public double OffRouteMetres { get; }
    }

    public enum RouteJoinKind
    {
        /// <summary>The drawing starts on the route, at the user's place on it (a wall is between, or no leg on this floor).</summary>
        None,

        /// <summary>A short line from the user to their place on the route, then along it.</summary>
        LeadIn,

        /// <summary>Straight from the user to node <see cref="RouteJoin.AimIndex"/>, then along the route.</summary>
        Direct,
    }

    /// <summary>Where the drawn route starts for the user (<see cref="RouteProgress.Join"/>).</summary>
    public readonly struct RouteJoin
    {
        public RouteJoin(RouteJoinKind kind, RouteSnap snap, int aimIndex, double joinMetres)
        {
            Kind = kind;
            Snap = snap;
            AimIndex = aimIndex;
            JoinMetres = joinMetres;
        }

        public RouteJoinKind Kind { get; }
        public RouteSnap Snap { get; }

        /// <summary>The first route node drawn after the start: the node aimed at, or the next node after the snap.</summary>
        public int AimIndex { get; }

        /// <summary>Length of the line drawn from the user (to the node aimed at, or to the snap); 0 when the drawing starts on the route.</summary>
        public double JoinMetres { get; }

        /// <summary>True when the drawing starts at the user's feet.</summary>
        public bool FromUser => Kind != RouteJoinKind.None;
    }
}
