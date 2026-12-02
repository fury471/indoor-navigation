using System;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.UIElements;

namespace IndoorNavigation.UI
{
    /// <summary>
    /// Copy and paste for every text field (build 30, decision record 24; reworked in build 32). The fields
    /// edit inline with the keyboard's own input hidden (<see cref="ScreenPresenter.ConfigureInput"/>), so
    /// iOS's edit menu never appears. This is the app's own edit menu, laid out like iOS's (Apple:
    /// <c>UIEditMenuInteraction</c> "displays a menu with edit actions, such as Copy, Cut, Paste, Select,
    /// and Select All, above or below the selection").
    ///
    /// When it opens, as iOS's does:
    /// - as soon as text in a focused field is selected, by a tap, a double tap or a drag (build 32: the
    ///   selection is watched while a field has focus, ten times a second, so it does not depend on how the
    ///   touch reached the field; on the phone build 30's long press alone never opened it);
    /// - on a double tap in a focused field, which also offers Paste in an empty field;
    /// - on a long press (0.45 s, moving less than 10 pt).
    ///
    /// Where it is drawn (build 32):
    /// - In the panel's top layer, so nothing drawn after the field (screen 2's list) covers it. Build 30
    ///   drew it inside the field, under every later element.
    /// - Above the field, or below it when the space above is under the status bar or the camera housing
    ///   (from the screen's safe area, not a fixed size), and inside the screen's side margins.
    /// - It follows the field while it is open, so it rides up with the keyboard.
    /// - Touching it changes no focus (<c>FocusController.IgnoreEvent</c>), so the field keeps the keyboard.
    ///
    /// The clipboard is iOS's general pasteboard through the native bridge. Its presence check
    /// (<c>hasStrings</c>) does not notify the user; reading it for Paste may show iOS's "Allow Paste"
    /// question, because the menu is the app's, not a system control.
    /// </summary>
    public sealed class TextEditMenu
    {
#if UNITY_IOS && !UNITY_EDITOR
        [DllImport("__Internal")] private static extern int INUI_ClipboardHasText();
        [DllImport("__Internal")] private static extern IntPtr INUI_ClipboardText();
        [DllImport("__Internal")] private static extern void INUI_SetClipboardText(byte[] utf8);
        [DllImport("__Internal")] private static extern void INUI_FreeText(IntPtr text);
#endif

        public const string MenuClass = "text-edit-menu";
        public const string BelowClass = "text-edit-menu--below";
        public const string ItemClass = "text-edit-item";
        public const string DividedClass = "text-edit-item--divided";

        /// <summary>How long a press must last to open the menu (iOS's long press is about half a second).</summary>
        public const long PressMilliseconds = 450;

        /// <summary>Two taps closer in time than this are a double tap.</summary>
        public const long DoubleTapMilliseconds = 350;

        /// <summary>A press that moves further than this is a scroll or a drag, not a long press or a tap.</summary>
        public const float SlopPoints = 10f;

        /// <summary>How often the focused field's selection is checked.</summary>
        public const long WatchMilliseconds = 100;

        /// <summary>How often the open menu follows its field (30 times a second, so it rides with the keyboard).</summary>
        public const long FollowMilliseconds = 33;

        /// <summary>Space between the field and the menu, and between the menu and the screen's sides.</summary>
        private const float Gap = 8f;

        private readonly VisualElement root;
        private readonly VisualElement menu;
        private readonly Button paste, selectAll, copy, cut;
        private readonly IVisualElementScheduledItem press;
        private readonly IVisualElementScheduledItem watch;
        private TextField pressed;
        private Vector2 pressedAt;
        private long lastTapAt = long.MinValue / 2;
        private Vector2 lastTapPosition;
        private TextField owner;
        private TextField watched;
        private RangeInt lastSelection;

        private TextEditMenu(VisualElement root)
        {
            this.root = root;
            menu = new VisualElement { name = "text-edit-menu", pickingMode = PickingMode.Position };
            menu.AddToClassList(MenuClass);
            menu.style.position = Position.Absolute;
            // Touching the menu must not move the focus away from the field, or iOS's keyboard would close.
            menu.RegisterCallback<PointerDownEvent>(KeepFocus, TrickleDown.TrickleDown);
            menu.RegisterCallback<PointerUpEvent>(KeepFocus, TrickleDown.TrickleDown);
            paste = Item("Paste", Paste);
            // After Select all the menu opens again at once, now with Copy and Cut, as iOS's does.
            selectAll = Item("Select all", field => { SelectAll(field); root.schedule.Execute(() => Open(field)); });
            copy = Item("Copy", field => Copy(field, cutting: false));
            cut = Item("Cut", field => Copy(field, cutting: true));

            press = root.schedule.Execute(OnLongPress);
            press.Pause();
            watch = root.schedule.Execute(Watch).Every(WatchMilliseconds);
            watch.Pause();
            root.RegisterCallback<PointerDownEvent>(OnPointerDown, TrickleDown.TrickleDown);
            root.RegisterCallback<PointerMoveEvent>(OnPointerMove, TrickleDown.TrickleDown);
            root.RegisterCallback<PointerUpEvent>(_ => press.Pause(), TrickleDown.TrickleDown);
            root.RegisterCallback<PointerCancelEvent>(_ => press.Pause(), TrickleDown.TrickleDown);
            root.RegisterCallback<FocusInEvent>(OnFocusIn, TrickleDown.TrickleDown);
        }

        /// <summary>Adds the menu to every text field on the panel. Call once, on the root of the app's panel.</summary>
        public static TextEditMenu Attach(VisualElement root) => root == null ? null : new TextEditMenu(root);

        /// <summary>True when <paramref name="element"/> is part of an edit menu (the keyboard guard leaves it alone).</summary>
        public static bool IsMenu(VisualElement element)
        {
            for (VisualElement e = element; e != null; e = e.parent)
                if (e.ClassListContains(MenuClass)) return true;
            return false;
        }

        /// <summary>The field whose menu is open, or null.</summary>
        public TextField Owner => owner;

        /// <summary>The menu itself (for tests and screenshots).</summary>
        public VisualElement Element => menu;

        /// <summary>Opens the menu on <paramref name="field"/> (a selection, a double tap or a long press does this).</summary>
        public void Open(TextField field)
        {
            if (field == null || field.panel == null || !field.enabledInHierarchy) return;
            Close();
            if (!IsIn(field.panel.focusController?.focusedElement as VisualElement, field)) field.Focus();
            string text = field.value ?? "";
            RangeInt selection = Selection(field);
            bool selected = selection.length > 0;
            bool canPaste = !field.isReadOnly && ClipboardHasText();
            bool canSelectAll = text.Length > 0 && selection.length < text.Length;
            bool canCopy = text.Length > 0;
            bool canCut = canCopy && !field.isReadOnly;
            if (!canPaste && !canSelectAll && !canCopy) return; // nothing to offer
            copy.text = selected ? "Copy" : "Copy all";
            cut.text = selected ? "Cut" : "Cut all";
            Show(paste, canPaste);
            Show(selectAll, canSelectAll);
            Show(copy, canCopy);
            Show(cut, canCut);
            bool first = true;
            foreach ((Button item, bool shown) in new[] { (paste, canPaste), (selectAll, canSelectAll), (copy, canCopy), (cut, canCut) })
            {
                item.EnableInClassList(DividedClass, shown && !first);
                if (shown) first = false;
            }

            owner = field;
            lastSelection = selection;
            field.RegisterCallback<ChangeEvent<string>>(OnTyped);
            watch.Every(FollowMilliseconds);
            root.Add(menu); // the panel's top layer: drawn over everything after the field
            menu.BringToFront();
            Place();
            menu.schedule.Execute(Place); // again once the menu has its own size
            UiMotion.Enter(menu, menu.ClassListContains(BelowClass) ? -6f : 6f, 140);
        }

        /// <summary>Closes the menu, if it is open.</summary>
        public void Close()
        {
            if (owner == null) return;
            owner.UnregisterCallback<ChangeEvent<string>>(OnTyped);
            UiMotion.Stop(menu);
            menu.RemoveFromHierarchy();
            owner = null;
            watch.Every(WatchMilliseconds);
        }

        /// <summary>
        /// Puts the menu above the field, or below it when the space above lies under the status bar or the
        /// camera housing, and keeps it inside the screen's sides.
        /// </summary>
        private void Place()
        {
            if (owner == null || menu.panel == null) return;
            Rect panel = root.worldBound;
            Rect field = owner.worldBound;
            float height = menu.layout.height > 1f ? menu.layout.height : 44f;
            float width = menu.layout.width > 1f ? menu.layout.width : 0f;
            bool below = field.yMin - Gap - height < panel.yMin + SafeTop(panel.height);
            menu.EnableInClassList(BelowClass, below);
            float y = below ? field.yMax + Gap : field.yMin - Gap - height;
            float x = Mathf.Clamp(field.xMin + Gap, panel.xMin + Gap, Mathf.Max(panel.xMin + Gap, panel.xMax - width - Gap));
            Vector2 local = root.WorldToLocal(new Vector2(x, y));
            menu.style.left = local.x;
            menu.style.top = local.y;
        }

        /// <summary>The height of the screen's top unsafe area (status bar, camera housing) in panel points.</summary>
        private static float SafeTop(float panelHeight)
        {
            if (Screen.height <= 0) return 0f;
            float insetPixels = Screen.height - Screen.safeArea.yMax; // safeArea's origin is the bottom-left corner
            return Mathf.Max(0f, insetPixels) * panelHeight / Screen.height;
        }

        private Button Item(string label, Action<TextField> action)
        {
            var item = new Button(() =>
            {
                TextField field = owner;
                Close();
                if (field != null) action(field);
                if (field != null) lastSelection = Selection(field); // the action's own selection does not reopen the menu
            }) { text = label, focusable = false };
            item.AddToClassList(ItemClass);
            menu.Add(item);
            return item;
        }

        private static void Show(Button item, bool show) => item.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;

        private void KeepFocus(EventBase e) => menu.panel?.focusController?.IgnoreEvent(e);

        private void OnFocusIn(FocusInEvent e)
        {
            TextField field = FieldOf(e.target as VisualElement);
            if (field == null) return;
            watched = field;
            lastSelection = Selection(field);
            watch.Resume();
        }

        /// <summary>While a field has focus: open the menu when its selection becomes non-empty; follow it while open.</summary>
        private void Watch()
        {
            TextField field = watched;
            var focused = field?.panel?.focusController?.focusedElement as VisualElement;
            if (field == null || !IsIn(focused, field) || !Shown(field))
            {
                Close();
                watched = null;
                watch.Pause();
                return;
            }

            if (owner != null)
            {
                Place();
                return;
            }

            RangeInt selection = Selection(field);
            bool changed = selection.start != lastSelection.start || selection.length != lastSelection.length;
            lastSelection = selection;
            if (changed && selection.length > 0) Open(field);
        }

        private void OnPointerDown(PointerDownEvent e)
        {
            var target = e.target as VisualElement;
            if (IsMenu(target)) return;
            Close();
            pressed = FieldOf(target);
            if (pressed == null) return;
            long now = NowMilliseconds();
            bool doubleTap = now - lastTapAt <= DoubleTapMilliseconds && Vector2.Distance(lastTapPosition, e.position) <= SlopPoints * 2;
            lastTapAt = now;
            lastTapPosition = e.position;
            pressedAt = e.position;
            if (doubleTap && IsIn(pressed.panel?.focusController?.focusedElement as VisualElement, pressed))
            {
                TextField field = pressed;
                root.schedule.Execute(() => Open(field)).StartingIn(60); // after the field has handled its own double tap
                return;
            }

            press.ExecuteLater(PressMilliseconds);
        }

        private void OnPointerMove(PointerMoveEvent e)
        {
            if (pressed != null && Vector2.Distance(pressedAt, e.position) > SlopPoints) press.Pause();
        }

        private void OnLongPress()
        {
            press.Pause();
            TextField field = pressed;
            pressed = null;
            Open(field);
        }

        private void OnTyped(ChangeEvent<string> e) => Close();

        private static long NowMilliseconds() => (long)(Time.realtimeSinceStartupAsDouble * 1000.0);

        private static void Paste(TextField field)
        {
            string clip = ClipboardText();
            if (string.IsNullOrEmpty(clip) || field.isReadOnly) return;
            RangeInt range = Selection(field);
            string text = field.value ?? "";
            int start = Mathf.Clamp(range.start, 0, text.Length);
            int end = Mathf.Clamp(range.start + range.length, start, text.Length);
            if (SelectionUnknown(field)) start = end = text.Length; // the caret's place is not known: at the end
            string pasted = text.Substring(0, start) + clip + text.Substring(end);
            if (field.maxLength > 0 && pasted.Length > field.maxLength) pasted = pasted.Substring(0, field.maxLength);
            SetText(field, pasted, Mathf.Min(start + clip.Length, pasted.Length));
        }

        private static void SelectAll(TextField field)
        {
            string text = field.value ?? "";
            TouchScreenKeyboard keyboard = field.touchScreenKeyboard;
            if (keyboard != null && keyboard.active && keyboard.canSetSelection) keyboard.selection = new RangeInt(0, text.Length);
            field.textSelection.SelectAll();
        }

        private static void Copy(TextField field, bool cutting)
        {
            string text = field.value ?? "";
            RangeInt range = Selection(field);
            if (range.length == 0) range = new RangeInt(0, text.Length); // nothing selected: the whole text
            int start = Mathf.Clamp(range.start, 0, text.Length);
            int end = Mathf.Clamp(range.start + range.length, start, text.Length);
            if (end <= start) return;
            SetClipboardText(text.Substring(start, end - start));
            if (cutting && !field.isReadOnly) SetText(field, text.Substring(0, start) + text.Substring(end), start);
        }

        /// <summary>
        /// The selected range. The field's own selection is the one drawn on screen, so it comes first; the
        /// keyboard's is used when the field shows none (build 32: build 30 preferred the keyboard's, which on
        /// the phone did not follow a selection made by touch in the field).
        /// </summary>
        private static RangeInt Selection(TextField field)
        {
            int a = field.textSelection.cursorIndex, b = field.textSelection.selectIndex;
            var shown = new RangeInt(Mathf.Min(a, b), Mathf.Abs(a - b));
            if (shown.length > 0) return shown;
            TouchScreenKeyboard keyboard = field.touchScreenKeyboard;
            if (keyboard != null && keyboard.active && keyboard.canGetSelection) return keyboard.selection;
            return shown;
        }

        private static bool SelectionUnknown(TextField field)
        {
            if (field.textSelection.cursorIndex != field.textSelection.selectIndex) return false;
            TouchScreenKeyboard keyboard = field.touchScreenKeyboard;
            return keyboard != null && keyboard.active && !keyboard.canGetSelection;
        }

        /// <summary>Sets the field's text and caret, and the keyboard's, so the keyboard does not write the old text back.</summary>
        private static void SetText(TextField field, string text, int caret)
        {
            TouchScreenKeyboard keyboard = field.touchScreenKeyboard;
            if (keyboard != null && keyboard.active)
            {
                keyboard.text = text;
                if (keyboard.canSetSelection) keyboard.selection = new RangeInt(caret, 0);
            }

            field.value = text;
            field.textSelection.cursorIndex = caret;
            field.textSelection.selectIndex = caret;
        }

        /// <summary>False when the field or a parent is hidden (its screen was left), so the menu cannot float over another screen.</summary>
        private static bool Shown(VisualElement element)
        {
            for (VisualElement e = element; e != null; e = e.parent)
                if (e.resolvedStyle.display == DisplayStyle.None) return false;
            return element.panel != null;
        }

        private static TextField FieldOf(VisualElement element)
        {
            for (VisualElement e = element; e != null; e = e.parent)
                if (e is TextField field) return field;
            return null;
        }

        private static bool IsIn(VisualElement element, VisualElement container)
        {
            for (VisualElement e = element; e != null; e = e.parent)
                if (e == container) return true;
            return false;
        }

        private static bool ClipboardHasText()
        {
#if UNITY_IOS && !UNITY_EDITOR
            return INUI_ClipboardHasText() != 0;
#else
            return !string.IsNullOrEmpty(GUIUtility.systemCopyBuffer);
#endif
        }

        private static string ClipboardText()
        {
#if UNITY_IOS && !UNITY_EDITOR
            IntPtr text = INUI_ClipboardText();
            if (text == IntPtr.Zero) return null;
            string value = Marshal.PtrToStringUTF8(text);
            INUI_FreeText(text); // the bridge returns a malloc'd copy (strdup); free it there
            return value;
#else
            return GUIUtility.systemCopyBuffer;
#endif
        }

        private static void SetClipboardText(string text)
        {
#if UNITY_IOS && !UNITY_EDITOR
            byte[] bytes = System.Text.Encoding.UTF8.GetBytes(text ?? "");
            Array.Resize(ref bytes, bytes.Length + 1);
            INUI_SetClipboardText(bytes);
#else
            GUIUtility.systemCopyBuffer = text ?? "";
#endif
        }
    }
}
