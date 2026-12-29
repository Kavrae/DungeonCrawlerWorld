using Microsoft.Xna.Framework.Graphics;

namespace UIEngine.Rendering;

/// <summary>A spritesheet a sprite is cut from: its path under the spritesheets folder, and its texture once SpriteSheetService has loaded it.</summary>
/// <remarks>
/// The manifest resolver makes one per distinct path and every sprite on that sheet shares it, so drawing reads the texture
/// from here rather than looking the path up. Two sheets are equal when their paths are, whichever instance holds the texture.
/// </remarks>
public sealed class SpriteSheet(string relativePath, bool smooth = false) : IEquatable<SpriteSheet>
{
    private readonly int _hashCode = HashCode.Combine(StringComparer.Ordinal.GetHashCode(relativePath), smooth);

    /// <summary>The sheet's path, relative to the spritesheets folder.</summary>
    public string RelativePath { get; } = relativePath;

    /// <summary>Whether the sheet is drawn smoothly (SpriteSheetRecord.Smooth): its texture has mipmaps and is sampled linearly.</summary>
    public bool Smooth { get; } = smooth;

    /// <summary>The loaded texture; null until SpriteSheetService.GetTexture first loads it.</summary>
    internal Texture2D? Texture { get; set; }

    /// <summary>Which of the texture's pixels are painted, taken as it loaded.</summary>
    internal SpritePaintMask? PaintMask { get; set; }

    /// <summary>SpriteSheetService.TexturesVersion when Texture was taken: a texture from an older version may have been forgotten, so it is looked up again.</summary>
    internal int TextureVersion { get; set; }

    public bool Equals(SpriteSheet? other) => other is not null && (ReferenceEquals(this, other) || string.Equals(RelativePath, other.RelativePath, StringComparison.Ordinal) && Smooth == other.Smooth);

    public override bool Equals(object? obj) => Equals(obj as SpriteSheet);

    public override int GetHashCode() => _hashCode;

    public override string ToString() => RelativePath;
}
