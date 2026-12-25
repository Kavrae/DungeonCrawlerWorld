using Engine.Text;
using FontStashSharp;
using Microsoft.Xna.Framework;
using System.Runtime.CompilerServices;
using TextStyle = Engine.Text.TextStyle;

namespace UIEngine.Fonts;

/// <summary>Measures text in one FontStashSharp font -- widths, as Engine.Text's layout asks for them, and each glyph's ink centre -- and lays text out in it.</summary>
/// <remarks>
/// FontStashSharp measures a string or a StringBuilder but not a span, so a span is copied into one reused
/// StringBuilder and measured there (TextFace) -- no allocation per measurement. One instance per regular font, from
/// FontService.GetTextMeasurer; not thread-safe, like the font itself.
/// </remarks>
/// <param name="createFace">Makes the face of a regular font's size that is bold, italic, both or neither.</param>
public sealed class FontStashTextMeasurer(SpriteFontBase font, Func<SpriteFontBase, bool, bool, TextFace> createFace) : ITextMeasurer
{
    /// <summary>This font's faces, by bold + 2 x italic; each made the first time it is asked for.</summary>
    private readonly TextFace?[] _faces = new TextFace?[4];

    /// <summary>How many strings' ink centres are kept before all are forgotten: text that keeps changing (a count, a price) would otherwise be kept for the session.</summary>
    internal const int MaximumKeptInkCenters = 2048;

    private const int RecentInkCenterSlots = 256;

    // TextBounds is a pure function of the font and the exact string, and the same glyphs repeat every frame across
    // the visible map, so each is measured once.
    private readonly Dictionary<string, Vector2> _inkCentersAtOrigin = [];

    // The same string instance is asked for every frame it is drawn, so it is found here by reference before its
    // characters are hashed for the dictionary.
    private readonly (string? Text, Vector2 InkCenter)[] _recentInkCenters = new (string? Text, Vector2 InkCenter)[RecentInkCenterSlots];

    /// <summary>How many strings' ink centres are kept now.</summary>
    internal int KeptInkCenterCount => _inkCentersAtOrigin.Count;

    /// <summary>The regular font this measures, and whose faces it has.</summary>
    public SpriteFontBase Font { get; } = font;

    /// <summary>The face emphasis is drawn in: regular, bold, italic or both, whatever else it holds.</summary>
    public TextFace GetFace(TextEmphasis emphasis)
    {
        var isBold = (emphasis & TextEmphasis.Bold) != 0;
        var isItalic = (emphasis & TextEmphasis.Italic) != 0;
        ref var face = ref _faces[(isBold ? 1 : 0) + (isItalic ? 2 : 0)];
        return face ??= createFace(Font, isBold, isItalic);
    }

    public float MeasureWidth(ReadOnlySpan<char> text, TextEmphasis emphasis = TextEmphasis.None) => GetFace(emphasis).MeasureWidth(text);

    public float MeasureOverhang(TextEmphasis emphasis) => GetFace(emphasis).Overhang;

    /// <summary>A square as tall as a line, so an icon never makes its line taller.</summary>
    public float IconWidth { get; } = MathF.Ceiling(font.LineHeight);

    /// <summary>text laid out in this font, each line as tall as the regular font's own.</summary>
    /// <remarks>For something kept; what a draw asks for each frame goes through a TextLayoutCache.</remarks>
    /// <param name="baseStyle">The style of what shows the text, which its own styles are inside.</param>
    public TextLayout LayOut(FormattedText text, float maximumWidth, TextLayoutMode mode, TextStyle baseStyle = default) =>
        TextLayout.Create(text, this, Font.LineHeight, maximumWidth, mode, baseStyle);

    /// <summary>How wide text is drawn on one line.</summary>
    /// <param name="baseStyle">See LayOut.</param>
    public float MeasureLineWidth(FormattedText text, TextStyle baseStyle = default) =>
        LayOut(text, float.PositiveInfinity, TextLayoutMode.SingleLine, baseStyle).DrawnWidth;

    /// <summary>How thick an underline or a strikethrough is.</summary>
    public float DecorationThickness { get; } = System.Math.Max(1f, MathF.Round(font.FontSize / 14f));

    /// <summary>How far down its line the top of an underline is: just below the baseline, over a letter's descender.</summary>
    public float UnderlineY => GetFace(TextEmphasis.None).BaselineY + 1f;

    /// <summary>How far down its line the top of a strikethrough is: through the middle of a lower-case letter.</summary>
    public float StrikethroughY => GetFace(TextEmphasis.None).BaselineY - MathF.Round((_lowerCaseHeight + DecorationThickness) / 2f);

    private readonly float _lowerCaseHeight = MeasureLowerCaseHeight(font);

    private static float MeasureLowerCaseHeight(SpriteFontBase font)
    {
        var bounds = font.TextBounds("x", Vector2.Zero, null, 0f, 0f);
        return bounds.Y2 - bounds.Y;
    }

    /// <summary>The centre of everything a one-line layout inks, drawn at (0, 0); (0, 0) when it draws nothing.</summary>
    /// <remarks>GetInkCenterAtOrigin for text in more than one face. An icon counts as its whole square, whatever is drawn in it. Not kept: the caller keeps it with the layout.</remarks>
    public Vector2 MeasureInkCenter(TextLayout textLayout)
    {
        var segments = textLayout.Segments;
        if (segments.IsEmpty)
        {
            return Vector2.Zero;
        }

        var regularBaselineY = GetFace(TextEmphasis.None).BaselineY;
        var (left, top, right, bottom) = (float.MaxValue, float.MaxValue, float.MinValue, float.MinValue);
        foreach (var segment in segments)
        {
            if (segment.Style.Icon is not null)
            {
                left = System.Math.Min(left, segment.X);
                top = System.Math.Min(top, 0f);
                right = System.Math.Max(right, segment.X + segment.Width);
                bottom = System.Math.Max(bottom, textLayout.LineHeight);
                continue;
            }

            var face = GetFace(segment.Style.Emphasis);
            var inkBounds = face.GetInkBounds(segment.Text);
            var baselineShift = regularBaselineY - face.BaselineYOf(segment.Text);
            left = System.Math.Min(left, segment.X + inkBounds.X);
            top = System.Math.Min(top, inkBounds.Y + baselineShift);
            right = System.Math.Max(right, segment.X + inkBounds.X2);
            bottom = System.Math.Max(bottom, inkBounds.Y2 + baselineShift);
        }

        return new Vector2((left + right) / 2f, (top + bottom) / 2f);
    }

    /// <summary>Letters reaching the font's highest ascender and lowest descender, whose ink spans every line of text in it.</summary>
    private const string LineInkReference = "Hbdfghjklpqy";

    /// <summary>The vertical centre of the band any line in this font inks, ascenders to descenders, if drawn at (0,0) -- one value per font, so text centred on it keeps one baseline whichever letters it holds.</summary>
    public float LineInkCenterYAtOrigin => GetInkCenterAtOrigin(LineInkReference).Y;

    /// <summary>The centre of glyph's tight ink bounding box if drawn at (0,0) -- TextBounds translates linearly with position, so this alone is enough to centre it in any footprint.</summary>
    public Vector2 GetInkCenterAtOrigin(string glyph)
    {
        ref var recent = ref _recentInkCenters[RuntimeHelpers.GetHashCode(glyph) & (RecentInkCenterSlots - 1)];
        if (ReferenceEquals(recent.Text, glyph))
        {
            return recent.InkCenter;
        }

        if (!_inkCentersAtOrigin.TryGetValue(glyph, out var inkCenter))
        {
            if (_inkCentersAtOrigin.Count >= MaximumKeptInkCenters)
            {
                _inkCentersAtOrigin.Clear();
                Array.Clear(_recentInkCenters);
            }

            var bounds = Font.TextBounds(glyph, Vector2.Zero, null, 0f, 0f);
            inkCenter = new Vector2((bounds.X + bounds.X2) / 2f, (bounds.Y + bounds.Y2) / 2f);
            _inkCentersAtOrigin[glyph] = inkCenter;
        }

        recent = (glyph, inkCenter);
        return inkCenter;
    }
}
