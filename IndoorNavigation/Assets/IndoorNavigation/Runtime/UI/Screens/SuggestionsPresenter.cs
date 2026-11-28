using IndoorNavigation.Core.Ports;
using IndoorNavigation.Core.Session;
using IndoorNavigation.Core.Venue;
using UnityEngine.UIElements;

namespace IndoorNavigation.UI.Screens
{
    /// <summary>4 · Suggestions with reasons, and 4b · No matching place.</summary>
    public sealed class SuggestionsPresenter : ScreenPresenter
    {
        private readonly Label request;
        private readonly ScrollView list;
        private readonly VisualElement noMatch;
        private readonly VisualElement noMatchSpacer;
        private readonly Label noMatchText;
        private readonly Label footnote;
        private readonly Button browseButton;
        private readonly Button refineButton;
        private readonly Button editButton;
        private readonly Button showOnMap;
        private readonly Button browseMap;
        private readonly VisualElement browseRow;
        private readonly ReportSheet report;
        private readonly PlaceMap placeMap;
        private SearchAnswer renderedAnswer;
        private bool renderedBrowsed;

        public SuggestionsPresenter(VisualElement root, AppSession session) : base(root, session)
        {
            request = Find<Label>("request");
            list = Find<ScrollView>("list");
            noMatch = Find<VisualElement>("no-match");
            noMatchSpacer = Find<VisualElement>("no-match-spacer");
            noMatchText = Find<Label>("no-match-text");
            footnote = Find<Label>("footnote");
            refineButton = Find<Button>("refine");
            browseButton = Find<Button>("browse");
            editButton = Find<Button>("edit");
            refineButton.clicked += () => RunAsync(Session.RefineAsync());
            editButton.clicked += Session.EditSearch;
            browseButton.clicked += () => Session.BrowsePlaces();

            // 4d · Show on map, and 4b · Browse the map (6): compact 2-row footer so cards fit short screens.
            VisualElement parent = editButton.parent;
            showOnMap = new Button(Session.ShowPlacesOnMap) { name = "show-on-map", text = "Show on map" };
            showOnMap.AddToClassList("button");
            parent.Insert(parent.IndexOf(browseButton), showOnMap);

            var editRow = new VisualElement();
            editRow.AddToClassList("row");
            parent.Insert(parent.IndexOf(browseButton), editRow);
            refineButton.AddToClassList("half-button");
            editButton.AddToClassList("half-button");
            editRow.Add(refineButton);
            editRow.Add(editButton);

            browseRow = new VisualElement();
            browseRow.AddToClassList("row");
            parent.Insert(parent.IndexOf(browseButton), browseRow);
            browseButton.AddToClassList("half-button");
            browseMap = new Button(Session.ChoosePlaceOnMap) { name = "browse-map", text = "Browse the map" };
            browseMap.AddToClassList("button");
            browseMap.AddToClassList("half-button");
            browseRow.Add(browseButton);
            browseRow.Add(browseMap);

            report = new ReportSheet(root, session);
            placeMap = new PlaceMap(root, session, report);
        }

        public override void Render()
        {
            request.text = Session.RequestText ?? "";
            var suggestions = Session.Suggestions;
            bool none = suggestions.Count == 0;
            SetVisible(list, !none);
            SetVisible(footnote, !none);
            SetVisible(noMatch, none);
            SetVisible(noMatchSpacer, none);
            SetVisible(showOnMap, !none);
            SetVisible(refineButton, !none && !Session.BrowsedCatalogue);
            SetVisible(browseRow, none);
            editButton.EnableInClassList("button--primary", none);
            placeMap.Render();
            noMatchText.text = Session.Answer?.Text ?? "";
            if (renderedAnswer == Session.Answer && renderedBrowsed == Session.BrowsedCatalogue)
            {
                return;
            }

            renderedAnswer = Session.Answer;
            renderedBrowsed = Session.BrowsedCatalogue;
            list.Clear();
            bool markBest = !Session.BrowsedCatalogue && suggestions.Count > 1;
            for (int i = 0; i < suggestions.Count; i++)
            {
                Suggestion suggestion = suggestions[i];
                list.Add(Card(Session.Venue.FindPlace(suggestion.PlaceId), suggestion.Reason, markBest && i == 0));
            }
        }

        private VisualElement Card(Place place, string reason, bool bestMatch)
        {
            var card = new Button(() => Session.PickPlace(place.Id));
            card.AddToClassList("catalogue-card");
            card.style.height = StyleKeyword.Auto;
            card.style.alignItems = Align.FlexStart;

            if (bestMatch)
            {
                ListRows.Pill(card, "Best match", "pill--ok");
            }

            var name = new Label(place.Name);
            name.AddToClassList("strong");
            var where = new Label(Wording.Where(Session.Venue, place));
            where.AddToClassList("small");
            var why = new Label(reason);
            why.AddToClassList("body");

            card.Add(name);
            card.Add(where);
            card.Add(why);
            if (place.LastChecked != null)
            {
                var checkedOn = new Label("Record checked " + place.LastChecked);
                checkedOn.AddToClassList("small");
                card.Add(checkedOn);
            }

            return card;
        }
    }
}
