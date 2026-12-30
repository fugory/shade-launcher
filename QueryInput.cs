using System;
using I = System.Windows.Input;
using Key = System.Windows.Input.Key;
using Mods = System.Windows.Input.ModifierKeys;

partial class Shade
{
    // Selection is logical. Keep focus and the native editing/IME pipeline on Query.
    bool composing, wakeSpace;
    Mods wakeModifiers;
    enum QueryAction { Edit, Handled, Open, Reveal, Elevated, Fresh, Close }

    void BeginQueryInput(int hotkey)
    {
        composing = false;
        // MOD_ALT and MOD_SHIFT have the same values as the WPF flags.
        wakeModifiers = (Mods)hotkey & (Mods.Alt | Mods.Shift) & I.Keyboard.Modifiers;
        wakeSpace = hotkey != 0 && GetAsyncKeyState(32) < 0;
    }

    void ReleaseWakeKey(Key key)
    {
        if (key == Key.LeftAlt || key == Key.RightAlt)
            wakeModifiers &= ~Mods.Alt;
        if (key == Key.LeftShift || key == Key.RightShift)
            wakeModifiers &= ~Mods.Shift;
        if (key == Key.Space)
            wakeSpace = false;
    }

    void TrackComposition(int msg)
    {
        if (msg == 0x10D) // WM_IME_STARTCOMPOSITION
            composing = true;
        else if (msg == 0x10E || msg == 8) // WM_IME_ENDCOMPOSITION / WM_KILLFOCUS
            composing = false;
    }

    void InitQueryInput()
    {
        // WPF text services can deliver composition without a legacy IME message.
        I.TextCompositionManager.AddPreviewTextInputStartHandler(box, (s, e) =>
        {
            if (e.TextComposition.AutoComplete == I.TextCompositionAutoComplete.Off)
                composing = true;
        });
        I.TextCompositionManager.AddPreviewTextInputUpdateHandler(box, (s, e) => composing = true);
        box.PreviewTextInput += (s, e) => composing = false;
        box.LostKeyboardFocus += (s, e) => composing = false;
        box.PreviewMouseDown += (s, e) => ReturnToEditing();
        panel.PreviewKeyDown += (s, e) =>
        {
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            var action = QueryKey(key, I.Keyboard.Modifiers, e.IsRepeat);
            if (action == QueryAction.Edit)
                return;
            e.Handled = true;
            if (action == QueryAction.Close)
                HidePanel();
            else if (action != QueryAction.Handled)
                Launch(action == QueryAction.Elevated, action == QueryAction.Reveal,
                       action == QueryAction.Fresh);
        };
    }

    void ReturnToEditing()
    {
        if (!explicitSelection)
            return;
        explicitSelection = false;
        if (box.Text.Length != 0 && pos != 0)
        {
            pos = offset = 0;
            Render();
        }
    }

    QueryAction QueryKey(Key key, Mods held, bool repeat)
    {
        wakeModifiers &= held;
        Mods mods = held & ~wakeModifiers;
        if (composing || key == Key.ImeProcessed || key == Key.DeadCharProcessed)
        {
            emptyDeleteAt = null;
            return QueryAction.Edit;
        }
        if (DoubleDelete(key, repeat, Environment.TickCount))
            return QueryAction.Close;
        if (key == Key.Escape)
            return QueryAction.Close;
        if (key == Key.D && mods == Mods.Control)
        {
            if (!repeat)
            {
                waitingForDrop = !waitingForDrop;
                view = 0;
                box.Clear();
                Search();
            }
            return QueryAction.Handled;
        }
        if (key == Key.V && mods == Mods.Control && PasteImage())
            return QueryAction.Handled;

        if (key == Key.Enter)
        {
            if (repeat || needsReselect || hits.Count == 0 || waitingForDrop)
                return QueryAction.Handled;
            switch (mods)
            {
            case Mods.None: return QueryAction.Open;
            case Mods.Alt: return QueryAction.Reveal;
            case Mods.Control: return QueryAction.Elevated;
            case Mods.Shift: return QueryAction.Fresh;
            default: return QueryAction.Edit;
            }
        }
        if (key == Key.Space)
        {
            if (wakeSpace && repeat)
                return QueryAction.Handled;
            wakeSpace = false;
            if (mods != Mods.None)
                return QueryAction.Edit;
            if (SpaceOpens())
                return repeat ? QueryAction.Handled : QueryAction.Open;
            return box.Text.Length == 0 ? QueryAction.Handled : QueryAction.Edit;
        }
        if (key == Key.Tab && (mods == Mods.None || mods == Mods.Shift))
        {
            if (!waitingForDrop && hits.Count > 0)
            {
                if (needsReselect)
                    MoveBy(0);
                else if (!explicitSelection)
                    explicitSelection = true;
                else
                    MoveBy(mods == Mods.Shift ? -1 : 1);
            }
            return QueryAction.Handled;
        }
        if ((key == Key.Up || key == Key.Down) && mods == Mods.None)
        {
            if (!waitingForDrop)
                Navigate(key == Key.Up ? -1 : 1, repeat);
            return QueryAction.Handled;
        }
        if (key == Key.Left || key == Key.Right)
        {
            if (mods == Mods.None && (explicitSelection || (needsReselect && box.Text.Length == 0)) && hits.Count > 0)
            {
                MoveBy(key == Key.Left ? -1 : 1);
                return QueryAction.Handled;
            }
            ReturnToEditing();
        }
        if (key == Key.Home || key == Key.End || key == Key.Back || key == Key.Delete ||
            (key == Key.A && mods == Mods.Control))
            ReturnToEditing();
        return QueryAction.Edit;
    }
}
