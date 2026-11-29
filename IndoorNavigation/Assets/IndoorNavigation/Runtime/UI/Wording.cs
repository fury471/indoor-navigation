using System;
using System.Collections.Generic;
using System.Globalization;
using IndoorNavigation.Core.Routing;
using IndoorNavigation.Core.Ports;
using IndoorNavigation.Core.Session;
using IndoorNavigation.Core.Venue;

namespace IndoorNavigation.UI
{
    /// <summary>Wording shared by several screens, kept in one place.</summary>
    public static class Wording
    {
        public static string Metres(double metres) =>
            metres.ToString("F0", CultureInfo.InvariantCulture) + " m";

        /// <summary>
        /// Walking time for the route summary, rounded up to whole minutes. It assumes an unhurried
        /// indoor pace of 1 m/s, so that the app does not promise a time people cannot keep.
        /// </summary>
        public static string Minutes(double metres) =>
            System.Math.Max(1, (int)System.Math.Ceiling(metres / 60.0)).ToString(CultureInfo.InvariantCulture) + " min";

        /// <summary>"0.4 MB", or "320 KB" for a small package: never "0.0 MB".</summary>
        public static string Size(long bytes) =>
            bytes >= 104858 ? (bytes / 1048576.0).ToString("0.0", CultureInfo.InvariantCulture) + " MB"
                : System.Math.Max(1, bytes / 1024).ToString(CultureInfo.InvariantCulture) + " KB";

        public static string Floor(int floor) => "Floor " + floor.ToString(CultureInfo.InvariantCulture);

        /// <summary>"Lab 2 · Floor 2": the room a place is in, and its floor.</summary>
        public static string Where(VenuePackage venue, Place place)
        {
            if (venue == null || place == null) return "";
            Place space = place;
            int limit = venue.Places.Count + 1;
            while (space != null && space.Kind != PlaceKind.Space && limit-- > 0)
            {
                space = venue.ParentOf(space);
            }

            string floor = Floor(venue.FloorOf(place));
            return space == null || space == place ? floor : space.Name + " · " + floor;
        }

        /// <summary>
        /// The instruction card on screens B, A and D (blueprint p. 15): the next step as the title,
        /// such as "Turn right", and how far it is, with what to pass, as the detail line, such as
        /// "In 20 m, through the door". The steps come from <see cref="Manoeuvres"/> (build 23).
        /// </summary>
        public static (string Title, string Detail) Instruction(AppSession session)
        {
            if (session.Route == null)
            {
                return ("", "");
            }

            if (session.AwaitingFloorChange)
            {
                GraphNode link = session.Route.Nodes[session.NextNodeIndex - 1];
                string direction = session.NextFloor > session.UserFloor ? "up" : "down";
                string title = link.Kind == NodeKind.Lift
                    ? "Take the lift to floor " + session.NextFloor.ToString(CultureInfo.InvariantCulture)
                    : "Take the stairs " + direction + " to floor " + session.NextFloor.ToString(CultureInfo.InvariantCulture);
                return (title, session.DetectsFloorChanges ? "The app notices when you arrive" : "Confirm the floor when you get there");
            }

            if (session.PositionState != PositionState.Found)
            {
                return ("Finding your position", "Turn instructions resume when you are found");
            }

            // B4 (build 24): "Turn around" replaces the next step while the way lies behind the user.
            if (session.FacingAway)
            {
                return ("Turn around", session.FacingAwayAfterReroute ? "You left the route. Directions updated." : "The way to go is behind you");
            }

            Manoeuvre step = session.NextStep(out double metres);
            if (step == null) return ("Arrive at " + session.Destination.Name, "");
            return (StepTitle(step, session.Destination), Distance(metres) + StepExtra(step, ", "));
        }

        /// <summary>The instruction card's icon: the next step's, or the stairs or lift while a floor change is under way.</summary>
        public static string InstructionIcon(AppSession session)
        {
            if (session.Route == null) return "place";
            if (session.AwaitingFloorChange)
            {
                GraphNode link = session.Route.Nodes[session.NextNodeIndex - 1];
                return link.Kind == NodeKind.Lift ? "lift" : session.NextFloor > session.UserFloor ? "stairs-up" : "stairs-down";
            }

            if (session.PositionState != PositionState.Found) return "place";
            return session.FacingAway ? "u-turn" : IconOf(session.NextStep(out _));
        }

        /// <summary>The icon for a step: the arrow of the turn, a door, stairs, a lift or the pin.</summary>
        public static string IconOf(Manoeuvre step)
        {
            if (step == null) return "place";
            switch (step.Kind)
            {
                case ManoeuvreKind.SlightLeft: return "slight-left";
                case ManoeuvreKind.SlightRight: return "slight-right";
                case ManoeuvreKind.Left: return "left";
                case ManoeuvreKind.Right: return "right";
                case ManoeuvreKind.SharpLeft: return "sharp-left";
                case ManoeuvreKind.SharpRight: return "sharp-right";
                case ManoeuvreKind.TurnAround: return "u-turn";
                case ManoeuvreKind.Door: return "door";
                case ManoeuvreKind.StairsUp: return "stairs-up";
                case ManoeuvreKind.StairsDown: return "stairs-down";
                case ManoeuvreKind.LiftUp:
                case ManoeuvreKind.LiftDown: return "lift";
                default: return "place";
            }
        }

        /// <summary>"Turn right", "Go through the door", "Take the lift to floor 3", "Arrive at 308 Datorsal".</summary>
        public static string StepTitle(Manoeuvre step, Place destination)
        {
            string floor = step.ToFloor.ToString(CultureInfo.InvariantCulture);
            switch (step.Kind)
            {
                case ManoeuvreKind.SlightLeft: return "Slight left";
                case ManoeuvreKind.SlightRight: return "Slight right";
                case ManoeuvreKind.Left: return "Turn left";
                case ManoeuvreKind.Right: return "Turn right";
                case ManoeuvreKind.SharpLeft: return "Sharp left";
                case ManoeuvreKind.SharpRight: return "Sharp right";
                case ManoeuvreKind.TurnAround: return "Turn around";
                case ManoeuvreKind.Door: return "Go through the door";
                case ManoeuvreKind.StairsUp: return "Take the stairs up to floor " + floor;
                case ManoeuvreKind.StairsDown: return "Take the stairs down to floor " + floor;
                case ManoeuvreKind.LiftUp:
                case ManoeuvreKind.LiftDown: return "Take the lift to floor " + floor;
                default: return "Arrive at " + (destination?.Name ?? "your destination");
            }
        }

        /// <summary>What to pass at the step: "through the door", "by the Wide Lift"; empty when nothing.</summary>
        public static string StepExtra(Manoeuvre step, string lead)
        {
            if (step == null) return "";
            if (step.ThroughDoor) return lead + "through the door";
            if (step.Landmark != null && step.Kind != ManoeuvreKind.Door) return lead + "by " + step.Landmark;
            if (step.Landmark != null) return lead + step.Landmark;
            return "";
        }

        /// <summary>
        /// "Now" within 2 m; "In 7 m" to 10 m; then to the nearest 5 m, and to 10 m past 50 m, as
        /// the position itself errs by a metre or more (decision record 11).
        /// </summary>
        public static string Distance(double metres)
        {
            if (metres < 2) return "Now";
            double shown = metres < 10 ? Math.Round(metres) : metres < 50 ? Math.Round(metres / 5) * 5 : Math.Round(metres / 10) * 10;
            return "In " + shown.ToString("F0", CultureInfo.InvariantCulture) + " m";
        }

        /// <summary>The metres of one text step: from the step before (or the start) to this one.</summary>
        public static double StepMetres(IReadOnlyList<Manoeuvre> steps, int index) =>
            index <= 0 ? steps[0].AtMetres : steps[index].AtMetres - steps[index - 1].AtMetres;
    }
}
