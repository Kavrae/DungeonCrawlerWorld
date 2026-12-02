using System.Runtime.CompilerServices;

namespace Engine.Text;

/// <summary>What the compiler turns FormattedText.Format's interpolated string into: literal parts read as markup, values inserted as they are.</summary>
/// <remarks>
/// Values are formatted in the current culture, as in any interpolated string; null adds nothing. A format
/// ("{amount:N0}") is only for IFormattable values, and there is no alignment ("{name,10}"), so neither compiles for a
/// FormattedText, whose formatting it would lose. FormattedText? has its own overload for the same reason.
/// </remarks>
[InterpolatedStringHandler]
public readonly ref struct FormattedTextInterpolatedStringHandler
{
    private readonly TextMarkupParser _parser;

    /// <remarks>The compiler passes both counts; neither is needed.</remarks>
    public FormattedTextInterpolatedStringHandler(int literalLength, int formattedCount)
    {
        _parser = new TextMarkupParser(null);
    }

    public void AppendLiteral(string literal) => _parser.ReadMarkup(literal);

    public void AppendFormatted(string? value) => _parser.InsertValue(value ?? string.Empty);

    public void AppendFormatted(FormattedText value) => _parser.InsertValue(value);

    public void AppendFormatted(FormattedText? value) => _parser.InsertValue(value ?? FormattedText.Empty);

    public void AppendFormatted<TValue>(TValue value) => _parser.InsertValue(value?.ToString() ?? string.Empty);

    public void AppendFormatted<TValue>(TValue value, string? format) where TValue : IFormattable =>
        _parser.InsertValue(value?.ToString(format, null) ?? string.Empty);

    internal FormattedText Build() => _parser.Finish();
}
