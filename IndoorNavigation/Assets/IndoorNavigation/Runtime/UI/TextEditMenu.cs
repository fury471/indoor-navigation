using System;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.UIElements;

namespace IndoorNavigation.UI
{
    /// <summary>
    /// Copy and paste for every text field (build 30, decision record 24). The fields edit inline with the
    /// keyboard's own input hidden (<see cref="ScreenPresenter.ConfigureInput"/>), so iOS's edit menu never
    /// appears and nothing could be pasted. This is the app's own edit menu, laid out like iOS's
    /// (Apple: <c>UIEditMenuInteraction</c> "displays a menu with edit actions, such as Copy, Cut, Paste,
    /// Select, and Select All, above or below the selection").
    ///
    /// How it behaves:
    /// - A long press (0.45 s, moving less than 10 pt) on a text field opens the menu above the field, or
    ///   below it when there is no room above.
    /// - It offers Paste when the clipboard holds text, Select all when there is text, and Copy and Cut
    ///   when there is a selection (or, as nothing can be selected by dragging here, the whole text).
    /// - Any other touch, typing, or the field losing focus closes it.
    /// - The menu is a child of the field, so touching it keeps the field focused and the keyboard up.
    ///
    /// The clipboard is iOS's general pasteboard through the native bridge. Its presence check
    /// (<c>hasStrings</c>) does not notify the user; reading it for Paste may show iOS's "Allow Paste"
    /// question the first time, because the menu is the app's, not a system control.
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

        /// <summary>A press that moves further than this is a scroll or a drag, not a long press.</summary>
        public const float SlopPoints = 10f;

        /// <summary>The menu's height plus its gap, to decide whether it fits above the field.</summary>
        private const float RoomAbove = 56f;

        private readonly VisualElement root;
        private readonly VisualElement menu;
        private readonly Button paste, selectAll, copy, cut;
        private readonly IVisualElementScheduledItem press;
        private TextField pressed;
        private Vector2 pressedAt;
        private TextField owner;

        private TextEditMenu(VisualElement root)
        {
            this.root = root;
            menu = new VisualElement { name = "text-edit-menu" };
            menu.AddToClassList(MenuClass);
            paste = Item("Paste", Paste);
            // After Select all the menu opens again at once, now with Copy and Cut, as iOS's does.
            selectAll = Item("Select all", field => { SelectAll(field); root.schedule.Execute(() => Open(field)); });
            copy = Item("Copy", field => Copy(field, cutting: false));
            cut = Item("Cut", field => Copy(field, cutting: true));

            press = root.schedule.Execute(OnLongPress);
            press.Pause();
            root.RegisterCallback<PointerDownEvent>(OnPointerDown, TrickleDown.TrickleDown);
            root.RegisterCallback<PointerMoveEvent>(OnPointerMove, TrickleDown.TrickleDown);
            root.RegisterCallback<PointerUpEvent>(_ => press.Pause(), TrickleDown.TrickleDown);
            root.RegisterCallback<PointerCancelEvent>(_ => press.Pause(), TrickleDown.TrickleDown);
            root.RegisterCallback<FocusOutEvent>(e => { if (owner != null && IsIn(e.target as VisualElement, owner)) root.schedule.Execute(CloseIfBlurred); }, TrickleDown.TrickleDown);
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

        /// <summary>Opens the menu on <paramref name="field"/> (a long press does this; tests call it directly).</summary>
        public void Open(TextField field)
        {
            if (field == null || field.panel == null || !field.enabledInHierarchy) return;
            Close();
            if (field.panel.focusController?.focusedElement == null || !IsIn(field.panel.focusController.focusedElement as VisualElement, field))
                field.Focus();
            string text = field.value ?? "";
            bool selected = Selection(field).length > 0;
            Show(paste, ClipboardHasText());
            Show(selectAll, text.Length > 0 && Selection(field).length < text.Length);
            Show(copy, text.Length > 0);
            Show(cut, text.Length > 0 && !field.isReadOnly);
            copy.text = selected ? "Copy" : "Copy all";
            cut.text = selected ? "Cut" : "Cut all";
            if (!paste.visible && !selectAll.visible && !copy.visible) return; // nothing to offer
            owner = field;
            bool first = true;
            foreach (VisualElement item in menu.Children())
            {
                item.EnableInClassList(DividedClass, item.visible && !first);
                if (item.visible) first = false;
            }

            bool below = field.worldBound.yMin - (root.panel?.visualTree.worldBound.yMin ?? 0) < RoomAbove;
            menu.EnableInClassList(BelowClass, below);
            // Above the field's top edge, or below its bottom edge: positioned against the field's own height.
            menu.style.left = 8f;
            menu.style.bottom = below ? (StyleLength)StyleKeyword.Auto : new StyleLength(Length.Percent(100));
            menu.style.top = below ? new StyleLength(Length.Percent(100)) : (StyleLength)StyleKeyword.Auto;
            field.hierarchy.Add(menu);
            field.RegisterCallback<ChangeEvent<string>>(OnTyped);
            menu.schedule.Execute(ClampToScreen);
            UiMotion.Enter(menu, below ? -6f : 6f, 140);
        }

        private void ClampToScreen()
        {
            if (owner == null || menu.panel == null) return;
            Rect panelBounds = menu.panel.visualTree.worldBound;
            Rect fieldBounds = owner.worldBound;
            Rect menuBounds = menu.worldBound;
            if (panelBounds.width < 1f || menuBounds.width < 1f) return;
            float desiredWorldX = Mathf.Clamp(fieldBounds.xMin + 8f, panelBounds.xMin + 8f, Mathf.Max(panelBounds.xMin + 8f, panelBounds.xMax - menuBounds.width - 8f));
            menu.style.left = desiredWorldX - fieldBounds.xMin;
        }

        /// <summary>Closes the menu, if it is open.</summary>
        public void Close()
        {
            if (owner == null) return;
            owner.UnregisterCallback<ChangeEvent<string>>(OnTyped);
            UiMotion.Stop(menu);
            menu.RemoveFromHierarchy();
            owner = null;
        }

        private Button Item(string label, Action<TextField> action)
        {
            var item = new Button(() =>
            {
                TextField field = owner;
                Close();
                if (field != null) action(field);
            }) { text = label, focusable = false };
            item.AddToClassList(ItemClass);
            menu.Add(item);
            return item;
        }

        private static void Show(Button item, bool show)
        {
            item.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
            item.visible = show;
        }

        private void OnPointerDown(PointerDownEvent e)
        {
            var target = e.target as VisualElement;
            if (IsMenu(target)) return;
            Close();
            pressed = FieldOf(target);
            if (pressed == null) return;
            pressedAt = e.position;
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

        private void CloseIfBlurred()
        {
            if (owner == null) return;
            var focused = owner.panel?.focusController?.focusedElement as VisualElement;
            if (!IsIn(focused, owner)) Close();
        }

        private static void Paste(TextField field)
        {
            string clip = ClipboardText();
            if (string.IsNullOrEmpty(clip) || field.isReadOnly) return;
            RangeInt range = Selection(field);
            string text = field.value ?? "";
            int start = Mathf.Clamp(range.start, 0, text.Length);
            int end = Mathf.Clamp(range.start + range.length, start, text.Length);
            if (SelectionUnknown(field)) start = end = text.Length; // the keyboard cannot say where the caret is: at the end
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

        /// <summary>The selected range: the keyboard's when it can say, else the field's own.</summary>
        private static RangeInt Selection(TextField field)
        {
            TouchScreenKeyboard keyboard = field.touchScreenKeyboard;
            if (keyboard != null && keyboard.active && keyboard.canGetSelection) return keyboard.selection;
            int a = field.textSelection.cursorIndex, b = field.textSelection.selectIndex;
            return new RangeInt(Mathf.Min(a, b), Mathf.Abs(a - b));
        }

        private static bool SelectionUnknown(TextField field)
        {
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
