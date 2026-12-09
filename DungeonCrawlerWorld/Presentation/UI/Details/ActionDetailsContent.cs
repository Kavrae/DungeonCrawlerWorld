using Engine.Utilities;
using Game.Modules.Actions;
using Game.Views;
using UIEngine.UI;

namespace Presentation.UI.Details;

/// <summary>Action Details' sections for one action: the sections it shares with Item Details, with no pricing.</summary>
/// <remarks>With a user, values are as that player would use the action and its state (on, blocked, cooling down) is shown; without one (the Workshop), the definition's own.</remarks>
public sealed class ActionDetailsContent(
    ElementServices services,
    EffectTextNames names,
    ActivationPreviews? activationPreviews,
    ActionDetailsUser? user) : IDetailsContent
{
    private readonly ActivatableDetailsSections _sections = new(services.ElementPoolService, services.FontService, names);

    private ActionDefinition? _definition;
    private ActivatablePreview? _preview;
    private ActivationBlocker _displayedBlocker;
    private int _displayedCooldownSeconds;
    private bool _displayedToggledOn;
    private int? _displayedPreviewStamp;

    /// <summary>The action shown.</summary>
    public ActionDefinition ActionDefinition => _definition!;

    public IReadOnlyList<ItemComparisonStat> ComparisonStats(DetailsMode mode) => ItemComparisonStatExtraction.Extract(_definition!, names, _preview, mode);

    public void Configure(ActionDefinition definition) => _definition = definition;

    /// <summary>The player the action is shown for, or null with no user or no player yet.</summary>
    private int? UserEntityId => user is { } shownFor && shownFor.PlayerQuery.PlayerEntityId >= 0 ? shownFor.PlayerQuery.PlayerEntityId : null;

    /// <summary>definition as the user would use it now, or null with no user.</summary>
    private ActivatablePreview? PreviewOf(ActivatableDefinition definition) =>
        UserEntityId is { } entityId && activationPreviews is not null ? activationPreviews.Preview(entityId, definition) : null;

    public void Refresh()
    {
        _displayedPreviewStamp = ComputePreviewStamp();
        _preview = PreviewOf(_definition!);
        _displayedToggledOn = ComputeToggledOn();
        _displayedBlocker = ComputeBlocker();
        _displayedCooldownSeconds = ComputeCooldownSeconds();
    }

    /// <summary>What the user can do with the action changed -- its blocker, its cooldown, a toggle switching -- or the player's modifiers changed its values.</summary>
    public bool HasChanged() =>
        ComputeBlocker() != _displayedBlocker ||
        ComputeCooldownSeconds() != _displayedCooldownSeconds ||
        ComputeToggledOn() != _displayedToggledOn ||
        ComputePreviewStamp() != _displayedPreviewStamp;

    public void Build(DetailsSection section, Window host, float width, in DetailsColumn column)
    {
        var definition = _definition!;
        switch (section)
        {
            case DetailsSection.Header:
                _sections.BuildNameRowWithButtons(host, definition.SpriteName, definition.Glyph, definition.GlyphColor, definition.Name, width, column.HeaderButtons);
                break;
            case DetailsSection.Status:
                _sections.BuildStatusSection(host, width, _displayedToggledOn, _displayedBlocker, _displayedCooldownSeconds);
                break;
            case DetailsSection.Effects:
                _sections.BuildEffectsSection(host, definition, column.Mode, width, column.LineStyle, _preview, activationPreviews is null ? null : activationPreviews.PreviewAura);
                break;
            case DetailsSection.Cost:
                _sections.BuildCostSection(host, definition, width, column.LineStyle, _preview);
                break;
            case DetailsSection.Activation:
                _sections.BuildActivationSection(host, definition, definition.Activator, column.Mode, width, column.LineStyle, _preview, isToggle: definition.Toggle is not null, auras: ActivatableDetailsSections.AurasPlacedBy(definition, _preview));
                break;
            case DetailsSection.Resources:
                _sections.BuildResourcesSection(host, definition.Activator, width, column.LineStyle);
                break;
            case DetailsSection.Description:
                _sections.BuildDescriptionSection(host, definition, width);
                break;
            case DetailsSection.Tags:
                _sections.BuildTagsSection(host, definition, width);
                break;
        }
    }

    private ActivationBlocker ComputeBlocker() =>
        UserEntityId is { } entityId ? user!.ActionStateView.GetActionBlocker(entityId, _definition!.Id) : ActivationBlocker.None;

    private int ComputeCooldownSeconds() =>
        UserEntityId is { } entityId
            ? (int)System.Math.Ceiling(user!.ActionStateView.ActionCooldownFramesRemaining(entityId, _definition!.Id) / (float)GameTiming.FramesPerSecond)
            : 0;

    private bool ComputeToggledOn() =>
        UserEntityId is { } entityId && _definition!.Toggle is not null && user!.ActionStateView.IsActionToggledOn(entityId, _definition.Id);

    private int? ComputePreviewStamp() => UserEntityId is { } entityId && activationPreviews is not null ? activationPreviews.ChangeStampOf(entityId) : null;
}
