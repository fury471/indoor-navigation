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
    /// Build 24, as the blueprint: "About: …", "What's wrong?", one choice from a list of radio rows,
    /// and "Add a note (optional)" over the field.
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
            var header = new VisualElement();
            header.AddToClassList("row");
            header.AddToClassList("report-header");
            NavigationPanels.Text(header, "Report a problem", "strong").AddToClassList("report-title");
            var close = new Button(Close) { name = "report-close", tooltip = "Close" };
            close.AddToClassList("back-button");
            close.AddToClassList("report-close");
            close.Add(new NavigationIcon("close", NavigationIcon.Ink));
            header.Add(close);
            sheet.Add(header);
            subtitle = NavigationPanels.Text(sheet, "", "small");
            NavigationPanels.Text(sheet, "What's wrong?", "sheet-title").AddToClassList("report-question");
            chips = ListRows.Card(sheet);
            chips.name = "report-options";
            NavigationPanels.Text(sheet, "Add a note (optional)", "strong").AddToClassList("report-note-label");
            text = new TextField { multiline = true, maxLength = 500 };
            ScreenPresenter.ConfigureInput(text);
            text.AddToClassList("text-field");
            text.AddToClassList("report-field");
            text.textEdition.placeholder = "For example, what was missing or blocked";
            sheet.Add(text);
            NavigationPanels.Text(sheet, "The building team reviews every report before anything on the map changes.", "small");
            send = NavigationPanels.Action(sheet, "Send report", Send, true);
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
            subtitle.text = place == null ? "About: the app and the route" : "About: " + place.Name;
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
            ScreenPresenter.DismissKeyboard(overlay);
            ScreenPresenter.SetVisible(overlay, false);
            session.SetViewInteraction(false);
        }

        private void Choose(string chosen)
        {
            category = chosen;
            chips.Clear();
            for (int i = 0; i < activeCategories.Length; i++)
            {
                string value = activeCategories[i];
                bool on = value == category;
                var row = new Button(() => Choose(value));
                row.AddToClassList("list-row");
                row.AddToClassList("radio-row");
                if (i == 0) row.AddToClassList("list-row--first");
                var radio = new VisualElement { pickingMode = PickingMode.Ignore };
                radio.AddToClassList("radio");
                radio.EnableInClassList("radio--on", on);
                var dot = new VisualElement { pickingMode = PickingMode.Ignore };
                dot.AddToClassList("radio-dot");
                radio.Add(dot);
                row.Add(radio);
                var label = new Label(value) { pickingMode = PickingMode.Ignore };
                label.AddToClassList("radio-text");
                row.Add(label);
                chips.Add(row);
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
    /// (build 23). The places of the current list are pins on the plan of one floor at a time. The
    /// list stays the session's (<see cref="AppSession.Suggestions"/>), so the map and the cards always
    /// show the same places. Back returns to the list.
    ///
    /// 4d (build 24, blueprint p. 6 and the glossary's "Result pins and cards"): numbered pins match
    /// numbered cards in a row to swipe; the chosen pair turns teal. A tap on a pin or a card chooses
    /// it (a card on another floor shows that floor); a tap on the chosen card opens the route preview
    /// (5), and Details opens 6b with Report wrong information. 6 (browsing): a tap on a pin shows 6b's card.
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
        private readonly ScrollView strip;
        private readonly Button details;
        private readonly List<Button> stripCards = new List<Button>();
        private readonly List<Label> stripNext = new List<Label>();
        private string stripKey;
        private Place stripSelected;
        private bool stripPlaced;
        private bool stripGliding;
        private IVisualElementScheduledItem stripSnap;
        private IVisualElementScheduledItem stripScroll;
        private bool detailsOpen;

        // Build 28: places that share a pin, listed as chips to swipe under the map when the pin is tapped.
        private readonly VisualElement pick;
        private readonly Label pickTitle;
        private readonly ScrollView pickChips;
        private readonly List<Place> picking = new List<Place>();
        private string pickKey;

        public PlaceMap(VisualElement root, AppSession session, ReportSheet report)
        {
            this.session = session;
            this.report = report;
            overlay = new VisualElement { name = "place-map" };
            overlay.AddToClassList("place-map");
            overlay.AddToClassList(ScreenPresenter.PageClass);
            var header = new VisualElement();
            header.AddToClassList("place-map-header");
            var back = new Button(session.HidePlacesOnMap) { tooltip = "Back to the list" };
            back.AddToClassList("back-button");
            back.AddToClassList("back-button--surface");
            back.Add(new NavigationIcon("back", NavigationIcon.Ink));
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
            map.MarkerTapped += i => { picking.Clear(); if (i >= 0 && i < shownPlaces.Count) Select(shownPlaces[i]); };
            map.GroupTapped += OpenPick;
            map.Tapped += (x, z) => { picking.Clear(); if (session.BrowsedCatalogue) Select(null); else Render(); };
            pick = new VisualElement { name = "place-pick" };
            pick.AddToClassList("pick-strip");
            pick.AddToClassList(ScreenPresenter.AnimateInClass);
            pickTitle = new Label { pickingMode = PickingMode.Ignore };
            pickTitle.AddToClassList("pick-title");
            pick.Add(pickTitle);
            pickChips = new ScrollView(ScrollViewMode.Horizontal) { name = "place-pick-chips" };
            pickChips.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            pickChips.verticalScrollerVisibility = ScrollerVisibility.Hidden;
            pickChips.AddToClassList("pick-chips");
            pick.Add(pickChips);
            overlay.Insert(overlay.IndexOf(holder) + 1, pick); // right under the map, over the cards
            ScreenPresenter.SetVisible(pick, false);
            strip = new ScrollView(ScrollViewMode.Horizontal) { name = "place-strip" };
            strip.AddToClassList("place-strip");
            strip.AddToClassList(ScreenPresenter.AnimateInClass); // fades back in from the details
            strip.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            strip.verticalScrollerVisibility = ScrollerVisibility.Hidden;
            strip.RegisterCallback<GeometryChangedEvent>(_ => SizeCards());
            strip.horizontalScroller.valueChanged += OnStripScrolled;
            // A finger on the strip takes over from a glide at once.
            strip.RegisterCallback<PointerDownEvent>(_ => UiMotion.StopTween(strip), TrickleDown.TrickleDown);
            overlay.Add(strip);
            details = new Button(() => { detailsOpen = !detailsOpen; Render(); }) { name = "place-details" };
            details.AddToClassList("text-button");
            details.AddToClassList("place-details");
            overlay.Add(details);
            card = new VisualElement();
            card.AddToClassList("card");
            card.AddToClassList("place-card");
            card.AddToClassList(ScreenPresenter.AnimateInClass); // fades in as the details open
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
                detailsOpen = false;
                stripKey = null;
                picking.Clear();
                pickKey = null;
                ScreenPresenter.SetVisible(pick, false);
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

            bool cards = !session.BrowsedCatalogue;
            if (!cards || selected == null) detailsOpen = false;
            ScreenPresenter.SetVisible(strip, cards && !detailsOpen);
            ScreenPresenter.SetVisible(details, cards && selected != null);
            details.text = detailsOpen ? "Back to the cards" : "Details and report";
            if (cards) RenderStrip();
            RenderPick();
            // Build 30: while a shared pin's chips wait for a choice, the chips are the question; a card that only
            // said "Choose one of the places above" looked like a text box, so there is none.
            bool waitingForPick = selected == null && picking.Count > 1;
            ScreenPresenter.SetVisible(card, (!cards || detailsOpen) && !waitingForPick);
            RenderCard();
        }

        /// <summary>A pin for several places was tapped: list them as chips, and choose the first in 4d.</summary>
        /// <summary>A card that only holds a hint: no surface, no border (Tokens.uss).</summary>
        public const string HintClass = "place-card--hint";

        private void OpenPick(IReadOnlyList<int> members)
        {
            picking.Clear();
            foreach (int i in members)
                if (i >= 0 && i < shownPlaces.Count) picking.Add(shownPlaces[i]);
            if (picking.Count == 0) return;
            if (selected == null || !picking.Contains(selected)) selected = session.BrowsedCatalogue ? null : picking[0];
            Render();
        }

        /// <summary>
        /// The chips for a shared pin (build 28): one per place, swiped sideways like the suggestion chips,
        /// the chosen one filled. A chip chooses its place (6: its card; 4d: its card in the row).
        /// </summary>
        private void RenderPick()
        {
            picking.RemoveAll(p => !shownPlaces.Contains(p));
            bool show = picking.Count > 1;
            ScreenPresenter.SetVisible(pick, show);
            if (!show) { pickKey = null; return; }
            var key = new System.Text.StringBuilder(selected?.Id ?? "");
            foreach (Place p in picking) key.Append('|').Append(p.Id);
            if (key.ToString() == pickKey) return;
            pickKey = key.ToString();
            pickTitle.text = picking.Count + " places here" + (selected == null ? " · choose one" : "");
            pickChips.Clear();
            foreach (Place place in picking)
            {
                bool on = place == selected;
                var chip = new Button(() => Select(place)) { tooltip = place.Name };
                chip.AddToClassList("pick-chip");
                chip.EnableInClassList("pick-chip--on", on);
                if (!session.BrowsedCatalogue)
                {
                    var number = new Label((places.IndexOf(place) + 1).ToString(System.Globalization.CultureInfo.InvariantCulture)) { pickingMode = PickingMode.Ignore };
                    number.AddToClassList("pick-number");
                    chip.Add(number);
                }
                else
                {
                    var icon = new NavigationIcon(Wording.IconOfPlace(place), on ? NavigationIcon.White : NavigationIcon.Ink) { pickingMode = PickingMode.Ignore };
                    icon.AddToClassList("pick-icon");
                    chip.Add(icon);
                }

                chip.Add(new Label(place.Name) { pickingMode = PickingMode.Ignore });
                pickChips.Add(chip);
            }
        }

        /// <summary>
        /// 4d's cards (build 29): one per place in the list's order, numbered as the pins, all the same
        /// width, a single card included. The chosen card stands in the middle of the strip, the cards
        /// beside it peeking in at the edges, as map apps show a row of results. Rebuilt only when the list
        /// changes; a new choice only restyles the cards and glides the strip to centre the chosen one.
        /// </summary>
        private void RenderStrip()
        {
            var key = new System.Text.StringBuilder();
            foreach (Place p in places) key.Append('|').Append(p.Id);
            if (key.ToString() != stripKey)
            {
                stripKey = key.ToString();
                BuildStrip();
                stripSelected = null;
                stripPlaced = false;
            }

            if (stripSelected == selected && stripPlaced) return;
            stripSelected = selected;
            for (int i = 0; i < stripCards.Count; i++)
            {
                bool on = places[i] == selected;
                stripCards[i].EnableInClassList("place-strip-card--on", on);
                stripNext[i].text = on ? "Tap again for the route" : "Tap to show it on the map";
            }

            CentreChosen(animate: stripPlaced);
        }

        private void BuildStrip()
        {
            stripScroll?.Pause(); // a scroll waiting for the old cards would aim at a card no longer in the strip
            UiMotion.StopTween(strip);
            strip.Clear();
            stripCards.Clear();
            stripNext.Clear();
            for (int i = 0; i < places.Count; i++)
            {
                Place place = places[i];
                var cardButton = new Button(() => { if (place == selected) session.PickPlace(place.Id); else Select(place); });
                cardButton.AddToClassList("place-strip-card");
                var head = new VisualElement();
                head.AddToClassList("row");
                head.pickingMode = PickingMode.Ignore;
                var number = new Label((i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture)) { pickingMode = PickingMode.Ignore };
                number.AddToClassList("place-strip-number");
                head.Add(number);
                var name = new Label(place.Name) { pickingMode = PickingMode.Ignore };
                name.AddToClassList("strong");
                name.AddToClassList("place-strip-name");
                head.Add(name);
                cardButton.Add(head);
                var where = new Label(Wording.Where(session.Venue, place)) { pickingMode = PickingMode.Ignore };
                where.AddToClassList("small");
                cardButton.Add(where);
                string reason = Reason(place);
                if (!string.IsNullOrEmpty(reason))
                {
                    var why = new Label(reason) { pickingMode = PickingMode.Ignore };
                    why.AddToClassList("small");
                    why.AddToClassList("place-strip-why");
                    cardButton.Add(why);
                }

                var next = new Label("Tap to show it on the map") { pickingMode = PickingMode.Ignore };
                next.AddToClassList("place-strip-next");
                cardButton.Add(next);
                strip.Add(cardButton);
                stripCards.Add(cardButton);
                stripNext.Add(next);
            }

            SizeCards();
        }

        /// <summary>
        /// Every card takes the same share of the strip, one card or many, and the row has room at each end
        /// so the first and the last card can stand in the middle too.
        /// </summary>
        private void SizeCards()
        {
            float width = strip.layout.width;
            if (float.IsNaN(width) || width <= 0) return;
            float each = Mathf.Round(width * StripCardShare);
            float side = Mathf.Max(0, (width - each) / 2 - StripGap / 2);
            foreach (Button c in stripCards)
            {
                c.style.width = each;
                c.style.marginLeft = StripGap / 2;
                c.style.marginRight = StripGap / 2;
            }

            strip.contentContainer.style.paddingLeft = side;
            strip.contentContainer.style.paddingRight = side;
            if (!stripPlaced && stripCards.Count > 0) CentreChosen(animate: false);
        }

        /// <summary>The share of the strip one card takes; the rest shows the cards beside it.</summary>
        private const float StripCardShare = 0.84f;

        /// <summary>The space between two cards, in points.</summary>
        private const float StripGap = 10f;

        /// <summary>How long the strip glides to centre a card, in milliseconds.</summary>
        private const int StripGlideMilliseconds = 260;

        /// <summary>
        /// Centres the chosen card (the first when none is chosen). The glide animates scrollOffset with an
        /// ease-out curve: the strip's content moves as a transform, so no layout runs while it glides.
        /// Waits for the first layout, when the cards have their positions.
        /// </summary>
        private void CentreChosen(bool animate)
        {
            int index = selected == null ? 0 : places.IndexOf(selected);
            if (index < 0 || index >= stripCards.Count) return;
            Button target = stripCards[index];
            float viewport = strip.contentViewport.layout.width;
            if (float.IsNaN(target.layout.width) || target.layout.width <= 0 || float.IsNaN(viewport) || viewport <= 0)
            {
                stripScroll?.Pause();
                stripScroll = strip.schedule.Execute(() => CentreChosen(animate: false)).StartingIn(30);
                return;
            }

            float goal = Mathf.Max(0, target.layout.x + target.layout.width / 2 - viewport / 2);
            stripPlaced = true;
            UiMotion.StopTween(strip);
            float from = strip.scrollOffset.x;
            if (!animate || Mathf.Abs(goal - from) < 1f)
            {
                stripGliding = true;
                strip.scrollOffset = new Vector2(goal, 0);
                stripGliding = false;
                return;
            }

            // The glide is a UiMotion tween: the same easing as every motion, and the app draws every frame
            // while it runs. A finished animation goes back to Unity's pool, so no reference to it is kept here.
            UiMotion.Tween(strip, from, goal, StripGlideMilliseconds,
                x => { stripGliding = true; strip.scrollOffset = new Vector2(x, 0); stripGliding = false; });
        }

        /// <summary>
        /// After the finger lets the strip go and it comes to rest, the card nearest the middle is chosen and
        /// centred, so a swipe moves from one place to the next, as the pins follow.
        /// </summary>
        private void OnStripScrolled(float value)
        {
            if (stripGliding || UiMotion.IsGliding(strip) || stripCards.Count == 0) return;
            if (stripSnap == null) stripSnap = strip.schedule.Execute(SnapStrip);
            stripSnap.ExecuteLater(StripRestMilliseconds);
        }

        /// <summary>How long the strip must be still before it snaps.</summary>
        private const long StripRestMilliseconds = 140;

        private void SnapStrip()
        {
            if (stripGliding || UiMotion.IsGliding(strip) || stripCards.Count == 0) return;
            float middle = strip.scrollOffset.x + strip.contentViewport.layout.width / 2;
            int nearest = 0;
            float best = 1e9f;
            for (int i = 0; i < stripCards.Count; i++)
            {
                float d = Mathf.Abs(stripCards[i].layout.x + stripCards[i].layout.width / 2 - middle);
                if (d < best) { best = d; nearest = i; }
            }

            if (places[nearest] != selected) Select(places[nearest]);
            else CentreChosen(animate: true);
        }

        /// <summary>Why the search suggested the place, from the session's list; else the place's own hint.</summary>
        private string Reason(Place place)
        {
            foreach (Suggestion s in session.Suggestions)
                if (s.PlaceId == place.Id && !string.IsNullOrWhiteSpace(s.Reason)) return s.Reason;
            return place.Hint;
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
                // 4d numbers the pins as the cards; 6 (browsing) keeps plain pins.
                int number = session.BrowsedCatalogue ? 0 : places.IndexOf(p) + 1;
                // Build 28: places in one room (or of one kind) a few metres apart share a pin.
                string group = p.ParentId ?? p.Type;
                markers.Add(new RouteView.Marker(node.X, node.Z, p == selected, number, group));
            }

            map.Markers = markers;
            PlanPose? you = session.PositionState == PositionState.Found ? session.Pose : (PlanPose?)null;
            map.Show(session.Venue, null, floorShown, you, -1, MapOrientation.NorthUp, session.CameraFovDegrees, false, session.UserFloor);
        }

        private void RenderCard()
        {
            card.Clear();
            // Build 30: with no place chosen the card is only a hint, shown as plain text on the background, so it
            // cannot be mistaken for a field to type in.
            card.EnableInClassList(HintClass, selected == null);
            if (selected == null)
            {
                NavigationPanels.Text(card, shownPlaces.Count == 0 ? "No places on this floor." : "Tap a pin to see the place.", "small");
                return;
            }

            // 6b · Place details.
            Place place = selected;
            NavigationPanels.Text(card, place.Name, "strong");
            NavigationPanels.Text(card, Wording.Where(session.Venue, place), "small");
            if (!string.IsNullOrEmpty(place.Description)) NavigationPanels.Text(card, place.Description, "body");
            if (!string.IsNullOrEmpty(place.Hint)) NavigationPanels.Text(card, place.Hint, "small");
            if (!string.IsNullOrEmpty(place.Rules)) NavigationPanels.Text(card, place.Rules, "small");
            NavigationPanels.Text(card, place.LastChecked == null ? "No check date recorded" : Wording.Checked(place.LastChecked), "small");
            NavigationPanels.Action(card, "Route here", () => session.PickPlace(place.Id), true).name = "place-route-here";
            var reportButton = new Button(() => report.Open(place)) { name = "place-report", text = "Report wrong information" };
            reportButton.AddToClassList("text-button");
            card.Add(reportButton);
        }

        private void Select(Place place)
        {
            selected = place;
            if (place != null)
            {
                // A card for a place on another floor shows that floor.
                GraphNode node = session.PlaceNode(place);
                if (node != null && node.Floor != floorShown)
                {
                    floorShown = node.Floor;
                    Render();
                    return;
                }
            }

            Render();
        }
    }
}
