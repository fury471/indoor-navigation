using System.Collections.Generic;
using System.Linq;
using IndoorNavigation.Core.Session;
using IndoorNavigation.Core.Venue;
using UnityEngine;
using UnityEngine.UIElements;

namespace IndoorNavigation.UI.Screens
{
    /// <summary>
    /// 2 and 2b: described needs, common places and catalogue-backed names while typing.
    /// - 2 (idle discovery): building chip, prompt, common-place chips, one-tap described-need examples,
    ///   and Browse places / Choose on map at the bottom.
    /// - 2b (typing, blueprint p. 4): collapses the top header so the search bar and Cancel sit cleanly
    ///   above the keyboard, hides the bottom footer so there are never two competing Search buttons,
    ///   lists instant-route place matches first, and offers one clear on-device smart-search card.
    /// </summary>
    public sealed class AskPresenter : ScreenPresenter
    {
        private const int MaxQuotedLength = 42;

        private readonly VisualElement askHeader;
        private readonly Label building;
        private readonly TextField request;
        private readonly VisualElement discovery;
        private readonly VisualElement typingSection;
        private readonly VisualElement typedPlaces;
        private readonly VisualElement smartSection;
        private readonly Label smartLabel;
        private readonly VisualElement smartCard;
        private readonly VisualElement smartIconTile;
        private readonly NavigationIcon smartIcon;
        private readonly Label smartTitle;
        private readonly Label smartDetail;
        private readonly VisualElement common;
        private readonly VisualElement footer;
        private VenuePackage renderedVenue;
        private readonly Button clearTyping;
        private readonly Button cancelTyping;
        private string lastSessionRequest;
        private bool fieldFocused;

        public AskPresenter(VisualElement root, AppSession session) : base(root, session)
        {
            askHeader = Find<VisualElement>("ask-header");
            building = Find<Label>("building");
            request = Find<TextField>("request");
            SearchField.Decorate(request, "Describe a need or name a place");
            discovery = Find<VisualElement>("discovery");
            typingSection = Find<VisualElement>("typing");
            typedPlaces = Find<VisualElement>("typed-places");
            smartSection = Find<VisualElement>("smart-section");
            smartLabel = Find<Label>("smart-label");
            smartCard = Find<VisualElement>("smart-search");
            common = Find<VisualElement>("common");
            footer = Find<VisualElement>("ask-footer");

            Find<Button>("change").clicked += () =>
            {
                DismissKeyboard(Root);
                RunAsync(Session.ChangeBuildingAsync());
            };

            Button browse = Find<Button>("browse");
            browse.clicked += () =>
            {
                DismissKeyboard(Root);
                Session.BrowsePlaces();
            };

            // 6 · Choose a place on the map (build 23): two equal buttons aligned flush with full-width controls.
            var row = new VisualElement();
            row.AddToClassList("row");
            row.AddToClassList("button-row");
            browse.parent.Insert(browse.parent.IndexOf(browse), row);
            row.Add(browse);
            browse.AddToClassList("half-button");
            var onMap = new Button(() =>
            {
                DismissKeyboard(Root);
                Session.ChoosePlaceOnMap();
            }) { text = "Choose on map" };
            onMap.AddToClassList("button");
            onMap.AddToClassList("half-button");
            row.Add(onMap);

            // Examples of described needs: a tap runs smart search directly, matching the row's chevron.
            VisualElement examples = Find<VisualElement>("examples");
            foreach (string example in new[] { "I need a document printed now", "I need to charge my phone", "Where can I get lunch?" })
            {
                string text = example;
                ListRows.Row(examples, ListRows.Tile("sparkle"), text, null, () => SubmitText(text))
                    .AddToClassList("list-row--plain");
            }

            // 2b: inline clear button inside the input + Cancel beside it while active.
            var fieldRow = new VisualElement();
            fieldRow.AddToClassList("row");
            fieldRow.AddToClassList("request-row");
            request.parent.Insert(request.parent.IndexOf(request), fieldRow);
            fieldRow.Add(request);
            request.AddToClassList("request-row-field");

            clearTyping = new Button(() =>
            {
                request.value = "";
                request.Focus();
            }) { name = "clear-typing", tooltip = "Clear text" };
            clearTyping.AddToClassList("field-clear");
            clearTyping.Add(new NavigationIcon("close", NavigationIcon.Muted));
            request.Add(clearTyping);

            cancelTyping = new Button(() =>
            {
                fieldFocused = false;
                request.value = "";
                DismissKeyboard(Root);
                UpdateTyping();
            }) { name = "cancel-typing", text = "Cancel" };
            cancelTyping.AddToClassList("text-button");
            fieldRow.Add(cancelTyping);

            // Single smart-search action card: adapts its copy depending on whether place names also matched.
            smartIconTile = new VisualElement { pickingMode = PickingMode.Ignore };
            smartIconTile.AddToClassList("icon-tile");
            smartIcon = new NavigationIcon("sparkle", NavigationIcon.White);
            smartIconTile.Add(smartIcon);
            Button smartRow = ListRows.Row(
                smartCard,
                smartIconTile,
                "Search with smart search",
                "On-device smart search · checks the building's records",
                () => SubmitText(request.value));
            smartTitle = smartRow.Q<Label>(className: "list-title");
            smartDetail = smartRow.Q<Label>(className: "small");

            request.RegisterCallback<FocusInEvent>(_ =>
            {
                fieldFocused = true;
                UpdateTyping();
            });
            request.RegisterCallback<FocusOutEvent>(_ =>
            {
                fieldFocused = false;
                UpdateTyping();
            });
            request.RegisterValueChangedCallback(_ => UpdateTyping());
            request.RegisterCallback<KeyDownEvent>(e =>
            {
                if ((e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) && !string.IsNullOrWhiteSpace(request.value))
                {
                    SubmitText(request.value);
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
                var chip = new Button(() =>
                {
                    DismissKeyboard(Root);
                    Session.BrowsePlaces(chipTerm);
                }) { text = chipTerm };
                chip.AddToClassList("common-chip");
                common.Add(chip);
            }
            UpdateTyping();
        }

        protected override void OnShown()
        {
            fieldFocused = false;
            UpdateTyping();
        }

        private void SubmitText(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return;
            fieldFocused = false;
            DismissKeyboard(Root);
            RunAsync(Session.AskAsync(raw));
        }

        private void UpdateTyping()
        {
            string trimmed = request.value?.Trim() ?? "";
            bool hasText = trimmed.Length > 0;
            bool compactMode = hasText || fieldFocused;

            request.EnableInClassList("text-field--has-clear", hasText);
            SetVisible(clearTyping, hasText);
            SetVisible(askHeader, !compactMode);
            SetVisible(cancelTyping, compactMode);
            SetVisible(footer, !compactMode);
            SetVisible(discovery, !hasText);

            typedPlaces.Clear();
            if (!hasText)
            {
                SetVisible(typingSection, false);
                SetVisible(smartSection, false);
                return;
            }

            IReadOnlyList<Place> matches = Session.NamedPlaces(trimmed);
            bool hasPlaces = matches.Count > 0;
            SetVisible(typingSection, hasPlaces);
            foreach (Place place in matches)
            {
                string placeId = place.Id;
                Button row = ListRows.Row(
                    typedPlaces,
                    ListRows.Tile(Wording.IconOfPlace(place)),
                    place.Name,
                    Wording.Where(Session.Venue, place) + " · Route preview",
                    () =>
                    {
                        fieldFocused = false;
                        DismissKeyboard(Root);
                        Session.PickNamedPlace(placeId);
                    });
                Label title = row.Q<Label>(className: "list-title");
                if (title != null) title.text = Highlight(place.Name, trimmed);
            }

            SetVisible(smartSection, true);
            SetVisible(smartLabel, hasPlaces);
            smartCard.EnableInClassList("smart-search-card--primary", !hasPlaces);
            smartIconTile.EnableInClassList("icon-tile--solid", !hasPlaces);
            smartIcon.Colour = hasPlaces ? NavigationIcon.Accent : NavigationIcon.White;

            string quoted = Quote(trimmed);
            if (hasPlaces)
            {
                smartTitle.text = "Find matches for “" + quoted + "”";
                smartDetail.text = "On-device smart search · checks what each place offers";
            }
            else
            {
                smartTitle.text = "Search for “" + quoted + "”";
                smartDetail.text = "On-device smart search · checks the building's records";
            }
        }

        private static string Quote(string text) =>
            text.Length <= MaxQuotedLength ? text : text.Substring(0, MaxQuotedLength - 1).TrimEnd() + "…";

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
                : Session.Venue.Places.Where(p => !string.IsNullOrWhiteSpace(p.Type)
                        && !string.Equals(p.Type.Trim(), Core.Search.SearchPrompt.GenericType, System.StringComparison.OrdinalIgnoreCase)
                        && Session.Venue.ApproachNodeOf(p) != null)
                    .GroupBy(p => p.Type.Trim().ToLowerInvariant())
                    .OrderByDescending(g => g.Count()).ThenBy(g => g.Key)
                    .Take(max).Select(g => Wording.TypeLabel(g.Key));
    }
}
