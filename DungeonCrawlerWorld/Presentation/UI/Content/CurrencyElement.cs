using Presentation.Rendering;
using FontStashSharp;
using Game.Modules.Currency;
using Microsoft.Xna.Framework;
using Presentation.Input.DragDrop;
using UIEngine;
using UIEngine.Fonts;
using UIEngine.Input;
using UIEngine.Rendering;
using UIEngine.UI;
using UIEngine.UI.Chrome;
using UIEngine.UI.ColorPalettes;

namespace Presentation.UI.Content;

/// <summary>
/// One half of a CurrencyRowContent -- "Gold : {n} [sprite]" or "Credits : {n} [sprite]" for one
/// entity. A plain Element (not Window) -- no title/chrome needed, same reasoning
/// InventoryItemStackCell/Folder/Button use -- hoverable/draggable/right-clickable exactly like
/// InventoryItemStackCell (same fill and hover look via GridCellHighlights, highlighted while
/// IsPointerOver, OnRightClicked inherited free from Element). No
/// IsSelected/click-to-inspect concept -- hover + drag + right-click only, matching what was asked.
/// </summary>
public sealed class CurrencyElement(ElementServices services, SpriteSheetService spriteSheetService)
    : Element(services), IContentDragSource
{
    private const float IconGap = 4f;

    private SpriteFontBase _textFont = null!;
    private FontStashTextMeasurer _glyphFontMeasurer = null!;
    private int _amount;

    /// <summary>The amount as drawn and its measured size, rebuilt only when the amount, label or font changes.</summary>
    private readonly KeyedCache<(string Label, int Amount, bool ShowLabel, SpriteFontBase Font), (string Text, Vector2 Size)> _drawnText = new();

    /// <summary>The entity whose Currency this element represents -- what UiInputController's content-drag path reads as a transfer's origin entity, and what the owning CurrencyRowContent's context menu reads to decide Give vs. Take (mirrors InventoryItemStackCell.EntityId exactly).</summary>
    public int EntityId { get; private set; }

    /// <summary>Which currency this element represents -- which sprite/label it draws, and (via CurrencyMoves) which balance a drag or menu option moves.</summary>
    public CurrencyType Type { get; private set; }

    /// <summary>True (the default) draws "Gold : 10" -- Configure's own showLabel param sets this false for just "10" instead, for CurrencyRowContent's trade-window callers, the column being too narrow to spare the label. Set in Configure, not a bare settable property, so a pooled-and-reused element can't carry a stale value from its previous consumer.</summary>
    private bool _showLabel = true;

    /// <summary>The square icon's own on-screen size -- what TryBeginContentDrag uses as the drag ghost's size, not CurrentSize (this element's full "Gold : 10 [sprite]" bounds, much wider than tall): drawing the ghost at the whole element's size stretched the sprite horizontally.</summary>
    public Vector2 IconSize => new(ContentSize.Y, ContentSize.Y);

    /// <summary>Label/sprite key/glyph-fallback char/glyph-fallback color for each CurrencyType -- the one place this element switches on it, so adding a new currency here (and to CurrencyType/CurrencyComponent) is enough for this element to draw it.</summary>
    private (string Label, Guid SpriteId, string Glyph, Color GlyphColor) TypeDisplay => Type switch
    {
        CurrencyType.Gold => ("Gold", PresentationSpriteIds.Gold, "G", Color.Gold),
        CurrencyType.Credits => ("Credits", PresentationSpriteIds.Credit, "C", Color.LightBlue),
        _ => throw new ArgumentOutOfRangeException(),
    };

    /// <summary>elementSize sizes the sprite/glyph-fallback font -- same "known fixed size, not ContentSize" reasoning InventoryItemStackCell.Configure documents (this runs immediately after CreateElement, before layout has necessarily settled).</summary>
    public void Configure(int entityId, CurrencyType type, Vector2 elementSize, bool showLabel = true)
    {
        EntityId = entityId;
        Type = type;
        _showLabel = showLabel;
        _textFont = FontService.GetFont(FontChrome.DefaultFontSize);
        _glyphFontMeasurer = FontService.GetTextMeasurer(FontService.GetFont((int)(elementSize.Y * FontChrome.IconGlyphFontFraction)));
    }

    /// <summary>Called every frame by the owning CurrencyRowContent -- Currency has no version watcher, so an unconditional re-read is the simplest correct option (same cost the old CurrencyRow.Format paid every Update).</summary>
    public void SetAmount(int amount) => _amount = amount;

    protected override Color ContentBackgroundColor => WindowPalette.GridSquareBase;

    protected override void AddHighlightsUnderContent(List<ElementHighlight> highlights)
    {
        base.AddHighlightsUnderContent(highlights);
        if (IsPointerOver)
        {
            highlights.Add(GridCellHighlights.Hovered);
        }
    }

    public override void DrawContent(GameTime gameTime)
    {
        var spriteBatch = Render.Batch;

        var (label, spriteId, glyph, glyphColor) = TypeDisplay;

        var (text, textSize) = _drawnText.Get((label, _amount, _showLabel, _textFont), static key =>
        {
            var builtText = key.ShowLabel ? $"{key.Label} : {key.Amount}" : $"{key.Amount}";
            return (builtText, key.Font.MeasureString(builtText));
        });
        var textPosition = new Vector2(0, (ContentSize.Y - textSize.Y) / 2f);
        LabelRenderer.Draw(spriteBatch, _textFont, text, textPosition, WindowPalette.TitleTextColor);

        // Sits IconGap past the text's own measured width, not pinned to the element's right edge --
        // "Gold : 10" then the sprite immediately after, not stranded at the far side of the row.
        var iconPosition = new Vector2(textPosition.X + textSize.X + IconGap, 0);
        SpriteView? sprite = spriteSheetService.Sprites.TryGetFirst(spriteId, out var spriteView) ? spriteView : null;
        SpriteOrGlyphRenderer.Draw(spriteBatch, spriteSheetService, sprite, _glyphFontMeasurer, glyph, glyphColor, iconPosition, IconSize, SpriteFit.Contain, Color.White);
    }

    /// <summary>Picks up this row's currency, by the amount modifiers call for (DragPayload.WithAmountFor). The ghost is IconSize -- the square icon alone; the whole "Gold : 10 [sprite]" bounds stretched it horizontally.</summary>
    public bool TryBeginContentDrag(Point pressPosition, KeyModifiers modifiers, out ContentDragStart start)
    {
        start = new ContentDragStart(new DragPayload(DragPayloadOrigin.Currency, CurrencyType: Type, OriginEntityId: EntityId).WithAmountFor(modifiers, _amount), IconSize);
        return true;
    }
}
