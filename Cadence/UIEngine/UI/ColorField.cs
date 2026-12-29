using System.Globalization;
using Microsoft.Xna.Framework;
using UIEngine.Rendering;
using UIEngine.UI.ColorPalettes;
using UIEngine.UI.Content;

namespace UIEngine.UI;

/// <summary>
/// A TextBox holding a colour as hex -- RRGGBB, or RRGGBBAA with alpha -- with a swatch of it at the right edge. The
/// text is read when Enter submits it or the box loses focus; text that isn't a colour puts the last one back.
/// </summary>
/// <remarks>Configure before Initialize, the usual contract; SetValue changes it afterwards without raising ValueChanged.</remarks>
public sealed class ColorField(ElementServices services, CursorTextContent? cursorTextContent = null, ContextMenuController? contextMenuController = null)
    : TextBox(services, cursorTextContent, contextMenuController)
{
    private const int SwatchInset = 2;

    public Color Value { get; private set; }

    /// <summary>Raised with the new colour when the player changes it. Not raised when the text read back to the same colour.</summary>
    public event Action<Color>? ValueChanged;

    public override void Build(Element? parent, ElementOptions options)
    {
        base.Build(parent, options);

        TextSubmitted += _ => CommitTypedText();
        FocusChanged += _ =>
        {
            if (!IsFocused)
            {
                CommitTypedText();
            }
        };
    }

    public void Configure(Color value)
    {
        Value = value;
    }

    public override void Initialize()
    {
        base.Initialize();

        SetText(Format(Value));
    }

    /// <summary>Shows value without raising ValueChanged -- the owner's own data changed.</summary>
    public void SetValue(Color value)
    {
        Value = value;
        SetText(Format(Value));
    }

    protected override bool AcceptsCharacter(char character) => char.IsAsciiHexDigit(character) || character == '#';

    public override void DrawContent(GameTime gameTime)
    {
        base.DrawContent(gameTime);

        var spriteBatch = Render.Batch;
        var side = LocalContentRectangle.Height - SwatchInset * 2;
        var swatch = new Rectangle(LocalContentRectangle.Right - SwatchInset - side, SwatchInset, side, side);
        spriteBatch.FillRectangle(swatch, WindowPalette.BorderColor);
        spriteBatch.FillRectangle(new Rectangle(swatch.X + 1, swatch.Y + 1, swatch.Width - 2, swatch.Height - 2), Color.FromNonPremultiplied(Value.R, Value.G, Value.B, Value.A));
    }

    /// <summary>Reads RRGGBB or RRGGBBAA, with or without a leading #.</summary>
    public static bool TryParse(string text, out Color color)
    {
        var digits = text.StartsWith('#') ? text[1..] : text;
        if (digits.Length is not (6 or 8) || !uint.TryParse(digits, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var packed))
        {
            color = default;
            return false;
        }

        if (digits.Length == 6)
        {
            packed = (packed << 8) | 0xFF;
        }

        color = new Color((byte)(packed >> 24), (byte)(packed >> 16), (byte)(packed >> 8), (byte)packed);
        return true;
    }

    /// <summary>#RRGGBB for an opaque colour, #RRGGBBAA otherwise.</summary>
    public static string Format(Color color) =>
        color.A == byte.MaxValue
            ? $"#{color.R:X2}{color.G:X2}{color.B:X2}"
            : $"#{color.R:X2}{color.G:X2}{color.B:X2}{color.A:X2}";

    /// <summary>Whether what is typed isn't yet the colour.</summary>
    public bool HasTypedText => OriginalText != Format(Value);

    /// <summary>Shows the colour again in place of anything typed; false when nothing was.</summary>
    public bool RevertTypedText()
    {
        if (!HasTypedText)
        {
            return false;
        }

        SetValue(Value);
        return true;
    }

    /// <summary>Takes what is typed as the colour now (text that isn't a colour shows the colour again), as leaving the field or Enter does -- for an owner that reads Value on a press that doesn't move focus.</summary>
    public void CommitTypedText()
    {
        if (TryParse(OriginalText, out var typed) && typed != Value)
        {
            Value = typed;
            ValueChanged?.Invoke(Value);
        }

        SetText(Format(Value));
    }
}
