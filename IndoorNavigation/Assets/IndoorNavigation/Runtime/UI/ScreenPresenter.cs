using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using IndoorNavigation.Core.Session;
using UnityEngine;
using UnityEngine.UIElements;

namespace IndoorNavigation.UI
{
    /// <summary>
    /// Base class for the presenter of one screen (Model-View-Presenter with a passive view,
    /// Fowler 2006). The UXML file holds the layout and the USS the style; the presenter only
    /// fills in text, shows or hides parts, and forwards taps to the session as requests.
    /// </summary>
    public abstract class ScreenPresenter
    {
#if UNITY_IOS && !UNITY_EDITOR
        [DllImport("__Internal")]
        private static extern void INUI_DismissKeyboard();
#endif

        protected ScreenPresenter(VisualElement root, AppSession session)
        {
            Root = root ?? throw new ArgumentNullException(nameof(root), "A screen is missing from AppShell.uxml.");
            Session = session ?? throw new ArgumentNullException(nameof(session));
        }

        /// <summary>The screen's element in AppShell.uxml.</summary>
        public VisualElement Root { get; }

        protected AppSession Session { get; }

        /// <summary>Copies the session's current data onto the screen. Called after every change.</summary>
        public abstract void Render();

        /// <summary>Called when the screen becomes the one shown, before its <see cref="Render"/> (build 24).</summary>
        public void Shown() => OnShown();

        /// <summary>Override to refresh what may have changed while the screen was hidden.</summary>
        protected virtual void OnShown()
        {
        }

        public static void SetVisible(VisualElement element, bool visible)
        {
            if (element == null) return;
            if (!visible && ContainsFocusedTextField(element))
                DismissKeyboard(element);

            // Build 29: overlays slide in and out, .animate-in elements fade in (UiMotion). Shown again while
            // going out, an element stops where it is and stays.
            bool overlay = element.ClassListContains(OverlayClass);
            if (visible && UiMotion.IsLeaving(element)) UiMotion.Stop(element);
            bool wasHidden = element.style.display == DisplayStyle.None;
            if (!visible)
            {
                if (wasHidden || UiMotion.IsLeaving(element)) return;
                if (overlay && element.panel != null)
                {
                    UiMotion.Exit(element);
                    return;
                }

                UiMotion.Stop(element);
                element.style.display = DisplayStyle.None;
                return;
            }

            element.style.display = DisplayStyle.Flex;
            if (!wasHidden) return;
            if (overlay) UiMotion.EnterOverlay(element);
            else if (element.ClassListContains(PageClass)) UiMotion.Enter(element, UiMotion.Rise);
            else if (element.ClassListContains(AnimateInClass)) UiMotion.Enter(element, -UiMotion.Rise * 0.6f);
        }

        /// <summary>Elements with this class fade and drop in when they appear (build 28; animated by <see cref="UiMotion"/> since build 29).</summary>
        public const string AnimateInClass = "animate-in";

        /// <summary>A full-screen view over a screen (the place map): fades and rises in like a new screen.</summary>
        public const string PageClass = "animate-page";

        /// <summary>A full-screen scrim with a sheet: slides in and out (<see cref="UiMotion.EnterOverlay"/>).</summary>
        public const string OverlayClass = "overlay";

        /// <summary>
        /// Edits directly inside the styled UI Toolkit field instead of opening Unity's duplicate floating
        /// mobile input bar above the keyboard.
        /// </summary>
        public static void ConfigureInput(TextField field)
        {
            if (field == null) return;
            field.hideMobileInput = true;
        }

        /// <summary>
        /// Blurs any focused text input and tells iOS UIKit to resign first responder so the keyboard never
        /// stays on screen after choosing a row, tapping an action, or switching views.
        /// </summary>
        public static void DismissKeyboard(VisualElement context = null)
        {
            Focusable focused = context?.panel?.focusController?.focusedElement;
            if (focused is VisualElement focusedElement)
            {
                for (VisualElement e = focusedElement; e != null; e = e.parent)
                {
                    if (e is TextField tf && tf.touchScreenKeyboard != null)
                        tf.touchScreenKeyboard.active = false;
                }

                if (OwnsTextField(focusedElement))
                    focused.Blur();
            }

            context?.Query<TextField>().ForEach(tf =>
            {
                if (tf.touchScreenKeyboard != null && tf.touchScreenKeyboard.active)
                    tf.touchScreenKeyboard.active = false;
            });

#if UNITY_IOS && !UNITY_EDITOR
            INUI_DismissKeyboard();
#endif
        }

        /// <summary>
        /// Installs panel-wide keyboard hygiene: configures every <see cref="TextField"/> to edit inline and
        /// closes the keyboard whenever the user touches outside a text field while one is focused.
        /// </summary>
        public static void AttachKeyboardGuard(VisualElement root)
        {
            if (root == null) return;
            root.Query<TextField>().ForEach(ConfigureInput);
            root.RegisterCallback<PointerDownEvent>(e =>
            {
                Focusable focused = root.panel?.focusController?.focusedElement;
                if (!(focused is VisualElement focusedElement) || !OwnsTextField(focusedElement)) return;
                if (e.target is VisualElement target && (OwnsTextField(target) || TextEditMenu.IsMenu(target))) return;
                DismissKeyboard(root);
            }, TrickleDown.TrickleDown);
        }

        private static bool OwnsTextField(VisualElement element)
        {
            for (VisualElement e = element; e != null; e = e.parent)
                if (e is TextField) return true;
            return false;
        }

        private static bool ContainsFocusedTextField(VisualElement container)
        {
            Focusable focused = container?.panel?.focusController?.focusedElement;
            if (!(focused is VisualElement focusedElement) || !OwnsTextField(focusedElement)) return false;
            for (VisualElement e = focusedElement; e != null; e = e.parent)
                if (e == container) return true;
            return false;
        }

        /// <summary>Finds a named element, and says clearly which one is missing if the UXML changed.</summary>
        protected T Find<T>(string name) where T : VisualElement =>
            Root.Q<T>(name) ?? throw new InvalidOperationException($"'{name}' is missing in the screen of {GetType().Name}.");

        /// <summary>
        /// Runs a request from a button. Button handlers cannot await, so any error is
        /// written to the Console instead of being lost.
        /// </summary>
        protected static async void RunAsync(Task request)
        {
            try
            {
                await request;
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }
        }
    }
}
