using System.Diagnostics.CodeAnalysis;
using Microsoft.Xna.Framework.Input;

namespace UIEngine.Input;

/// <summary>A mouse button an InputBinding can name.</summary>
public enum MouseButton : byte
{
    Left,
    Right,
    Middle,
    Side1,
    Side2,
}

/// <summary>A key or a mouse button, with the modifier keys held with it, that a user can bind something to.</summary>
/// <remarks>
/// Its text, which settings files hold, names the device: "Mouse.Left", "Key.Left" (the arrow key), "Control+Shift+Key.Q"; "None" is
/// nothing bound. What the user reads is InputBindingText's.
/// </remarks>
public sealed record InputBinding : IParsable<InputBinding>
{
    private const string KeyPrefix = "Key.";
    private const string MousePrefix = "Mouse.";
    private const char Separator = '+';
    private const string NoneText = "None";

    private static readonly KeyModifiers[] ModifiersInOrder = [KeyModifiers.Control, KeyModifiers.Shift, KeyModifiers.Alt];

    private InputBinding(Keys? key, MouseButton? button, KeyModifiers modifiers)
    {
        Key = key;
        Button = button;
        Modifiers = modifiers;
    }

    /// <summary>Nothing bound.</summary>
    public static InputBinding None { get; } = new(null, null, KeyModifiers.None);

    public bool IsNone => Key is null && Button is null;

    /// <summary>Null when it is a mouse button, or None.</summary>
    public Keys? Key { get; }

    /// <summary>Null when it is a key, or None.</summary>
    public MouseButton? Button { get; }

    public KeyModifiers Modifiers { get; }

    /// <summary>What is pressed for it, its modifiers aside.</summary>
    internal InputPress Press => new(Key, Button);

    public static InputBinding Of(Keys key, KeyModifiers modifiers = KeyModifiers.None) =>
        key == Keys.None ? throw new ArgumentException("A binding needs a key.", nameof(key)) : new(key, null, modifiers);

    public static InputBinding Of(MouseButton button, KeyModifiers modifiers = KeyModifiers.None) => new(null, button, modifiers);

    public override string ToString()
    {
        if (IsNone)
        {
            return NoneText;
        }

        var modifiers = string.Concat(ModifiersInOrder.Where(modifier => (Modifiers & modifier) != 0).Select(static modifier => $"{modifier}{Separator}"));
        return Key is { } key ? $"{modifiers}{KeyPrefix}{key}" : $"{modifiers}{MousePrefix}{Button}";
    }

    public static InputBinding Parse(string text, IFormatProvider? provider) =>
        TryParse(text, provider, out var binding) ? binding : throw new FormatException($"'{text}' isn't a key or mouse button.");

    public static bool TryParse([NotNullWhen(true)] string? text, IFormatProvider? provider, [MaybeNullWhen(false)] out InputBinding result)
    {
        result = null;
        if (text is null)
        {
            return false;
        }

        if (string.Equals(text, NoneText, StringComparison.OrdinalIgnoreCase))
        {
            result = None;
            return true;
        }

        var parts = text.Split(Separator);
        var modifiers = KeyModifiers.None;
        foreach (var part in parts[..^1])
        {
            if (!TryParseName<KeyModifiers>(part, out var modifier) || modifier == KeyModifiers.None || (modifiers & modifier) != 0)
            {
                return false;
            }

            modifiers |= modifier;
        }

        var input = parts[^1];
        if (input.StartsWith(KeyPrefix, StringComparison.OrdinalIgnoreCase) && TryParseName<Keys>(input[KeyPrefix.Length..], out var key) && key != Keys.None)
        {
            result = Of(key, modifiers);
        }
        else if (input.StartsWith(MousePrefix, StringComparison.OrdinalIgnoreCase) && TryParseName<MouseButton>(input[MousePrefix.Length..], out var button))
        {
            result = Of(button, modifiers);
        }

        return result is not null;
    }

    /// <summary>Reads one name of T, not the numbers and lists Enum.TryParse also takes.</summary>
    private static bool TryParseName<T>(string text, out T value)
        where T : struct, Enum =>
        Enum.TryParse(text, ignoreCase: true, out value) && string.Equals(Enum.GetName(value), text, StringComparison.OrdinalIgnoreCase);
}
