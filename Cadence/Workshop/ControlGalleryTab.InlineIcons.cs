using Engine.Text;
using Microsoft.Xna.Framework;
using UIEngine.UI;
using UIEngine.UI.ColorPalettes;

namespace Workshop;

/// <summary>The gallery's examples of icons among text (FormattedTextBuilder.AppendIcon), in each kind of control that shows them.</summary>
public sealed partial class ControlGalleryTab
{
    /// <summary>A sprite no table holds, so its icon is drawn as its glyph.</summary>
    private static readonly Guid NoSpriteId = Guid.Empty;

    private static readonly string[] IconGlyphs = ["🔥", "☠", "⚡"];

    private void AddInlineIconsGroup(ref float y)
    {
        AddGroupHeading(ref y, "Icons in text");

        var iconText = BuildIconText();
        foreach (var fontSize in FormattedTextFontSizes)
        {
            AddFormattedLabel(ref y, $"Icons, {fontSize} px", iconText, label => label.SetFont(_context.UiEngine.FontService.GetFont(fontSize)), width: WideControlWidth * 1.5f);
        }

        AddFormattedLabel(ref y, "Icons, outlined", iconText, label => label.IsOutlined = true, width: WideControlWidth * 1.5f);
        AddFormattedLabel(ref y, "Icons, cut short", iconText, label => label.ShowsFullTextWhenCut = true, width: FieldWidth / 2);

        var disabledButton = Add<Button>(ref y, "Icons, disabled", new Vector2(WideControlWidth * 1.5f, RowHeight), EditableLook);
        disabledButton.SetText(iconText);
        disabledButton.Enabled = false;

        Add<TextBox>(ref y, "Icons, text box", new Vector2(WideControlWidth, RowHeight), EditableLook, box => box.SetTextShowingStart(iconText));

        var pane = Add<SplitPane>(ref y, "Icons, drag to wrap", new Vector2(WideControlWidth, RowHeight * 6), FramedLook, control => control.Configure(SplitOrientation.SideBySide, SplitSizedPane.First, 160));
        AddWrappedFormattedText(pane.FirstPane, iconText, ElementDisplayMode.Fill, Vector2.Zero);
    }

    /// <summary>Words with an icon before some of them: sprites the game has, spread through those it names icons (all of them when it names none), then one it doesn't have.</summary>
    private FormattedText BuildIconText()
    {
        var everySprite = _context.UiEngine.SpriteSheetService.Sprites.Entries;
        var namedIcons = everySprite.Where(static entry => entry.Name.Contains("Icon", StringComparison.OrdinalIgnoreCase)).ToArray();
        var sprites = namedIcons.Length > 0 ? namedIcons : everySprite;
        var spriteIds = IconGlyphs.Select((_, index) => sprites.Count == 0 ? NoSpriteId : sprites[index * sprites.Count / IconGlyphs.Length].Id).ToArray();
        var red = new TextStyle(TextEmphasis.None, TextColorReference.FromPackedRgba(new Color(208, 64, 32).PackedValue));
        var bold = new TextStyle(TextEmphasis.Bold);

        return new FormattedTextBuilder()
            .Append("Deals 12 ").AppendIcon(spriteIds[0], IconGlyphs[0], red).Append(" ").Append("incomprehensible", red)
            .Append(" damage, 3 ").AppendIcon(spriteIds[1], IconGlyphs[1], bold).Append(" ").Append("toxic", bold)
            .Append(", two together ").AppendIcon(spriteIds[2], IconGlyphs[2]).AppendIcon(spriteIds[2], IconGlyphs[2])
            .Append(" and no sprite ").AppendIcon(NoSpriteId, IconGlyphs[0], red).Append(" ").Append("fire", red)
            .Build();
    }
}
