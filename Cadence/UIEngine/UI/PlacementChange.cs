namespace UIEngine.UI;

/// <summary>What the user's drag changed about where an element sits.</summary>
[Flags]
public enum PlacementChange : byte
{
    None = 0,
    Position = 1,
    Size = 2,
}
