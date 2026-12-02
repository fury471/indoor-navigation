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
            bool wasHidden = element.style.display == DisplayStyle.None;
            element.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (visible && wasHidden && (element.ClassListContains("overlay") || element.ClassListContains(AnimateInClass)))
                PlayIn(element, RevealingClass);
        }

        /// <summary>Elements with this class fade and slide in when they appear (build 28).</summary>
        public const string AnimateInClass = "animate-in";
        public const string RevealingClass = "revealing";

        /// <summary>
        /// A short entrance (build 28): the element starts in its <paramref name="startClass"/> state
        /// (transparent, a little lower) and the class is removed on the next frame, so the USS transition
        /// runs once. Only opacity and translate animate: neither lays out the panel again, so the cost
        /// is a few repaints, then nothing.
        /// </summary>
        public static void PlayIn(VisualElement element, string startClass)
        {
            if (element == null) return;
            element.AddToClassList(startClass);
            element.schedule.Execute(() => element.RemoveFromClassList(startClass)).StartingIn(20);
        }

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
                if (e.target is VisualElement target && OwnsTextField(target)) return;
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
