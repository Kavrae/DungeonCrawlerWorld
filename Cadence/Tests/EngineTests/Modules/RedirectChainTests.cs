using Engine.Modules;

namespace Cadence.Tests.EngineTests.Modules;

[TestClass]
public sealed class RedirectChainTests
{
    private static readonly Guid First = Guid.NewGuid();
    private static readonly Guid Second = Guid.NewGuid();
    private static readonly Guid Third = Guid.NewGuid();

    [TestMethod]
    public void ARegisteredGuid_IsItself_WhateverRedirectsIt()
    {
        var registered = new Dictionary<Guid, int> { [First] = 1, [Second] = 2 };

        Assert.IsTrue(RedirectChain.TryFollow(First, new Dictionary<Guid, Guid> { [First] = Second }, registered, out var id, out var value));
        Assert.AreEqual((First, 1), (id, value));
    }

    [TestMethod]
    public void AChain_LeadsToTheFirstRegisteredGuidOnIt()
    {
        var redirects = new Dictionary<Guid, Guid> { [First] = Second, [Second] = Third };

        Assert.IsTrue(RedirectChain.TryFollow(First, redirects, new Dictionary<Guid, int> { [Third] = 3 }, out var id, out var value));
        Assert.AreEqual((Third, 3), (id, value));
    }

    [TestMethod]
    public void ADeadEndOrACycle_FindsNothing()
    {
        var registered = new Dictionary<Guid, int>();

        Assert.IsFalse(RedirectChain.TryFollow(First, new Dictionary<Guid, Guid> { [First] = Second }, registered, out var deadEnd, out _));
        Assert.AreEqual(Second, deadEnd);
        Assert.IsFalse(RedirectChain.TryFollow(First, new Dictionary<Guid, Guid> { [First] = Second, [Second] = First }, registered, out _, out _));
    }
}
