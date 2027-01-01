using UIEngine.UI;
using Workshop;

namespace Cadence.Tests.UIEngine;

[TestClass]
public sealed class InputHookImplementationTests
{
    [TestMethod]
    [DataRow(typeof(Element))]
    [DataRow(typeof(IIdeTab))]
    public void EveryHandlerMethodNamedForAHookMember_ImplementsIt(Type typeInAssembly)
    {
        var drifted = InputHooks.DriftedMethodsIn(typeInAssembly.Assembly);

        Assert.IsEmpty(drifted, $"Not implementing their hook member: {string.Join(", ", drifted)}.");
    }
}
