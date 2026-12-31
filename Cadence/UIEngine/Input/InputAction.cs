using Engine.Settings;

namespace UIEngine.Input;

/// <summary>Something the application does on a key or mouse button the user can choose: code asks for the action, never for a key.</summary>
/// <remarks>Which key it has now is InputActionMap's to say. The setting is its identity in the settings file, and says what may be bound to it.</remarks>
/// <param name="name">What the user knows it as.</param>
/// <param name="group">The heading it is listed under.</param>
public sealed class InputAction(UserSetting<InputBinding> setting, string name, string group)
{
    public UserSetting<InputBinding> Setting { get; } = setting;

    public string Name { get; } = name;

    public string Group { get; } = group;

    /// <summary>The modifiers that may be held besides its binding's own without stopping it.</summary>
    public KeyModifiers ToleratedModifiers { get; init; }

    /// <summary>Whether it works while text is being typed, when its key types nothing: a function key, or one with Ctrl.</summary>
    public bool WorksWhileTyping { get; init; }

    /// <summary>Whether it always has its default key, which nothing else can then be given.</summary>
    public bool IsFixed { get; init; }

    public override string ToString() => Name;
}
