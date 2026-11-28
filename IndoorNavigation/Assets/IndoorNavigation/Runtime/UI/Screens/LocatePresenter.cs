using System.Collections.Generic;
using System.Globalization;
using IndoorNavigation.Core.Ports;
using IndoorNavigation.Core.Positioning;
using IndoorNavigation.Core.Session;
using IndoorNavigation.Core.Venue;
using UnityEngine.UIElements;

namespace IndoorNavigation.UI.Screens
{
    /// <summary>
    /// 1 · Finding your position (decision record 11). The person first says which floor they are on;
    /// that floor's world map is then tried, and the screen leaves by itself when it is recognised.
    /// Meanwhile a hint says how to hold the phone, and after about ten seconds with the phone raised
    /// it reminds the person that they can tell the app where they are instead. Nothing switches by
    /// itself: "Tell the app where I am" opens the rooms people start in and the corridor doors only
    /// when tapped, and "Keep trying" goes back. Choosing a room or door opens 1b. The same screen
    /// serves "Fix position" and the floor change, with a Back button.
    /// </summary>
    public sealed class LocatePresenter : ScreenPresenter
    {
        private readonly Label building;
        private readonly Label title;
        private readonly VisualElement floorSection;
        private readonly ScrollView floorList;
        private readonly VisualElement floorRow;
        private readonly Label floorChosen;
        private readonly Button changeFloor;
        private readonly Label hint;
        private readonly Label status;
        private readonly Button showDoors;
        private readonly VisualElement doorSection;
        private readonly Label doorIntro;
        private readonly ScrollView doorList;
        private readonly Button hideDoors;
        private readonly Button close;
        private readonly VisualElement areaSection;
        private readonly Label areaIntro;
        private readonly VisualElement areaList;
        private string areasShown;
        private string doorsShown;
        private string floorsShown;
        private readonly Button setOnMap;
        private readonly Button openSettings;
        private readonly Label cameraNote;

        public LocatePresenter(VisualElement root, AppSession session) : base(root, session)
        {
            building = Find<Label>("building");
            title = Find<Label>("title");
            floorSection = Find<VisualElement>("floor-section");
            floorList = Find<ScrollView>("floor-list");
            floorRow = Find<VisualElement>("floor-row");
            floorChosen = Find<Label>("floor-chosen");
            changeFloor = Find<Button>("change-floor");
            hint = Find<Label>("hint");
            status = Find<Label>("status");
            showDoors = Find<Button>("show-doors");
            doorSection = Find<VisualElement>("door-section");
            doorIntro = Find<Label>("door-intro");
            doorList = Find<ScrollView>("door-list");
            hideDoors = Find<Button>("hide-doors");
            close = Find<Button>("close");
            areaSection = Find<VisualElement>("area-section");
            areaIntro = Find<Label>("area-intro");
            areaList = Find<VisualElement>("area-list");

            // 1c and 0b (build 23): open Settings when camera is off, and offer setting position on the map below the door list.
            openSettings = new Button(() => UnityEngine.Application.OpenURL("app-settings:")) { name = "open-settings", text = "Open Settings" };
            openSettings.AddToClassList("button");
            openSettings.AddToClassList("button--primary");
            showDoors.parent.Insert(showDoors.parent.IndexOf(showDoors), openSettings);

            setOnMap = new Button(Session.OpenSetOnMap) { name = "set-on-map", text = "Choose my position on the map" };
            setOnMap.AddToClassList("button");
            close.parent.Insert(close.parent.IndexOf(close), setOnMap);

            cameraNote = new Label("Without the camera, you set your position on the map. You can still search and see routes in 2D, but your dot won't move.");
            cameraNote.AddToClassList("small");
            cameraNote.AddToClassList("footnote");
            close.parent.Insert(close.parent.IndexOf(close), cameraNote);

            changeFloor.clicked += Session.ChangeFloor;
            showDoors.clicked += Session.ShowDoors;
            hideDoors.clicked += Session.HideDoors;
            close.clicked += Session.CloseLocate;
        }

        public override void Render()
        {
            building.text = Session.Venue?.Name ?? "";
            string floor = Session.UserFloor.ToString(CultureInfo.InvariantCulture);
            SetVisible(close, Session.Relocating);

            SetVisible(openSettings, false);
            SetVisible(cameraNote, false);
            if (Session.CameraDenied)
            {
                // 0b · Camera access off: the map and the doors both need the camera.
                title.text = "Camera access is off";
                hint.text = "The app needs the camera to find where you are in the building. You can turn it on in Settings.";
                SetVisible(hint, true);
                foreach (VisualElement part in new VisualElement[] { floorSection, floorRow, status, showDoors, doorSection, areaSection }) SetVisible(part, false);
                SetVisible(openSettings, true);
                SetVisible(setOnMap, true);
                SetVisible(cameraNote, true);
                setOnMap.text = "Continue without camera";
                return;
            }

            if (Session.ChoosingFloor)
            {
                SetVisible(setOnMap, false);
                title.text = "Which floor are you on?";
                SetVisible(floorSection, true);
                foreach (VisualElement part in new VisualElement[] { floorRow, hint, status, showDoors, doorSection, areaSection }) SetVisible(part, false);
                RenderFloors();
                return;
            }

            SetVisible(floorSection, false);
            bool doors = Session.LocateHint == LocateHint.UseDoor;
            bool reminder = Session.LocateHint == LocateHint.TakingLong;
            // 1b · Room not recognised: after the reminder time the title says so plainly.
            title.text = reminder ? "Can't recognise this room yet"
                : Session.RelocatingAfterFloorChange ? "You're on floor " + floor
                : Session.Relocating ? "Find your position again"
                : "Finding where you are";
            setOnMap.text = reminder || doors ? "Set my position on the map" : "Choose my position on the map";
            SetVisible(setOnMap, true);
            floorChosen.text = "Floor " + floor;
            SetVisible(floorRow, !Session.Relocating); // the floor is known after a floor change, and kept by Fix position
            hint.text = Hint();
            SetVisible(hint, hint.text.Length > 0);
            status.text = Status();
            SetVisible(status, status.text.Length > 0);

            SetVisible(showDoors, !doors);
            showDoors.EnableInClassList("button--primary", reminder);
            SetVisible(doorSection, doors);
            RenderAreas(!doors);
            SetVisible(hideDoors, doors && Session.TryingMap);
            if (doors) RenderDoors();
        }

        private string Hint()
        {
            switch (Session.LocateHint)
            {
                case LocateHint.RaisePhone:
                    return "Hold the phone up, as if taking a photo, and look around you.";
                case LocateHint.LookAround:
                    return "Good. Keep it up and turn slowly to the left and the right.";
                case LocateHint.TakingLong:
                    return "The app has not recognised this floor yet. Keep looking around slowly, or tell it where you are: at a door, or on the map.";
                default:
                    return Session.TryingMap ? "" : "This floor has no saved map here. Tell the app where you are:";
            }
        }

        private string Status()
        {
            if (Session.PositionState == PositionState.Lost) return "Lost the room. Keep looking around slowly.";
            if (!Session.TryingMap) return "";
            return "Recognising floor " + Session.UserFloor.ToString(CultureInfo.InvariantCulture) + "… "
                + Session.LocateSeconds.ToString("F0", CultureInfo.InvariantCulture) + " s";
        }

        /// <summary>
        /// "Where on this floor?": one chip per area with a map. Optional; a tap tries that area's map
        /// first (decision record 13). The chosen one is highlighted.
        /// </summary>
        private void RenderAreas(bool show)
        {
            IReadOnlyList<AreaInfo> areas = Session.AreasOnFloor;
            show = show && areas.Count > 1;
            SetVisible(areaSection, show);
            if (!show) return;
            areaIntro.text = "Where on floor " + Session.UserFloor.ToString(CultureInfo.InvariantCulture) + "? Tap one to find you faster.";

            var key = new System.Text.StringBuilder(Session.HintedArea ?? "");
            foreach (AreaInfo a in areas) key.Append('|').Append(a.Id);
            if (key.ToString() == areasShown) return;
            areasShown = key.ToString();

            areaList.Clear();
            foreach (AreaInfo area in areas)
            {
                string id = area.Id;
                var chip = new Button(() => Session.HintArea(id)) { text = ShortName(area) };
                chip.AddToClassList("area-chip");
                chip.EnableInClassList("area-chip--on", id == Session.HintedArea);
                areaList.Add(chip);
            }
        }

        /// <summary>"Floor 1, inside the VR lab" becomes "Inside the VR lab".</summary>
        private static string ShortName(AreaInfo area)
        {
            string name = area.Name ?? area.Id;
            int comma = name.IndexOf(", ", System.StringComparison.Ordinal);
            if (comma >= 0 && name.StartsWith("Floor", System.StringComparison.Ordinal)) name = name.Substring(comma + 2);
            return name.Length > 0 ? char.ToUpperInvariant(name[0]) + name.Substring(1) : name;
        }

        private void RenderFloors()
        {
            IReadOnlyList<FloorInfo> floors = Session.Floors;
            var key = new System.Text.StringBuilder();
            foreach (FloorInfo f in floors) key.Append(f.Number).Append('=').Append(f.Name).Append('|');
            if (key.ToString() == floorsShown) return;
            floorsShown = key.ToString();

            floorList.Clear();
            foreach (FloorInfo f in floors)
            {
                int number = f.Number;
                var button = new Button(() => Session.ChooseFloor(number)) { text = f.Name };
                button.AddToClassList("button");
                button.AddToClassList("locate-door");
                floorList.Add(button);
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

            doorIntro.text = "Where are you? Choose the room you're in, or the door you're standing in front of, outside it. You'll then aim at that door.";
            int lastFloor = int.MinValue;
            bool? lastInside = null;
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
                }

                string doorKey = door.Key;
                var button = new Button(() => Session.ChooseDoor(doorKey)) { text = door.DisplayName };
                button.AddToClassList("button");
                button.AddToClassList("locate-door");
                doorList.Add(button);
            }
        }
    }
}
