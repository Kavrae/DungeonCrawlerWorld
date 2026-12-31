namespace Game.Characters;

/// <summary>The character a game plays, by CharacterIdentity.Id, from a "--character=3f9a1c7e" command-line argument; with none, the most recently played.</summary>
public static class CharacterArgument
{
    public const string ArgumentPrefix = "--character=";

    /// <summary>The ID args give, or null when they give none.</summary>
    public static string? Parse(IEnumerable<string> args) =>
        args.FirstOrDefault(static arg => arg.StartsWith(ArgumentPrefix, StringComparison.OrdinalIgnoreCase)) is { } argument
            ? argument[ArgumentPrefix.Length..].Trim().ToLowerInvariant()
            : null;
}
