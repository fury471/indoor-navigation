using System.Collections.Generic;
using System.Linq;
using IndoorNavigation.Core.Session;
using IndoorNavigation.Core.Venue;
using UnityEngine;
using UnityEngine.UIElements;

namespace IndoorNavigation.UI.Screens
{
    /// <summary>
    /// 2 and 2b: described needs, common places and catalogue-backed names while typing. Build 26, as
    /// the blueprint (p. 4): the common places come from this building's catalogue (its most common
    /// kinds of place), the examples are described needs, and while typing the matching names show with
    /// the typed letters in the accent colour, with "Describe what you need instead" below them and
    /// Cancel beside the field.
    /// </summary>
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
        private readonly Button cancelTyping;
        private readonly VisualElement describeInstead;
        private string lastSessionRequest;

        public AskPresenter(VisualElement root, AppSession session) : base(root, session)
        {
            building = Find<Label>("building");
            request = Find<TextField>("request");
            SearchField.Decorate(request, "I need to charge my phone");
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
            foreach (string example in new[] { "I need a document printed now", "I need to charge my phone", "Where can I get lunch?" })
            {
                string text = example;
                ListRows.Row(examples, null, text, null, () => { request.value = text; request.Focus(); }).AddToClassList("list-row--plain");
            }
            // 2b: Cancel beside the field while typing; it clears the words and closes the keyboard.
            var fieldRow = new VisualElement();
            fieldRow.AddToClassList("row");
            fieldRow.AddToClassList("request-row");
            request.parent.Insert(request.parent.IndexOf(request), fieldRow);
            fieldRow.Add(request);
            request.AddToClassList("request-row-field");
            cancelTyping = new Button(() =>
            {
                request.value = "";
                request.Blur();
            }) { name = "cancel-typing", text = "Cancel" };
            cancelTyping.AddToClassList("text-button");
            fieldRow.Add(cancelTyping);
            describeInstead = new VisualElement { name = "describe-instead" };
            describeInstead.AddToClassList("list-card");
            typingSection.parent.Insert(typingSection.parent.IndexOf(typingSection) + 1, describeInstead);
            ListRows.Row(describeInstead, ListRows.Tile("list"), "Describe what you need instead", null,
                () => RunAsync(Session.AskAsync(request.value))).AddToClassList("list-row--first");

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
            foreach (string term in CommonTypes(5))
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
            SetVisible(cancelTyping, typing);
            SetVisible(describeInstead, typing);
            typedPlaces.Clear();
            var matches = Session.NamedPlaces(request.value);
            SetVisible(typingSection, matches.Count > 0);
            foreach (Place place in matches)
            {
                string placeId = place.Id;
                Button row = ListRows.Row(typedPlaces, ListRows.Tile(Wording.IconOfPlace(place)), place.Name, Wording.Where(Session.Venue, place), () => Session.PickNamedPlace(placeId));
                Label title = row.Q<Label>(className: "list-title");
                if (title != null) title.text = Highlight(place.Name, request.value.Trim());
            }
        }

        /// <summary>The typed letters in the accent colour and bold, as the blueprint's autocomplete row shows them.</summary>
        private static string Highlight(string name, string typed)
        {
            int at = string.IsNullOrEmpty(typed) ? -1 : name.IndexOf(typed, System.StringComparison.OrdinalIgnoreCase);
            if (at < 0) return name;
            return name.Substring(0, at) + "<color=#0F766E><b>" + name.Substring(at, typed.Length) + "</b></color>" + name.Substring(at + typed.Length);
        }

        /// <summary>This building's most common kinds of place, as chip words, so every chip finds something here.</summary>
        private IEnumerable<string> CommonTypes(int max) =>
            Session.Venue == null
                ? Enumerable.Empty<string>()
                : Session.Venue.Places.Where(p => !string.IsNullOrWhiteSpace(p.Type))
                    .GroupBy(p => p.Type.Trim().ToLowerInvariant())
                    .OrderByDescending(g => g.Count()).ThenBy(g => g.Key)
                    .Take(max).Select(g => Wording.TypeLabel(g.Key));
    }
}
