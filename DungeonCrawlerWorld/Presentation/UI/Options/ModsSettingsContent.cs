using Engine.Settings;
using Game.Characters;
using Presentation.UI.Chrome;
using UIEngine.Fonts;
using UIEngine.UI;

namespace Presentation.UI.Options;

/// <summary>The Settings window's Mods tab: a checkbox for each installed mod, for the character being played.</summary>
/// <remarks>A mod that is on but not installed is listed too, so it can be switched off.</remarks>
public sealed class ModsSettingsContent(UserSettingsStore settings, CharacterMods mods, ElementPoolService elementPoolService, FontService fontService)
    : SettingsTabContent(settings, [], elementPoolService, fontService)
{
    private readonly Dictionary<string, Toggle> _toggles = [];

    protected override bool HasReset => false;

    protected override string? SaveProblem => mods.SaveProblem;

    /// <summary>The checkbox of the mod named name.</summary>
    internal Toggle ToggleOf(string name) => _toggles[name];

    /// <summary>What the tab says above the mods.</summary>
    internal Label Note { get; private set; } = null!;

    protected override void AddRows()
    {
        _toggles.Clear();
        Note = AddNoteRow(mods.Listed.Count > 0
            ? "For this character. A change takes effect the next time the game starts."
            : mods.OpenProblem ?? "No mods are installed.");
        foreach (var name in mods.Listed)
        {
            var top = NextRowTop;
            _toggles.Add(name, AddToggleRow(name, explanation: null, () => mods.IsOn(name), isOn => mods.SetOn(name, isOn)));
            if (!mods.IsInstalled(name))
            {
                AddRowNote(SettingsChrome.LineHeight + SettingsChrome.PartGap, top).SetText("Not installed");
            }
        }
    }
}
