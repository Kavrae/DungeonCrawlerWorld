using Engine.Diagnostics;

namespace Tests.GameTests.Bootstrap;

[TestClass]
public sealed class StartupStagesTests
{
    [TestMethod]
    [DoNotParallelize]
    public void AGameBuild_EmitsEachStage_WithEveryModulesPhaseNestedInside_InStageOrder()
    {
        var profiler = new StartupProfiler();
        using (EngineHooks.DiagnosticScopes.Subscribe(profiler))
        {
            BuiltInTestModules.BuildModules([]);
        }

        var stages = profiler.Phases.Where(phase => phase.Depth == 0).Select(phase => phase.Name).ToArray();
        CollectionAssert.AreEqual(new[] { "DeclareModules", "RegisterComponents", "Configure", "ResolveBlueprints", "RegisterBehavior" }, stages);

        var registerComponentsIndex = profiler.Phases.ToList().FindIndex(phase => phase.Name == "RegisterComponents");
        var modulePhases = profiler.Phases.Skip(registerComponentsIndex + 1).TakeWhile(phase => phase.Depth == 1).ToList();
        Assert.IsNotEmpty(modulePhases);
        Assert.IsTrue(modulePhases.All(phase => phase.Name.StartsWith("RegisterComponents:", StringComparison.Ordinal)), string.Join(", ", modulePhases));
    }
}
