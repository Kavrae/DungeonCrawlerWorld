using Microsoft.Xna.Framework.Input;

namespace UIEngine.Input;

/// <summary>What a key, a mouse button or a binding is called where a user reads it.</summary>
/// <remarks>A punctuation key has the name of what it types on a US keyboard.</remarks>
public static class InputBindingText
{
    /// <summary>A binding as a sentence or a menu says it ("Ctrl+Shift+S", "Page Up"); empty for None.</summary>
    public static string LongNameOf(InputBinding binding) => binding switch
    {
        { Key: { } key } => LongNameOf(key, binding.Modifiers),
        { Button: { } button } => LongModifiersOf(binding.Modifiers) + LongNameOf(button),
        _ => string.Empty,
    };

    /// <summary>A key and its modifiers as a sentence or a menu says them.</summary>
    public static string LongNameOf(Keys key, KeyModifiers modifiers = KeyModifiers.None) => LongModifiersOf(modifiers) + LongKeyNameOf(key);

    /// <summary>A binding in as few characters as it can be told by, for the corner of an icon ("⬆1", "PgUp"); empty for None.</summary>
    public static string ShortNameOf(InputBinding binding) => binding switch
    {
        { Key: { } key } => ShortModifiersOf(binding.Modifiers) + ShortKeyNameOf(key),
        { Button: { } button } => ShortModifiersOf(binding.Modifiers) + ShortNameOf(button),
        _ => string.Empty,
    };

    private static string LongModifiersOf(KeyModifiers modifiers) =>
        ((modifiers & KeyModifiers.Control) != 0 ? "Ctrl+" : string.Empty)
        + ((modifiers & KeyModifiers.Shift) != 0 ? "Shift+" : string.Empty)
        + ((modifiers & KeyModifiers.Alt) != 0 ? "Alt+" : string.Empty);

    private static string ShortModifiersOf(KeyModifiers modifiers) =>
        ((modifiers & KeyModifiers.Control) != 0 ? "^" : string.Empty)
        + ((modifiers & KeyModifiers.Shift) != 0 ? "⬆" : string.Empty)
        + ((modifiers & KeyModifiers.Alt) != 0 ? "Alt+" : string.Empty);

    private static string LongNameOf(MouseButton button) => button switch
    {
        MouseButton.Left => "Left Button",
        MouseButton.Right => "Right Button",
        MouseButton.Middle => "Middle Button",
        MouseButton.Side1 => "Side Button 1",
        MouseButton.Side2 => "Side Button 2",
        _ => button.ToString(),
    };

    private static string ShortNameOf(MouseButton button) => button switch
    {
        MouseButton.Left => "M1",
        MouseButton.Right => "M2",
        MouseButton.Middle => "M3",
        MouseButton.Side1 => "M4",
        MouseButton.Side2 => "M5",
        _ => button.ToString(),
    };

    private static string LongKeyNameOf(Keys key) => key switch
    {
        >= Keys.NumPad0 and <= Keys.NumPad9 => $"Num {key - Keys.NumPad0}",
        Keys.Multiply => "Num *",
        Keys.Add => "Num +",
        Keys.Subtract => "Num -",
        Keys.Decimal => "Num .",
        Keys.Divide => "Num /",
        Keys.PageUp => "Page Up",
        Keys.PageDown => "Page Down",
        Keys.Back => "Backspace",
        Keys.CapsLock => "Caps Lock",
        Keys.NumLock => "Num Lock",
        Keys.PrintScreen => "Print Screen",
        _ => CommonKeyNameOf(key),
    };

    private static string ShortKeyNameOf(Keys key) => key switch
    {
        >= Keys.NumPad0 and <= Keys.NumPad9 => $"N{key - Keys.NumPad0}",
        Keys.Multiply => "N*",
        Keys.Add => "N+",
        Keys.Subtract => "N-",
        Keys.Decimal => "N.",
        Keys.Divide => "N/",
        Keys.PageUp => "PgUp",
        Keys.PageDown => "PgDn",
        Keys.Back => "Bksp",
        Keys.CapsLock => "Caps",
        Keys.NumLock => "NumLk",
        Keys.Scroll => "ScrLk",
        Keys.PrintScreen => "PrtSc",
        _ => CommonKeyNameOf(key),
    };

    private static string CommonKeyNameOf(Keys key) => key switch
    {
        >= Keys.D0 and <= Keys.D9 => (key - Keys.D0).ToString(),
        Keys.Delete => "Del",
        Keys.Insert => "Ins",
        Keys.Scroll => "Scroll Lock",
        Keys.OemTilde => "`",
        Keys.OemMinus => "-",
        Keys.OemPlus => "=",
        Keys.OemOpenBrackets => "[",
        Keys.OemCloseBrackets => "]",
        Keys.OemPipe => "\\",
        Keys.OemSemicolon => ";",
        Keys.OemQuotes => "'",
        Keys.OemComma => ",",
        Keys.OemPeriod => ".",
        Keys.OemQuestion => "/",
        _ => key.ToString(),
    };
}
