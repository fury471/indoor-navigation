using System;
using IndoorNavigation.Core.Ports;
using IndoorNavigation.Core.Venue;

namespace IndoorNavigation.Core.Routing
{
    /// <summary>
    /// B4 · Off route, new directions (blueprint p. 9 and the glossary's "Off-route step": "Turn around"
    /// replaces the next step; the route redraws from where you are). Says whether the user faces away
    /// from the way the route leaves them, so the card can say "Turn around" first (build 24).
    ///
    /// "Away" uses the categories of the route's own steps (decision record 18, after Klippel et al.
    /// 2004): beyond <see cref="Manoeuvres.TurnDegrees"/> only a sharp turn or turning around would
    /// face the way to go. It ends below <see cref="LeaveDegrees"/>, a plain turn, so a heading near
    /// the limit does not flip the card back and forth (hysteresis). A glance back lasting less than
    /// <see cref="EnterSeconds"/> is not turning away; right after new directions it counts at once,
    /// as the blueprint's B4 shows "Turn around" with them.
    /// </summary>
    public sealed class FacingCheck
    {
        /// <summary>Facing away starts beyond this angle between the heading and the way to go.</summary>
        public const double EnterDegrees = Manoeuvres.TurnDegrees;

        /// <summary>Facing away ends below this angle: the user then faces at most a plain turn from the way.</summary>
        public const double LeaveDegrees = 90;

        /// <summary>How long the user must face away before the card says so (a chosen value; a glance back is shorter).</summary>
        public const double EnterSeconds = 1.0;

        /// <summary>The way to go is measured to a point at least this far ahead, so standing on a node gives a direction.</summary>
        public const double MinAheadMetres = 1.0;

        private DateTime? awaySince;

        /// <summary>True while the user faces away from the way to go.</summary>
        public bool IsAway { get; private set; }

        /// <summary>
        /// Updates with the angle between the user's heading and the way to go (null: no way to tell).
        /// <paramref name="atOnce"/> skips the wait, right after the route was planned again. Returns
        /// true when <see cref="IsAway"/> changed.
        /// </summary>
        public bool Update(double? degreesOff, DateTime now, bool atOnce = false)
        {
            bool was = IsAway;
            if (degreesOff == null)
            {
                awaySince = null;
                IsAway = false;
            }
            else if (IsAway)
            {
                if (degreesOff.Value < LeaveDegrees) IsAway = false;
            }
            else if (degreesOff.Value > EnterDegrees)
            {
                awaySince = awaySince ?? now;
                IsAway = atOnce || (now - awaySince.Value).TotalSeconds >= EnterSeconds;
            }
            else
            {
                awaySince = null;
            }

            if (!IsAway && was) awaySince = null;
            return IsAway != was;
        }

        public void Reset()
        {
            IsAway = false;
            awaySince = null;
        }

        /// <summary>
        /// The angle, 0 to 180 degrees, between the user's heading and the way the route leaves them:
        /// towards the point the drawn route aims at from their feet (<see cref="RouteProgress.Join"/>),
        /// or else the next node, taking the node after it while the user stands within
        /// <see cref="MinAheadMetres"/> of it. Null on another floor or at the end.
        /// </summary>
        public static double? DegreesOff(Route route, int nextNodeIndex, PlanPose pose, FloorPlan plan, NavigationTuning tuning = null)
        {
            if (route == null || nextNodeIndex >= route.Nodes.Count) return null;
            RouteJoin join = RouteProgress.Join(route, nextNodeIndex, pose, plan, tuning);
            int index = join.Kind == RouteJoinKind.Direct ? join.AimIndex : Math.Max(nextNodeIndex, join.Snap.NextIndex);
            for (; index < route.Nodes.Count; index++)
            {
                GraphNode node = route.Nodes[index];
                if (node.Floor != pose.Floor) return null;
                double dx = node.X - pose.X, dz = node.Z - pose.Z;
                if ((dx * dx) + (dz * dz) < MinAheadMetres * MinAheadMetres) continue;
                double h = pose.HeadingDegrees * Math.PI / 180.0;
                // A plan heading h points along (sin h, -cos h) (PlanPose).
                return Math.Abs(Manoeuvres.SignedDegrees(Math.Sin(h), -Math.Cos(h), dx, dz));
            }

            return null;
        }
    }
}
