namespace Presentation.UI.Content;

/// <summary>A button at the right end of a CurrencyRowContent.</summary>
/// <param name="Width">Its width, taken from the row's currency amounts whether or not it is shown, so they never move.</param>
/// <param name="GetState">What it shows now, asked every update.</param>
/// <param name="Pressed">What a press does.</param>
/// <param name="StacksLargeAmounts">Whether the button leaves the row too narrow for amounts past four digits, which then take a row each.</param>
public sealed record CurrencyRowButton(float Width, Func<CurrencyRowButtonState> GetState, Action Pressed, bool StacksLargeAmounts = true);

/// <summary>What a CurrencyRowButton shows at one moment.</summary>
public readonly record struct CurrencyRowButtonState(string Label, bool IsEnabled, bool IsShown = true);
