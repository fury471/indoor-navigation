using System;
using System.Collections.Generic;
using IndoorNavigation.Core.Session;
using IndoorNavigation.Core.Venue;
using UnityEngine;
using UnityEngine.UIElements;

namespace IndoorNavigation.UI.Screens
{
    /// <summary>V1, V1b and V2: search supported buildings, inspect coverage, then download.</summary>
    public sealed class BuildingSearchPresenter : ScreenPresenter
    {
        private readonly ScrollView list;
        private readonly TextField query;
        private readonly VisualElement empty;
        private readonly VisualElement searchView;
        private readonly VisualElement detailsView;
        private readonly Label supportedLabel;
        private readonly Label notListed;
        private readonly Label venueName;
        private readonly Label venueStatus;
        private readonly Label coverage;
        private readonly VisualElement downloadCard;
        private readonly Button downloadButton;
        private readonly Label wifiNote;
        private IReadOnlyList<VenueSummary> renderedVenues;
        private VenueSummary selected;

        public BuildingSearchPresenter(VisualElement root, AppSession session) : base(root, session)
        {
            list = Find<ScrollView>("venue-list");
            query = Find<TextField>("query");
            SearchField.Decorate(query, "Search by building name");
            Button back = Find<Button>("back");
            back.Add(new NavigationIcon("back", NavigationIcon.Ink));
            Find<VisualElement>("empty-icon").Add(new NavigationIcon("building", NavigationIcon.Muted));
            empty = Find<VisualElement>("empty");
            searchView = Find<VisualElement>("search-view");
            detailsView = Find<VisualElement>("details-view");
            supportedLabel = Find<Label>("supported-label");
            notListed = Find<Label>("not-listed");
            venueName = Find<Label>("venue-name");
            venueStatus = Find<Label>("venue-status");
            coverage = Find<Label>("coverage");
            downloadCard = Find<VisualElement>("download-card");
            downloadButton = Find<Button>("download");
            wifiNote = Find<Label>("wifi-note");

            query.RegisterValueChangedCallback(_ => Rebuild());
            query.RegisterCallback<KeyDownEvent>(e =>
            {
                if (e.keyCode != KeyCode.Return && e.keyCode != KeyCode.KeypadEnter) return;
                DismissKeyboard(Root);
                e.StopPropagation();
            });
            Find<Button>("show-all").clicked += () =>
            {
                query.value = "";
                DismissKeyboard(Root);
            };
            back.clicked += Back;
            Find<Button>("another").clicked += Back;
            downloadButton.clicked += () =>
            {
                DismissKeyboard(Root);
                if (selected?.Status == VenueStatus.Available) RunAsync(Session.DownloadAsync(selected.Id));
            };
            SetVisible(detailsView, false);
            BuildWelcome(root);
        }

        /// <summary>
        /// 0 · Welcome, at every start of the app (build 26, Fury: "the initial surface should always be
        /// 0"): what the app does and what it needs, then Get started opens V1 beneath it, so every
        /// visit goes 0 → V1 → V2 → V3 (blueprint p. 2). Shown once per start, not when the person
        /// comes back to V1 with Change building.
        /// </summary>
        private void BuildWelcome(VisualElement root)
        {
            var welcome = new VisualElement { name = "welcome" };
            welcome.AddToClassList("welcome");
            var icon = new VisualElement();
            icon.AddToClassList("icon-tile");
            icon.AddToClassList("icon-tile--solid");
            icon.Add(new NavigationIcon("place", NavigationIcon.White));
            welcome.Add(icon);
            NavigationPanels.Text(welcome, "Indoor Navigation", "title");
            NavigationPanels.Text(welcome, "Find places and things in mapped buildings, and get guided there.", "body");
            VisualElement card = ListRows.Card(welcome);
            ListRows.Info(card, ListRows.Number("1"), "Choose your building and download its map", "Saved on the phone so later visits start faster.").AddToClassList("list-row--plain");
            ListRows.Info(card, ListRows.Number("2"), "Look around, so the app knows where you are", "Or set your position at a door or on the map.").AddToClassList("list-row--plain");
            ListRows.Info(card, ListRows.Number("3"), "Say what you need, then follow the map or AR arrows", "Hold the phone low for the map, raise it for AR.").AddToClassList("list-row--plain");
            var spacer = new VisualElement();
            spacer.AddToClassList("spacer");
            welcome.Add(spacer);
            NavigationPanels.Text(welcome, "The camera is asked for after the download and only used to find your position. Camera images stay on this phone.", "small")
                .AddToClassList("footnote");
            NavigationPanels.Action(welcome, "Get started", () =>
            {
                SetVisible(welcome, false);
                Session.LogExternal("screen", "0 Get started");
            }, true).name = "get-started";
            root.Q(className: "screen").Add(welcome);
        }

        public override void Render()
        {
            if (!ReferenceEquals(renderedVenues, Session.Venues))
            {
                renderedVenues = Session.Venues;
                Back();
                Rebuild();
            }
        }

        /// <summary>Back on V1 after a download, Cancel or Change building: the rows show what is on the phone now.</summary>
        protected override void OnShown()
        {
            Rebuild();
            if (selected != null) ShowDetails(selected);
        }

        private void Back()
        {
            selected = null;
            SetVisible(detailsView, false);
            SetVisible(searchView, true);
        }

        private void Rebuild()
        {
            list.Clear();
            VisualElement card = ListRows.Card(list);
            string filter = query.value?.Trim() ?? "";
            foreach (VenueSummary venue in Session.Venues)
            {
                if (venue.Name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0) continue;
                Button row = ListRows.Row(card, ListRows.Tile("building"), venue.Name, venue.Coverage, () => ShowDetails(venue));
                // Build 24: a building already on the phone says so, so choosing it again is not mistaken for a new download.
                var pills = new VisualElement { pickingMode = PickingMode.Ignore };
                pills.AddToClassList("venue-on-phone");
                ListRows.Copy(row).Add(pills);
                ListRows.Pill(pills, StatusText(venue.Status), PillClass(venue.Status));
                VenueOnPhone onPhone = Session.OnPhone(venue);
                if (onPhone != VenueOnPhone.NotOnPhone) ListRows.Pill(pills, onPhone == VenueOnPhone.UpToDate ? "On this phone" : "Update available");
            }

            // V1b: nothing matches. The list, its heading and the footnote give way to the explanation.
            bool none = card.childCount == 0;
            SetVisible(empty, none);
            SetVisible(list, !none);
            SetVisible(supportedLabel, !none);
            SetVisible(notListed, !none);
        }

        private void ShowDetails(VenueSummary venue)
        {
            DismissKeyboard(Root);
            selected = venue;
            venueName.text = venue.Name;
            venueStatus.text = StatusText(venue.Status);
            venueStatus.EnableInClassList("pill--ok", venue.Status == VenueStatus.Available);
            venueStatus.EnableInClassList("pill--warning", venue.Status == VenueStatus.NotAvailable);
            coverage.text = venue.Coverage;
            downloadCard.Clear();
            ListRows.Info(downloadCard, null, "Size", null, ListRows.Value(venue.DownloadBytes > 0 ? Wording.Size(venue.DownloadBytes) : "Included with the app"))
                .AddToClassList("list-row--plain");
            if (!string.IsNullOrEmpty(venue.LatestVersion))
                ListRows.Info(downloadCard, null, "Version", null, ListRows.Value(venue.LatestVersion)).AddToClassList("list-row--plain");

            // Build 24: what is on the phone decides the button. Nothing is downloaded twice: an up-to-date
            // building only gets a quick update check on V3, then opens.
            VenueOnPhone onPhone = Session.OnPhone(venue);
            string installed = Session.InstalledVersion(venue.Id);
            if (installed != null)
                ListRows.Info(downloadCard, null, "On this phone", null, ListRows.Value(installed)).AddToClassList("list-row--plain");
            downloadButton.text = onPhone == VenueOnPhone.UpToDate ? "Continue"
                : onPhone == VenueOnPhone.UpdateAvailable ? "Update and continue"
                : "Download and continue";
            wifiNote.text = onPhone == VenueOnPhone.UpToDate
                ? "Already on this phone. The app checks for an update, then opens it."
                : "Use Wi-Fi if you can. The map stays on this phone, so later visits start faster.";
            downloadButton.SetEnabled(venue.Status == VenueStatus.Available);
            SetVisible(searchView, false);
            SetVisible(detailsView, true);
        }

        private static string PillClass(VenueStatus status) =>
            status == VenueStatus.Available ? "pill--ok" : status == VenueStatus.ComingSoon ? null : "pill--warning";

        private static string StatusText(VenueStatus status) =>
            status == VenueStatus.Available ? "Available" : status == VenueStatus.ComingSoon ? "Coming soon" : "Not available now";
    }
}
