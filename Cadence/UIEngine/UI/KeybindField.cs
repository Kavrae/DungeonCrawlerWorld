using Engine.Text;
using FontStashSharp;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using UIEngine.Input;
using UIEngine.UI.ColorPalettes;

namespace UIEngine.UI;

/// <summary>A key or mouse button the user can change: pressed, it waits for one and hands it to its owner.</summary>
/// <remarks>
/// While it waits it takes every key, Tab and Escape included, and the middle and side mouse buttons wherever the cursor is, so none
/// of them does anything else. A modifier key alone goes on waiting for the key to go with it. Escape, a left or right press outside
/// the field or losing focus stops the wait and changes nothing. A key the owner refuses shows why, and the wait goes on. The field
/// shows only what SetBinding gives it: the owner decides whether the key chosen is used.
/// </remarks>
public sealed class KeybindField(ElementServices services) : PressableElement(services), ILightDismissable
{
    public const string WaitingText = "Press a key...";
    public const string NoKeyText = "No key";

    private UiLayerStack _layers = null!;
    private Func<InputBinding, FormattedText?> _whyRefused = static _ => null;
    private Label _label = null!;

    /// <summary>Raised with a key that wasn't refused, once the wait is over.</summary>
    public event Action<InputBinding>? KeyChosen;

    /// <summary>Raised after the field starts or stops waiting for a key.</summary>
    public event Action? WaitingChanged;

    /// <summary>What the field shows while it isn't waiting.</summary>
    public InputBinding Binding { get; private set; } = InputBinding.None;

    /// <summary>Whether the key is shown in grey, as one the owner gets from elsewhere.</summary>
    public bool IsDimmed { get; private set; }

    public bool IsWaiting { get; private set; }

    /// <summary>What the field says now: its key, that it has none, that it waits, or why the last key was refused.</summary>
    public string Text => _label.Text;

    public override bool IsTabStop => Enabled;

    bool ILightDismissable.IsOpen => IsWaiting;

    public override void Build(Element? parent, ElementOptions options)
    {
        base.Build(parent, options);

        Binding = InputBinding.None;
        IsDimmed = false;
        IsWaiting = false;
        BorderStyle = BorderStyle.Outset;
        FocusChanged += _ =>
        {
            if (!IsFocused)
            {
                StopWaiting();
            }
        };
    }

    /// <summary>Called once, after CreateElement and before Initialize.</summary>
    /// <param name="layers">The layers the field is on, for a press outside it to stop the wait.</param>
    /// <param name="whyRefused">Why a key can't be used, in a few words; null when it can.</param>
    public void Configure(UiLayerStack layers, SpriteFontBase font, Func<InputBinding, FormattedText?> whyRefused)
    {
        _layers = layers;
        _whyRefused = whyRefused;
        _label = ElementPoolService.CreateElement<Label>(this, new ElementOptions
        {
            Layout = new ElementLayoutOptions { RelativePosition = Vector2.Zero, DisplayMode = ElementDisplayMode.Fill },
        });
        _label.IsCentered = true;
        _label.ShowsFullTextWhenCut = true;
        _label.SetFont(font);
        AddChild(_label);
        ShowBinding();
    }

    /// <param name="isDimmed">IsDimmed from now on.</param>
    public void SetBinding(InputBinding binding, bool isDimmed = false)
    {
        Binding = binding;
        IsDimmed = isDimmed;
        if (!IsWaiting)
        {
            ShowBinding();
        }
    }

    bool ILightDismissable.CountsAsInside(Element element) => element == this;

    void ILightDismissable.Dismiss() => StopWaiting();

    protected override bool OnContentClickAction(Point mousePosition)
    {
        OnActivated();
        return true;
    }

    protected override void OnActivated()
    {
        if (IsWaiting)
        {
            return;
        }

        IsWaiting = true;
        _layers.OpenLightDismiss(this);
        ShowText(WaitingText, WindowPalette.ControlLabelTextColor);
        ApplyBorderStyle();
        WaitingChanged?.Invoke();
    }

    protected override bool OnKeyPressAction(Keys key)
    {
        if (!IsWaiting)
        {
            if (key != Keys.Enter || !Enabled)
            {
                return base.OnKeyPressAction(key);
            }

            OnActivated();
            return true;
        }

        if (key == Keys.Escape)
        {
            StopWaiting();
        }
        else if (key != Keys.None && !IsModifier(key))
        {
            Offer(InputBinding.Of(key, InputModifiers));
        }

        return true;
    }

    protected override bool OnActionButtonPressAction(MouseButton button)
    {
        if (!IsWaiting)
        {
            return base.OnActionButtonPressAction(button);
        }

        Offer(InputBinding.Of(button, InputModifiers));
        return true;
    }

    protected internal override Rectangle? FocusBorderRectangle => Rectangle;

    protected override void OnPressedChanged() => ApplyBorderStyle();

    protected internal override void OnClosed()
    {
        IsWaiting = false;
        _layers?.CloseLightDismiss(this);
        base.OnClosed();
    }

    private void Offer(InputBinding binding)
    {
        if (_whyRefused(binding) is { } reason)
        {
            ShowText(reason, WindowPalette.WarningTextColor);
            return;
        }

        StopWaiting();
        KeyChosen?.Invoke(binding);
    }

    private void StopWaiting()
    {
        if (!IsWaiting)
        {
            return;
        }

        IsWaiting = false;
        _layers.CloseLightDismiss(this);
        ShowBinding();
        ApplyBorderStyle();
        WaitingChanged?.Invoke();
    }

    private void ShowBinding()
    {
        var color = Binding.IsNone ? WindowPalette.WarningTextColor : WindowPalette.ControlLabelTextColor;
        ShowText(Binding.IsNone ? NoKeyText : InputBindingText.LongNameOf(Binding), IsDimmed ? WindowPalette.DimmedLabelTextColor : color);
    }

    private void ShowText(FormattedText text, Color color)
    {
        _label.TextColor = color;
        _label.SetText(text);
    }

    private void ApplyBorderStyle() => BorderStyle = IsPressed || IsWaiting ? BorderStyle.Inset : BorderStyle.Outset;

    private static bool IsModifier(Keys key) => key is Keys.LeftControl or Keys.RightControl or Keys.LeftShift or Keys.RightShift
        or Keys.LeftAlt or Keys.RightAlt or Keys.LeftWindows or Keys.RightWindows;
}
