namespace Presentation.UI.Details;

/// <summary>One section of an item's or action's details, in the order every details view shows them.</summary>
/// <remarks>A section the shown thing doesn't have builds nothing (IDetailsContent.Build).</remarks>
public enum DetailsSection : byte
{
    /// <summary>The icon and name, with the host's buttons.</summary>
    Header,

    /// <summary>"Active", why it can't be used now, and "Cooling down".</summary>
    Status,

    Effects,

    Cost,

    Activation,

    /// <summary>What using it spends that it holds itself: a wand's charges.</summary>
    Resources,

    /// <summary>What a container item opens into.</summary>
    OpensInto,

    Description,

    /// <summary>An item's buy and sell prices.</summary>
    Gold,

    /// <summary>The open shop's stock bands and receipt for an item.</summary>
    Shop,

    /// <summary>An item's restrictions, then the tags.</summary>
    Tags,
}

/// <summary>The details sections in the order they are shown.</summary>
public static class DetailsSections
{
    public static readonly IReadOnlyList<DetailsSection> InOrder = Enum.GetValues<DetailsSection>();
}
