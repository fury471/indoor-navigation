using System;
using System.Collections.Generic;
using IndoorNavigation.Core.Session;
using UnityEngine;
using UnityEngine.UIElements;

namespace IndoorNavigation.UI
{
    /// <summary>
    /// Shows exactly one screen: the one the session's state and view mode select
    /// (decision record 2). Screens never open each other; this is the only place that
    /// switches between them.
    /// </summary>
    public sealed class ScreenHost
    {
        private readonly AppSession session;
        private readonly Dictionary<string, ScreenPresenter> presenters = new Dictionary<string, ScreenPresenter>();
        private ScreenPresenter current;
        private string missingCodeReported;

        public ScreenHost(AppSession session)
        {
            this.session = session;
            session.Changed += OnSessionChanged;
        }

        /// <summary>The gap between the toast and the sheet under it.</summary>
        private const float ToastGap = 12f;

        /// <summary>
        /// Where the toast sits on a screen without a bottom sheet (the camera view): this share of the
        /// screen's height above its bottom, clear of the minimap and the buttons in the bottom corners.
        /// </summary>
        private const float ToastHeightWithoutSheet = 0.3f;

        private VisualElement toastLayer;
        private VisualElement toast;
        private NavigationIcon toastIcon;
        private Label toastText;
        private SessionNotice? toastShown;

        /// <summary>
        /// The toast (blueprint glossary: "Short message above the sheet for 3 s. Never blocks and never
        /// needs a tap."): a dark pill with an icon, just above the bottom sheet of whichever screen is
        /// showing, so it never covers the instruction card at the top. It sits over the screens, so a
        /// screen change does not cut it short, and it takes no touches.
        /// </summary>
        private KeyboardAvoidance keyboard;
        private TextEditMenu editMenu;

        /// <summary>The panel's edit menu (copy and paste), for tests.</summary>
        public TextEditMenu EditMenu => editMenu;

        public void AttachToast(VisualElement app)
        {
            toastLayer = new VisualElement { name = "toast-layer", pickingMode = PickingMode.Ignore };
            toastLayer.AddToClassList("toast-layer");
            toast = new VisualElement { name = "toast", pickingMode = PickingMode.Ignore };
            toast.AddToClassList("toast");
            toastIcon = new NavigationIcon("check", NavigationIcon.White) { pickingMode = PickingMode.Ignore };
            toastIcon.AddToClassList("toast-icon");
            toastText = new Label { pickingMode = PickingMode.Ignore };
            toastText.AddToClassList("toast-text");
            toast.Add(toastIcon);
            toast.Add(toastText);
            toastLayer.Add(toast);
            app.Add(toastLayer);
            ScreenPresenter.SetVisible(toastLayer, false);
            ScreenPresenter.AttachKeyboardGuard(app.parent ?? app);
            keyboard = KeyboardAvoidance.Attach(app.parent ?? app); // build 28: fields ride above the keyboard
            editMenu = TextEditMenu.Attach(app.parent ?? app); // build 30: copy and paste in every field
        }

        private void RenderToast()
        {
            if (toastLayer == null) return;
            bool show = session.NoticeShowing;
            ScreenPresenter.SetVisible(toastLayer, show);
            if (!show) return;
            // Placed after the screen has laid out, and again whenever the toast shows over a new screen.
            toastLayer.schedule.Execute(PlaceToast);
            if (Equals(toastShown, session.Notice)) return;
            toastShown = session.Notice;
            toastText.text = session.Notice.Value.Text;
            toastIcon.Kind = ToastIcon(session.Notice.Value.Kind);
            toastLayer.BringToFront();
            // Hide it on time even when nothing else changes in the session.
            toastLayer.schedule.Execute(RenderToast).StartingIn((long)(SessionNotice.ShowSeconds * 1000) + 50);
        }

        /// <summary>Just above the lowest visible sheet of the current screen (not a centred dialog).</summary>
        private void PlaceToast()
        {
            VisualElement app = toastLayer.parent;
            if (app == null || current == null) return;
            float top = float.NaN, lowest = float.NegativeInfinity;
            current.Root.Query(className: "sheet").ForEach(sheet =>
            {
                if (sheet.ClassListContains("dialog-sheet") || !Shown(sheet)) return;
                Rect bounds = sheet.worldBound;
                if (bounds.yMax <= lowest) return;
                lowest = bounds.yMax;
                top = bounds.yMin;
            });

            Rect area = app.worldBound;
            float bottom = float.IsNaN(top) ? area.height * ToastHeightWithoutSheet : area.yMax - top + ToastGap;
            toastLayer.style.bottom = Mathf.Clamp(bottom, ToastGap, area.height * 0.8f);
        }

        private static bool Shown(VisualElement element)
        {
            for (VisualElement e = element; e != null; e = e.parent)
                if (e.resolvedStyle.display == DisplayStyle.None) return false;
            return true;
        }

        /// <summary>The icon beside each kind of message, as in the blueprint's toasts.</summary>
        private static string ToastIcon(NoticeKind kind)
        {
            switch (kind)
            {
                case NoticeKind.Rerouted: return "reroute";
                case NoticeKind.FloorReached: return "floors";
                case NoticeKind.PositionSet: return "pin";
                case NoticeKind.ViewHold: return "hold";
                default: return "check";
            }
        }

        /// <summary>
        /// The fastest the screens are drawn again for a new pose alone (build 28): 15 times a second
        /// (every second 30 fps frame), about 9 cm at walking pace, matching WorldMapPositionSource's 10 cm
        /// pose step. Screens that do not draw a live pose skip pose-only refreshes altogether.
        /// </summary>
        public const long PoseRefreshMilliseconds = 66;

        private long lastRefreshAt = -PoseRefreshMilliseconds; // never drawn yet: the first pose draws at once
        private IVisualElementScheduledItem trailingRefresh;

        private void OnSessionChanged()
        {
            if (session.LastChangeFromPose && !ShowsLivePose()) return;
            VisualElement scheduler = toastLayer?.parent;
            long now = NowMilliseconds();
            if (!session.LastChangeFromPose || scheduler == null || now - lastRefreshAt >= PoseRefreshMilliseconds)
            {
                trailingRefresh?.Pause();
                lastRefreshAt = now;
                Refresh();
                return;
            }

            // Too soon after the last drawing: draw once more when the interval is up, with the newest pose.
            if (trailingRefresh == null)
            {
                trailingRefresh = scheduler.schedule.Execute(() =>
                {
                    lastRefreshAt = NowMilliseconds();
                    Refresh();
                });
            }

            trailingRefresh.ExecuteLater(Math.Max(1, PoseRefreshMilliseconds - (now - lastRefreshAt)));
        }

        private bool ShowsLivePose()
        {
            string code = session.Screen;
            switch (code)
            {
                case ScreenCodes.Preview:
                case ScreenCodes.Map2D:
                case ScreenCodes.OtherFloor:
                case ScreenCodes.ArGuidance:
                case ScreenCodes.Miniature3D:
                case ScreenCodes.SetOnMap:
                    return true;
                case ScreenCodes.Suggestions:
                    return session.PlacesOnMap;
                case ScreenCodes.Arrived:
                    return session.Destination?.Photo == null;
                default:
                    return false;
            }
        }

        private static long NowMilliseconds() => (long)(Time.realtimeSinceStartupAsDouble * 1000.0);

        public void Add(string screenCode, ScreenPresenter presenter)
        {
            presenters[screenCode] = presenter;
            ScreenPresenter.SetVisible(presenter.Root, false);
        }

        public void Refresh()
        {
            RenderToast();
            string code = session.Screen;
            if (!presenters.TryGetValue(code, out ScreenPresenter next))
            {
                if (missingCodeReported != code)
                {
                    Debug.LogWarning($"[IndoorNavigation] Screen {code} is not built yet; keeping the current screen.");
                    missingCodeReported = code;
                }

                return;
            }

            if (next != current)
            {
                ScreenPresenter.DismissKeyboard(current?.Root ?? next.Root);
                if (current != null) ScreenPresenter.SetVisible(current.Root, false);
                ScreenPresenter.SetVisible(next.Root, true);
                UiMotion.Enter(next.Root, UiMotion.Rise, UiMotion.EnterMilliseconds); // build 29: the new screen fades and rises in
                current = next;
                current.Shown();
            }

            current.Render();
        }
    }
}
