using System;
using System.Collections.Generic;
using IndoorNavigation.Core.Miniature;
using IndoorNavigation.Core.Ports;
using IndoorNavigation.Core.Routing;
using IndoorNavigation.Core.Session;
using UnityEngine;
using UnityEngine.UIElements;

namespace IndoorNavigation.UI.Screens
{
    /// <summary>
    /// D · 3D miniature (blueprint screen D): the floors the route uses, stacked apart, with the
    /// route and you on them. Build 21 gestures, as in map apps (Google Maps SDK, "Controls and
    /// gestures") and as on the 2D map: one finger moves the model, pinch zooms, a two-finger twist
    /// turns it and a two-finger swipe up or down tilts it (the mouse wheel zooms in the Editor). A
    /// two-finger gesture is read as a tilt or as a pinch and twist from its first movement, so a pinch
    /// does not tilt by accident. "2D" and "Back to route" return to the screen it was opened from.
    /// The model is rebuilt only when the route, the floor or your position changes, never per frame.
    /// </summary>
    public sealed class MiniaturePresenter : ScreenPresenter
    {
        /// <summary>A two-finger gesture is decided after this much movement (points).</summary>
        private const float DecideAfterPoints = 10f;

        /// <summary>A twist turns the model only once it has turned this far, so a pinch stays straight.</summary>
        private const float TwistFromDegrees = 8f;

        private enum TwoFingers { Undecided, PinchAndTwist, Tilt }
        private TwoFingers twoFingers;
        private float twistSoFar, tiltSoFar, pinchSoFar;
        private bool twisting;
        private const double RebuildMetres = 0.5;
        private const int MaxPictureSide = 1280;
        private const float LabelHeight = 20f;

        private readonly NavigationIcon stepIcon = new NavigationIcon("right");
        private readonly IMiniatureView view;
        private readonly Button stepsButton;
        private readonly VisualElement instructionIcon;
        private readonly VisualElement warningIcon;
        private readonly Label instruction;
        private readonly Label destination;
        private readonly Label summary;
        private readonly VisualElement viewport;
        private readonly VisualElement labelLayer;
        private readonly Image picture = new Image { pickingMode = PickingMode.Ignore, scaleMode = ScaleMode.StretchToFill };
        private readonly Dictionary<int, Vector2> pointers = new Dictionary<int, Vector2>();
        private readonly List<(Label Label, double X, double Y, double Z, bool Centred)> labels = new List<(Label, double, double, double, bool)>();
        private readonly List<Rect> placedLabels = new List<Rect>();

        private MiniatureModel model;
        private object builtVenue;
        private Route builtRoute;
        private int builtFloor = int.MinValue;
        private PlanPose? builtPose;
        private bool shown;

        public MiniaturePresenter(VisualElement root, AppSession session, IMiniatureView miniatureView) : base(root, session)
        {
            view = miniatureView;
            instruction = Find<Label>("instruction");
            destination = Find<Label>("destination");
            summary = Find<Label>("summary");
            viewport = Find<VisualElement>("viewport");
            labelLayer = Find<VisualElement>("labels");
            var panels = new NavigationPanels(root, session);
            stepsButton = Find<Button>("steps");
            stepsButton.clicked += panels.ShowSteps;
            instructionIcon = Find<VisualElement>("instruction-icon");
            warningIcon = Find<VisualElement>("warning-icon");
            instructionIcon.Add(stepIcon);
            warningIcon.Add(new NavigationIcon("warning", NavigationIcon.Warning));
            viewport.Insert(0, picture);
            picture.style.position = Position.Absolute;
            picture.style.left = 0;
            picture.style.top = 0;
            picture.style.right = 0;
            picture.style.bottom = 0;

            Find<Button>("show-2d").clicked += () => Session.ShowMiniature(false);
            Find<Button>("back-to-route").clicked += () => Session.ShowMiniature(false);
            Find<Button>("reset-view").clicked += () =>
            {
                view?.ResetView();
                AfterCameraMoved();
            };

            viewport.RegisterCallback<GeometryChangedEvent>(_ => Resize());
            viewport.RegisterCallback<PointerDownEvent>(OnPointerDown);
            viewport.RegisterCallback<PointerMoveEvent>(OnPointerMove);
            viewport.RegisterCallback<PointerUpEvent>(e => Release(e.pointerId));
            viewport.RegisterCallback<PointerCancelEvent>(e => Release(e.pointerId));
            viewport.RegisterCallback<PointerCaptureOutEvent>(e =>
            {
                if (pointers.Remove(e.pointerId) && pointers.Count == 0) Session.SetViewInteraction(false);
                ResetTwoFingers();
            });
            viewport.RegisterCallback<WheelEvent>(e =>
            {
                view?.Zoom(Mathf.Pow(1.1f, Mathf.Clamp(e.delta.y, -10f, 10f) / 3f));
                AfterCameraMoved();
                e.StopPropagation();
            });

            // ScreenHost hides and shows the screen; the picture is rendered only while it shows.
            Session.Changed += UpdateActive;
            Root.RegisterCallback<GeometryChangedEvent>(_ => UpdateActive());
        }

        public override void Render()
        {
            if (Session.Screen != ScreenCodes.Miniature3D || Session.Route == null || Session.Destination == null)
            {
                UpdateActive();
                return;
            }

            destination.text = Session.Destination.Name;
            bool navigating = Session.State == SessionState.Navigating;
            bool lost = navigating && Session.PositionState != PositionState.Found;
            instruction.text = lost ? "Position uncertain" : navigating ? Wording.Instruction(Session).Title : "Route to " + Session.Destination.Name;
            stepIcon.Kind = Wording.InstructionIcon(Session);
            stepsButton.EnableInClassList("instruction-card--warning", lost);
            SetVisible(instructionIcon, !lost);
            SetVisible(warningIcon, lost);
            string via = Session.Route.UsesStairs ? " · stairs" : Session.Route.UsesLift ? " · lift" : "";
            summary.text = lost ? "Turn instructions are paused"
                : navigating ? Wording.Instruction(Session).Detail
                : Wording.Where(Session.Venue, Session.Destination) + " · " + Wording.Metres(Session.Route.LengthMetres) + via;

            PlanPose? you = Session.PositionState == PositionState.Found ? Session.Pose : Session.LastKnownPose;
            bool rebuilt = NeedsRebuild(you);
            if (rebuilt)
            {
                builtVenue = Session.Venue;
                builtRoute = Session.Route;
                builtFloor = Session.UserFloor;
                builtPose = you;
                int? destinationFloor = Session.Route.End.Floor;
                model = MiniatureBuilder.Build(Session.Venue, Session.Route, you, Session.UserFloor, destinationFloor);
                view?.Show(model);
                MakeLabels();
            }

            bool wasShown = shown;
            UpdateActive();
            if (rebuilt || !wasShown) AfterCameraMoved();
        }

        private bool NeedsRebuild(PlanPose? you)
        {
            if (model == null || builtVenue != Session.Venue || builtRoute != Session.Route || builtFloor != Session.UserFloor) return true;
            if (you.HasValue != builtPose.HasValue) return true;
            if (!you.HasValue) return false;
            PlanPose a = you.Value, b = builtPose.Value;
            double dx = a.X - b.X, dz = a.Z - b.Z;
            return a.Floor != b.Floor || ((dx * dx) + (dz * dz)) > RebuildMetres * RebuildMetres;
        }

        /// <summary>Renders only while this screen is displayed.</summary>
        private void UpdateActive()
        {
            bool now = Session.Screen == ScreenCodes.Miniature3D && Root.style.display.value != DisplayStyle.None;
            if (now == shown) return;
            shown = now;
            if (!now)
            {
                if (pointers.Count > 0)
                {
                    pointers.Clear();
                    Session.SetViewInteraction(false);
                }
                ResetTwoFingers();
            }

            view?.SetActive(now);
            if (now) Resize();
        }

        private void Resize()
        {
            if (view == null) return;
            Rect area = viewport.contentRect;
            if (area.width < 1 || area.height < 1 || viewport.panel == null) return;

            // Pixels per UI point: the screen's height over the panel's height.
            float rootHeight = viewport.panel.visualTree.layout.height;
            float ppp = rootHeight > 1 ? Mathf.Max(1f, Screen.height / rootHeight) : 1f;
            float side = Mathf.Max(area.width, area.height) * ppp;
            if (side > MaxPictureSide) ppp *= MaxPictureSide / side;

            view.SetSize(Mathf.Max(1, Mathf.RoundToInt(area.width * ppp)), Mathf.Max(1, Mathf.RoundToInt(area.height * ppp)));
            picture.image = view.Picture;
            AfterCameraMoved();
        }

        private void OnPointerDown(PointerDownEvent e)
        {
            // Floating 2D/3D buttons live over the viewport; their taps must not start an orbit.
            for (VisualElement target = e.target as VisualElement; target != null && target != viewport; target = target.parent)
                if (target is Button) return;
            pointers[e.pointerId] = e.position;
            viewport.CapturePointer(e.pointerId);
            Session.SetViewInteraction(true);
            ResetTwoFingers();
            e.StopPropagation();
        }

        private void OnPointerMove(PointerMoveEvent e)
        {
            if (!pointers.TryGetValue(e.pointerId, out Vector2 before)) return;
            Vector2 now = e.position;
            if (pointers.Count == 1)
            {
                view?.Pan(now - before, viewport.contentRect.size);
            }
            else if (pointers.Count >= 2)
            {
                Vector2 other = default;
                foreach (KeyValuePair<int, Vector2> entry in pointers)
                {
                    if (entry.Key == e.pointerId) continue;
                    other = entry.Value;
                    break;
                }

                Vector2 was = before - other, isNow = now - other;
                if (was.magnitude > 4f && isNow.magnitude > 4f)
                {
                    float scale = isNow.magnitude / was.magnitude;
                    float twist = Vector2.SignedAngle(was, isNow); // UI y runs down, so positive is clockwise on screen
                    float lift = (now.y - before.y) / 2f;            // the middle between the fingers moves half as far
                    bool countedTwist = false;
                    if (twoFingers == TwoFingers.Undecided)
                    {
                        pinchSoFar += Mathf.Abs(Mathf.Log(scale)) * 100f;
                        twistSoFar += twist;
                        countedTwist = true;
                        tiltSoFar += lift;
                        bool sideBySide = Mathf.Abs(isNow.x) > Mathf.Abs(isNow.y);
                        if (sideBySide && Mathf.Abs(tiltSoFar) > DecideAfterPoints && pinchSoFar < 6f && Mathf.Abs(twistSoFar) < 6f) twoFingers = TwoFingers.Tilt;
                        else if (pinchSoFar > 6f || Mathf.Abs(twistSoFar) > 6f) twoFingers = TwoFingers.PinchAndTwist;
                    }

                    if (twoFingers == TwoFingers.Tilt)
                    {
                        view?.Tilt(lift);
                    }
                    else if (twoFingers == TwoFingers.PinchAndTwist)
                    {
                        view?.Zoom(1f / scale);
                        if (!countedTwist) twistSoFar += twist;
                        if (!twisting && Mathf.Abs(twistSoFar) > TwistFromDegrees) twisting = true;
                        if (twisting) view?.Rotate(twist);
                    }
                }
            }

            pointers[e.pointerId] = now;
            AfterCameraMoved();
            e.StopPropagation();
        }

        private void Release(int pointerId)
        {
            bool removed = pointers.Remove(pointerId);
            if (viewport.HasPointerCapture(pointerId)) viewport.ReleasePointer(pointerId);
            if (removed && pointers.Count == 0) Session.SetViewInteraction(false);
            ResetTwoFingers();
        }

        private void ResetTwoFingers()
        {
            twoFingers = TwoFingers.Undecided;
            twistSoFar = tiltSoFar = pinchSoFar = 0f;
            twisting = false;
        }

        /// <summary>A label for each floor, and one over the destination.</summary>
        private void MakeLabels()
        {
            foreach (var entry in labels) entry.Label.RemoveFromHierarchy();
            labels.Clear();
            if (model == null) return;

            foreach (MiniatureLabel l in model.Labels)
            {
                AddLabel(l.Text, l.X, l.Y, l.Z, l.Strong ? "miniature-floor miniature-floor--you" : "miniature-floor", false);
            }

            Route route = Session.Route;
            foreach ((int floor, double elevation) in model.Floors)
            {
                if (floor != route.End.Floor) continue;
                AddLabel(Session.Destination.Name, route.End.X, elevation + 3.2, -route.End.Z, "miniature-destination", true);
            }
        }

        private void AddLabel(string text, double x, double y, double z, string classes, bool centred)
        {
            var label = new Label(text) { pickingMode = PickingMode.Ignore };
            foreach (string c in classes.Split(' ')) label.AddToClassList(c);
            labelLayer.Add(label);
            labels.Add((label, x, y, z, centred));
        }

        private void AfterCameraMoved()
        {
            picture.MarkDirtyRepaint();
            Rect area = viewport.contentRect;
            // Labels never cover each other: a label that would overlap one already placed moves down.
            placedLabels.Clear();
            foreach (var entry in labels)
            {
                Vector2 p = default;
                bool visible = view != null && view.TryProject(entry.X, entry.Y, entry.Z, out p) && p.x >= 0 && p.x <= 1 && p.y >= 0 && p.y <= 1;
                entry.Label.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
                if (!visible) continue;

                // Floor labels sit just above their slab's corner; the destination's name is centred over its marker.
                float width = EstimatedWidth(entry.Label); // build 30: the destination's name too, by its own size
                width = Mathf.Min(width, Mathf.Max(1, area.width - 16));
                float x = p.x * area.width, y = p.y * area.height;
                var box = new Rect(entry.Centred ? x - (width / 2) : x - 4, y - 22, width, LabelHeight);
                for (int tries = 0; tries < 8 && Overlaps(box, placedLabels); tries++) box.y += LabelHeight + 2;
                box.x = Mathf.Clamp(box.x, 8, Mathf.Max(8, area.width - width - 8));
                box.y = Mathf.Clamp(box.y, 8, Mathf.Max(8, area.height - LabelHeight - 8));
                placedLabels.Add(box);
                entry.Label.style.maxWidth = Mathf.Max(1, area.width - 16);
                entry.Label.style.left = box.x;
                entry.Label.style.top = box.y;
            }
        }

        /// <summary>The label's laid-out width, or before its first layout its text measured in its own font (build 30).</summary>
        private static float EstimatedWidth(Label label)
        {
            float laidOut = label.resolvedStyle.width;
            if (laidOut > 1f && !float.IsNaN(laidOut)) return laidOut;
            return RouteView.Measure(label, label.text, new Vector2((label.text?.Length ?? 0) * 7f + 16f, LabelHeight)).x;
        }

        private static bool Overlaps(Rect box, List<Rect> placed)
        {
            foreach (Rect other in placed)
            {
                if (box.Overlaps(other)) return true;
            }

            return false;
        }
    }
}
