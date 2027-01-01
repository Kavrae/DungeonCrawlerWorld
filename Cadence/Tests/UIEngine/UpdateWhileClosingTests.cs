using Microsoft.Xna.Framework;
using UIEngine.UI;

namespace Cadence.Tests.UIEngine;

/// <summary>An element's update that closes or adds others the same pass is still to reach.</summary>
[TestClass]
[DoNotParallelize]
public sealed class UpdateWhileClosingTests
{
    private sealed class ActingElement(ElementServices services) : Element(services)
    {
        public Action? Act { get; set; }

        public int Updates { get; private set; }

        public override void Update(GameTime gameTime)
        {
            Updates++;
            Act?.Invoke();
            base.Update(gameTime);
        }
    }

    private static ControlTestHarness Harness()
    {
        var harness = new ControlTestHarness();
        harness.Pool.RegisterFactory(() => new ActingElement(TestElementServices.For(harness.Pool, TestFonts.Shared)));
        return harness;
    }

    private static ActingElement AddChild(ControlTestHarness harness, Element parent)
    {
        var child = harness.Pool.CreateElement<ActingElement>(parent, new ElementOptions());
        parent.AddChild(child);
        return child;
    }

    [TestMethod]
    public void AChildClosingItsSibling_LeavesTheRestUpdating()
    {
        var harness = Harness();
        var parent = harness.AddRoot<ActingElement>(Vector2.Zero, new Vector2(300, 200));
        var first = AddChild(harness, parent);
        var closed = AddChild(harness, parent);
        var last = AddChild(harness, parent);
        first.Act = () =>
        {
            first.Act = null;
            harness.Pool.CloseElement(closed);
        };

        parent.Update(new GameTime());

        Assert.AreEqual(0, closed.Updates);
        Assert.AreEqual(1, last.Updates);
    }

    [TestMethod]
    public void AWindowClosedByAnotherInItsLayer_IsNotUpdated()
    {
        var harness = Harness();
        var host = new UiLayerHost(harness.Layers, TestElementServices.RenderFor(harness.Pool));
        var first = harness.AddRoot<ActingElement>(Vector2.Zero, new Vector2(300, 200));
        var closed = harness.AddRoot<ActingElement>(Vector2.Zero, new Vector2(300, 200));
        var last = harness.AddRoot<ActingElement>(Vector2.Zero, new Vector2(300, 200));
        first.Act = () =>
        {
            first.Act = null;
            harness.Layers.Remove(UiLayer.DynamicHud, closed);
            harness.Pool.CloseElement(closed);
        };

        host.Update(new GameTime());

        Assert.AreEqual(0, closed.Updates);
        Assert.AreEqual(1, last.Updates);
    }
}
