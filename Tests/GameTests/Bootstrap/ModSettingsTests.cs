using Engine.Bootstrap;
using Engine.Math;
using Engine.Modules;
using Engine.Settings;
using Game.Bootstrap;
using Game.Modules;
using Game.Modules.Sight;
using Game.World;

namespace Tests.GameTests.Bootstrap;

/// <summary>A mod's settings.json: a layer over the game's file and under the player's, kept or dropped with the mod.</summary>
[TestClass]
public sealed class ModSettingsTests
{
    private const string AmbientLight = "SightModule.AmbientLight";

    private string _modsDirectory = null!;

    [TestInitialize]
    public void CreateDirectory() => _modsDirectory = Directory.CreateTempSubdirectory().FullName;

    [TestCleanup]
    public void DeleteDirectory() => TestDirectory.TryDelete(_modsDirectory);

    /// <summary>A mod of content alone, holding no records unless table is given.</summary>
    private void WriteMod(string name, string settings, string? items = null)
    {
        var definitions = Directory.CreateDirectory(Path.Combine(_modsDirectory, name, ModuleLoader.DefinitionsDirectoryName)).FullName;
        File.WriteAllText(Path.Combine(_modsDirectory, name, FileSettingsSource.FileName), settings);
        if (items is not null)
        {
            File.WriteAllText(Path.Combine(definitions, "Items.jsonl"), items);
        }
    }

    private static string AmbientLightOf(string value) => $$"""{ "{{AmbientLight}}": "{{value}}" }""";

    private FileSettingsSource Source(SettingsLayer layer, string value)
    {
        var path = Path.Combine(Directory.CreateDirectory(Path.Combine(_modsDirectory, "Files")).FullName, $"{layer}.json");
        File.WriteAllText(path, AmbientLightOf(value));
        return FileSettingsSource.Read(path, layer);
    }

    private (ValidatedMods Mods, GameSession Session) Build(params ISettingsSource[] sources)
    {
        var validated = ModValidation.Validate(_modsDirectory, TestContent.Layers, sources);
        return (validated, GameBootstrapper.Build(validated, new Map(new Vector3Int(5, 5, 1)), TestContent.Layers, sessionSeed: 0, initialEntityCapacity: 100, initialComponentCapacity: 50, settingsSources: sources));
    }

    [TestMethod]
    public void AModsValue_IsOverTheGames_AndUnderThePlayersAndTheCommandLines()
    {
        WriteMod("Bright", AmbientLightOf("0.5"));

        var overGame = Build(Source(SettingsLayer.Game, "0.25")).Session;
        var underPlayer = Build(Source(SettingsLayer.Application, "0.75"), Source(SettingsLayer.Game, "0.25")).Session;
        var underCommandLine = Build(new CommandLineSettingsSource([$"--setting={AmbientLight}=1"]), Source(SettingsLayer.Application, "0.75")).Session;

        Assert.AreEqual(0.5f, overGame.Settings.Get(SightModule.AmbientLight));
        Assert.AreEqual(0.75f, underPlayer.Settings.Get(SightModule.AmbientLight));
        Assert.AreEqual(1f, underCommandLine.Settings.Get(SightModule.AmbientLight));
        Assert.AreEqual(SettingsLayer.Mod, Assert.ContainsSingle(overGame.SettingsOverrides).Layer);
    }

    [TestMethod]
    public void OfTwoMods_TheLaterInLoadOrderWins()
    {
        WriteMod("B", AmbientLightOf("0.75"));
        WriteMod("A", AmbientLightOf("0.5"));

        Assert.AreEqual(0.75f, Build().Session.Settings.Get(SightModule.AmbientLight));
    }

    [TestMethod]
    public void ADroppedModsSettings_AreNotUsed()
    {
        WriteMod("Broken", AmbientLightOf("0.5"), items: "not a table\n");

        var (mods, session) = Build();

        Assert.ContainsSingle(mods.Failures);
        Assert.IsEmpty(mods.SettingsSources);
        Assert.IsEmpty(session.SettingsOverrides);
    }

    [TestMethod]
    public void AModWithAMalformedSettingsFile_KeepsItsContent_AndTheFileIsReported()
    {
        WriteMod("Malformed", "{ not json");

        var (mods, session) = Build();

        Assert.IsEmpty(mods.Failures);
        Assert.ContainsSingle(mods.ContentLayers);
        Assert.Contains("Malformed", Assert.ContainsSingle(session.SettingsFailures).Source);
        Assert.IsEmpty(session.SettingsOverrides);
    }

    [TestMethod]
    public void TheShippedFile_HoldsOnlySettingsTheGameDeclares_WithValuesTheyAllow()
    {
        var path = Path.Combine(TestRepository.Root, "DungeonCrawlerWorld", "Content", "Settings", FileSettingsSource.FileName);
        Assert.IsTrue(File.Exists(path));

        var declarations = EcsBuilder.Declare<GameModuleContext>(GameBootstrapper.BuiltInModules(), settingsSources: [FileSettingsSource.Read(path, SettingsLayer.Game)]);

        Assert.IsEmpty(declarations.SettingsFailures);
    }
}
