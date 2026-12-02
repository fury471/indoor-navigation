using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.UIElements;

namespace IndoorNavigation.UI
{
    /// <summary>
    /// Keeps the focused text field above the software keyboard (build 28). The fields edit inline
    /// (<see cref="ScreenPresenter.ConfigureInput"/>), so iOS's keyboard would otherwise cover a field near
    /// the bottom, such as 3's "Add a detail" or the report sheet's note.
    ///
    /// How it moves:
    /// - The native bridge reads UIKit's keyboard notifications: the part of the screen the keyboard will
    ///   cover, and its animation's duration.
    /// - The field's container (the nearest <c>.keyboard-lift</c>, else its sheet, else the field's row)
    ///   is moved up with <c>translate</c>, by exactly the overlap plus a small gap, with a USS transition
    ///   of the keyboard's duration. It rides up and down with the keyboard.
    /// - A <c>.keyboard-pad</c> scroll view on the same screen gets the same space at its bottom, so what
    ///   was above the field stays reachable.
    ///
    /// Why this is cheap:
    /// - translate is a transform, so the panel does not lay out again while it animates.
    /// - The bridge is read only while a field has focus or the keyboard is still going down, at most 30
    ///   times a second. Otherwise nothing runs.
    /// </summary>
    public sealed class KeyboardAvoidance
    {
#if UNITY_IOS && !UNITY_EDITOR
        [DllImport("__Internal")] private static extern float INUI_KeyboardCover();
        [DllImport("__Internal")] private static extern float INUI_KeyboardDuration();
#endif

        /// <summary>Space left between the field and the top of the keyboard, in panel points.</summary>
        public const float Gap = 10f;

        private const long PollMilliseconds = 33;
        public const string LiftClass = "keyboard-lift";
        public const string PadClass = "keyboard-pad";
        public const string MovingClass = "keyboard-moving";
        private const float NoKeyboard = 1e9f;

        private readonly VisualElement root;
        private readonly IVisualElementScheduledItem poll;
        private VisualElement lifted;
        private ScrollView padded;
        private float cover = -1;
        private float lift;

        private KeyboardAvoidance(VisualElement root)
        {
            this.root = root;
            poll = root.schedule.Execute(Update).Every(PollMilliseconds);
            poll.Pause();
            root.RegisterCallback<FocusInEvent>(e => { if (IsField(e.target as VisualElement)) Start(); }, TrickleDown.TrickleDown);
            root.RegisterCallback<FocusOutEvent>(e => { if (IsField(e.target as VisualElement)) Start(); }, TrickleDown.TrickleDown);
        }

        /// <summary>Starts watching the panel's text fields. Call once, on the root of the app's panel.</summary>
        public static KeyboardAvoidance Attach(VisualElement root) => root == null ? null : new KeyboardAvoidance(root);

        /// <summary>The part of the screen's height the keyboard covers, 0 to 1 (0 off iOS: the Editor has none).</summary>
        public static float Cover()
        {
#if UNITY_IOS && !UNITY_EDITOR
            return Mathf.Clamp01(INUI_KeyboardCover());
#else
            return TouchScreenKeyboard.visible ? Mathf.Clamp01(TouchScreenKeyboard.area.height / Mathf.Max(1, Screen.height)) : 0f;
#endif
        }

        private static float Duration()
        {
#if UNITY_IOS && !UNITY_EDITOR
            float d = INUI_KeyboardDuration();
            return d > 0.05f && d < 1f ? d : 0.25f;
#else
            return 0.25f;
#endif
        }

        private void Start()
        {
            cover = -1; // read again at once
            poll.Resume();
        }

        private void Update()
        {
            VisualElement field = FocusedField();
            float now = Cover();
            if (field == null && now <= 0.001f && lifted == null)
            {
                poll.Pause();
                return;
            }

            if (Mathf.Abs(now - cover) < 0.002f && (field == null || Owner(field) == lifted)) return;
            cover = now;
            float panelHeight = root.panel?.visualTree.layout.height ?? 0;
            if (panelHeight <= 0) return;
            float keyboardTop = panelHeight * (1 - now);

            VisualElement target = field != null && now > 0.001f ? Owner(field) : null;
            if (target != lifted) Release();
            if (target == null) return;

            // The field's bottom where it would be without the lift, so moving it does not feed back.
            float bottom = field.worldBound.yMax - CurrentLift(target);
            float needed = Mathf.Max(0, bottom + Gap - keyboardTop);
            Apply(target, needed, Duration(), keyboardTop);
        }

        private void Apply(VisualElement target, float amount, float seconds, float keyboardTop = NoKeyboard)
        {
            lifted = target;
            lift = amount;
            var time = new List<TimeValue> { new TimeValue(seconds, TimeUnit.Second) };
            target.style.transitionProperty = new List<StylePropertyName> { new StylePropertyName("translate") };
            target.style.transitionDuration = time;
            target.style.transitionTimingFunction = new List<EasingFunction> { new EasingFunction(EasingMode.EaseOutCubic) };
            // Back down: the inline value is cleared, so the element's own USS (a sheet's entrance) applies again.
            if (amount > 0) target.style.translate = new Translate(0, -amount, 0);
            else target.style.translate = StyleKeyword.Null;
            target.EnableInClassList(MovingClass, amount > 0);

            // The scroll view keeps what the keyboard or the lifted row now hides within reach.
            padded = ScreenOf(target)?.Q<ScrollView>(className: PadClass);
            if (padded != null)
            {
                bool showing = keyboardTop < NoKeyboard;
                float hidden = showing ? Mathf.Max(amount, padded.worldBound.yMax - keyboardTop) : 0;
                padded.contentContainer.style.paddingBottom = Mathf.Max(0, hidden);
                // A conversation (3) keeps its latest lines in view; a list keeps its place.
                ScrollView view = padded;
                if (amount > 0) view.schedule.Execute(() => view.scrollOffset = new Vector2(0, NoKeyboard));
            }
        }

        private void Release()
        {
            if (lifted == null) return;
            Apply(lifted, 0, Duration());
            if (padded != null) padded.contentContainer.style.paddingBottom = StyleKeyword.Null;
            lifted = null;
            padded = null;
            lift = 0;
        }

        private float CurrentLift(VisualElement target) => target == lifted ? lift : 0;

        private VisualElement FocusedField()
        {
            var focused = root.panel?.focusController?.focusedElement as VisualElement;
            for (VisualElement e = focused; e != null; e = e.parent)
                if (e is TextField) return e.resolvedStyle.display == DisplayStyle.None ? null : e;
            return null;
        }

        private static bool IsField(VisualElement element)
        {
            for (VisualElement e = element; e != null; e = e.parent)
                if (e is TextField) return true;
            return false;
        }

        /// <summary>What moves with the field: its <c>.keyboard-lift</c>, else its sheet, else its row.</summary>
        private static VisualElement Owner(VisualElement field)
        {
            for (VisualElement e = field.parent; e != null; e = e.parent)
            {
                if (e.ClassListContains(LiftClass) || e.ClassListContains("sheet")) return e;
                if (e.ClassListContains("screen")) break;
            }

            return field.parent ?? field;
        }

        private static VisualElement ScreenOf(VisualElement element)
        {
            for (VisualElement e = element; e != null; e = e.parent)
                if (e.ClassListContains("screen")) return e;
            return null;
        }
    }
}
