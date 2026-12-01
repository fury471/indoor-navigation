using System.Collections.Generic;
using IndoorNavigation.Core.Routing;
using IndoorNavigation.Core.Session;
using IndoorNavigation.Core.Ports;
using UnityEngine;
using UnityEngine.UIElements;

namespace IndoorNavigation.UI.Screens
{
    /// <summary>5 · Route preview and options, and 5b · No step-free route.</summary>
    public sealed class PreviewPresenter : ScreenPresenter
    {
        private readonly Label destination;
        private readonly Label where;
        private readonly Label summary;
        private readonly Label summaryDetail;
        private readonly VisualElement summaryRow;
        private readonly Toggle avoidStairs;
        private readonly Label avoidDetail;
        private readonly Button stepsButton;
        private readonly Label stepsDetail;
        private readonly VisualElement noRoute;
        private readonly Label noRouteTitle;
        private readonly Label noRouteDetail;
        private readonly Button start;
        private readonly Button showStepFree;
        private readonly VisualElement mapSwitch;
        private readonly Button orientation;
        private readonly CompassIcon compass = new CompassIcon();
        private readonly RouteView map = new RouteView();
        private readonly MapControls controls;
        private readonly NavigationPanels panels;
        private readonly VisualElement firstTip;
        private bool firstTipOpen;
        private readonly ScrollView routesScroll;
        private readonly VisualElement routesList;
        private readonly List<Route> routeLines = new List<Route>();
        private IReadOnlyList<RouteChoice> builtRoutes;
        private int builtSelected = -1;
        private const string TipKey = "IndoorNavigation.RouteTipSeen";

        public PreviewPresenter(VisualElement root, AppSession session) : base(root, session)
        {
            destination = Find<Label>("destination");
            where = Find<Label>("where");
            summary = Find<Label>("summary");
            summaryDetail = Find<Label>("summary-detail");
            summaryRow = Find<VisualElement>("summary-row");
            routesScroll = Find<ScrollView>("routes-scroll");
            routesList = Find<VisualElement>("routes");
            avoidStairs = Find<Toggle>("avoid-stairs");
            avoidDetail = Find<Label>("avoid-detail");
            stepsButton = Find<Button>("steps");
            stepsDetail = Find<Label>("steps-detail");
            var knob = new VisualElement { pickingMode = PickingMode.Ignore };
            knob.AddToClassList("toggle-knob");
            avoidStairs.Q(className: "unity-toggle__checkmark")?.Add(knob);
            noRoute = Find<VisualElement>("no-route");
            noRouteTitle = Find<Label>("no-route-title");
            noRouteDetail = Find<Label>("no-route-detail");
            Button back = Find<Button>("back");
            back.Add(new NavigationIcon("back", NavigationIcon.Ink));
            Find<VisualElement>("avoid-icon").Add(new NavigationIcon("steps"));
            Find<VisualElement>("steps-icon").Add(new NavigationIcon("list"));
            Find<VisualElement>("steps-chevron").Add(new NavigationIcon("chevron", NavigationIcon.Muted));
            Find<VisualElement>("no-route-icon").Add(new NavigationIcon("warning", NavigationIcon.Warning));
            Find<VisualElement>("tip-raise-icon").Add(new NavigationIcon("straight"));
            Find<VisualElement>("tip-lower-icon").Add(new NavigationIcon("map"));
            start = Find<Button>("start");
            showStepFree = new Button(Session.ShowStepFreePlaces) { name = "show-step-free", text = "Show step-free places" };
            showStepFree.AddToClassList("button");
            showStepFree.AddToClassList("button--primary");
            start.parent.Insert(start.parent.IndexOf(start) + 1, showStepFree);
            SetVisible(showStepFree, false);
            Find<VisualElement>("map").Insert(0, map);
            map.EnableInteraction(Session.SetViewInteraction);
            map.ChoiceTapped += Session.SelectRoute;
            panels = new NavigationPanels(root, session);
            controls = new MapControls(root, session, panels, map.Recentre);
            stepsButton.clicked += panels.ShowSteps;
            firstTip = Find<VisualElement>("first-tip");
            SetVisible(firstTip, false);
            Find<Button>("got-it").clicked += () =>
            {
                PlayerPrefs.SetInt(TipKey, 1);
                PlayerPrefs.Save();
                firstTipOpen = false;
                SetVisible(firstTip, false);
                Session.SetViewInteraction(false);
                Session.StartRoute();
            };
            Find<Button>("show-3d").clicked += () => Session.ShowMiniature(true);
            mapSwitch = Find<Button>("show-2d").parent;
            orientation = Find<Button>("orientation");
            orientation.Add(compass);
            orientation.clicked += Session.ToggleMapOrientation;

            avoidStairs.RegisterValueChangedCallback(change => Session.SetAvoidStairs(change.newValue));
            start.clicked += () =>
            {
                if (!Session.ArAvailable || PlayerPrefs.GetInt(TipKey, 0) == 1) Session.StartRoute();
                else { firstTipOpen = true; Session.SetViewInteraction(true); SetVisible(firstTip, true); firstTip.BringToFront(); }
            };
            back.clicked += Session.BackFromPreview;
            Session.Changed += () =>
            {
                if (firstTipOpen && (Session.Relocating || Session.State != SessionState.Previewing))
                {
                    firstTipOpen = false;
                    SetVisible(firstTip, false);
                }
            };
        }

        public override void Render()
        {
            if (Session.Destination == null)
            {
                return;
            }

            destination.text = Session.Destination.Name;
            where.text = Wording.Where(Session.Venue, Session.Destination);
            avoidStairs.SetValueWithoutNotify(Session.AvoidStairs);

            bool hasRoute = Session.Route != null;
            SetVisible(noRoute, !hasRoute);
            noRouteTitle.text = Session.AvoidStairs ? "No step-free route mapped" : "No route mapped";
            noRouteDetail.text = Session.AvoidStairs ? "Switch off Avoid stairs, or choose another place." : "The building's records do not connect your position to this place.";
            avoidDetail.text = !hasRoute ? (Session.AvoidStairs ? "On: only step-free routes" : "Off")
                : Session.Route.UsesStairs ? "This route uses the stairs"
                : Session.Route.UsesLift ? "This route uses the lift" : "This route has no stairs";
            int steps = hasRoute ? Session.Steps.Count : 0;
            stepsDetail.text = hasRoute ? steps + (steps == 1 ? " step" : " steps") + ", from here to " + Session.Destination.Name : "No route to describe";
            bool choosing = hasRoute && Session.Routes.Count > 1;
            SetVisible(summaryRow, hasRoute && !choosing);
            SetVisible(routesScroll, choosing);
            BuildRoutes(choosing);
            bool offerStepFree = !hasRoute && Session.AvoidStairs;
            SetVisible(start, !offerStepFree);
            SetVisible(showStepFree, offerStepFree);
            if (offerStepFree)
            {
                showStepFree.text = StepFreeLabel(Session.Destination.Type);
            }

            start.SetEnabled(hasRoute);
            stepsButton.SetEnabled(hasRoute);
            SetVisible(mapSwitch, hasRoute);
            summary.text = hasRoute ? Wording.Minutes(Session.Route.LengthMetres) : "";
            summaryDetail.text = hasRoute ? Summary() : "";
            bool lost = Session.PositionState != PositionState.Found;
            map.Choices = choosing ? routeLines : (IReadOnlyList<Route>)System.Array.Empty<Route>();
            map.ChosenIndex = choosing ? Session.SelectedRoute : -1;
            map.Show(Session.Venue, Session.Route, Session.View.FloorShown, lost ? Session.LastKnownPose : Session.Pose, -1,
                Session.MapOrientation, Session.CameraFovDegrees, lost, Session.UserFloor);
            orientation.EnableInClassList("map-control--on", Session.MapOrientation == MapOrientation.HeadingUp);
            compass.Degrees = map.NorthOnScreenDegrees;
            controls.Render();
        }

        /// <summary>
        /// 5's route options (build 26), as in map apps: one row per option with its name, what sets it
        /// apart and its time; the chosen one is marked, and tapping a row (or the line on the map)
        /// chooses it. Rebuilt only when the options or the choice change, not on every position.
        /// </summary>
        private void BuildRoutes(bool choosing)
        {
            if (!choosing)
            {
                if (builtRoutes != null) routesList.Clear();
                builtRoutes = null;
                builtSelected = -1;
                routeLines.Clear();
                return;
            }

            IReadOnlyList<RouteChoice> routes = Session.Routes;
            if (ReferenceEquals(routes, builtRoutes) && builtSelected == Session.SelectedRoute) return;
            builtRoutes = routes;
            builtSelected = Session.SelectedRoute;
            routesList.Clear();
            routeLines.Clear();
            for (int i = 0; i < routes.Count; i++)
            {
                RouteChoice choice = routes[i];
                routeLines.Add(choice.Route);
                int index = i;
                bool on = i == Session.SelectedRoute;
                string name = Wording.RouteName(Session.Venue, choice);
                var row = new Button(() => Session.SelectRoute(index)) { name = "route-" + (i + 1), tooltip = name };
                row.AddToClassList("route-choice");
                row.EnableInClassList("route-choice--on", on);
                if (i == 0) row.AddToClassList("route-choice--first");

                var icon = new VisualElement { pickingMode = PickingMode.Ignore };
                icon.AddToClassList("icon-tile");
                icon.Add(new NavigationIcon(choice.Route.UsesLift ? "lift" : choice.Route.UsesStairs ? "stairs" : "straight", on ? NavigationIcon.Accent : NavigationIcon.Ink));
                row.Add(icon);

                var copy = new VisualElement { pickingMode = PickingMode.Ignore };
                copy.AddToClassList("list-copy");
                var title = new Label(name) { pickingMode = PickingMode.Ignore };
                title.AddToClassList("list-title");
                title.AddToClassList("route-choice__name");
                var tags = new Label(Wording.RouteTags(choice, routes[0])) { pickingMode = PickingMode.Ignore };
                tags.AddToClassList("small");
                copy.Add(title);
                copy.Add(tags);
                row.Add(copy);

                var time = new VisualElement { pickingMode = PickingMode.Ignore };
                time.AddToClassList("route-choice__time");
                var minutes = new Label(Wording.Minutes(choice.Route.LengthMetres)) { pickingMode = PickingMode.Ignore };
                minutes.AddToClassList("route-choice__minutes");
                var metres = new Label(Wording.Metres(choice.Route.LengthMetres)) { pickingMode = PickingMode.Ignore };
                metres.AddToClassList("small");
                time.Add(minutes);
                time.Add(metres);
                row.Add(time);
                routesList.Add(row);
            }
        }

        private string Summary()
        {
            int floor = Session.Venue.FloorOf(Session.Destination);
            string to = floor != Session.UserFloor ? " to " + Wording.Floor(floor).ToLowerInvariant() : "";
            string via = Session.Route.UsesStairs ? " · stairs" + to : Session.Route.UsesLift ? " · lift" + to : "";
            return Wording.Metres(Session.Route.LengthMetres) + via;
        }

        private static string StepFreeLabel(string placeType)
        {
            if (string.IsNullOrWhiteSpace(placeType)) return "Show step-free places";
            string lower = placeType.Trim().ToLowerInvariant();
            string plural = lower.EndsWith("s", System.StringComparison.Ordinal) ? lower : lower + "s";
            return "Show step-free " + plural;
        }
    }
}
