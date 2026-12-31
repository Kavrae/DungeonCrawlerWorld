using Engine.Settings;
using Game;
using Presentation.UI;
using Presentation.UI.FloatingText;
using Presentation.UI.Inventory;
using UIEngine.UI;

namespace Presentation.Settings;

/// <summary>Puts the Gameplay, Visual and Keybinds settings into effect: all of them when built, and each again as it changes.</summary>
public sealed class PlayerSettingsApplier
{
    private readonly UserSettingsStore _settings;
    private readonly MapViewState _mapViewState;
    private readonly ActionTargetingController _actionTargeting;
    private readonly ItemDetailsModeSetting _detailsMode;
    private readonly FloatingTextDisplay _floatingText;

    /// <param name="settings">The played character's, which holds PlayerSettings.Character.</param>
    public PlayerSettingsApplier(UserSettingsStore settings, MapViewState mapViewState, ActionTargetingController actionTargeting, ItemDetailsModeSetting detailsMode, FloatingTextDisplay floatingText)
    {
        _settings = settings;
        _mapViewState = mapViewState;
        _actionTargeting = actionTargeting;
        _detailsMode = detailsMode;
        _floatingText = floatingText;
        foreach (var setting in PlayerSettings.Gameplay.Concat(PlayerSettings.Visual).Concat(PlayerSettings.Keybinds))
        {
            Apply(setting);
        }

        settings.Changed += Apply;
    }

    private void Apply(UserSetting setting)
    {
        if (setting == PlayerSettings.DefaultTargetingMode)
        {
            _mapViewState.TargetingMode = _settings.Get(PlayerSettings.DefaultTargetingMode);
        }
        else if (setting == PlayerSettings.WalkIntoRange)
        {
            _actionTargeting.WalksIntoRange = _settings.Get(PlayerSettings.WalkIntoRange);
        }
        else if (setting == PlayerSettings.HoverDelaySeconds)
        {
            HoverDelays.SetDelayedSeconds((float)_settings.Get(PlayerSettings.HoverDelaySeconds));
        }
        else if (setting == PlayerSettings.DefaultItemMode)
        {
            _detailsMode.Chosen = _settings.Get(PlayerSettings.DefaultItemMode);
        }
        else if (setting == PlayerSettings.ShowFloatingText)
        {
            _floatingText.IsOn = _settings.Get(PlayerSettings.ShowFloatingText);
        }
        else if (setting == PlayerSettings.ShowDamageTakenText)
        {
            _floatingText.ShowsDamageTaken = _settings.Get(PlayerSettings.ShowDamageTakenText);
        }
        else if (setting == PlayerSettings.ShowHealingText)
        {
            _floatingText.ShowsHealing = _settings.Get(PlayerSettings.ShowHealingText);
        }
        else if (setting == PlayerSettings.ShowRegenerationText)
        {
            _floatingText.ShowsRegeneration = _settings.Get(PlayerSettings.ShowRegenerationText);
        }
        else if (setting == PlayerSettings.ShowStatusEffectText)
        {
            _floatingText.ShowsStatusEffects = _settings.Get(PlayerSettings.ShowStatusEffectText);
        }
        else if (setting == PlayerSettings.ShowDodgeAndImmuneText)
        {
            _floatingText.ShowsDodgeAndImmune = _settings.Get(PlayerSettings.ShowDodgeAndImmuneText);
        }
        else if (setting == PlayerSettings.FloatingTextScale)
        {
            _floatingText.TextScale = (float)_settings.Get(PlayerSettings.FloatingTextScale);
        }
        else if (setting == PlayerSettings.FloatingTextSeconds)
        {
            _floatingText.LifetimeFrames = (int)Math.Round(_settings.Get(PlayerSettings.FloatingTextSeconds) * GameFrameRate.FramesPerSecond);
        }
        else if (setting == PlayerSettings.MoveWith)
        {
            _mapViewState.MouseButtons.MoveButton = MapMouseButtons.ButtonOf(_settings.Get(PlayerSettings.MoveWith))!.Value;
        }
        else if (setting == PlayerSettings.ConfirmWith)
        {
            _mapViewState.MouseButtons.ConfirmButton = MapMouseButtons.ButtonOf(_settings.Get(PlayerSettings.ConfirmWith))!.Value;
        }
    }
}
