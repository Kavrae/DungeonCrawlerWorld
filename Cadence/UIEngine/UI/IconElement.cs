using FontStashSharp;
using Microsoft.Xna.Framework;
using UIEngine.Fonts;
using UIEngine.Rendering;
using UIEngine.UI.Chrome;
using UIEngine.UI.ColorPalettes;

namespace UIEngine.UI;

/// <summary>A plain icon: a sprite by Guid, else a coloured glyph, drawn through SpriteOrGlyphRenderer to fill its content area.</summary>
/// <remarks>
/// No badge, glow or border of its own: a details row's item icon, a browser row's icon and symbols, a button's picture. The sprite is looked up again whenever the manifest is replaced (SpriteSheetService.SpritesVersion), so an icon shows a sprite edit without being rebuilt.
/// The glyph's font is a fraction of the icon's height (FontChrome.IconGlyphFontFraction) unless one is given. Inside a
/// disabled pressable control, sprite and glyph are both greyed.
/// </remarks>
public sealed class IconElement(ElementServices services, SpriteSheetService spriteSheetService) : Element(services)
{
    private Guid? _spriteId;
    private int _resolvedForSpritesVersion;
    private SpriteView? _sprite;
    private string _glyph = string.Empty;
    private Color _glyphColor;
    private FontStashTextMeasurer _glyphFontMeasurer = null!;

    /// <summary>The glyph shown when the sprite isn't in the manifest.</summary>
    public string Glyph => _glyph;

    public Color GlyphColor => _glyphColor;

    public override void Build(Element? parent, ElementOptions options)
    {
        base.Build(parent, options);

        CanUserFocus = false;
    }

    /// <summary>Shows spriteId's sprite when the manifest has it, else glyph in glyphColor, sized for an icon iconSize across.</summary>
    public void Configure(Guid? spriteId, string glyph, Color glyphColor, Vector2 iconSize) =>
        Configure(spriteId, glyph, glyphColor, FontService.GetFont((int)(iconSize.Y * FontChrome.IconGlyphFontFraction)));

    /// <summary>Shows spriteId's sprite when the manifest has it, else glyph in glyphColor drawn in glyphFont.</summary>
    public void Configure(Guid? spriteId, string glyph, Color glyphColor, SpriteFontBase glyphFont)
    {
        _spriteId = spriteId;
        ResolveSprite();
        _glyph = glyph;
        _glyphColor = glyphColor;
        _glyphFontMeasurer = FontService.GetTextMeasurer(glyphFont);
    }

    public override void DrawContent(GameTime gameTime)
    {
        if (_resolvedForSpritesVersion != spriteSheetService.SpritesVersion)
        {
            ResolveSprite();
        }

        var isDisabled = PressableElement.IsHeldByDisabledControl(this);
        SpriteOrGlyphRenderer.Draw(Render.Batch, spriteSheetService, _sprite, _glyphFontMeasurer, _glyph, isDisabled ? WindowPalette.DisabledContentColor : _glyphColor, Vector2.Zero, ContentSize, SpriteFit.Contain, isDisabled ? WindowPalette.DisabledContentColor : Color.White);
    }

    private void ResolveSprite()
    {
        _sprite = spriteSheetService.Sprites.FirstOrNull(_spriteId);
        _resolvedForSpritesVersion = spriteSheetService.SpritesVersion;
    }
}
