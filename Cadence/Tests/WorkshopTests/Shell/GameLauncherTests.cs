using Workshop;

namespace Cadence.Tests.WorkshopTests.Shell;

[TestClass]
public sealed class GameLauncherTests
{
    private static GameLauncher LauncherFor(string arguments) =>
        new(new GameLaunchTarget(Path.Combine(Environment.SystemDirectory, "cmd.exe"), arguments, Environment.SystemDirectory));

    private static Task WaitUntilNotRunningAsync(GameLauncher launcher) =>
        TestWait.UntilAsync(() => !launcher.IsGameRunning, () => $"the game exited; its status is \"{launcher.Status}\"");

    [TestMethod]
    public void IsGameRunning_BeforeAnyLaunch_IsFalse()
    {
        Assert.IsFalse(LauncherFor("/c exit").IsGameRunning);
    }

    [TestMethod]
    public async Task AfterTheGameExits_IsGameRunningIsFalse_AndPlayStartsAnotherOne()
    {
        var launcher = LauncherFor("/c exit");

        Assert.IsTrue(launcher.TryLaunch(out _));
        await WaitUntilNotRunningAsync(launcher);

        Assert.IsFalse(launcher.IsGameRunning);
        Assert.IsTrue(launcher.TryLaunch(out var status), status);
    }

    [TestMethod]
    public void WhileTheGameRuns_PlayStartsNothing()
    {
        var launcher = LauncherFor("/c ping -n 6 127.0.0.1 > nul");
        Assert.IsTrue(launcher.TryLaunch(out _));
        try
        {
            Assert.IsTrue(launcher.IsGameRunning);
            Assert.IsFalse(launcher.TryLaunch(out var status));
            Assert.AreEqual("The game is already running.", status);
        }
        finally
        {
            launcher.Stop(out _);
        }
    }

    [TestMethod]
    public void WithNoBuiltExecutable_PlayStartsNothing_AndSaysWhere()
    {
        var missingPath = Path.Combine(Path.GetTempPath(), "no-such-game", "DungeonCrawlerWorld.exe");
        var launcher = new GameLauncher(new GameLaunchTarget(missingPath, string.Empty, Path.GetTempPath()));

        Assert.IsFalse(launcher.TryLaunch(out var status));
        StringAssert.Contains(status, missingPath);
        Assert.IsFalse(launcher.IsGameRunning);
    }

    private static List<GameOutputLine> OutputOf(GameLauncher launcher)
    {
        var lines = new List<GameOutputLine>();
        launcher.DrainOutput(lines);
        return lines;
    }

    [TestMethod]
    public async Task TheGamesOutput_IsCaptured_WithErrorsMarked()
    {
        var launcher = LauncherFor("/c echo to-standard-output& echo to-standard-error 1>&2");

        Assert.IsTrue(launcher.TryLaunch(out _));
        await WaitUntilNotRunningAsync(launcher);
        var output = OutputOf(launcher);

        CollectionAssert.Contains(output, new GameOutputLine("to-standard-output", IsError: false));
        CollectionAssert.Contains(output, new GameOutputLine("to-standard-error ", IsError: true));
    }

    [TestMethod]
    public async Task ExtraArguments_ComeAfterTheTargetsOwn_ForThatLaunchOnly()
    {
        var launcher = LauncherFor("/c echo");

        Assert.IsTrue(launcher.TryLaunch(out _, extraArguments: "--seed=7"));
        await WaitUntilNotRunningAsync(launcher);

        CollectionAssert.Contains(OutputOf(launcher), new GameOutputLine("--seed=7", IsError: false));
    }

    [TestMethod]
    public async Task AGameThatExitsWithAnErrorCode_SaysSoInTheStatus()
    {
        var launcher = LauncherFor("/c exit 3");

        Assert.IsTrue(launcher.TryLaunch(out _));
        await WaitUntilNotRunningAsync(launcher);

        StringAssert.Contains(launcher.Status, "exit code 3");
    }

    [TestMethod]
    public async Task AGameThatExitsCleanly_SaysGameClosed_AndMovesTheStatusVersionOn()
    {
        var launcher = LauncherFor("/c exit");
        Assert.IsTrue(launcher.TryLaunch(out _));
        var startedVersion = launcher.StatusVersion;

        await WaitUntilNotRunningAsync(launcher);

        Assert.AreEqual(GameLauncher.GameClosedStatus, launcher.Status);
        Assert.AreNotEqual(startedVersion, launcher.StatusVersion);
    }

    [TestMethod]
    public async Task BuildFirst_AFailingBuild_StartsNoGame_AndSaysSo()
    {
        var cmd = Path.Combine(Environment.SystemDirectory, "cmd.exe");
        var launcher = new GameLauncher(new GameLaunchTarget(cmd, "/c echo game-ran", Environment.SystemDirectory, new ProcessCommand(cmd, "/c exit 2", Environment.SystemDirectory)));

        Assert.IsTrue(launcher.TryLaunch(out var status, buildFirst: true));
        Assert.AreEqual("Building...", status);
        await WaitUntilNotRunningAsync(launcher);

        Assert.IsNull(launcher.RunningBuildStatus);
        StringAssert.Contains(launcher.Status, "Build failed (exit code 2)");
        Assert.IsFalse(OutputOf(launcher).Any(line => line.Text == "game-ran"));
    }

    [TestMethod]
    public void Stop_EndsARunningGame_AndPlayStartsAnotherOne()
    {
        var launcher = LauncherFor("/c ping -n 30 127.0.0.1 > nul");
        Assert.IsTrue(launcher.TryLaunch(out _));

        Assert.IsTrue(launcher.Stop(out var status));

        Assert.AreEqual(GameLauncher.GameStoppedStatus, status);
        Assert.AreEqual(GameLauncher.GameStoppedStatus, launcher.Status);
        Assert.IsFalse(launcher.IsGameRunning);
        Assert.IsTrue(launcher.LastExit!.WasStopped);
        Assert.IsTrue(launcher.TryLaunch(out status), status);
        launcher.Stop(out _);
    }

    [TestMethod]
    [OSCondition(OperatingSystems.Windows)]
    public async Task Stop_AsksAGameWithAWindowToClose_AndIsDoneOnceItHas()
    {
        const string script = "Add-Type -AssemblyName System.Windows.Forms; $form = New-Object System.Windows.Forms.Form; $form.StartPosition = 'Manual'; $form.Location = '-5000,-5000'; $form.Add_Shown({ [Console]::Out.WriteLine('shown') }); [void]$form.ShowDialog(); [Console]::Out.WriteLine('saved')";
        var powerShell = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");
        var launcher = new GameLauncher(new GameLaunchTarget(powerShell, $"-NoProfile -Command \"{script}\"", Environment.SystemDirectory));
        Assert.IsTrue(launcher.TryLaunch(out _));
        var output = new List<GameOutputLine>();
        await TestWait.UntilAsync(
            () =>
            {
                launcher.DrainOutput(output);
                return output.Any(static line => line.Text == "shown");
            },
            "the window opened");

        Assert.IsTrue(launcher.Stop(out var status));
        Assert.AreEqual(GameLauncher.StoppingStatus, status);
        await WaitUntilNotRunningAsync(launcher);

        launcher.DrainOutput(output);
        Assert.IsTrue(output.Any(static line => line.Text == "saved"), "It closed itself.");
        Assert.AreEqual(GameLauncher.GameStoppedStatus, launcher.Status);
        Assert.IsTrue(launcher.LastExit!.WasStopped);
    }

    [TestMethod]
    public async Task Stop_DuringTheBuild_StartsNoGame_AndPlayStartsAgain()
    {
        var cmd = Path.Combine(Environment.SystemDirectory, "cmd.exe");
        var launcher = new GameLauncher(new GameLaunchTarget(cmd, "/c echo game-ran", Environment.SystemDirectory, new ProcessCommand(cmd, "/c echo building& ping -n 30 127.0.0.1 > nul", Environment.SystemDirectory)));
        Assert.IsTrue(launcher.TryLaunch(out _, buildFirst: true));
        var output = new List<GameOutputLine>();
        await TestWait.UntilAsync(
            () =>
            {
                launcher.DrainOutput(output);
                return output.Any(static line => line.Text.StartsWith("building", StringComparison.Ordinal));
            },
            "the build started");
        Assert.AreEqual(GameLauncher.BuildingStatus, launcher.RunningBuildStatus);

        Assert.IsTrue(launcher.Stop(out _));

        Assert.IsNull(launcher.RunningBuildStatus);
        Assert.IsFalse(launcher.IsGameRunning);
        Assert.AreEqual(GameLauncher.GameStoppedStatus, launcher.Status);
        Assert.IsTrue(launcher.TryLaunch(out var status), status);
        await WaitUntilNotRunningAsync(launcher);
        launcher.DrainOutput(output);
        Assert.AreEqual(1, output.Count(static line => line.Text == "game-ran"));
    }

    [TestMethod]
    public void Stop_WithNothingRunning_StopsNothing()
    {
        var launcher = LauncherFor("/c exit");

        Assert.IsFalse(launcher.Stop(out var status));
        Assert.AreEqual("Nothing is running.", status);
        Assert.AreEqual(string.Empty, launcher.Status);
    }

    [TestMethod]
    public async Task AGameThatExits_KeepsItsExitCodeAndLastErrorLine()
    {
        var launcher = LauncherFor("/c (echo first)1>&2 & (echo last)1>&2 & exit 2");

        Assert.IsTrue(launcher.TryLaunch(out _));
        await WaitUntilNotRunningAsync(launcher);

        Assert.AreEqual(new GameExit(2, 2, "last", WasStopped: false), launcher.LastExit);
    }

    [TestMethod]
    public async Task BuildFirst_ASucceedingBuild_ThenStartsTheGame()
    {
        var cmd = Path.Combine(Environment.SystemDirectory, "cmd.exe");
        var launcher = new GameLauncher(new GameLaunchTarget(cmd, "/c echo game-ran", Environment.SystemDirectory, new ProcessCommand(cmd, "/c echo built", Environment.SystemDirectory)));

        Assert.IsTrue(launcher.TryLaunch(out _, buildFirst: true));
        await WaitUntilNotRunningAsync(launcher);
        var output = OutputOf(launcher);

        CollectionAssert.Contains(output, new GameOutputLine("built", IsError: false));
        CollectionAssert.Contains(output, new GameOutputLine("game-ran", IsError: false));
        Assert.AreEqual(GameLauncher.GameClosedStatus, launcher.Status);
    }
}
