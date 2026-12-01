using System;
using System.Collections.Generic;
using IndoorNavigation.Core.Routing;
using IndoorNavigation.Core.Ports;
using IndoorNavigation.Core.Session;
using IndoorNavigation.Core.Venue;
using UnityEngine;
using UnityEngine.UIElements;

namespace IndoorNavigation.UI
{
    /// <summary>Small vector controls, using the same line weight at every device resolution.</summary>
    public sealed class NavigationIcon : VisualElement
    {
        public static readonly Color32 Accent = new Color32(0x0F, 0x76, 0x6E, 255);
        public static readonly Color32 Muted = new Color32(0x5B, 0x62, 0x70, 255);
        public static readonly Color32 Ink = new Color32(0x14, 0x17, 0x1F, 255);
        public static readonly Color32 Warning = new Color32(0x7A, 0x4A, 0x00, 255);
        public static readonly Color32 White = new Color32(255, 255, 255, 255);

        private string kind;
        private Color32 colour;

        /// <summary>The drawing to show; changing it repaints (the instruction card's icon follows the next step).</summary>
        public string Kind
        {
            get => kind;
            set
            {
                if (kind == value) return;
                kind = value;
                MarkDirtyRepaint();
            }
        }

        public Color32 Colour
        {
            get => colour;
            set
            {
                if (colour.r == value.r && colour.g == value.g && colour.b == value.b && colour.a == value.a) return;
                colour = value;
                MarkDirtyRepaint();
            }
        }

        public NavigationIcon(string kind) : this(kind, Accent) { }

        public NavigationIcon(string kind, Color32 colour)
        {
            this.kind = kind;
            this.colour = colour;
            pickingMode = PickingMode.Ignore;
            style.width = 24;
            style.height = 24;
            generateVisualContent += Draw;
        }

        private void Draw(MeshGenerationContext context)
        {
            var p = context.painter2D;
            p.strokeColor = colour;
            p.lineWidth = 1.8f;
            p.lineCap = LineCap.Round;
            p.lineJoin = LineJoin.Round;
            switch (kind)
            {
                case "floors":
                    Path(p, 3, 9, 12, 4, 21, 9, 12, 14, 3, 9);
                    Path(p, 3, 13, 12, 18, 21, 13);
                    break;
                case "hold":
                    Path(p, 6, 11, 18, 11, 18, 21, 6, 21, 6, 11);
                    Path(p, 8, 11, 8, 7, 10, 4, 14, 4, 16, 7, 16, 11);
                    break;
                case "map":
                    Path(p, 3, 5, 9, 3, 15, 6, 21, 4, 21, 19, 15, 21, 9, 18, 3, 20, 3, 5);
                    Path(p, 9, 3, 9, 18); Path(p, 15, 6, 15, 21);
                    break;
                case "recentre":
                    Path(p, 4, 11, 21, 3, 13, 21, 11, 13, 4, 11);
                    break;
                case "steps":
                    Path(p, 3, 19, 9, 19, 9, 13, 15, 13, 15, 7, 21, 7);
                    break;
                case "check":
                    Path(p, 4, 12, 10, 18, 21, 6);
                    break;
                // Build 26: understanding the request (2b, 3, 4, 4b).
                case "printer":
                    Path(p, 6, 9, 18, 9, 20, 11, 20, 17, 4, 17, 4, 11, 6, 9);
                    Path(p, 7, 9, 7, 3, 17, 3, 17, 9);
                    Path(p, 7, 14, 17, 14, 17, 21, 7, 21, 7, 14);
                    break;
                case "clock":
                    Circle(p, 12, 12, 8);
                    Path(p, 12, 7.5f, 12, 12, 15, 14);
                    break;
                case "send":
                    Path(p, 12, 19, 12, 5);
                    Path(p, 6, 11, 12, 5, 18, 11);
                    break;
                case "sparkle":
                    Path(p, 12, 3, 14.2f, 9.8f, 21, 12, 14.2f, 14.2f, 12, 21, 9.8f, 14.2f, 3, 12, 9.8f, 9.8f, 12, 3);
                    Path(p, 19, 3.5f, 19, 7.5f);
                    Path(p, 17, 5.5f, 21, 5.5f);
                    break;
                case "question":
                    Circle(p, 12, 12, 9);
                    Path(p, 9.5f, 9.5f, 10.2f, 7.8f, 12, 7, 13.8f, 7.8f, 14.5f, 9.5f, 13.8f, 11, 12, 12.2f, 12, 14);
                    Path(p, 12, 16.8f, 12, 17);
                    break;
                case "search-x":
                    Circle(p, 10.5f, 10.5f, 6.5f);
                    Path(p, 15.5f, 15.5f, 21, 21);
                    Path(p, 8.4f, 8.4f, 12.6f, 12.6f);
                    Path(p, 12.6f, 8.4f, 8.4f, 12.6f);
                    break;
                case "close":
                    Path(p, 6, 6, 18, 18); Path(p, 18, 6, 6, 18);
                    break;
                case "reroute": // B4's "Route updated": a circular arrow
                    Path(p, 18.1f, 15.5f, 15.5f, 18.1f, 12.0f, 19.0f, 8.5f, 18.1f, 5.9f, 15.5f, 5.0f, 12.0f, 5.9f, 8.5f, 8.5f, 5.9f, 12.0f, 5.0f, 15.5f, 5.9f);
                    Path(p, 10.9f, 6.7f, 15.5f, 5.9f, 13.9f, 1.5f);
                    break;
                case "search":
                    Circle(p, 10.5f, 10.5f, 6.5f);
                    Path(p, 15.5f, 15.5f, 21, 21);
                    break;
                case "building":
                    Path(p, 4, 21, 4, 10, 12, 4, 20, 10, 20, 21);
                    Path(p, 9, 21, 9, 14, 15, 14, 15, 21);
                    break;
                case "warning":
                    Path(p, 12, 3, 22, 20, 2, 20, 12, 3);
                    Path(p, 12, 9, 12, 14);
                    Path(p, 12, 17, 12, 17.2f);
                    break;
                case "chevron":
                    Path(p, 9, 5, 16, 12, 9, 19);
                    break;
                case "back":
                    Path(p, 15, 5, 8, 12, 15, 19);
                    break;
                // Turn arrows (build 23): the stem comes from the bottom, as the walker's way so far.
                case "right":
                    Path(p, 7, 21, 7, 10, 20, 10); Path(p, 15, 5, 20, 10, 15, 15);
                    break;
                case "left":
                    Path(p, 17, 21, 17, 10, 4, 10); Path(p, 9, 5, 4, 10, 9, 15);
                    break;
                case "slight-right":
                    Path(p, 8, 21, 8, 13, 17, 5); Path(p, 11, 5, 17, 5, 17, 11);
                    break;
                case "slight-left":
                    Path(p, 16, 21, 16, 13, 7, 5); Path(p, 13, 5, 7, 5, 7, 11);
                    break;
                case "sharp-right":
                    Path(p, 7, 21, 7, 5, 18, 16); Path(p, 18, 10, 18, 16, 12, 16);
                    break;
                case "sharp-left":
                    Path(p, 17, 21, 17, 5, 6, 16); Path(p, 6, 10, 6, 16, 12, 16);
                    break;
                case "u-turn":
                    Path(p, 16, 21, 16, 9, 15.4f, 6.2f, 13.6f, 4.6f, 12, 4, 10.4f, 4.6f, 8.6f, 6.2f, 8, 9, 8, 17);
                    Path(p, 5, 14, 8, 17, 11, 14);
                    break;
                case "door":
                    Path(p, 6, 21, 6, 3, 18, 3, 18, 21);
                    Path(p, 3, 21, 21, 21);
                    Circle(p, 15, 12, 0.9f);
                    break;
                case "stairs-up":
                    Path(p, 3, 20, 8, 20, 8, 15, 13, 15, 13, 10, 18, 10, 18, 5, 21, 5);
                    Path(p, 4, 11, 10, 5); Path(p, 6, 5, 10, 5, 10, 9);
                    break;
                case "stairs-down":
                    Path(p, 3, 20, 8, 20, 8, 15, 13, 15, 13, 10, 18, 10, 18, 5, 21, 5);
                    Path(p, 10, 5, 4, 11); Path(p, 4, 7, 4, 11, 8, 11);
                    break;
                // Build 24: V3, 0b and screen 1.
                case "camera":
                    Path(p, 3, 8, 7, 8, 9, 5, 15, 5, 17, 8, 21, 8, 21, 19, 3, 19, 3, 8);
                    Circle(p, 12, 13, 3.5f);
                    break;
                case "camera-off":
                    Path(p, 3, 8, 7, 8, 9, 5, 15, 5, 17, 8, 21, 8, 21, 19, 3, 19, 3, 8);
                    Circle(p, 12, 13, 3.5f);
                    Path(p, 3, 3, 21, 21);
                    break;
                case "info":
                    Circle(p, 12, 12, 9f);
                    Path(p, 12, 11, 12, 17);
                    Circle(p, 12, 7.6f, 0.5f);
                    break;
                case "no-signal":
                    Path(p, 3, 9, 7, 6.2f, 12, 5, 17, 6.2f, 21, 9);
                    Path(p, 6.5f, 12.5f, 9.2f, 10.8f, 12, 10.2f, 14.8f, 10.8f, 17.5f, 12.5f);
                    Circle(p, 12, 17, 1f);
                    Path(p, 4, 3, 20, 21);
                    break;
                case "pin":
                    Path(p, 12, 21, 6.5f, 14, 5, 10, 5.6f, 6.8f, 8, 4, 12, 3, 16, 4, 18.4f, 6.8f, 19, 10, 17.5f, 14, 12, 21);
                    Circle(p, 12, 10, 2.5f);
                    break;
                case "expand":
                    Path(p, 6, 9, 12, 15, 18, 9);
                    break;
                case "collapse":
                    Path(p, 6, 15, 12, 9, 18, 15);
                    break;
                case "straight":
                    Path(p, 12, 21, 12, 4);
                    Path(p, 6, 10, 12, 4, 18, 10);
                    break;
                case "list":
                    Path(p, 8, 6, 21, 6); Path(p, 8, 12, 21, 12); Path(p, 8, 18, 21, 18);
                    Path(p, 3, 6, 3.2f, 6); Path(p, 3, 12, 3.2f, 12); Path(p, 3, 18, 3.2f, 18);
                    break;
                case "wc": // two figures, as on the building's own plan and signs
                    Circle(p, 8, 5.5f, 1.6f); Path(p, 8, 9, 8, 15); Path(p, 5, 11, 11, 11); Path(p, 8, 15, 6, 20); Path(p, 8, 15, 10, 20);
                    Circle(p, 16, 5.5f, 1.6f); Path(p, 16, 9, 13, 16, 19, 16, 16, 9); Path(p, 15, 16, 15, 20); Path(p, 17, 16, 17, 20);
                    break;
                case "lift": // a car with up and down arrows
                    Path(p, 5, 3, 19, 3, 19, 21, 5, 21, 5, 3);
                    Path(p, 9, 10, 12, 6, 15, 10, 9, 10);
                    Path(p, 9, 14, 12, 18, 15, 14, 9, 14);
                    break;
                case "stairs":
                    Path(p, 3, 20, 8, 20, 8, 15, 13, 15, 13, 10, 18, 10, 18, 5, 21, 5);
                    break;
                case "food": // fork and knife
                    Path(p, 8, 3, 8, 21); Path(p, 5, 3, 5, 8, 8, 10, 11, 8, 11, 3);
                    Path(p, 16, 21, 16, 3, 19, 6, 19, 13, 16, 13);
                    break;
                case "place":
                    Circle(p, 12, 10, 3);
                    Path(p, 12, 21, 6, 13, 5, 10, 7, 5, 12, 3, 17, 5, 19, 10, 18, 13, 12, 21);
                    break;
                default:
                    Path(p, 7, 21, 7, 10, 20, 10); Path(p, 15, 5, 20, 10, 15, 15);
                    break;
            }
        }

        private static void Circle(Painter2D p, float cx, float cy, float radius)
        {
            const int steps = 24;
            p.BeginPath();
            for (int i = 0; i <= steps; i++)
            {
                float a = 2f * Mathf.PI * i / steps;
                var point = new Vector2(cx + (Mathf.Cos(a) * radius), cy + (Mathf.Sin(a) * radius));
                if (i == 0) p.MoveTo(point); else p.LineTo(point);
            }
            p.Stroke();
        }

        private static void Path(Painter2D p, params float[] xy)
        {
            p.BeginPath();
            p.MoveTo(new Vector2(xy[0], xy[1]));
            for (int i = 2; i < xy.Length; i += 2) p.LineTo(new Vector2(xy[i], xy[i + 1]));
            p.Stroke();
        }
    }

    /// <summary>
    /// Blueprint lists: one card, rows divided by hairlines, an icon tile at the left, a title with a
    /// detail line, and a chevron (or a value) at the right edge.
    /// </summary>
    public static class ListRows
    {
        public static VisualElement Card(VisualElement parent)
        {
            var card = new VisualElement();
            card.AddToClassList("list-card");
            parent.Add(card);
            return card;
        }

        public static VisualElement Tile(string icon)
        {
            var tile = new VisualElement { pickingMode = PickingMode.Ignore };
            tile.AddToClassList("icon-tile");
            tile.Add(new NavigationIcon(icon));
            return tile;
        }

        public static Label Number(string text)
        {
            var label = new Label(text) { pickingMode = PickingMode.Ignore };
            label.AddToClassList("number-tile");
            return label;
        }

        public static Label Pill(VisualElement parent, string text, string modifier = null)
        {
            var pill = new Label(text) { pickingMode = PickingMode.Ignore };
            pill.AddToClassList("pill");
            if (modifier != null) pill.AddToClassList(modifier);
            parent.Add(pill);
            return pill;
        }

        /// <summary>A row to tap. Returns the row; its text column is <see cref="Copy"/>.</summary>
        public static Button Row(VisualElement card, VisualElement leading, string title, string detail, Action action, VisualElement trailing = null)
        {
            var row = new Button(action);
            Fill(card, row, leading, title, detail, trailing ?? new NavigationIcon("chevron", NavigationIcon.Muted));
            return row;
        }

        /// <summary>A row that only informs.</summary>
        public static VisualElement Info(VisualElement card, VisualElement leading, string title, string detail, VisualElement trailing = null)
        {
            var row = new VisualElement();
            Fill(card, row, leading, title, detail, trailing);
            return row;
        }

        public static VisualElement Copy(VisualElement row) => row.Q(className: "list-copy");

        public static Label Value(string text)
        {
            var label = new Label(text) { pickingMode = PickingMode.Ignore };
            label.AddToClassList("list-value");
            return label;
        }

        private static void Fill(VisualElement card, VisualElement row, VisualElement leading, string title, string detail, VisualElement trailing)
        {
            row.AddToClassList("list-row");
            if (card.childCount == 0) row.AddToClassList("list-row--first");
            if (leading != null) row.Add(leading);
            var copy = new VisualElement { pickingMode = PickingMode.Ignore };
            copy.AddToClassList("list-copy");
            NavigationPanels.Text(copy, title, "list-title").pickingMode = PickingMode.Ignore;
            if (!string.IsNullOrEmpty(detail)) NavigationPanels.Text(copy, detail, "small").pickingMode = PickingMode.Ignore;
            row.Add(copy);
            if (trailing != null)
            {
                trailing.pickingMode = PickingMode.Ignore;
                trailing.AddToClassList("list-trailing");
                row.Add(trailing);
            }
            card.Add(row);
        }
    }

    /// <summary>A search field as in the blueprint: a magnifier at the left and an accent border.</summary>
    public static class SearchField
    {
        public static void Decorate(TextField field, string placeholder)
        {
            ScreenPresenter.ConfigureInput(field);
            field.textEdition.placeholder = placeholder;
            field.AddToClassList("text-field--search");
            var icon = new NavigationIcon("search", NavigationIcon.Muted);
            icon.AddToClassList("text-field-icon");
            field.Add(icon);
        }
    }

    /// <summary>Shared floor picker, lock and recenter controls for the preview and live map.</summary>
    public sealed class MapControls
    {
        private readonly AppSession session;
        private readonly NavigationPanels panels;
        private readonly Button floors;
        private readonly Button hold;
        private readonly Label badge;
        private readonly Action recentre;

        public MapControls(VisualElement root, AppSession session, NavigationPanels panels, Action recentre)
        {
            this.session = session;
            this.panels = panels;
            this.recentre = recentre;
            VisualElement map = root.Q("map");
            map.RegisterCallback<GeometryChangedEvent>(e => map.EnableInClassList("route-map--compact", e.newRect.height < 300));
            floors = root.Q<Button>("floors");
            floors.Add(new NavigationIcon("floors"));
            badge = new Label();
            badge.AddToClassList("floor-badge");
            badge.pickingMode = PickingMode.Ignore;
            floors.Add(badge);
            floors.clicked += ShowFloors;
            hold = root.Q<Button>("hold-view");
            if (hold != null)
            {
                hold.Add(new NavigationIcon("hold"));
                hold.clicked += session.ToggleViewHold;
            }
            root.Q<Button>("recentre").Add(new NavigationIcon("recentre"));
            root.Q<Button>("recentre").clicked += () => { recentre(); session.Show2DMap(); };
        }

        public void Render()
        {
            badge.text = session.View.FloorShown.ToString();
            floors.tooltip = "Choose floor. Viewing " + Wording.Floor(session.View.FloorShown);
            if (hold == null) return;
            ScreenPresenter.SetVisible(hold, session.ArAvailable);
            hold.EnableInClassList("map-control--on", session.View.HoldView);
            hold.tooltip = session.View.HoldView ? "View held. Tap to resume tilt switching" : "Hold this view";
        }

        private void ShowFloors()
        {
            if (session.Venue == null) return;
            var body = panels.Open("Choose floor", "Looking at another floor does not move you.");
            VisualElement card = ListRows.Card(body);
            for (int i = session.Venue.Manifest.Floors.Count - 1; i >= 0; i--)
            {
                FloorInfo floor = session.Venue.Manifest.Floors[i];
                string detail = floor.Number == session.UserFloor ? "You're here" : "";
                if (session.Destination != null && session.Venue.FloorOf(session.Destination) == floor.Number)
                    detail += (detail.Length > 0 ? " · " : "") + "Destination";
                bool shown = floor.Number == session.View.FloorShown;
                Button row = ListRows.Row(card, ListRows.Number(floor.Number.ToString()), floor.Name, detail, () =>
                {
                    panels.Close();
                    recentre();
                    session.ShowMapFloor(floor.Number);
                }, shown ? new NavigationIcon("check") : new VisualElement());
                row.EnableInClassList("list-row--on", shown);
            }
        }
    }

    /// <summary>Route details, text steps and recovery tips share one scrollable, dismissible sheet.</summary>
    public sealed class NavigationPanels
    {
        private readonly AppSession session;
        private readonly VisualElement overlay;
        private readonly Label title;
        private readonly Label detail;
        private readonly ScrollView body;
        private readonly VisualElement footer;
        private bool opened;

        private readonly VisualElement root;

        public NavigationPanels(VisualElement root, AppSession session)
        {
            this.session = session;
            this.root = root;
            overlay = new VisualElement { name = "navigation-dialog" };
            overlay.AddToClassList("overlay");
            overlay.AddToClassList("overlay--bottom");
            var sheet = new VisualElement();
            sheet.AddToClassList("sheet");
            sheet.AddToClassList("dialog-sheet");
            var handle = new VisualElement();
            handle.AddToClassList("sheet-handle");
            sheet.Add(handle);
            title = Text(sheet, "", "sheet-title");
            detail = Text(sheet, "", "small");
            body = new ScrollView { horizontalScrollerVisibility = ScrollerVisibility.Hidden, verticalScrollerVisibility = ScrollerVisibility.Hidden };
            body.AddToClassList("dialog-body");
            sheet.Add(body);
            Action(sheet, "Done", Close, true);
            footer = new VisualElement();
            sheet.Add(footer);
            overlay.Add(sheet);
            // A tap on the dimmed area closes the sheet, like "Done".
            overlay.RegisterCallback<PointerDownEvent>(e => { if (e.target == overlay) Close(); });
            root.Q(className: "screen").Add(overlay);
            ScreenPresenter.SetVisible(overlay, false);
            overlay.RegisterCallback<KeyDownEvent>(e => { if (e.keyCode == KeyCode.Escape) Close(); });
            session.Changed += () =>
            {
                if (opened && (session.Relocating || (session.State != SessionState.Navigating && session.State != SessionState.Previewing))) Close();
            };
        }

        public VisualElement Open(string heading, string description = "")
        {
            title.text = heading;
            detail.text = description;
            ScreenPresenter.SetVisible(detail, description.Length > 0);
            body.Clear();
            footer.Clear();
            opened = true;
            session.SetViewInteraction(true);
            ScreenPresenter.SetVisible(overlay, true);
            overlay.BringToFront();
            return body;
        }

        public void Close()
        {
            if (!opened) return;
            opened = false;
            ScreenPresenter.SetVisible(overlay, false);
            session.SetViewInteraction(false);
        }

        /// <summary>
        /// 5c · Steps as text: one row per instruction (build 23: turns, doors, floor changes and the
        /// arrival from <see cref="AppSession.Steps"/>, not one row per graph node), each with its icon,
        /// what to do, where, and the metres from the step before. The next step is marked "Now".
        /// </summary>
        public void ShowSteps()
        {
            if (session.Route == null) return;
            IReadOnlyList<Manoeuvre> steps = session.Steps;
            int count = steps.Count;
            var content = Open("Steps to " + session.Destination.Name,
                count + (count == 1 ? " step · " : " steps · ") + Wording.Minutes(session.Route.LengthMetres) + " · " + Wording.Metres(session.Route.LengthMetres));
            Manoeuvre next = session.State == SessionState.Navigating && session.PositionState == PositionState.Found ? session.NextStep(out _) : null;
            VisualElement card = count > 0 ? ListRows.Card(content) : null;
            for (int i = 0; i < count; i++)
            {
                Manoeuvre step = steps[i];
                string value = step.IsFloorChange
                    ? FloorsMoved(Math.Abs(step.ToFloor - step.Floor))
                    : Wording.Metres(Wording.StepMetres(steps, i));
                string where = step.IsFloorChange
                    ? (session.DetectsFloorChanges ? "The app notices when you arrive" : "Confirm the floor in the app when you get there")
                    : Wording.Floor(step.Floor) + Wording.StepExtra(step, " · ");
                VisualElement row = ListRows.Info(card, ListRows.Tile(Wording.IconOf(step)), Wording.StepTitle(step, session.Destination), where, ListRows.Value(value));
                if (step != next) continue;
                row.AddToClassList("list-row--on");
                ListRows.Pill(ListRows.Copy(row), "Now", "pill--solid").SendToBack();
            }

            if (count == 0) Text(content, "You are near your destination.", "body");
        }

        private static string FloorsMoved(int floors) =>
            floors == 1 ? "1 floor" : floors.ToString(System.Globalization.CultureInfo.InvariantCulture) + " floors";

        public void ShowDetails()
        {
            if (session.Destination == null) return;
            Place place = session.Destination;
            var content = Open(place.Name, Wording.Where(session.Venue, place));
            if (!string.IsNullOrEmpty(place.Description)) Text(content, place.Description, "body");
            if (!string.IsNullOrEmpty(place.Hint)) Text(content, place.Hint, "strong");
            if (!string.IsNullOrEmpty(place.Rules)) Text(content, place.Rules, "body");
            Text(content, place.LastChecked == null ? "No check date recorded" : Wording.Checked(place.LastChecked), "small");
            Action(footer, "Report wrong information", () =>
            {
                Close();
                (report ?? (report = new ReportSheet(root, session))).Open(place);
            });
        }

        private ReportSheet report;

        public void ShowTips()
        {
            var content = Open("Help the app find you", "Guidance resumes when your position is found.");
            string[] tips = { "Hold the phone up at chest height.", "Point at walls, doors and signs, not the floor.", "Move slowly, or stand still for a moment.", "Make sure the room is well lit." };
            VisualElement card = ListRows.Card(content);
            for (int i = 0; i < tips.Length; i++) ListRows.Info(card, ListRows.Number((i + 1).ToString()), tips[i], null).AddToClassList("list-row--plain");
            var row = new VisualElement();
            row.AddToClassList("row");
            row.AddToClassList("button-row");
            footer.Add(row);
            if (!session.CameraDenied)
            {
                Button atDoor = Action(row, "Fix at a door", () => { Close(); session.FixPosition(); });
                atDoor.name = "tips-door";
                atDoor.AddToClassList("half-button");
            }

            Button onMap = Action(row, session.CameraDenied ? "Set my position on the map" : "Set on map", () => { Close(); session.OpenSetOnMap(); });
            onMap.name = "tips-map";
            onMap.AddToClassList("half-button");
        }

        public static Label Text(VisualElement parent, string value, string className)
        {
            var label = new Label(value);
            label.AddToClassList(className);
            parent.Add(label);
            return label;
        }

        public static Button Action(VisualElement parent, string text, Action action, bool primary = false)
        {
            var button = new Button(action) { text = text };
            button.AddToClassList("button");
            if (primary) button.AddToClassList("button--primary");
            parent.Add(button);
            return button;
        }
    }

    /// <summary>
    /// A point of interest on the 2D map (build 21): one round badge, one size, one colour, with a solid
    /// white glyph. Solid glyphs on a 24-unit grid with a 14-unit live area hold up at badge size, where
    /// the thin line icons blurred; the shapes follow the public-information symbols people know from
    /// signs (ISO 7001: two figures for toilets, up and down arrows for lifts, a stair profile, a fork and
    /// knife). Amenities are neutral slate, so the teal accent stays the route's alone; the stairs or lift
    /// the route uses get the teal connection badge instead.
    /// </summary>
    public sealed class MapPoiIcon : VisualElement
    {
        public const float Size = 22f;
        public static readonly Color32 Fill = new Color32(0x5B, 0x62, 0x70, 255); // 6.1:1 with the white glyph
        private readonly string kind;

        public MapPoiIcon(string kind)
        {
            this.kind = kind;
            pickingMode = PickingMode.Ignore;
            style.width = Size;
            style.height = Size;
            generateVisualContent += Draw;
        }

        private void Draw(MeshGenerationContext context)
        {
            Painter2D p = context.painter2D;
            float s = Size / 24f;
            Vector2 c = new Vector2(Size / 2, Size / 2);
            Disc(p, c, Size / 2, NavigationIcon.White);          // the white ring
            Disc(p, c, Size / 2 - 1.5f, Fill);
            p.fillColor = NavigationIcon.White;
            p.strokeColor = NavigationIcon.White;
            switch (kind)
            {
                case "wc":
                    Disc(p, new Vector2(8.6f, 6.6f) * s, 1.8f * s, NavigationIcon.White);
                    Shape(p, s, 6.9f, 9.4f, 10.3f, 9.4f, 10.3f, 18.6f, 6.9f, 18.6f);
                    Disc(p, new Vector2(15.4f, 6.6f) * s, 1.8f * s, NavigationIcon.White);
                    Shape(p, s, 15.4f, 9.2f, 18.3f, 15.6f, 12.5f, 15.6f);
                    Shape(p, s, 14.5f, 15.4f, 16.3f, 15.4f, 16.3f, 18.6f, 14.5f, 18.6f);
                    break;
                case "lift":
                    Shape(p, s, 12f, 5f, 16.2f, 10.4f, 7.8f, 10.4f);
                    Shape(p, s, 7.8f, 13.6f, 16.2f, 13.6f, 12f, 19f);
                    break;
                case "stairs":
                    Shape(p, s, 5f, 19f, 5f, 15.5f, 8.6f, 15.5f, 8.6f, 12f, 12.2f, 12f, 12.2f, 8.5f, 15.8f, 8.5f, 15.8f, 5f, 19f, 5f, 19f, 19f);
                    break;
                case "food":
                    p.lineWidth = 1.5f * s;
                    p.lineCap = LineCap.Round;
                    foreach (float x in new[] { 7.3f, 9.5f, 11.7f })
                    {
                        p.BeginPath(); p.MoveTo(new Vector2(x, 5f) * s); p.LineTo(new Vector2(x, 9.2f) * s); p.Stroke();
                    }

                    Shape(p, s, 7.3f, 9.2f, 11.7f, 9.2f, 10.4f, 11.4f, 10.4f, 19f, 8.6f, 19f, 8.6f, 11.4f);
                    Shape(p, s, 14.6f, 19f, 14.6f, 5f, 17.4f, 7.6f, 17.4f, 12.6f, 16.4f, 12.6f, 16.4f, 19f);
                    break;
                default:
                    Disc(p, c, 3f * s, NavigationIcon.White);
                    break;
            }
        }

        private static void Disc(Painter2D p, Vector2 centre, float radius, Color colour)
        {
            p.fillColor = colour;
            p.BeginPath();
            for (int i = 0; i < 32; i++)
            {
                float a = i * Mathf.PI * 2f / 32f;
                Vector2 point = centre + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radius;
                if (i == 0) p.MoveTo(point); else p.LineTo(point);
            }

            p.ClosePath();
            p.Fill();
        }

        /// <summary>A filled polygon from x, y pairs on the 24-unit grid.</summary>
        private static void Shape(Painter2D p, float s, params float[] xy)
        {
            p.fillColor = NavigationIcon.White;
            p.BeginPath();
            p.MoveTo(new Vector2(xy[0], xy[1]) * s);
            for (int i = 2; i + 1 < xy.Length; i += 2) p.LineTo(new Vector2(xy[i], xy[i + 1]) * s);
            p.ClosePath();
            p.Fill();
        }
    }
}
