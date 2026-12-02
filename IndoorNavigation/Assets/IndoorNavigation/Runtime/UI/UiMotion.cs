using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.UIElements;
using UnityEngine.UIElements.Experimental;

namespace IndoorNavigation.UI
{
    /// <summary>
    /// The app's motion (build 29): screens, overlays, cards and folds come in and go out smoothly.
    ///
    /// How it runs:
    /// - Each motion is a UI Toolkit value animation (<c>experimental.animation.Start</c>) that writes
    ///   inline styles for a fixed time and then clears them, so the element's own USS applies again.
    ///   Build 28's entrances added a USS class and removed it a frame later; the panel did not always
    ///   resolve the first state before the class went, so the transition often never ran.
    /// - Entrances and exits animate only <c>opacity</c> and <c>translate</c>. Neither lays the panel out
    ///   again (Unity: transforms avoid layout; opacity has a fast path), so they cost a few repaints.
    /// - A fold animates its height, because what is below it has to move. That lays the panel out for
    ///   the fold's 0.22 s, and then never again.
    /// - With Reduce Motion on (iOS Accessibility), nothing slides or grows: elements only fade
    ///   (Apple: replace motion with "a dissolve, highlight fade, or color shift").
    ///
    /// <see cref="Running"/> tells the power budget that something is moving, so the app draws every
    /// frame until it ends.
    /// </summary>
    public static class UiMotion
    {
#if UNITY_IOS && !UNITY_EDITOR
        [DllImport("__Internal")] private static extern int INUI_ReduceMotion();
#endif

        /// <summary>A screen or card coming in.</summary>
        public const int EnterMilliseconds = 220;

        /// <summary>An overlay's sheet sliding up.</summary>
        public const int SheetMilliseconds = 260;

        /// <summary>Something going out: a little quicker than coming in.</summary>
        public const int ExitMilliseconds = 160;

        /// <summary>A fold opening or closing.</summary>
        public const int FoldMilliseconds = 220;

        /// <summary>How far a screen or card rises as it comes in, in panel points.</summary>
        public const float Rise = 10f;

        /// <summary>How far an overlay's sheet slides up.</summary>
        public const float SheetRise = 36f;

        private static readonly Dictionary<VisualElement, ValueAnimation<float>> running =
            new Dictionary<VisualElement, ValueAnimation<float>>();

        private static readonly Dictionary<VisualElement, Action> finish = new Dictionary<VisualElement, Action>();

        private static readonly Dictionary<VisualElement, IVisualElementScheduledItem> measuring =
            new Dictionary<VisualElement, IVisualElementScheduledItem>();

        private static readonly Dictionary<VisualElement, EventCallback<GeometryChangedEvent>> measureCallbacks =
            new Dictionary<VisualElement, EventCallback<GeometryChangedEvent>>();

        /// <summary>How often, and how many times, a fold whose rectangle did not change is checked for its height.</summary>
        private const long MeasurePollMilliseconds = 32;
        private const int MeasurePolls = 6;

        private static readonly HashSet<VisualElement> leaving = new HashSet<VisualElement>();

        /// <summary>Value glides that move something other than an element's look (a scroll offset), by owner.</summary>
        private static readonly Dictionary<VisualElement, Glide> tweens = new Dictionary<VisualElement, Glide>();

        private sealed class Glide
        {
            public ValueAnimation<float> Animation;
            public Action Finish;
        }

        /// <summary>True while any motion runs.</summary>
        public static bool Running => running.Count > 0 || measuring.Count > 0 || tweens.Count > 0;

        /// <summary>True while <paramref name="element"/> is moving.</summary>
        public static bool IsMoving(VisualElement element) =>
            element != null && (running.ContainsKey(element) || measuring.ContainsKey(element));

        /// <summary>True while <paramref name="element"/> is going out (<see cref="Exit"/>, <see cref="Collapse"/>).</summary>
        public static bool IsLeaving(VisualElement element) => element != null && leaving.Contains(element);

        /// <summary>The system's Reduce Motion setting (iOS); off in the Editor.</summary>
        public static bool ReduceMotion
        {
            get
            {
#if UNITY_IOS && !UNITY_EDITOR
                return INUI_ReduceMotion() != 0;
#else
                return false;
#endif
            }
        }

        /// <summary>Fades <paramref name="element"/> in while it rises by <paramref name="rise"/> points (negative: drops in).</summary>
        public static void Enter(VisualElement element, float rise = Rise, int milliseconds = EnterMilliseconds)
        {
            if (!CanAnimate(element)) return;
            if (ReduceMotion) rise = 0;
            Run(element, milliseconds, (e, t) =>
            {
                e.style.opacity = t;
                e.style.translate = new Translate(0, rise * (1 - t), 0);
            }, () => ClearLook(element));
        }

        /// <summary>An overlay coming in: its scrim fades while its sheets slide up.</summary>
        public static void EnterOverlay(VisualElement overlay)
        {
            if (!CanAnimate(overlay)) return;
            float rise = ReduceMotion ? 0 : SheetRise;
            List<VisualElement> sheets = Sheets(overlay);
            Run(overlay, SheetMilliseconds, (e, t) =>
            {
                e.style.opacity = Mathf.Clamp01(t * 1.6f); // the scrim is in before the sheet settles
                foreach (VisualElement sheet in sheets) sheet.style.translate = new Translate(0, rise * (1 - t), 0);
            }, () =>
            {
                overlay.style.opacity = StyleKeyword.Null;
                foreach (VisualElement sheet in sheets) sheet.style.translate = StyleKeyword.Null;
            });
        }

        /// <summary>
        /// Fades <paramref name="element"/> out, then hides it (display none) and calls <paramref name="done"/>.
        /// Showing it again before then stops the exit (<see cref="Stop"/>).
        /// </summary>
        public static void Exit(VisualElement element, Action done = null, int milliseconds = ExitMilliseconds)
        {
            // Only something on screen goes out slowly; one that was never laid out (a sheet hidden as it
            // is built, or on a hidden screen) just hides.
            if (!CanAnimate(element) || !OnScreen(element))
            {
                if (element != null) element.style.display = DisplayStyle.None;
                done?.Invoke();
                return;
            }

            float fall = ReduceMotion ? 0 : Rise * 0.6f;
            List<VisualElement> sheets = element.ClassListContains("overlay") ? Sheets(element) : null;
            float sheetFall = ReduceMotion ? 0 : SheetRise;
            Run(element, milliseconds, (e, t) =>
            {
                e.style.opacity = 1 - t;
                if (sheets == null) e.style.translate = new Translate(0, fall * t, 0);
                else foreach (VisualElement sheet in sheets) sheet.style.translate = new Translate(0, sheetFall * t, 0);
            }, () =>
            {
                element.style.display = DisplayStyle.None;
                ClearLook(element);
                if (sheets != null) foreach (VisualElement sheet in sheets) sheet.style.translate = StyleKeyword.Null;
                done?.Invoke();
            });
            leaving.Add(element);
        }

        /// <summary>
        /// Opens a fold: <paramref name="element"/> is shown and grows from no height to its own, fading in;
        /// what is below it moves down with it. <paramref name="done"/> runs when it is open.
        /// </summary>
        public static void Expand(VisualElement element, Action done = null)
        {
            if (element == null) return;
            Stop(element);
            element.style.display = DisplayStyle.Flex;
            if (!CanAnimate(element) || ReduceMotion)
            {
                Enter(element, 0, EnterMilliseconds);
                done?.Invoke();
                return;
            }

            // Its height is known only after a layout pass. It is measured out of the flow (absolute, at the
            // width it will have, invisible), so nothing below jumps while it is measured.
            float width = element.parent != null ? element.parent.contentRect.width : -1f;
            if (!(width > 0))
            {
                Enter(element, 0, EnterMilliseconds);
                done?.Invoke();
                return;
            }

            element.style.position = Position.Absolute;
            element.style.width = width - element.resolvedStyle.marginLeft - element.resolvedStyle.marginRight;
            element.style.visibility = Visibility.Hidden;
            finish[element] = () =>
            {
                ClearMeasure(element);
                ClearFold(element);
                done?.Invoke();
            };
            element.RegisterCallback<DetachFromPanelEvent>(OnDetached);

            // Build 30: measure only once the panel has laid the fold out. Build 29 read its height on the next
            // scheduler tick, which can come before the layout pass of the same frame: the first time, the fold
            // had never been laid out, its height read 0, and it jumped open instead of growing.
            // The layout pass raises GeometryChangedEvent when the fold's rectangle changes; if it does not
            // change (the same size as when it was last open), a short poll reads the height it already has.
            int polls = 0;
            EventCallback<GeometryChangedEvent> laidOut = null;
            void Measure()
            {
                if (!measuring.ContainsKey(element)) return;
                EndMeasure(element);
                finish.Remove(element);
                float height = element.layout.height;
                ClearMeasure(element);
                element.style.overflow = Overflow.Hidden;
                Grow(element, height, done);
            }

            laidOut = e => { if (e.newRect.height > 0) Measure(); };
            element.RegisterCallback(laidOut);
            measureCallbacks[element] = laidOut;
            measuring[element] = element.schedule.Execute(() =>
            {
                polls++;
                // Two polls (64 ms) span at least one layout pass at 30 fps, so a height read here is current.
                if ((element.layout.height > 0 && polls >= 2) || polls >= MeasurePolls) Measure();
            }).StartingIn(MeasurePollMilliseconds).Every(MeasurePollMilliseconds);
        }

        /// <summary>Closes a fold: it shrinks to no height while fading, then is hidden. <paramref name="done"/> runs at the end.</summary>
        public static void Collapse(VisualElement element, Action done = null)
        {
            if (element == null) return;
            Stop(element);
            float height = element.layout.height;
            if (!CanAnimate(element) || ReduceMotion || float.IsNaN(height) || height <= 0)
            {
                Exit(element, done);
                return;
            }

            element.style.overflow = Overflow.Hidden;
            Run(element, FoldMilliseconds, (e, t) =>
            {
                e.style.overflow = Overflow.Hidden;
                e.style.height = height * (1 - t);
                e.style.opacity = 1 - Mathf.Clamp01(t * 1.5f);
            }, () =>
            {
                element.style.display = DisplayStyle.None;
                ClearFold(element);
                done?.Invoke();
            });
            leaving.Add(element);
        }

        /// <summary>
        /// Ends <paramref name="element"/>'s motion at once, in its final state: an entrance shows it, an exit
        /// or a collapse hides it.
        /// </summary>
        public static void Complete(VisualElement element)
        {
            if (element == null) return;
            finish.TryGetValue(element, out Action end);
            if (measuring.ContainsKey(element))
            {
                EndMeasure(element);
                Forget(element);
                end?.Invoke();
                return;
            }

            if (!running.TryGetValue(element, out ValueAnimation<float> animation)) return;
            Forget(element);
            animation.Stop();
            end?.Invoke();
        }

        /// <summary>Ends every running motion at once, in its final state (for screenshots and layout checks).</summary>
        public static void CompleteAll()
        {
            var elements = new List<VisualElement>(running.Keys);
            elements.AddRange(measuring.Keys);
            foreach (VisualElement element in elements) Complete(element);
            foreach (VisualElement owner in new List<VisualElement>(tweens.Keys))
            {
                Glide glide = tweens[owner];
                tweens.Remove(owner);
                glide.Animation.Stop();
                glide.Finish();
            }
        }

        /// <summary>
        /// Glides a value from <paramref name="from"/> to <paramref name="to"/> with the same easing as every other
        /// motion, for things that are not an element's look (4d's strip scrolling to the chosen card).
        /// <paramref name="step"/> gets each value; <paramref name="done"/> runs when it arrives. One glide per
        /// <paramref name="owner"/>: a new one replaces the old.
        /// </summary>
        public static void Tween(VisualElement owner, float from, float to, int milliseconds, Action<float> step, Action done = null)
        {
            if (owner == null) return;
            StopTween(owner);
            if (owner.panel == null)
            {
                step(to);
                done?.Invoke();
                return;
            }

            var glide = new Glide { Finish = () => { step(to); done?.Invoke(); } };
            glide.Animation = owner.experimental.animation.Start(from, to, milliseconds, (e, v) => step(v)).Ease(Easing.OutCubic);
            tweens[owner] = glide;
            owner.RegisterCallback<DetachFromPanelEvent>(OnTweenDetached);
            glide.Animation.OnCompleted(() =>
            {
                if (!tweens.TryGetValue(owner, out Glide current) || current != glide) return;
                tweens.Remove(owner);
                done?.Invoke();
            });
        }

        /// <summary>True while <paramref name="owner"/> has a glide running (<see cref="Tween"/>).</summary>
        public static bool IsGliding(VisualElement owner) => owner != null && tweens.ContainsKey(owner);

        /// <summary>Stops <paramref name="owner"/>'s glide where it is.</summary>
        public static void StopTween(VisualElement owner)
        {
            if (owner == null || !tweens.TryGetValue(owner, out Glide glide)) return;
            tweens.Remove(owner); // first, so the animation's own completion does nothing
            glide.Animation.Stop();
        }

        private static void OnTweenDetached(DetachFromPanelEvent e)
        {
            if (!(e.currentTarget is VisualElement owner) || !tweens.TryGetValue(owner, out Glide glide)) return;
            tweens.Remove(owner);
            owner.UnregisterCallback<DetachFromPanelEvent>(OnTweenDetached);
            glide.Animation.Stop();
            glide.Finish();
        }

        /// <summary>
        /// Stops <paramref name="element"/>'s motion where it is and clears what it wrote, so the element looks
        /// as its USS says. Used before a new motion starts on the same element, or when it is shown again
        /// during its exit.
        /// </summary>
        public static void Stop(VisualElement element)
        {
            if (element == null) return;
            if (measuring.ContainsKey(element))
            {
                EndMeasure(element);
                finish.Remove(element);
                ClearMeasure(element);
            }

            if (!running.TryGetValue(element, out ValueAnimation<float> animation)) return;
            Forget(element);
            animation.Stop();
            ClearLook(element);
            ClearFold(element);
            if (element.ClassListContains("overlay"))
                foreach (VisualElement sheet in Sheets(element)) sheet.style.translate = StyleKeyword.Null;
        }

        private static void Grow(VisualElement element, float height, Action done)
        {
            if (float.IsNaN(height) || height <= 0)
            {
                ClearFold(element);
                ClearLook(element);
                done?.Invoke();
                return;
            }

            element.style.height = 0;
            Run(element, FoldMilliseconds, (e, t) =>
            {
                e.style.overflow = Overflow.Hidden;
                e.style.height = height * t;
                e.style.opacity = Mathf.Clamp01((t - 0.25f) / 0.75f); // the content shows once there is room for it
            }, () =>
            {
                ClearFold(element);
                ClearLook(element);
                done?.Invoke();
            });
        }

        private static void Run(VisualElement element, int milliseconds, Action<VisualElement, float> step, Action end)
        {
            Stop(element);
            step(element, 0);
            ValueAnimation<float> animation = element.experimental.animation
                .Start(0f, 1f, milliseconds, step)
                .Ease(Easing.OutCubic);
            running[element] = animation;
            finish[element] = end;
            element.RegisterCallback<DetachFromPanelEvent>(OnDetached); // registering twice is a no-op
            animation.OnCompleted(() =>
            {
                // Stop() and Complete() forget the animation first, so only a motion that ran to its end
                // gets here with itself still registered.
                if (!running.TryGetValue(element, out ValueAnimation<float> current) || current != animation) return;
                Forget(element);
                end?.Invoke();
            });
        }

        /// <summary>An element taken off the panel stops ticking: it takes its end state, so nothing waits on it.</summary>
        private static void OnDetached(DetachFromPanelEvent e)
        {
            if (e.currentTarget is VisualElement element) Complete(element);
        }

        private static void Forget(VisualElement element)
        {
            element.UnregisterCallback<DetachFromPanelEvent>(OnDetached);
            running.Remove(element);
            finish.Remove(element);
            leaving.Remove(element);
        }

        /// <summary>An element that is not on a panel, or not shown, cannot animate: it just takes its end state.</summary>
        private static bool CanAnimate(VisualElement element) =>
            element != null && element.panel != null && element.style.display != DisplayStyle.None;

        private static bool OnScreen(VisualElement element)
        {
            Rect box = element.worldBound;
            return !float.IsNaN(box.height) && box.height > 0 && box.width > 0;
        }

        private static void ClearLook(VisualElement element)
        {
            element.style.opacity = StyleKeyword.Null;
            element.style.translate = StyleKeyword.Null;
        }

        /// <summary>Stops waiting for a fold's layout: its poll and its layout callback.</summary>
        private static void EndMeasure(VisualElement element)
        {
            if (measuring.TryGetValue(element, out IVisualElementScheduledItem poll)) poll.Pause();
            measuring.Remove(element);
            if (measureCallbacks.TryGetValue(element, out EventCallback<GeometryChangedEvent> laidOut)) element.UnregisterCallback(laidOut);
            measureCallbacks.Remove(element);
        }

        private static void ClearMeasure(VisualElement element)
        {
            element.style.position = StyleKeyword.Null;
            element.style.width = StyleKeyword.Null;
            element.style.visibility = StyleKeyword.Null;
        }

        private static void ClearFold(VisualElement element)
        {
            element.style.height = StyleKeyword.Null;
            element.style.overflow = StyleKeyword.Null;
            element.style.opacity = StyleKeyword.Null;
        }

        /// <summary>
        /// An overlay's sheets. A sheet the keyboard lifted keeps that lift's inline transition on translate
        /// (<see cref="KeyboardAvoidance"/>); it is cleared here, or it would lag every frame this motion writes.
        /// </summary>
        private static List<VisualElement> Sheets(VisualElement overlay)
        {
            var sheets = new List<VisualElement>();
            foreach (VisualElement child in overlay.Children())
            {
                if (!child.ClassListContains("sheet")) continue;
                child.style.transitionProperty = StyleKeyword.Null;
                child.style.transitionDuration = StyleKeyword.Null;
                child.style.transitionTimingFunction = StyleKeyword.Null;
                sheets.Add(child);
            }

            return sheets;
        }
    }
}
