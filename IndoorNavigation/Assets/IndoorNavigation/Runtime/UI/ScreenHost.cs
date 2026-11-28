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
            session.Changed += Refresh;
        }

        private Label toast;
        private SessionNotice? toastShown;

        /// <summary>
        /// The toast (blueprint B4, E2, F, G, H): a short line at the top of whichever screen is showing,
        /// for <see cref="SessionNotice.ShowSeconds"/>, asking nothing. It sits above the screens so a
        /// screen change does not cut it short.
        /// </summary>
        public void AttachToast(VisualElement app)
        {
            toast = new Label { name = "toast", pickingMode = PickingMode.Ignore };
            toast.AddToClassList("toast");
            app.Add(toast);
            ScreenPresenter.SetVisible(toast, false);
        }

        private void RenderToast()
        {
            if (toast == null) return;
            bool show = session.NoticeShowing;
            ScreenPresenter.SetVisible(toast, show);
            if (!show || Equals(toastShown, session.Notice)) return;
            toastShown = session.Notice;
            toast.text = session.Notice.Value.Text;
            toast.BringToFront();
            // Hide it on time even when nothing else changes in the session.
            toast.schedule.Execute(RenderToast).StartingIn((long)(SessionNotice.ShowSeconds * 1000) + 50);
        }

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
                if (current != null) ScreenPresenter.SetVisible(current.Root, false);
                ScreenPresenter.SetVisible(next.Root, true);
                current = next;
            }

            current.Render();
        }
    }
}
