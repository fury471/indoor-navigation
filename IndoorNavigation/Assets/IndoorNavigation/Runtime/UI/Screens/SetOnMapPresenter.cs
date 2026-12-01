using System;
using System.Collections.Generic;
using IndoorNavigation.Core.Ports;
using IndoorNavigation.Core.Session;
using IndoorNavigation.Core.Venue;
using UnityEngine.UIElements;

namespace IndoorNavigation.UI.Screens
{
    /// <summary>
    /// 1c · Set your position on the map (build 23). Two taps: where the user stands, then a spot ahead
    /// of them (a door, the corridor), which turns the arrow; with the phone held upright that way,
    /// "Confirm position" fixes the position (<see cref="AppSession.SetPositionOnMap"/>). A tap after
    /// both starts again from the new spot. Two taps are easier to get right than dragging a dial with
    /// one thumb, and the second tap names something the user can see. The blueprint's layout (build
    /// 24): "Where are you?" in a card on top with the next step, the map, and a sheet with what happens
    /// next and the buttons. Different on purpose from the blueprint's centred pin, which sets no
    /// direction: with the camera, tracking carries on from the set position at once (decision record 18).
    /// </summary>
    public sealed class SetOnMapPresenter : ScreenPresenter
    {
        private readonly Label step;
        private readonly Label note;
        private readonly VisualElement floors;
        private readonly Label message;
        private readonly Button confirm;
        private readonly RouteView map = new RouteView();
        private int floorShown = int.MinValue;
        private (double X, double Z)? here;
        private double? heading;
        private string floorsKey;
        private bool wasOpen;

        public SetOnMapPresenter(VisualElement root, AppSession session) : base(root, session)
        {
            step = Find<Label>("step");
            note = Find<Label>("note");
            Find<VisualElement>("set-icon").Add(new NavigationIcon("pin", NavigationIcon.Accent));
            floors = Find<VisualElement>("floors");
            message = Find<Label>("message");
            confirm = Find<Button>("confirm");
            Button back = Find<Button>("back");
            back.Add(new NavigationIcon("back", NavigationIcon.Ink));
            back.clicked += Session.CancelSetOnMap;
            Find<Button>("restart").clicked += Restart;
            confirm.clicked += Confirm;
            Find<VisualElement>("map").Add(map);
            map.WholeFloor = true;
            map.EnableInteraction(Session.SetViewInteraction);
            map.Tapped += OnTap;
        }

        public override void Render()
        {
            if (Session.Venue == null) return;
            bool open = Session.Panel == LocatePanel.SetOnMap;
            if (open && !wasOpen)
            {
                // Each opening starts afresh, on the floor the session believes the user is on.
                floorShown = Session.UserFloor;
                here = null;
                heading = null;
            }

            wasOpen = open;
            bool noCamera = Session.CameraDenied;
            step.text = here == null ? "Tap the spot where you are standing."
                : heading == null && !noCamera ? "Now tap a spot ahead of you, such as a door or the corridor."
                : heading == null ? "Tap Confirm position, or tap ahead to show your direction."
                : "Hold the phone upright, pointing the way the arrow shows.";
            note.text = noCamera
                ? "Without the camera, your dot stays here until you set it again."
                : "From here the camera follows you. Move the phone slowly at first.";
            message.text = Session.FixMessage ?? "";
            SetVisible(message, message.text.Length > 0 && (heading != null || noCamera));
            confirm.SetEnabled(here != null && (heading != null || noCamera));
            RenderFloors();
            map.Placing = here.HasValue ? (here.Value.X, here.Value.Z, heading) : ((double, double, double?)?)null;
            map.Show(Session.Venue, null, floorShown, null, -1, MapOrientation.NorthUp, Session.CameraFovDegrees, false, Session.UserFloor);
        }

        private void RenderFloors()
        {
            IReadOnlyList<FloorInfo> all = Session.Floors;
            string key = floorShown + "|" + all.Count;
            if (key == floorsKey) return;
            floorsKey = key;
            floors.Clear();
            foreach (FloorInfo f in all)
            {
                int number = f.Number;
                var chip = new Button(() => { floorShown = number; Restart(); }) { text = f.Name };
                chip.AddToClassList("floor-chip");
                chip.EnableInClassList("floor-chip--on", number == floorShown);
                floors.Add(chip);
            }

            SetVisible(floors, all.Count > 1);
        }

        private void OnTap(double x, double z)
        {
            if (here == null || heading != null)
            {
                here = (x, z);
                heading = null;
            }
            else
            {
                double dx = x - here.Value.X, dz = z - here.Value.Z;
                if ((dx * dx) + (dz * dz) < 0.25) return; // too close to tell a direction
                double degrees = Math.Atan2(dx, -dz) * 180.0 / Math.PI; // clockwise from up the plan
                heading = degrees < 0 ? degrees + 360.0 : degrees;
            }

            Render();
        }

        private void Restart()
        {
            here = null;
            heading = null;
            Render();
        }

        private void Confirm()
        {
            if (here == null || (heading == null && !Session.CameraDenied)) return;
            if (!Session.SetPositionOnMap(new PlanPose(floorShown, here.Value.X, here.Value.Z, heading ?? 0))) Render();
        }
    }
}
