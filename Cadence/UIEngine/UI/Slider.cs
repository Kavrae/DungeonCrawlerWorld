using Engine.Text;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using UIEngine.Fonts;
using UIEngine.Input;
using UIEngine.Rendering;
using UIEngine.UI.Chrome;
using UIEngine.UI.ColorPalettes;

namespace UIEngine.UI;

/// <summary>A number between limits, chosen by dragging a thumb along a horizontal track, with the value written after it.</summary>
/// <remarks>
/// A press on the track moves the thumb there and goes on dragging it; one on the thumb picks it up where it was pressed. The wheel over the
/// slider steps it, and focused, the arrows step it, Page Up and Page Down move it by a tenth of the range, and Home and End set the limits.
/// ValueChanged follows every change, ValueCommitted only the value a gesture ends on: a drag's release, a key's release, a
/// turn of the wheel, focus leaving, or the slider closing.
/// Configure before Initialize, the usual contract.
/// </remarks>
public sealed class Slider(ElementServices services)
    : Element(services)
{
    private const int ThumbWidth = 9;
    private const int ThumbMaximumHeight = 16;
    private const int TrackHeight = 4;
    private const float ValueTextGap = 6f;
    private const float DisabledOpacity = 0.45f;
    private const int FocusBorderGap = 2;

    private readonly KeyRepeat _keyRepeat = new();
    private SliderScale _scale = new(0, 1, 1);
    private Func<double, FormattedText>? _formatValue;
    private FontStashTextMeasurer _valueTextMeasurer = null!;
    private TextLayout? _valueLayout;
    private float _valueTextReserve;
    private double _committedValue;
    private bool _isDragging;
    private bool _hasUnsettledChange;
    private int _dragPressX;
    private double _dragThumbOffset;

    public double Value { get; private set; }

    /// <summary>The value's text; WindowPalette.ControlLabelTextColor unless set.</summary>
    public Color ValueTextColor { get; set; }

    /// <summary>The track up to the thumb; WindowPalette.ToggleOnColor unless set.</summary>
    public Color AccentColor { get; set; }

    /// <summary>The text shown after the track; empty when Configure was given no formatValue.</summary>
    internal string ValueText => _valueLayout?.Text.Text ?? string.Empty;

    /// <summary>Raised with the new value at every change the player makes, each one of a drag included.</summary>
    public event Action<double>? ValueChanged;

    /// <summary>Raised with the value the player settled on, when it differs from the last one settled on.</summary>
    public event Action<double>? ValueCommitted;

    public override bool IsTabStop => Enabled;

    public override void Build(Element? parent, ElementOptions options)
    {
        base.Build(parent, options);

        ContentPadding = Vector2.Zero;
        ValueTextColor = WindowPalette.ControlLabelTextColor;
        AccentColor = WindowPalette.ToggleOnColor;
        _keyRepeat.Clear();
        _isDragging = false;
        _hasUnsettledChange = false;
        FocusChanged += _ =>
        {
            if (!IsFocused)
            {
                _keyRepeat.Clear();
                if (!_isDragging)
                {
                    Commit();
                }
            }
        };
    }

    /// <param name="formatValue">The text written after the track; null writes none. Its space is the wider of the two limits' texts, so give every value as many decimal places as they have.</param>
    /// <exception cref="ArgumentOutOfRangeException">minimum is above maximum, or step isn't above zero.</exception>
    public void Configure(double value, double minimum, double maximum, double step, Func<double, FormattedText>? formatValue = null)
    {
        _scale = new SliderScale(minimum, maximum, step);
        _formatValue = formatValue;
        _valueTextMeasurer = FontService.GetTextMeasurer(FontService.GetFont(FontChrome.DefaultFontSize));
        _valueTextReserve = formatValue is null
            ? 0f
            : MathF.Ceiling(System.Math.Max(LayOut(formatValue(minimum)).Width, LayOut(formatValue(maximum)).Width)) + ValueTextGap;
        ShowValue(_scale.Snap(value));
        _committedValue = Value;
    }

    /// <summary>Shows the value nearest to value without raising anything: the owner's own data changed.</summary>
    /// <remarks>While the player is changing the value it doesn't count as settled on, so an owner may pass back each value ValueChanged gives it, or one it allows instead, and still be told what a drag settles on.</remarks>
    public void SetValue(double value)
    {
        var snapped = _scale.Snap(value);
        if (snapped == Value)
        {
            return;
        }

        ShowValue(snapped);
        if (!_hasUnsettledChange)
        {
            _committedValue = Value;
        }
    }

    private void ShowValue(double value)
    {
        Value = value;
        _valueLayout = _formatValue is { } formatValue ? LayOut(formatValue(value)) : null;
    }

    private TextLayout LayOut(FormattedText text) => _valueTextMeasurer.LayOut(text, float.PositiveInfinity, TextLayoutMode.SingleLine);

    private void ChangeValue(double value)
    {
        if (value == Value)
        {
            return;
        }

        _hasUnsettledChange = true;
        ShowValue(value);
        ValueChanged?.Invoke(Value);
    }

    private void Commit()
    {
        _hasUnsettledChange = false;
        if (Value == _committedValue)
        {
            return;
        }

        _committedValue = Value;
        ValueCommitted?.Invoke(Value);
    }

    /// <summary>The track's area in content coordinates: the content but for the value's text.</summary>
    private Rectangle TrackArea
    {
        get
        {
            var content = LocalContentRectangle;
            return new Rectangle(0, 0, System.Math.Max(0, content.Width - (int)_valueTextReserve), content.Height);
        }
    }

    /// <summary>How far the thumb travels, in pixels.</summary>
    private double ThumbTravel => TrackArea.Width - ThumbWidth;

    /// <summary>The middle of the thumb across the track, unrounded, in content coordinates.</summary>
    private double ThumbCenterX => ThumbWidth / 2d + _scale.FractionOf(Value) * System.Math.Max(0, ThumbTravel);

    /// <summary>The thumb in content coordinates.</summary>
    internal Rectangle ThumbRectangle
    {
        get
        {
            var area = TrackArea;
            var height = System.Math.Min(ThumbMaximumHeight, area.Height);
            return new Rectangle((int)System.Math.Round(ThumbCenterX - ThumbWidth / 2d), (area.Height - height) / 2, ThumbWidth, height);
        }
    }

    protected override bool IsPointerDragHandleAt(Point position)
    {
        var local = ToContentLocal(new Vector2(position.X, position.Y));
        return Enabled && TrackArea.Contains((int)local.X, (int)local.Y);
    }

    protected override void OnPointerDragStartedAction(Point pressPosition)
    {
        var local = ToContentLocal(new Vector2(pressPosition.X, pressPosition.Y));
        _isDragging = true;
        _dragPressX = pressPosition.X;
        _dragThumbOffset = ThumbRectangle.Contains((int)local.X, (int)local.Y) ? local.X - ThumbCenterX : 0;
        MoveThumbTo(pressPosition.X);
    }

    protected override void OnPointerDragAction(Vector2 totalMouseDelta)
    {
        if (Enabled)
        {
            MoveThumbTo(_dragPressX + totalMouseDelta.X);
        }
    }

    /// <summary>A slider closed while it is being changed settles on the value it shows.</summary>
    protected internal override void OnClosing()
    {
        base.OnClosing();
        Commit();
    }

    protected override void OnPointerDragEndedAction()
    {
        _isDragging = false;
        Commit();
    }

    private void MoveThumbTo(float screenX)
    {
        if (ThumbTravel <= 0)
        {
            return;
        }

        var thumbCenterX = ToContentLocal(new Vector2(screenX, 0)).X - _dragThumbOffset;
        ChangeValue(_scale.ValueAt((thumbCenterX - ThumbWidth / 2d) / ThumbTravel));
    }

    /// <summary>Steps the value once a notch; held at a limit it still uses the wheel, so what is around it doesn't start scrolling there.</summary>
    protected override bool OnMouseWheelAction(int notches)
    {
        if (!Enabled)
        {
            return false;
        }

        if (!_isDragging)
        {
            ChangeValue(_scale.StepFrom(Value, notches));
            Commit();
        }

        return true;
    }

    /// <summary>Takes the slider's own keys, which OnHotkeysAction acts on, so nothing around it acts on them too.</summary>
    protected override bool OnKeyPressAction(Keys key) =>
        key is Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.PageUp or Keys.PageDown or Keys.Home or Keys.End || base.OnKeyPressAction(key);

    protected override void OnHotkeysAction(KeyboardState keyboardState, KeyboardState previousKeyboardState)
    {
        base.OnHotkeysAction(keyboardState, previousKeyboardState);

        if (!Enabled || _isDragging)
        {
            return;
        }

        var steps = StepsFrom(Keys.Right, 1, keyboardState) + StepsFrom(Keys.Up, 1, keyboardState)
            + StepsFrom(Keys.Left, -1, keyboardState) + StepsFrom(Keys.Down, -1, keyboardState)
            + StepsFrom(Keys.PageUp, _scale.StepsPerPage, keyboardState) + StepsFrom(Keys.PageDown, -_scale.StepsPerPage, keyboardState);
        if (steps != 0)
        {
            ChangeValue(_scale.StepFrom(Value, steps));
        }

        if (WasKeyPressed(keyboardState, previousKeyboardState, Keys.Home))
        {
            ChangeValue(_scale.Minimum);
        }

        if (WasKeyPressed(keyboardState, previousKeyboardState, Keys.End))
        {
            ChangeValue(_scale.Maximum);
        }

        if (_hasUnsettledChange && !IsAnySliderKeyDown(keyboardState))
        {
            Commit();
        }
    }

    private int StepsFrom(Keys key, int steps, KeyboardState keyboardState) => _keyRepeat.ShouldFire(key, keyboardState) ? steps : 0;

    private static bool IsAnySliderKeyDown(KeyboardState keyboardState) =>
        keyboardState.IsKeyDown(Keys.Left) || keyboardState.IsKeyDown(Keys.Right)
        || keyboardState.IsKeyDown(Keys.Up) || keyboardState.IsKeyDown(Keys.Down)
        || keyboardState.IsKeyDown(Keys.PageUp) || keyboardState.IsKeyDown(Keys.PageDown)
        || keyboardState.IsKeyDown(Keys.Home) || keyboardState.IsKeyDown(Keys.End);

    /// <summary>Around the thumb, not the whole control.</summary>
    protected internal override Rectangle? FocusBorderRectangle
    {
        get
        {
            var thumb = ThumbRectangle;
            var origin = ContentDrawOrigin;
            var onScreen = new Rectangle(thumb.X + (int)origin.X, thumb.Y + (int)origin.Y, thumb.Width, thumb.Height);
            onScreen.Inflate(FocusBorderGap, FocusBorderGap);
            return onScreen;
        }
    }

    /// <summary>The track, filled up to the thumb, the thumb, lit while hovered or dragged, and the value's text at the right.</summary>
    public override void DrawContent(GameTime gameTime)
    {
        var target = Render.Batch;
        var area = TrackArea;
        var thumb = ThumbRectangle;
        var track = new Rectangle(0, (area.Height - TrackHeight) / 2, area.Width, TrackHeight);
        target.FillRectangle(track, ShownColor(WindowPalette.ScrollbarTrackColor));
        target.FillRectangle(new Rectangle(track.X, track.Y, thumb.Center.X, TrackHeight), ShownColor(AccentColor));

        var thumbColor = _isDragging ? WindowPalette.ScrollbarThumbPressedColor
            : IsPointerOver ? WindowPalette.ScrollbarThumbHoverColor
            : WindowPalette.ScrollbarThumbColor;
        target.FillRectangle(thumb, ShownColor(thumbColor));
        var (top, bottom, left, right) = BorderThickness.GetEdgeRectangles(thumb, BorderThickness.Uniform(Vector2.One));
        BorderRenderer.Draw(target, BorderStyle.Outset, WindowPalette.BorderColor, top, bottom, left, right, Enabled ? 1f : DisabledOpacity);

        if (_valueLayout is { } valueLayout)
        {
            var position = LabelRenderer.GetRightAlignedPosition(_valueTextMeasurer.Font, valueLayout.Width, Vector2.Zero, ContentSize);
            DrawTextLayout(_valueTextMeasurer, valueLayout, position, ValueTextColor, alphaMultiplier: Enabled ? 1f : DisabledOpacity, usesTextColors: Enabled);
        }
    }

    private Color ShownColor(Color color) => Enabled ? color : WindowPalette.DisabledBackground(color);
}
