using IndoorNavigation.Core.Session;
using IndoorNavigation.Core.Venue;
using UnityEngine;
using UnityEngine.UIElements;

namespace IndoorNavigation.UI.Screens
{
    /// <summary>2 and 2b: described needs, common places and catalogue-backed names while typing.</summary>
    public sealed class AskPresenter : ScreenPresenter
    {
        private readonly Label building;
        private readonly TextField request;
        private readonly Button search;
        private readonly VisualElement discovery;
        private readonly VisualElement typingSection;
        private readonly VisualElement typedPlaces;
        private readonly VisualElement common;
        private VenuePackage renderedVenue;
        private string lastSessionRequest;

        public AskPresenter(VisualElement root, AppSession session) : base(root, session)
        {
            building = Find<Label>("building");
            request = Find<TextField>("request");
            SearchField.Decorate(request, "A place, or what you need");
            search = Find<Button>("search");
            discovery = Find<VisualElement>("discovery");
            typingSection = Find<VisualElement>("typing");
            typedPlaces = Find<VisualElement>("typed-places");
            common = Find<VisualElement>("common");
            Find<Button>("change").clicked += () => RunAsync(Session.ChangeBuildingAsync());
            search.clicked += () => RunAsync(Session.AskAsync(request.value));
            Button browse = Find<Button>("browse");
            browse.clicked += () => Session.BrowsePlaces();
            // 6 · Choose a place on the map (build 23).
            // The two ways to browse share one row, so the footer stays two rows tall on short phones.
            var row = new VisualElement();
            row.AddToClassList("row");
            browse.parent.Insert(browse.parent.IndexOf(browse), row);
            row.Add(browse);
            browse.AddToClassList("half-button");
            var onMap = new Button(Session.ChoosePlaceOnMap) { text = "Choose on map" };
            onMap.AddToClassList("button");
            onMap.AddToClassList("half-button");
            row.Add(onMap);
            // Examples of described needs: a tap fills the field, so the visitor can edit before searching.
            VisualElement examples = Find<VisualElement>("examples");
            foreach (string example in new[] { "Where can I print?", "I need to charge my phone", "Where is the nearest toilet?" })
            {
                string text = example;
                ListRows.Row(examples, null, text, null, () => { request.value = text; request.Focus(); }).AddToClassList("list-row--plain");
            }
            request.RegisterValueChangedCallback(_ => UpdateTyping());
            request.RegisterCallback<KeyDownEvent>(e =>
            {
                if ((e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) && !string.IsNullOrWhiteSpace(request.value))
                {
                    RunAsync(Session.AskAsync(request.value));
                    e.StopPropagation();
                }
            });
            UpdateTyping();
        }

        public override void Render()
        {
            building.text = Session.Venue == null ? "" : Session.Venue.Name + " · " + Wording.Floor(Session.UserFloor);
            if (lastSessionRequest != Session.RequestText)
            {
                lastSessionRequest = Session.RequestText;
                request.SetValueWithoutNotify(Session.RequestText ?? "");
                UpdateTyping();
            }
            if (renderedVenue == Session.Venue) return;
            renderedVenue = Session.Venue;
            common.Clear();
            foreach (string term in new[] { "Toilet", "Printer", "Charger", "Kitchen", "Exit" })
            {
                string chipTerm = term;
                var chip = new Button(() => Session.BrowsePlaces(chipTerm)) { text = chipTerm };
                chip.AddToClassList("common-chip");
                common.Add(chip);
            }
            UpdateTyping();
        }

        private void UpdateTyping()
        {
            bool typing = !string.IsNullOrWhiteSpace(request.value);
            search.SetEnabled(typing);
            SetVisible(discovery, !typing);
            typedPlaces.Clear();
            var matches = Session.NamedPlaces(request.value);
            SetVisible(typingSection, matches.Count > 0);
            foreach (Place place in matches)
            {
                string placeId = place.Id;
                ListRows.Row(typedPlaces, ListRows.Tile("place"), place.Name, Wording.Where(Session.Venue, place), () => Session.PickNamedPlace(placeId));
            }
        }
    }
}
