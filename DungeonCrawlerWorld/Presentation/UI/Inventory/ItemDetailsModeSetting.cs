namespace Presentation.UI.Inventory;

/// <summary>The mode the player chose for Item Details: the Default Item Mode setting's until the mode button switches it, kept for the session.</summary>
/// <remarks>One instance, shared by Item Details, Action Details and the Comparison window (ShellServices.DetailsMode), so closing and reopening keeps it, and a comparison shows the same mode on both sides.</remarks>
public sealed class ItemDetailsModeSetting
{
    public DetailsMode Chosen { get; set; } = DetailsMode.Simple;

    public void Toggle() => Chosen = Chosen == DetailsMode.Simple ? DetailsMode.Advanced : DetailsMode.Simple;
}
