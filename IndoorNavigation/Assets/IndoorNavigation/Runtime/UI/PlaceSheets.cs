using System;
using System.Collections.Generic;
using IndoorNavigation.Core.Ports;
using IndoorNavigation.Core.Session;
using IndoorNavigation.Core.Venue;
using UnityEngine;
using UnityEngine.UIElements;

namespace IndoorNavigation.UI
{
    /// <summary>
    /// H · Report a problem (build 23): what kind of problem, a few words, Send. The report goes into
    /// the session log on this phone (<see cref="AppSession.Report"/>), which the study team reads; a
    /// toast confirms it. Opened from 6b (Report wrong information), G and the destination details.
    /// </summary>
    public sealed class ReportSheet
    {
        private static readonly string[] PlaceCategories = { "The item isn't here", "The location is wrong", "I couldn't get in", "Something else" };
        private static readonly string[] GeneralCategories = { "Wrong information", "Route problem", "Position problem", "Something else" };

        private readonly AppSession session;
        private readonly VisualElement overlay;
        private readonly Label subtitle;
        private readonly VisualElement chips;
        private readonly TextField text;
        private readonly Button send;
        private string[] activeCategories = PlaceCategories;
        private string category;
        private string placeId;

        public ReportSheet(VisualElement root, AppSession session)
        {
            this.session = session;
            overlay = new VisualElement { name = "report-sheet" };
            overlay.AddToClassList("overlay");
            overlay.AddToClassList("overlay--bottom");
            var sheet = new VisualElement();
            sheet.AddToClassList("sheet");
            sheet.AddToClassList("dialog-sheet");
            var handle = new VisualElement();
            handle.AddToClassList("sheet-handle");
            sheet.Add(handle);
            NavigationPanels.Text(sheet, "Report a problem", "sheet-title");
            subtitle = NavigationPanels.Text(sheet, "", "small");
            chips = new VisualElement();
            chips.AddToClassList("report-chips");
            sheet.Add(chips);
            text = new TextField { multiline = true, maxLength = 500 };
            text.AddToClassList("text-field");
            text.AddToClassList("report-field");
            text.textEdition.placeholder = "Add a note, e.g. what was missing or blocked (optional)";
            sheet.Add(text);
            NavigationPanels.Text(sheet, "The building team reviews every report before anything on the map changes.", "small");
            send = NavigationPanels.Action(sheet, "Send report", Send, true);
            NavigationPanels.Action(sheet, "Cancel", Close);
            overlay.Add(sheet);
            overlay.RegisterCallback<PointerDownEvent>(e => { if (e.target == overlay) Close(); });
            overlay.RegisterCallback<KeyDownEvent>(e => { if (e.keyCode == KeyCode.Escape) Close(); });
            root.Q(className: "screen").Add(overlay);
            ScreenPresenter.SetVisible(overlay, false);
            session.Changed += () =>
            {
                if (IsOpen && (session.State == SessionState.ChoosingBuilding || session.State == SessionState.GettingData || session.State == SessionState.Locating))
                {
                    Close();
                }
            };
        }

        public bool IsOpen { get; private set; }

        public void BringToFront() => overlay.BringToFront();

        /// <summary>Opens the sheet about a place (6b, G), or about the app in general (null).</summary>
        public void Open(Place place, string preset = null)
        {
            placeId = place?.Id;
            activeCategories = place != null ? PlaceCategories : GeneralCategories;
            subtitle.text = place == null ? "What's wrong?" : "About: " + place.Name;
            text.SetValueWithoutNotify("");
            Choose(preset ?? (place != null ? activeCategories[1] : null));
            IsOpen = true;
            session.SetViewInteraction(true);
            ScreenPresenter.SetVisible(overlay, true);
            overlay.BringToFront();
        }

        public void Close()
        {
            if (!IsOpen) return;
            IsOpen = false;
            ScreenPresenter.SetVisible(overlay, false);
            session.SetViewInteraction(false);
        }

        private void Choose(string chosen)
        {
            category = chosen;
            chips.Clear();
            foreach (string c in activeCategories)
            {
                string value = c;
                var chip = new Button(() => Choose(value)) { text = value };
                chip.AddToClassList("area-chip");
                chip.EnableInClassList("area-chip--on", value == category);
                chips.Add(chip);
            }

            send.SetEnabled(category != null);
        }

        private void Send()
        {
            if (category == null) return;
            session.Report(category, text.value, placeId);
            Close();
        }
    }

    /// <summary>
    /// 4d · Suggestions on the map and 6 · Choose a place on the map, with 6b · Place details
    /// (build 23). The places of the current list are pins on the plan of one floor at a time; a tap
    /// on a pin chooses it and the card below shows its details with Route here and Report wrong
    /// information. The list stays the session's (<see cref="AppSession.Suggestions"/>), so the map
    /// and the cards always show the same places. Back returns to the list.
    /// </summary>
    public sealed class PlaceMap
    {
        private readonly AppSession session;
        private readonly ReportSheet report;
        private readonly VisualElement overlay;
        private readonly Label title;
        private readonly VisualElement floors;
        private readonly RouteView map = new RouteView();
        private readonly VisualElement card;
        private readonly List<Place> places = new List<Place>();
        private readonly List<RouteView.Marker> markers = new List<RouteView.Marker>();
        private Place selected;
        private int floorShown = int.MinValue;
        private string floorsKey;

        public PlaceMap(VisualElement root, AppSession session, ReportSheet report)
        {
            this.session = session;
            this.report = report;
            overlay = new VisualElement { name = "place-map" };
            overlay.AddToClassList("place-map");
            var header = new VisualElement();
            header.AddToClassList("place-map-header");
            var back = new Button(session.HidePlacesOnMap) { tooltip = "Back to the list" };
            back.AddToClassList("map-control");
            back.Add(new NavigationIcon("back"));
            header.Add(back);
            title = NavigationPanels.Text(header, "", "title");
            overlay.Add(header);
            floors = new VisualElement();
            floors.AddToClassList("place-map-floors");
            overlay.Add(floors);
            var holder = new VisualElement();
            holder.AddToClassList("map");
            holder.Add(map);
            overlay.Add(holder);
            map.WholeFloor = true;
            map.EnableInteraction(session.SetViewInteraction);
            map.MarkerTapped += i => { if (i >= 0 && i < shownPlaces.Count) Select(shownPlaces[i]); };
            map.Tapped += (x, z) => Select(null);
            card = new VisualElement();
            card.AddToClassList("card");
            card.AddToClassList("place-card");
            overlay.Add(card);
            root.Q(className: "screen").Add(overlay);
            ScreenPresenter.SetVisible(overlay, false);
        }

        private readonly List<Place> shownPlaces = new List<Place>();
        private bool autoSelected;

        public void Render()
        {
            bool open = session.PlacesOnMap && session.Venue != null;
            ScreenPresenter.SetVisible(overlay, open);
            if (!open)
            {
                selected = null;
                floorShown = int.MinValue;
                autoSelected = false;
                return;
            }

            overlay.BringToFront();
            if (report != null && report.IsOpen) report.BringToFront();
            places.Clear();
            foreach (Suggestion s in session.Suggestions)
            {
                Place p = session.Venue.FindPlace(s.PlaceId);
                if (p != null && session.PlaceNode(p) != null) places.Add(p);
            }

            if (selected != null && !places.Contains(selected)) selected = null;
            title.text = !session.BrowsedCatalogue && !string.IsNullOrWhiteSpace(session.RequestText)
                ? session.RequestText
                : places.Count == 1 ? "1 place on the map" : places.Count + " places on the map";
            if (floorShown == int.MinValue) floorShown = FirstFloor();
            RenderFloors();
            RenderMap();
            if (!autoSelected && !session.BrowsedCatalogue && shownPlaces.Count > 0)
            {
                autoSelected = true;
                selected = shownPlaces[0];
                RenderMap();
            }

            RenderCard();
        }

        /// <summary>The user's floor when a place is there, else the lowest floor with a place.</summary>
        private int FirstFloor()
        {
            int lowest = int.MaxValue;
            foreach (Place p in places)
            {
                int f = session.PlaceNode(p).Floor;
                if (f == session.UserFloor) return f;
                lowest = Math.Min(lowest, f);
            }

            return lowest == int.MaxValue ? session.UserFloor : lowest;
        }

        private void RenderFloors()
        {
            var counts = new SortedDictionary<int, int>();
            foreach (Place p in places)
            {
                int f = session.PlaceNode(p).Floor;
                counts[f] = counts.TryGetValue(f, out int n) ? n + 1 : 1;
            }

            var key = new System.Text.StringBuilder(floorShown.ToString());
            foreach (KeyValuePair<int, int> c in counts) key.Append('|').Append(c.Key).Append('=').Append(c.Value);
            if (key.ToString() == floorsKey) return;
            floorsKey = key.ToString();
            floors.Clear();
            foreach (KeyValuePair<int, int> c in counts)
            {
                int f = c.Key;
                var chip = new Button(() => { floorShown = f; selected = null; autoSelected = false; Render(); }) { text = Wording.Floor(f) + " · " + c.Value };
                chip.AddToClassList("floor-chip");
                chip.EnableInClassList("floor-chip--on", f == floorShown);
                floors.Add(chip);
            }

            ScreenPresenter.SetVisible(floors, counts.Count > 1);
        }

        private void RenderMap()
        {
            markers.Clear();
            shownPlaces.Clear();
            foreach (Place p in places)
            {
                GraphNode node = session.PlaceNode(p);
                if (node.Floor != floorShown) continue;
                shownPlaces.Add(p);
                markers.Add(new RouteView.Marker(node.X, node.Z, p == selected));
            }

            map.Markers = markers;
            PlanPose? you = session.PositionState == PositionState.Found ? session.Pose : (PlanPose?)null;
            map.Show(session.Venue, null, floorShown, you, -1, MapOrientation.NorthUp, session.CameraFovDegrees, false, session.UserFloor);
        }

        private void RenderCard()
        {
            card.Clear();
            if (selected == null)
            {
                NavigationPanels.Text(card, shownPlaces.Count == 0 ? "No places on this floor." : "Tap a pin to see the place.", "body");
                return;
            }

            // 6b · Place details.
            Place place = selected;
            NavigationPanels.Text(card, place.Name, "strong");
            NavigationPanels.Text(card, Wording.Where(session.Venue, place), "small");
            if (!string.IsNullOrEmpty(place.Description)) NavigationPanels.Text(card, place.Description, "body");
            if (!string.IsNullOrEmpty(place.Hint)) NavigationPanels.Text(card, place.Hint, "small");
            NavigationPanels.Text(card, place.LastChecked == null ? "No check date recorded" : "Record checked " + place.LastChecked, "small");
            NavigationPanels.Action(card, "Route here", () => session.PickPlace(place.Id), true).name = "place-route-here";
            var reportButton = new Button(() => report.Open(place)) { name = "place-report", text = "Report wrong information" };
            reportButton.AddToClassList("text-button");
            card.Add(reportButton);
        }

        private void Select(Place place)
        {
            selected = place;
            RenderMap();
            RenderCard();
        }
    }
}
