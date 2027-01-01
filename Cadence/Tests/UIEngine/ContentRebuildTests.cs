using Microsoft.Xna.Framework;
using UIEngine.UI;

namespace Cadence.Tests.UIEngine;

[TestClass]
[DoNotParallelize]
public sealed class ContentRebuildTests
{
    private static Element AddHost(ControlTestHarness harness) => harness.AddRoot<Window>(new Vector2(0, 0), new Vector2(300, 200));

    /// <summary>A build that changes the size its children are laid out in, as one that adds a scrollbar does: a second build inside the first would double the children.</summary>
    [TestMethod]
    public void ASizeChangedWhileBuilding_BuildsAgainOnceThePassIsDone_NeverInsideIt()
    {
        var harness = new ControlTestHarness();
        var host = AddHost(harness);
        var depth = 0;
        var deepest = 0;
        var sizes = new List<Vector2>();
        var rebuild = new ContentRebuild(host, () =>
        {
            deepest = Math.Max(deepest, ++depth);
            sizes.Add(host.ContentSize);
            if (sizes.Count == 1)
            {
                host.SetSize(new Vector2(250, 200));
            }

            depth--;
        });

        rebuild.Run();

        Assert.AreEqual(1, deepest);
        Assert.HasCount(2, sizes);
        Assert.AreEqual(host.ContentSize, sizes[^1]);
    }

    [TestMethod]
    public void AResizedHost_BuildsItsContentAgain()
    {
        var harness = new ControlTestHarness();
        var host = AddHost(harness);
        var builds = 0;
        _ = new ContentRebuild(host, () => builds++);

        host.SetSize(new Vector2(250, 200));

        Assert.AreEqual(1, builds);
    }

    [TestMethod]
    public void ABuildThatThrows_CanRunAgain()
    {
        var harness = new ControlTestHarness();
        var shouldThrow = true;
        var builds = 0;
        var rebuild = new ContentRebuild(AddHost(harness), () =>
        {
            if (shouldThrow)
            {
                throw new InvalidOperationException();
            }

            builds++;
        });
        Assert.ThrowsExactly<InvalidOperationException>(rebuild.Run);
        shouldThrow = false;

        rebuild.Run();

        Assert.AreEqual(1, builds);
    }
}
