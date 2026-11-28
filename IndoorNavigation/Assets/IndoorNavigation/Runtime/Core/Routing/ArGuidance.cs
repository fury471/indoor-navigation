using System.Collections.Generic;
using IndoorNavigation.Core.Ports;
using IndoorNavigation.Core.Venue;

namespace IndoorNavigation.Core.Routing
{
    /// <summary>What the camera view draws now: the visible part of the route ahead and whether the destination pin shows.</summary>
    public sealed class ArGuidanceFrame
    {
        public ArGuidanceFrame(
            List<(double X, double Z)> points, double metresToDestination, bool reachesDestination, (double X, double Z)? pinAt, Manoeuvre turn = null,
            (double X, double Z)? turnAt = null)
        {
            Points = points;
            MetresToDestination = metresToDestination;
            ReachesDestination = reachesDestination;
            PinAt = pinAt;
            Turn = turn;
            TurnAt = turnAt;
        }

        /// <summary>The next turn, when it is close and in sight: a turn sign stands there (blueprint A, build 23); otherwise null.</summary>
        public Manoeuvre Turn { get; }

        /// <summary>Where the turn sign stands on the plan.</summary>
        public (double X, double Z)? TurnAt { get; }

        /// <summary>Plan points from the user along the route; fewer than two means no track.</summary>
        public List<(double X, double Z)> Points { get; }

        /// <summary>Route metres from the first point to the destination: the chevrons' fixed reference.</summary>
        public double MetresToDestination { get; }

        /// <summary>True when the last point is the destination, so the track ends there instead of fading.</summary>
        public bool ReachesDestination { get; }

        /// <summary>Where the destination pin stands, or null while the destination is out of sight (decision record 12).</summary>
        public (double X, double Z)? PinAt { get; }
    }

    /// <summary>
    /// Puts together the camera view's guidance (screen A, decision record 12): the route ahead
    /// (<see cref="RouteAhead"/>), cut a little past the point where it leaves the line of sight, and
    /// the destination pin only when the destination is in line of sight or close.
    /// </summary>
    public static class ArGuidance
    {
        /// <summary>A turn sign shows from this far before the turn: the length of track drawn ahead.</summary>
        public const double TurnSignMetres = RouteAhead.DefaultMetres;

        /// <summary>
        /// The frame for the camera view. With the route's <paramref name="steps"/>, the next turn gets
        /// a sign at its corner while it is within <see cref="TurnSignMetres"/> and in line of sight.
        /// </summary>
        public static ArGuidanceFrame Plan(
            Route route, int nextNodeIndex, PlanPose pose, FloorPlan plan, NavigationTuning tuning = null, IReadOnlyList<Manoeuvre> steps = null)
        {
            List<(double X, double Z)> ahead = RouteAhead.Points(route, nextNodeIndex, pose, plan, out _, RouteAhead.DefaultMetres, tuning);
            List<(double X, double Z)> visible = LineOfSight.VisiblePart(plan, ahead);

            // From the first point drawn: the line from the user, then the rest of the route.
            double toDestination = MetresToDestination(route, nextNodeIndex, pose, plan, tuning);

            bool reaches = false;
            (double X, double Z)? pin = null;
            if (route != null && route.End.Floor == pose.Floor)
            {
                GraphNode end = route.End;
                if (visible.Count >= 2)
                {
                    (double x, double z) = visible[visible.Count - 1];
                    reaches = System.Math.Abs(x - end.X) < 1e-6 && System.Math.Abs(z - end.Z) < 1e-6;
                }

                if (LineOfSight.DestinationVisible(plan, pose.X, pose.Z, end.X, end.Z)) pin = (end.X, end.Z);
            }

            Manoeuvre turn = null;
            (double X, double Z)? turnAt = null;
            if (steps != null && route != null)
            {
                Manoeuvre next = Manoeuvres.Upcoming(steps, route, nextNodeIndex, pose, out double metres, tuning);
                GraphNode corner = next == null ? null : route.Nodes[next.NodeIndex];
                if (next != null && next.IsTurn && corner.Floor == pose.Floor && metres <= TurnSignMetres
                    && LineOfSight.Clear(plan, pose.X, pose.Z, corner.X, corner.Z))
                {
                    turn = next;
                    turnAt = (corner.X, corner.Z);
                }
            }

            return new ArGuidanceFrame(visible, toDestination, reaches, pin, turn, turnAt);
        }

        /// <summary>
        /// Metres from the first point drawn to the destination, along the drawn way: the line from the
        /// user (<see cref="RouteProgress.Join"/>), then the route from the node it reaches.
        /// </summary>
        public static double MetresToDestination(Route route, int nextNodeIndex, PlanPose pose, FloorPlan plan, NavigationTuning tuning = null)
        {
            if (route == null || nextNodeIndex >= route.Nodes.Count) return 0;
            RouteJoin join = RouteProgress.Join(route, nextNodeIndex, pose, plan, tuning);
            if (!join.Snap.OnRoute) return RouteProgress.RemainingMetres(route, nextNodeIndex, pose, tuning);
            GraphNode aim = route.Nodes[join.AimIndex];
            double toAim = join.Kind == RouteJoinKind.Direct
                ? join.JoinMetres
                : join.JoinMetres + (aim.Floor == pose.Floor ? RouteGraph.PlanDistance(join.Snap.X, join.Snap.Z, aim.X, aim.Z) : 0);
            return toAim + RouteProgress.MetresFrom(route, join.AimIndex);
        }
    }
}
