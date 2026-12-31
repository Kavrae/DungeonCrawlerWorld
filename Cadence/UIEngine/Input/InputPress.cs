using Microsoft.Xna.Framework.Input;

namespace UIEngine.Input;

/// <summary>A key or a mouse button as it is pressed, whatever modifiers are held with it: exactly one of the two.</summary>
public readonly record struct InputPress(Keys? Key, MouseButton? Button)
{
    public static implicit operator InputPress(Keys key) => new(key, null);

    public static implicit operator InputPress(MouseButton button) => new(null, button);
}
