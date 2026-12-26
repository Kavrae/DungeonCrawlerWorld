namespace Workshop.Editing;

/// <summary>How a record looks: its glyph and glyph colour, and its sprite, named for the warning that another record looks the same.</summary>
public readonly record struct ContentAppearance(Guid Id, string Name, string Glyph, uint GlyphColor, Guid? SpriteId);

/// <summary>Where a record's look is held: the keys of its glyph and its sprite, which a warning that it looks like another is shown at.</summary>
public sealed record ContentAppearanceFields(string GlyphKey, string SpriteKey);
