namespace SpriteFormat;

/// <summary>One of a sprite's sizes: the same picture made to be drawn Pixels large, and the cell that holds it.</summary>
/// <param name="Pixels">The cell's longer edge, in pixels of its sheet.</param>
public sealed record SpriteManifestSize(int Pixels, SpriteManifestCell Cell);
