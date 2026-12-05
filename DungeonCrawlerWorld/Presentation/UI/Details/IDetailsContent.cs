using Game.Modules.Actions;
using Game.Views;
using UIEngine.UI;

namespace Presentation.UI.Details;

/// <summary>How a host asks a details section to be built: the mode, how each stat line is styled, and the buttons the name row carries.</summary>
public readonly record struct DetailsColumn(
    DetailsMode Mode,
    Func<ItemComparisonStat, LineStyle> LineStyle,
    IReadOnlyList<(string Label, Action OnClicked)> HeaderButtons);

/// <summary>What a details view shows for one item or action, built a section at a time into whatever host asks for it.</summary>
/// <remarks>
/// Refresh reads everything the sections show now -- the values as used, the blocker, the cooldown -- and keeps it, so
/// every section of one build shows the same moment and HasChanged can tell when a rebuild is due.
/// </remarks>
public interface IDetailsContent
{
    /// <summary>What is shown.</summary>
    ActivatableDefinition Definition { get; }

    /// <summary>What is shown, as the user would use it when Refresh last read it; null with no user.</summary>
    ActivatablePreview? Preview { get; }

    /// <summary>Reads everything the sections show now and keeps it for Build and HasChanged.</summary>
    void Refresh();

    /// <summary>Whether something Refresh read has changed since.</summary>
    bool HasChanged();

    /// <summary>Adds section's rows to host, each width wide -- nothing when the shown item or action has no such section.</summary>
    void Build(DetailsSection section, Window host, float width, in DetailsColumn column);
}
