using Presentation.UI;

namespace Tests.Presentation;

[TestClass]
public sealed class InputHookImplementationTests
{
    [TestMethod]
    public void EveryHandlerMethodNamedForAHookMember_ImplementsIt()
    {
        var drifted = InputHooks.DriftedMethodsIn(typeof(MapWindow).Assembly);

        Assert.IsEmpty(drifted, $"Not implementing their hook member: {string.Join(", ", drifted)}.");
    }
}
