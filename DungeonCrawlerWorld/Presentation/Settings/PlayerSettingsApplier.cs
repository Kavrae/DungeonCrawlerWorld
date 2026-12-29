using Engine.Settings;
using Presentation.UI;
using UIEngine.UI;

namespace Presentation.Settings;

/// <summary>Puts the Gameplay and Keybinds settings into effect: all of them when built, and each again as it changes.</summary>
public sealed class PlayerSettingsApplier
{
    private readonly UserSettingsStore _settings;
    private readonly MapViewState _mapViewState;
    private readonly ActionTargetingController _actionTargeting;

    public PlayerSettingsApplier(UserSettingsStore settings, MapViewState mapViewState, ActionTargetingController actionTargeting)
    {
        _settings = settings;
        _mapViewState = mapViewState;
        _actionTargeting = actionTargeting;
        foreach (var setting in PlayerSettings.Gameplay.Concat(PlayerSettings.Keybinds))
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
