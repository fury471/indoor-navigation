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
        private readonly Label noMatchText;
        private readonly Button browseButton;
        private readonly Button refineButton;
        private SearchAnswer renderedAnswer;

        public SuggestionsPresenter(VisualElement root, AppSession session) : base(root, session)
        {
            request = Find<Label>("request");
            list = Find<ScrollView>("list");
            noMatch = Find<VisualElement>("no-match");
            noMatchText = Find<Label>("no-match-text");
            refineButton = Find<Button>("refine");
            browseButton = Find<Button>("browse");
            refineButton.clicked += () => RunAsync(Session.RefineAsync());
            Find<Button>("edit").clicked += Session.EditSearch;
            browseButton.clicked += () => Session.BrowsePlaces();
            // 4d · Show on map, and 4b · Browse the map (6): the same places as pins (build 23).
            showOnMap = new Button(Session.ShowPlacesOnMap) { text = "Show on map" };
            showOnMap.AddToClassList("button");
            refineButton.parent.Insert(refineButton.parent.IndexOf(refineButton), showOnMap);
            browseMap = new Button(Session.ChoosePlaceOnMap) { text = "Browse the map" };
            browseMap.AddToClassList("button");
            browseButton.parent.Insert(browseButton.parent.IndexOf(browseButton) + 1, browseMap);
            report = new ReportSheet(root, session);
            placeMap = new PlaceMap(root, session, report);
        }

        private readonly Button showOnMap;
        private readonly Button browseMap;
        private readonly ReportSheet report;
        private readonly PlaceMap placeMap;

        public override void Render()
        {
            request.text = Session.RequestText ?? "";
            var suggestions = Session.Suggestions;
            bool none = suggestions.Count == 0;
            SetVisible(noMatch, none);
            SetVisible(browseButton, none);
            SetVisible(refineButton, !none);
            SetVisible(showOnMap, !none);
            SetVisible(browseMap, none);
            placeMap.Render();
            noMatchText.text = Session.Answer?.Text ?? "";
            if (renderedAnswer == Session.Answer)
            {
                return;
            }

            renderedAnswer = Session.Answer;
            list.Clear();
            foreach (Suggestion suggestion in suggestions)
            {
                list.Add(Card(Session.Venue.FindPlace(suggestion.PlaceId), suggestion.Reason));
            }
        }

        private VisualElement Card(Place place, string reason)
        {
            var card = new Button(() => Session.PickPlace(place.Id));
            card.AddToClassList("catalogue-card");
            card.style.height = StyleKeyword.Auto;
            card.style.alignItems = Align.FlexStart;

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
