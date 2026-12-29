using Engine.Settings;
using Presentation.Settings;
using UIEngine.Fonts;
using UIEngine.UI;

namespace Presentation.UI.Options;

/// <summary>The Settings window's Visual tab.</summary>
/// <remarks>While Show Floating Text is off, every other floating text control is disabled and keeps its value.</remarks>
public sealed class VisualSettingsContent(UserSettingsStore settings, ElementPoolService elementPoolService, FontService fontService)
    : SettingsTabContent(settings, PlayerSettings.Visual, elementPoolService, fontService)
{
    private const double ScaleStep = 0.1;
    private const double DurationStepSeconds = 0.5;

    public Toggle ShowFloatingText { get; private set; } = null!;

    public Toggle DamageTaken { get; private set; } = null!;

    public Toggle Healing { get; private set; } = null!;

    public Toggle Regeneration { get; private set; } = null!;

    public Toggle StatusEffects { get; private set; } = null!;

    public Toggle DodgeAndImmune { get; private set; } = null!;

    public Slider TextSize { get; private set; } = null!;

    public Slider Duration { get; private set; } = null!;

    protected override void AddRows()
    {
        AddHeading("Floating Text");
        ShowFloatingText = AddToggleRow(PlayerSettings.ShowFloatingText, "Show Floating Text", "The numbers and words that rise and fall over creatures on the map.", EnableFloatingTextControls);
        DamageTaken = AddToggleRow(PlayerSettings.ShowDamageTakenText, "Damage Taken", "Health lost to hits and to status effects such as Burning.");
        Healing = AddToggleRow(PlayerSettings.ShowHealingText, "Healing", "Health gained from potions, spells and other effects.");
        Regeneration = AddToggleRow(PlayerSettings.ShowRegenerationText, "Regeneration", "Health that comes back by itself.");
        StatusEffects = AddToggleRow(PlayerSettings.ShowStatusEffectText, "Status Effects", "Stacks of a status effect as they are added.");
        DodgeAndImmune = AddToggleRow(PlayerSettings.ShowDodgeAndImmuneText, "Dodge and Immune", "Hits dodged, and damage or status effects an immunity stopped.");
        TextSize = AddSliderRow(PlayerSettings.FloatingTextScale, "Text Size", "How large floating text is.",
            PlayerSettings.MinimumFloatingTextScale, PlayerSettings.MaximumFloatingTextScale, ScaleStep, static scale => $"{Math.Round(scale * 100)}%");
        Duration = AddSliderRow(PlayerSettings.FloatingTextSeconds, "Duration", "How long each text takes to fade out.",
            PlayerSettings.MinimumFloatingTextSeconds, PlayerSettings.MaximumFloatingTextSeconds, DurationStepSeconds, static seconds => $"{seconds:F1} s");
        OnShowValues(EnableFloatingTextControls);
    }

    private void EnableFloatingTextControls()
    {
        foreach (var control in (Element[])[DamageTaken, Healing, Regeneration, StatusEffects, DodgeAndImmune, TextSize, Duration])
        {
            control.Enabled = ShowFloatingText.IsOn;
        }
    }
}
