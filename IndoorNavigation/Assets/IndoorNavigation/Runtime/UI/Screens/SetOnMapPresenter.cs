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
    /// "I'm here" fixes the position (<see cref="AppSession.SetPositionOnMap"/>). A tap after both
    /// starts again from the new spot. Two taps are easier to get right than dragging a dial with one
    /// thumb, and the second tap names something the user can see.
    /// </summary>
    public sealed class SetOnMapPresenter : ScreenPresenter
    {
        private readonly Label step;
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
            floors = Find<VisualElement>("floors");
            message = Find<Label>("message");
            confirm = Find<Button>("confirm");
            Button back = Find<Button>("back");
            back.Add(new NavigationIcon("back"));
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
            step.text = here == null ? "Tap where you are standing on the map."
                : noCamera && heading == null ? "Without the camera, your dot stays here until you set it again. Tap I'm here, or tap ahead to point your direction."
                : noCamera ? "Without the camera, your dot stays here until you set it again. Tap I'm here to confirm."
                : heading == null ? "Now tap a spot ahead of you, such as a door or the corridor."
                : "Hold the phone upright, pointing the way the arrow shows, then tap I'm here.";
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
