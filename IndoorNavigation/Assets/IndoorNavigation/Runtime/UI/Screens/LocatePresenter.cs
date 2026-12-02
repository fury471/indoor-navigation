using System;
using System.Collections.Generic;
using System.Globalization;
using IndoorNavigation.Core.Ports;
using IndoorNavigation.Core.Positioning;
using IndoorNavigation.Core.Session;
using IndoorNavigation.Core.Venue;
using UnityEngine;
using UnityEngine.UIElements;

namespace IndoorNavigation.UI.Screens
{
    /// <summary>
    /// 1 · Finding your position, 1b · Room not recognised and 0b · Camera access off (blueprint p. 3-4,
    /// decision records 11, 13 and 19).
    ///
    /// The person first says which floor they are on; that floor's world maps are then tried, and the
    /// screen leaves by itself when one is recognised. Meanwhile, as in the blueprint, the sheet holds one
    /// line of advice, a bar that moves through the floor's maps (<see cref="LocateProgress"/>) with what
    /// is matched now, and "Choose my position on the map". The positioning guide frames the camera view,
    /// with ARKit's feature points as dots (<see cref="ScanGuide"/>).
    ///
    /// The other ways (change the floor, name the area, start at a door or room) are folded under "More
    /// ways to find you". The fold opens and closes with one tap, its summary says what is chosen, and it
    /// stays as the person left it, also on the next start, so it never jumps open by itself (build 24,
    /// Fury's request). After the reminder time the sheet becomes 1b: a warning card, "Try again" and the
    /// map. The same screen serves "Fix position" and the floor change, with Back.
    /// </summary>
    public sealed class LocatePresenter : ScreenPresenter
    {
        private const string MoreOpenKey = "indoor-navigation.locate-more-open";

        private readonly Label building;
        private readonly Button buildingChip;
        private readonly Label buildingChange;
        private readonly ScanGuide scan = new ScanGuide();
        private readonly VisualElement warningCard;
        private readonly Label warningTitle;
        private readonly Label warningBody;
        private readonly Label title;
        private readonly Label hint;
        private readonly VisualElement progress;
        private readonly VisualElement progressFill;
        private readonly Label status;
        private readonly VisualElement mappedNoteBox;
        private readonly Label mappedNote;
        private readonly ScrollView locateScroll;
        private readonly VisualElement floorSection;
        private readonly VisualElement floorList;
        private readonly VisualElement doorSection;
        private readonly Label doorIntro;
        private readonly VisualElement doorList;
        private readonly VisualElement searchActions;
        private readonly VisualElement searchClose;
        private readonly VisualElement locateFooter;
        private readonly Button hideDoors;
        private readonly Button retry;
        private readonly Button setOnMap;
        private readonly Button more;
        private readonly Label moreSummary;
        private readonly NavigationIcon moreIcon;
        private readonly VisualElement moreBody;
        private readonly VisualElement floorRow;
        private readonly Label floorChosen;
        private readonly VisualElement areaSection;
        private readonly Label areaIntro;
        private readonly VisualElement areaList;
        private readonly Button showDoors;
        private readonly Button close;
        private readonly VisualElement cameraOff;
        private readonly VisualElement sheet;
        private string areasShown;
        private string doorsShown;
        private string floorsShown;
        private bool moreOpen;

        public LocatePresenter(VisualElement root, AppSession session, Func<IReadOnlyList<Vector2>> featurePoints = null) : base(root, session)
        {
            building = Find<Label>("building");
            buildingChip = Find<Button>("building-chip");
            buildingChange = Find<Label>("building-change");
            buildingChip.clicked += () => RunAsync(Session.ChangeBuildingAsync()); // build 26: back to V1
            Find<VisualElement>("building-icon").Add(new NavigationIcon("building", NavigationIcon.Accent));
            Find<VisualElement>("scan-area").Add(scan);
            scan.Points = featurePoints;
            warningCard = Find<VisualElement>("warning-card");
            Find<VisualElement>("warning-icon").Add(new NavigationIcon("warning", NavigationIcon.Warning));
            warningTitle = Find<Label>("warning-title");
            warningBody = Find<Label>("warning-body");
            title = Find<Label>("title");
            hint = Find<Label>("hint");
            progress = Find<VisualElement>("progress");
            progressFill = Find<VisualElement>("progress-fill");
            status = Find<Label>("status");
            mappedNoteBox = Find<VisualElement>("mapped-note-box");
            mappedNote = Find<Label>("mapped-note");
            locateScroll = Find<ScrollView>("locate-scroll");
            floorSection = Find<VisualElement>("floor-section");
            floorList = Find<VisualElement>("floor-list");
            doorSection = Find<VisualElement>("door-section");
            doorIntro = Find<Label>("door-intro");
            doorList = Find<VisualElement>("door-list");
            searchActions = Find<VisualElement>("search-actions");
            searchClose = Find<VisualElement>("search-close");
            locateFooter = Find<VisualElement>("locate-footer");
            hideDoors = Find<Button>("hide-doors");
            retry = Find<Button>("retry");
            setOnMap = Find<Button>("set-on-map");
            more = Find<Button>("more");
            moreSummary = Find<Label>("more-summary");
            moreIcon = new NavigationIcon("collapse", NavigationIcon.Muted);
            Find<VisualElement>("more-icon").Add(moreIcon);
            moreBody = Find<VisualElement>("more-body");
            floorRow = Find<VisualElement>("floor-row");
            floorChosen = Find<Label>("floor-chosen");
            areaSection = Find<VisualElement>("area-section");
            areaIntro = Find<Label>("area-intro");
            areaList = Find<VisualElement>("area-list");
            showDoors = Find<Button>("show-doors");
            close = Find<Button>("close");
            cameraOff = Find<VisualElement>("camera-off");
            Find<VisualElement>("camera-off-icon").Add(new NavigationIcon("camera-off", NavigationIcon.Ink));
            sheet = Root.Q(className: "locate-sheet");
            moreOpen = PlayerPrefs.GetInt(MoreOpenKey, 0) == 1;

            Find<Button>("change-floor").clicked += Session.ChangeFloor;
            showDoors.clicked += Session.ShowDoors;
            hideDoors.clicked += Session.HideDoors;
            retry.clicked += Session.RetryLocating;
            setOnMap.clicked += Session.OpenSetOnMap;
            close.clicked += Session.CloseLocate;
            more.clicked += ToggleMore;
            Find<Button>("open-settings").clicked += () => Application.OpenURL("app-settings:");
            Find<Button>("without-camera").clicked += Session.OpenSetOnMap;
        }

        public override void Render()
        {
            building.text = BuildingText();
            SetVisible(buildingChip, building.text.Length > 0);
            // During Fix position on a route the chip only names the building; changing it would end the route.
            buildingChip.SetEnabled(!Session.Relocating);
            SetVisible(buildingChange, !Session.Relocating);
            SetVisible(close, Session.Relocating);

            // 0b · Camera access off: a page of its own; the map and the doors both need the camera.
            bool cameraDenied = Session.CameraDenied;
            SetVisible(cameraOff, cameraDenied);
            SetVisible(sheet, !cameraDenied);
            if (cameraDenied)
            {
                scan.Active = false;
                SetVisible(scan, false);
                return;
            }

            SetVisible(scan, true);
            bool choosingFloor = Session.ChoosingFloor;
            bool doors = !choosingFloor && Session.LocateHint == LocateHint.UseDoor;
            bool reminder = !choosingFloor && Session.LocateHint == LocateHint.TakingLong;
            bool searching = !choosingFloor && !doors;
            scan.Active = searching && Session.TryingMap;

            // The title: the floor question, the door list, or the search (1b has its title in the warning card).
            SetVisible(warningCard, reminder);
            warningTitle.text = "Can't recognise this room yet";
            warningBody.text = "Point the phone at walls, doors and signs, not the floor. Good light helps.";
            title.text = choosingFloor ? "Which floor are you on?"
                : doors ? "Where are you?"
                : Session.RelocatingAfterFloorChange ? "You're on floor " + Floor()
                : Session.Relocating ? "Find your position again"
                : "Finding where you are";
            SetVisible(title, !reminder);

            hint.text = searching ? Hint() : "";
            SetVisible(hint, hint.text.Length > 0 && !reminder);
            RenderProgress(searching && !reminder); // 1b has its own card instead of the bar
            mappedNote.text = "Only the mapped part of " + (Session.Venue?.Name ?? "the building") + " works. Outside it, choose your position on the map.";
            SetVisible(mappedNoteBox, reminder);

            SetVisible(floorSection, choosingFloor);
            if (choosingFloor)
            {
                doorIntro.text = "Choose the floor you're on now.";
                RenderFloors();
            }

            SetVisible(doorSection, doors);
            SetVisible(hideDoors, doors && Session.TryingMap);
            if (doors) RenderDoors();
            SetVisible(doorIntro, choosingFloor || doors);

            // In floor/door picker modes, action buttons stay pinned below a clean divider while the list scrolls;
            // while searching (1 and 1b), the whole sheet scrolls as one unified container without clipping borders.
            VisualElement mapHost = searching ? searchActions : locateFooter;
            if (setOnMap.parent != mapHost) mapHost.Add(setOnMap);
            VisualElement closeHost = searching ? searchClose : locateFooter;
            if (close.parent != closeHost) closeHost.Add(close);
            SetVisible(searchActions, searching);
            SetVisible(searchClose, searching && Session.Relocating);
            SetVisible(locateFooter, !searching);

            SetVisible(retry, reminder);
            setOnMap.EnableInClassList("button--primary", false);
            SetVisible(setOnMap, true);

            // "More ways to find you": only while the search runs, folded as the person left it.
            SetVisible(more, searching);
            SetVisible(moreBody, searching && moreOpen);
            // Fury (build 26): folded, the arrow points up, to where the options open; open, it points down.
            moreIcon.Kind = moreOpen ? "expand" : "collapse";
            moreSummary.text = Summary();
            if (searching && moreOpen)
            {
                floorChosen.text = "Floor " + Floor();
                SetVisible(floorRow, !Session.Relocating); // the floor is known after a floor change, and kept by Fix position
                RenderAreas();
            }
        }

        private void ToggleMore()
        {
            moreOpen = !moreOpen;
            PlayerPrefs.SetInt(MoreOpenKey, moreOpen ? 1 : 0);
            PlayerPrefs.Save();
            // Build 29: the fold opens and closes smoothly (UiMotion); Render leaves it alone while it moves.
            if (moreOpen)
            {
                UiMotion.Expand(moreBody, () =>
                {
                    if (moreOpen && showDoors.panel != null) locateScroll.ScrollTo(showDoors);
                });
            }
            else
            {
                UiMotion.Collapse(moreBody);
            }

            Render();
        }

        private string Floor() => Session.UserFloor.ToString(CultureInfo.InvariantCulture);

        /// <summary>"IKDC · floors 1–3", as the blueprint's chip "VR lab building · floors 1–2".</summary>
        private string BuildingText()
        {
            VenuePackage venue = Session.Venue;
            if (venue == null) return "";
            IReadOnlyList<FloorInfo> floors = venue.Manifest.Floors;
            if (floors.Count == 0) return venue.Name;
            int low = int.MaxValue, high = int.MinValue;
            foreach (FloorInfo f in floors)
            {
                low = Math.Min(low, f.Number);
                high = Math.Max(high, f.Number);
            }

            string range = low == high ? "floor " + low.ToString(CultureInfo.InvariantCulture)
                : "floors " + low.ToString(CultureInfo.InvariantCulture) + "–" + high.ToString(CultureInfo.InvariantCulture);
            return ShortName(venue.Name) + " · " + range;
        }

        /// <summary>"IKDC (Ingvar Kamprad Designcentrum)" becomes "IKDC", so the chip stays one line.</summary>
        private static string ShortName(string name)
        {
            int bracket = name.IndexOf(" (", StringComparison.Ordinal);
            return bracket > 0 ? name.Substring(0, bracket) : name;
        }

        /// <summary>What is chosen under the fold: "Floor 1 · Inside the VR lab".</summary>
        private string Summary()
        {
            string text = "Floor " + Floor();
            string area = Session.AreaName(Session.HintedArea);
            if (area != null) text += " · " + area;
            return text + (moreOpen ? "" : " · change the floor or area, or start at a door");
        }

        private string Hint()
        {
            switch (Session.LocateHint)
            {
                case LocateHint.RaisePhone:
                    return "Hold the phone up and slowly look around the room.";
                case LocateHint.LookAround:
                    return "Good. Keep turning slowly to the left and the right.";
                default:
                    return Session.TryingMap ? "Hold the phone up and slowly look around the room." : "This floor has no saved map here. Start at a door, or choose your position on the map.";
            }
        }

        /// <summary>
        /// The bar moves through the floor's maps as the search does (<see cref="LocateProgress.Fraction"/>);
        /// the line under it says which map is matched now and how many there are.
        /// </summary>
        private void RenderProgress(bool searching)
        {
            LocateProgress p = Session.LocateProgress;
            bool show = searching && (Session.TryingMap || Session.PositionState == PositionState.Lost);
            SetVisible(progress, show);
            if (!show) return;
            progressFill.style.width = Length.Percent((float)(p.Fraction * 100));
            if (Session.PositionState == PositionState.Lost && !Session.TryingMap)
            {
                status.text = "Lost the room. Keep looking around slowly.";
                return;
            }

            string area = Session.AreaName(p.AreaId);
            string which = p.MapCount > 1 && area != null
                ? " · " + area + " (" + (p.MapIndex + 1).ToString(CultureInfo.InvariantCulture) + " of " + p.MapCount.ToString(CultureInfo.InvariantCulture) + ")"
                : "";
            switch (p.Stage)
            {
                case LocateStage.LoadingMap:
                    status.text = "Loading the saved map" + which;
                    break;
                case LocateStage.Checking:
                    status.text = "Found a match. Checking it…";
                    break;
                default:
                    status.text = "Matching the room with the saved map" + which;
                    break;
            }
        }

        /// <summary>
        /// "Where on this floor?": one chip per area with a map. Optional; a tap tries that area's map
        /// first (decision record 13). The chosen one is highlighted.
        /// </summary>
        private void RenderAreas()
        {
            IReadOnlyList<AreaInfo> areas = Session.AreasOnFloor;
            bool show = areas.Count > 1;
            SetVisible(areaSection, show);
            if (!show) return;
            areaIntro.text = "Where on floor " + Floor() + "? Tap one to find you faster.";

            var key = new System.Text.StringBuilder(Session.HintedArea ?? "");
            foreach (AreaInfo a in areas) key.Append('|').Append(a.Id);
            if (key.ToString() == areasShown) return;
            areasShown = key.ToString();

            areaList.Clear();
            foreach (AreaInfo area in areas)
            {
                string id = area.Id;
                var chip = new Button(() => Session.HintArea(id)) { text = Session.AreaName(id) };
                chip.AddToClassList("area-chip");
                chip.EnableInClassList("area-chip--on", id == Session.HintedArea);
                areaList.Add(chip);
            }
        }

        private void RenderFloors()
        {
            IReadOnlyList<FloorInfo> floors = Session.Floors;
            var key = new System.Text.StringBuilder();
            foreach (FloorInfo f in floors) key.Append(f.Number).Append('=').Append(f.Name).Append('|');
            if (key.ToString() == floorsShown) return;
            floorsShown = key.ToString();

            floorList.Clear();
            if (floors.Count == 0) return;
            VisualElement card = ListRows.Card(floorList);
            foreach (FloorInfo f in floors)
            {
                int number = f.Number;
                ListRows.Row(card, ListRows.Number(number.ToString(CultureInfo.InvariantCulture)), f.Name, null, () => Session.ChooseFloor(number));
            }
        }

        /// <summary>The rooms and doors, grouped by floor, the user's floor first. Rebuilt only when the list changes.</summary>
        private void RenderDoors()
        {
            IReadOnlyList<DoorInfo> doors = Session.Doors;
            var key = new System.Text.StringBuilder();
            foreach (DoorInfo door in doors) key.Append(door.Key).Append('=').Append(door.DisplayName).Append('|');
            if (key.ToString() == doorsShown) return;
            doorsShown = key.ToString();

            doorList.Clear();
            if (doors.Count == 0)
            {
                doorIntro.text = "No rooms or doors are set up for this building yet.";
                return;
            }

            doorIntro.text = "Choose the room you're in, or the door you're standing in front of, outside it. You'll then aim at that door.";
            int lastFloor = int.MinValue;
            bool? lastInside = null;
            VisualElement card = null;
            foreach (DoorInfo door in doors)
            {
                if (door.Floor != lastFloor || door.Inside != lastInside)
                {
                    lastFloor = door.Floor;
                    lastInside = door.Inside;
                    string floorName = "Floor " + door.Floor.ToString(CultureInfo.InvariantCulture);
                    var heading = new Label(floorName + (door.Inside ? " · in a room" : " · at a door, outside it"));
                    heading.AddToClassList("locate-floor");
                    doorList.Add(heading);
                    card = ListRows.Card(doorList);
                }

                string doorKey = door.Key;
                ListRows.Row(card, ListRows.Tile(door.Inside ? "building" : "door"), door.DisplayName, null, () => Session.ChooseDoor(doorKey));
            }
        }
    }
}
