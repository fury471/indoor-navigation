using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using IndoorNavigation.Core.Ports;
using IndoorNavigation.Core.Session;
using IndoorNavigation.Core.Venue;
using UnityEngine.UIElements;

namespace IndoorNavigation.UI.Screens
{
    /// <summary>
    /// 4 · Suggestions with reasons and 4b · No matching place (blueprint p. 5 and the glossary, build 26):
    /// - the request on top; a tap edits it (back to 2 with the words);
    /// - the keyword banner when keyword search answered because the model could not ("Smart search is
    ///   unavailable. Showing keyword matches.");
    /// - "Looking for" with the need chip: how the app understood the request; × widens the search;
    /// - one card per place: its icon, "Best match" on the first, the room, floor and walking time, the
    ///   recorded facts behind the match (ticks) and when the record was checked; a tap previews (5);
    /// - "Not what you meant? Refine search", the footnote that suggestions come only from the records,
    ///   and Show on map (4d);
    /// - 4b: what the building's records do not list, other searches to try, Edit search and Browse.
    /// Browsing the catalogue (2's Browse places) uses the same list without the need and Refine.
    /// </summary>
    public sealed class SuggestionsPresenter : ScreenPresenter
    {
        private readonly Label request;
        private readonly VisualElement banner;
        private readonly VisualElement needRow;
        private readonly Label needText;
        private readonly Label count;
        private readonly ScrollView list;
        private readonly VisualElement noMatch;
        private readonly Label noMatchText;
        private readonly Label tryLabel;
        private readonly VisualElement tryChips;
        private readonly VisualElement refineRow;
        private readonly Label footnote;
        private readonly Button showOnMap;
        private readonly Label showOnMapText;
        private readonly Button editButton;
        private readonly VisualElement browseRow;
        private readonly PlaceMap placeMap;
        private SearchAnswer renderedAnswer;
        private bool renderedBrowsed;

        public SuggestionsPresenter(VisualElement root, AppSession session) : base(root, session)
        {
            request = Find<Label>("request");
            banner = Find<VisualElement>("banner");
            needRow = Find<VisualElement>("need-row");
            needText = Find<Label>("need-text");
            count = Find<Label>("count");
            list = Find<ScrollView>("list");
            noMatch = Find<VisualElement>("no-match");
            noMatchText = Find<Label>("no-match-text");
            tryLabel = Find<Label>("try-label");
            tryChips = Find<VisualElement>("try");
            refineRow = Find<VisualElement>("refine-row");
            footnote = Find<Label>("footnote");
            showOnMap = Find<Button>("show-on-map");
            showOnMapText = Find<Label>("show-on-map-text");
            editButton = Find<Button>("edit");
            browseRow = Find<VisualElement>("browse-row");

            Button back = Find<Button>("back");
            back.Add(new NavigationIcon("back", NavigationIcon.Ink));
            back.clicked += Session.EditSearch;
            Find<Button>("request-field").clicked += Session.EditSearch;
            Find<VisualElement>("request-icon").Add(new NavigationIcon("search", NavigationIcon.Muted));
            Find<VisualElement>("banner-icon").Add(new NavigationIcon("info", NavigationIcon.Warning));
            Find<VisualElement>("need-close").Add(new NavigationIcon("close", NavigationIcon.Accent));
            Find<Button>("need").clicked += () => RunAsync(Session.RemoveNeedAsync());
            Find<VisualElement>("no-match-icon").Add(new NavigationIcon("search-x", NavigationIcon.Ink));
            Find<VisualElement>("map-icon").Add(new NavigationIcon("map", NavigationIcon.Ink));
            Find<Button>("refine").clicked += () => RunAsync(Session.RefineAsync());
            showOnMap.clicked += Session.ShowPlacesOnMap;
            editButton.clicked += Session.EditSearch;
            Find<Button>("browse").clicked += () => Session.BrowsePlaces();
            Find<Button>("browse-map").clicked += Session.ChoosePlaceOnMap;

            var report = new ReportSheet(root, session);
            placeMap = new PlaceMap(root, session, report);
        }

        public override void Render()
        {
            bool browsing = Session.BrowsedCatalogue;
            request.text = browsing && string.IsNullOrWhiteSpace(Session.RequestText) ? "Places in this building" : Session.RequestText ?? "";
            IReadOnlyList<Suggestion> suggestions = Session.Suggestions;
            bool none = suggestions.Count == 0;
            SearchAnswer answer = Session.Answer;

            SetVisible(banner, answer != null && answer.ViaKeywords && !browsing);
            if (answer != null && answer.ViaKeywords)
            {
                Label bannerText = banner.Q<Label>(className: "banner-text");
                if (bannerText != null) bannerText.text = Wording.KeywordBanner(answer.FallbackReason);
            }
            bool showNeed = !none && !browsing && answer?.Need != null && !Session.Searching;
            SetVisible(needRow, showNeed);
            needText.text = answer?.Need ?? "";
            SetVisible(count, !none);
            count.text = Session.Searching ? "Looking wider…"
                : suggestions.Count == 1 ? (browsing ? "1 place" : "1 place matches")
                : suggestions.Count.ToString(CultureInfo.InvariantCulture) + (browsing ? " places" : " places match");
            SetVisible(list, !none);
            SetVisible(noMatch, none);
            SetVisible(refineRow, !none && !browsing);
            SetVisible(footnote, !none);
            SetVisible(showOnMap, !none);
            showOnMapText.text = suggestions.Count == 2 ? "Show both on map"
                : suggestions.Count > 2 ? "Show all " + suggestions.Count.ToString(CultureInfo.InvariantCulture) + " on map" : "Show on map";
            SetVisible(editButton, none);
            SetVisible(browseRow, none);
            placeMap.Render();

            if (renderedAnswer == answer && renderedBrowsed == browsing) return;
            renderedAnswer = answer;
            renderedBrowsed = browsing;
            if (none) RenderNoMatch(answer);
            else RenderCards(suggestions, browsing);
        }

        private void RenderCards(IReadOnlyList<Suggestion> suggestions, bool browsing)
        {
            list.Clear();
            bool markBest = !browsing && !Session.Widened && suggestions.Count > 1;
            for (int i = 0; i < suggestions.Count; i++)
            {
                Place place = Session.Venue.FindPlace(suggestions[i].PlaceId);
                list.Add(Card(place, suggestions[i], markBest && i == 0));
            }
        }

        private void RenderNoMatch(SearchAnswer answer)
        {
            noMatchText.text = answer?.Text ?? "This building's records don't list anything like that. Try other words, or browse the map.";
            tryChips.Clear();
            IEnumerable<string> tries = answer != null && answer.TryInstead.Count > 0 ? answer.TryInstead : CommonTypes(2);
            foreach (string term in tries)
            {
                string t = term;
                var chip = new Button(() =>
                {
                    Session.EditSearch();
                    RunAsync(Session.AskAsync(t));
                }) { text = t };
                chip.AddToClassList("common-chip");
                tryChips.Add(chip);
            }

            SetVisible(tryLabel, tryChips.childCount > 0);
        }

        /// <summary>The most common kinds of place in this building, as chip words ("Toilet", "Printer").</summary>
        private IEnumerable<string> CommonTypes(int max) =>
            Session.Venue == null
                ? Enumerable.Empty<string>()
                : Session.Venue.Places.Where(p => !string.IsNullOrWhiteSpace(p.Type)
                        && !string.Equals(p.Type.Trim(), Core.Search.SearchPrompt.GenericType, System.StringComparison.OrdinalIgnoreCase)
                        && Session.Venue.ApproachNodeOf(p) != null)
                    .GroupBy(p => p.Type.Trim().ToLowerInvariant())
                    .OrderByDescending(g => g.Count()).ThenBy(g => g.Key)
                    .Take(max).Select(g => Wording.TypeLabel(g.Key));

        private VisualElement Card(Place place, Suggestion suggestion, bool bestMatch)
        {
            var card = new Button(() => Session.PickPlace(place.Id));
            card.AddToClassList("catalogue-card");
            card.AddToClassList("suggestion-card");

            var head = new VisualElement { pickingMode = PickingMode.Ignore };
            head.AddToClassList("row");
            head.AddToClassList("suggestion-head");
            head.Add(ListRows.Tile(Wording.IconOfPlace(place)));
            var copy = new VisualElement { pickingMode = PickingMode.Ignore };
            copy.AddToClassList("suggestion-copy");
            if (bestMatch) ListRows.Pill(copy, "Best match", "pill--ok");
            var name = new Label(place.Name) { pickingMode = PickingMode.Ignore };
            name.AddToClassList("strong");
            copy.Add(name);
            string where = Wording.Where(Session.Venue, place);
            double? metres = Session.WalkingMetresTo(place);
            if (metres.HasValue) where += " · " + Wording.Minutes(metres.Value);
            var whereLabel = new Label(where) { pickingMode = PickingMode.Ignore };
            whereLabel.AddToClassList("small");
            copy.Add(whereLabel);
            head.Add(copy);
            card.Add(head);

            IReadOnlyList<string> facts = suggestion.Facts.Count > 0 ? suggestion.Facts
                : string.IsNullOrWhiteSpace(suggestion.Reason) ? new string[0] : new[] { suggestion.Reason };
            if (facts.Count > 0 || place.LastChecked != null)
            {
                var rule = new VisualElement { pickingMode = PickingMode.Ignore };
                rule.AddToClassList("suggestion-rule");
                card.Add(rule);
            }

            foreach (string fact in facts) card.Add(Line("check", NavigationIcon.Accent, fact, "suggestion-fact"));
            if (place.LastChecked != null) card.Add(Line("clock", NavigationIcon.Muted, Wording.Checked(place.LastChecked), "suggestion-checked"));
            return card;
        }

        private static VisualElement Line(string icon, UnityEngine.Color32 colour, string text, string className)
        {
            var row = new VisualElement { pickingMode = PickingMode.Ignore };
            row.AddToClassList("row");
            row.AddToClassList("suggestion-line");
            var mark = new NavigationIcon(icon, colour) { pickingMode = PickingMode.Ignore };
            mark.AddToClassList("suggestion-line-icon");
            row.Add(mark);
            var label = new Label(text) { pickingMode = PickingMode.Ignore };
            label.AddToClassList(className);
            row.Add(label);
            return row;
        }
    }
}
