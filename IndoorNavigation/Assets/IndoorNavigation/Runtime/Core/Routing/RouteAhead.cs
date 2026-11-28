using System;
using System.Collections.Generic;
using IndoorNavigation.Core.Ports;
using IndoorNavigation.Core.Venue;

namespace IndoorNavigation.Core.Routing
{
    /// <summary>
    /// The part of the route drawn in the camera view: from where the user stands, through the next
    /// nodes on the same floor, for a limited length. Only the near part is drawn, because the error
    /// of the AR position grows with the distance walked since the last fix (Feigl et al. 2020;
    /// decision record 11), and it shows most at the far end of a long line.
    /// </summary>
    public static class RouteAhead
    {
        public const double DefaultMetres = 15.0;

        /// <summary>
        /// Plan points (x, z) on the user's floor: where the route starts for the user, then the route's
        /// nodes after that, cut at <paramref name="maxMetres"/> along the way and at the first floor
        /// change. The start follows <see cref="RouteProgress.Join"/> (build 23): from the user's feet
        /// straight to the farthest node they can walk to in a line, or by a short line to their place on
        /// the route, or, through a wall, from their place on the route. Empty when there is nothing to
        /// draw. <paramref name="leadInMetres"/> is the length of the line from the user, 0 without one.
        /// </summary>
        public static List<(double X, double Z)> Points(
            Route route, int nextNodeIndex, PlanPose pose, FloorPlan plan, out double leadInMetres,
            double maxMetres = DefaultMetres, NavigationTuning tuning = null)
        {
            leadInMetres = 0;
            var points = new List<(double X, double Z)>();
            if (route == null || nextNodeIndex < 0 || nextNodeIndex >= route.Nodes.Count || maxMetres <= 0) return points;
            if (route.Nodes[nextNodeIndex].Floor != pose.Floor) return points;

            RouteJoin join = RouteProgress.Join(route, nextNodeIndex, pose, plan, tuning);
            RouteSnap snap = join.Snap;
            double x, z;
            if (join.FromUser)
            {
                x = pose.X;
                z = pose.Z;
            }
            else
            {
                x = snap.OnRoute ? snap.X : pose.X;
                z = snap.OnRoute ? snap.Z : pose.Z;
            }

            points.Add((x, z));
            double left = maxMetres;
            if (join.Kind == RouteJoinKind.LeadIn)
            {
                leadInMetres = Math.Min(join.JoinMetres, left);
                if (!Step(points, ref x, ref z, snap.X, snap.Z, ref left)) return points;
            }
            else if (join.Kind == RouteJoinKind.Direct)
            {
                leadInMetres = Math.Min(join.JoinMetres, left);
            }

            int first = snap.OnRoute ? join.AimIndex : nextNodeIndex;
            for (int i = first; i < route.Nodes.Count; i++)
            {
                GraphNode node = route.Nodes[i];
                if (node.Floor != pose.Floor) break;
                if (!Step(points, ref x, ref z, node.X, node.Z, ref left)) return points;
            }

            return points;
        }

        /// <summary>Adds the next point, or the point where the length runs out (then false).</summary>
        private static bool Step(List<(double X, double Z)> points, ref double x, ref double z, double toX, double toZ, ref double left)
        {
            double step = RouteGraph.PlanDistance(x, z, toX, toZ);
            if (step < 1e-9) return true; // already there
            if (step >= left)
            {
                double t = left / step;
                points.Add((x + (toX - x) * t, z + (toZ - z) * t));
                return false;
            }

            left -= step;
            x = toX;
            z = toZ;
            points.Add((x, z));
            return true;
        }
    }
}
