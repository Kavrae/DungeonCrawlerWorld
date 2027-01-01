using Microsoft.Xna.Framework;
using UIEngine.UI;

namespace Tests.Fixtures;

/// <summary>Leaves a window somewhere as the player's drag does, and checks that it opens there again.</summary>
internal static class TestWindowPlaces
{
    public static void LeaveAt(Window window, Vector2 position, Vector2 size)
    {
        window.SetBounds(position, size);
        window.NotifyPlacedByUser(PlacementChange.Position | PlacementChange.Size);
    }

    /// <summary>Chooses Reset Placement in the window's own right-click menu.</summary>
    public static void ResetPlacement(Window window, ContextMenuController contextMenus)
    {
        window.HandleRightClickTap(window.HeaderRectangle.Center);
        var row = contextMenus.Dropdowns.Menu.ChildElements.OfType<Button>().Single(static button => MenuRows.LabelOf(button) == "Reset Placement");
        Assert.IsTrue(row.Enabled);
        row.HandleClick(row.Rectangle.Center);
    }

    /// <summary>Leaves window elsewhere and larger, and checks that Reset Placement puts it back where it opened.</summary>
    public static void AssertResetsToWhereItOpened(Window window, ContextMenuController contextMenus)
    {
        var (position, size) = (window.RelativePosition, window.CurrentSize);
        LeaveAt(window, position + new Vector2(13, 17), size + new Vector2(40, 30));

        ResetPlacement(window, contextMenus);

        Assert.AreEqual(position, window.RelativePosition);
        Assert.AreEqual(size, window.CurrentSize);
    }

    /// <summary>Opens the window, leaves it elsewhere and larger, and opens it again after it closed.</summary>
    /// <param name="open">Opens the window when it is closed.</param>
    /// <param name="openWindow">The open window; null while it is closed.</param>
    public static void AssertOpensWhereItWasLeft(Action open, Func<Window?> openWindow)
    {
        open();
        var window = openWindow()!;
        var position = window.RelativePosition + new Vector2(13, 17);
        var size = window.CurrentSize + new Vector2(40, 30);
        LeaveAt(window, position, size);
        window.Close();
        Assert.IsNull(openWindow(), "Precondition: the window closed.");

        open();

        Assert.AreEqual(position, openWindow()!.RelativePosition);
        Assert.AreEqual(size, openWindow()!.CurrentSize);
    }
}
