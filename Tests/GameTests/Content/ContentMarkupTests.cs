using Engine.Content;
using Engine.Persistence;
using Engine.Text;
using Game.Bootstrap;
using Game.Content;
using Game.Modules.Actions;
using Game.Modules.Auras;
using Game.Modules.Inventory;
using Game.Modules.Lootboxes;
using Game.Modules.Rarity;
using Game.Tags;
using Game.Terrain;
using Presentation.UI.ColorPalettes;

namespace Tests.GameTests.Content;

/// <summary>Markup in descriptions and summaries: a mistake fails its record at its line and column, code's definitions are checked by the same rule, and every colour name has a colour.</summary>
[TestClass]
public sealed class ContentMarkupTests
{
    private static string MasterLine(string fileName, Guid id) =>
        File.ReadAllLines(TestMaster.PathOf(fileName)).Single(line => ContentTable.TryReadId(line, out var lineId) && lineId == id);

    /// <summary>line with the text of key replaced by stringText, written as it is between the quotes.</summary>
    private static string WithText(string line, string key, string stringText)
    {
        var keyText = $"\"{key}\":\"";
        var start = line.IndexOf(keyText, StringComparison.Ordinal) + keyText.Length;
        return line[..start] + stringText + line[line.IndexOf('"', start)..];
    }

    private static GameContent OpenOver(string fileName, string tableName, string line, ContentLayerKind kind = ContentLayerKind.Save)
    {
        var layer = ContentLayer.FromText("Edited", kind, new Dictionary<string, string> { [fileName] = $"{ContentTable.Header(tableName)}\n{line}\n" });
        return GameContent.Open(TestContent.Layers.With(layer), TestContent.Types);
    }

    private static void AssertFailsAt(GameContent content, string line, string mistakeText, string expectedMessage)
    {
        var failure = Assert.ContainsSingle(content.Failures);
        Assert.AreEqual(2, failure.Line);
        Assert.AreEqual(line.IndexOf(mistakeText, StringComparison.Ordinal) + 1, failure.Column);
        StringAssert.Contains(failure.Reason, expectedMessage);
    }

    [TestMethod]
    [DataRow("d", "A ball of [color=Fier]fire[/color].", "[color=Fier]", "No colour is named \"Fier\"")]
    [DataRow("su", "A ball of [color=Fier]fire[/color].", "[color=Fier]", "No colour is named \"Fier\"")]
    [DataRow("d", "First line\\nand \\\"quoted\\\" \\u2022 [bold]word", "[bold]", "is not a tag")]
    [DataRow("d", "Plain \\\\ then [b]never closed", "[b]", "never closed")]
    [DataRow("d", "[b][i]Crossed[/b][/i][/b]", "[/b]", "is still open")]
    [DataRow("d", "A bracket [ alone", "[ alone", "has no")]
    [DataRow("d", "Escaped \\u005bb] alone", "\\u005bb]", "never closed")]
    public void AMistakeInAnAction_FailsItAtItsColumn(string key, string stringText, string mistakeText, string expectedMessage)
    {
        var line = WithText(MasterLine(GameContent.ActionsFileName, BuiltInActionIds.Fireball), key, stringText);

        var content = OpenOver(GameContent.ActionsFileName, GameContent.ActionsTable, line);

        Assert.AreEqual(TestContent.Action(BuiltInActionIds.Fireball).Description, content.Actions.Single(action => action.Id == BuiltInActionIds.Fireball).Description, "The save's record is left out, so the master's is used.");
        AssertFailsAt(content, line, mistakeText, expectedMessage);
    }

    [TestMethod]
    public void AMistakeInATerrain_FailsItAtItsColumn()
    {
        var line = WithText(MasterLine(GameContent.TerrainFileName, BuiltInTerrainIds.Lava), "d", "Burns [color=Fier]you[/color].");

        var content = OpenOver(GameContent.TerrainFileName, GameContent.TerrainTable, line);

        Assert.IsNotEmpty(content.Terrain);
        AssertFailsAt(content, line, "[color=Fier]", "No colour is named \"Fier\"");
    }

    [TestMethod]
    public void AMistakeInAnItemOrAnAura_FailsItAtItsColumn()
    {
        var itemLine = WithText(MasterLine(GameContent.ItemsFileName, BuiltInItemIds.HealthPotion), "su", "Heals [color=Grean]you[/color].");
        var items = OpenOver(GameContent.ItemsFileName, GameContent.ItemsTable, itemLine);
        Assert.IsNotEmpty(items.Items);
        AssertFailsAt(items, itemLine, "[color=Grean]", "No colour is named \"Grean\"");

        var auraLine = WithText(MasterLine(GameContent.AurasFileName, BuiltInAuraIds.Lava), "d", "Hot [B]lava[/B]");
        var auras = OpenOver(GameContent.AurasFileName, GameContent.AurasTable, auraLine);
        Assert.IsNotEmpty(auras.Auras);
        AssertFailsAt(auras, auraLine, "[B]", "(and 1 more in this text)");
    }

    [TestMethod]
    public void AMistakeInAMod_StopsTheBuild()
    {
        var line = WithText(MasterLine(GameContent.ActionsFileName, BuiltInActionIds.Fireball), "d", "[color=Fier]fire[/color]");
        var content = OpenOver(GameContent.ActionsFileName, GameContent.ActionsTable, line, ContentLayerKind.Mod);

        var exception = Assert.ThrowsExactly<InvalidOperationException>(() => content.Actions);

        StringAssert.Contains(exception.Message, "No colour is named \"Fier\"");
    }

    [TestMethod]
    public void AName_IsPlainText()
    {
        var line = WithText(MasterLine(GameContent.ActionsFileName, BuiltInActionIds.Fireball), "n", "[b]Fireball");

        var content = OpenOver(GameContent.ActionsFileName, GameContent.ActionsTable, line);

        Assert.AreEqual("[b]Fireball", content.Actions.Single(action => action.Id == BuiltInActionIds.Fireball).Name);
        Assert.IsEmpty(content.Failures);
    }

    [TestMethod]
    public void CorrectMarkup_IsWrittenBackByteForByte()
    {
        var line = WithText(MasterLine(GameContent.ActionsFileName, BuiltInActionIds.Fireball), "d", "[color=Fire][b]Fire[/b][/color], [[really]: [color=#FF880080]hot[/color]\\n[u]Twice[/u].");

        var content = OpenOver(GameContent.ActionsFileName, GameContent.ActionsTable, line);

        var fireball = content.Actions.Single(action => action.Id == BuiltInActionIds.Fireball);
        Assert.IsEmpty(content.Failures);
        StringAssert.StartsWith(fireball.Description, "[color=Fire][b]Fire[/b][/color], [[really]");
        Assert.AreEqual(line, ContentTable.WriteLine(fireball, TestContent.Types));
    }

    [TestMethod]
    public void TheExamplesInMaster_HaveFormatting()
    {
        Assert.IsTrue(FormattedText.Parse(TestContent.Action(BuiltInActionIds.Fireball).Description).HasFormatting);
        Assert.IsTrue(FormattedText.Parse(TestContent.Items.Single(static item => item.Name == "Toxic Flask").Summary).HasFormatting);
    }

    /// <summary>A crafted definition with a mistake would be saved as a record the next session can't read, so it is kept as a draft.</summary>
    [TestMethod]
    public void ACraftedDefinitionWithAMistake_IsADraft_NeverASavedRecord()
    {
        var savesDirectory = Directory.CreateTempSubdirectory().FullName;
        try
        {
            using var save = SaveFolder.OpenOrCreate(savesDirectory, "Test");
            var session = GameBootstrapper.Build(ValidatedMods.None, GameBuildPass.CreatePlaceholderMap(), TestContent.Layers, sessionSeed: 0, initialEntityCapacity: 16, initialComponentCapacity: 16, buildsStagingWorldOnFirstRebuild: true, save: save);
            var store = session.ContentStore!;

            var action = store.Actions.CreatePersistent(TestContent.Action(BuiltInActionIds.MagicMissile) with { Name = "Copy", Summary = "[color=Fier]Hot[/color]" });
            var item = store.Items.CreatePersistent(TestContent.Item(BuiltInItemIds.HealthPotion) with { Name = "Copy", Description = "[b]Bold" });
            var aura = store.Auras.CreatePersistent(WithDescription(TestContent.Aura(BuiltInAuraIds.Lava), "[x]"));

            Assert.AreEqual(ContentStoreOutcome.SavedAsDraft, action.Outcome);
            Assert.AreEqual(ContentStoreOutcome.SavedAsDraft, item.Outcome);
            Assert.AreEqual(ContentStoreOutcome.SavedAsDraft, aura.Outcome);
        }
        finally
        {
            Directory.Delete(savesDirectory, recursive: true);
        }
    }

    private static ContentChecks ChecksOf(Game.Modules.GameModuleContext context) =>
        new(context.GameplayTags, context.ContentTypes.TextColorNames, context.Auras, context.Terrain, context.StatusEffectAppliers, context.Immunities);

    private static AuraDefinition WithDescription(AuraDefinition aura, string description) =>
        new(aura.Id, aura.Name, aura.GlowColor, aura.Effects, aura.Tags, aura.Magnitude, aura.Falloff, aura.GlowOpacityMultiplier, description);

    [TestMethod]
    public void AProblemInADefinitionCodeMade_NamesItAndWhereTheMistakeIs()
    {
        var action = TestContent.Action(BuiltInActionIds.Fireball) with { Description = "First line\nand [b]bold", Summary = "Hot [color=Fier]fire[/color]" };

        var problems = ChecksOf(BuiltInTestModules.Build(GameBuildPass.CreatePlaceholderMap()).Context).ProblemsOf(action);

        Assert.HasCount(2, problems);
        StringAssert.StartsWith(problems[0], "Action 'Fireball''s description, line 2, character 5: ");
        StringAssert.StartsWith(problems[1], "Action 'Fireball''s summary, character 5: No colour is named \"Fier\"");
    }

    [TestMethod]
    public void ATomesText_ShowsItsSpellsNameAsItIs_AndItsDescriptionsFormatting()
    {
        var spell = TestContent.Action(BuiltInActionIds.Fireball) with { Name = "[b]Bolt" };

        var tome = Tomes.Create(spell);

        Assert.IsTrue(FormattedText.TryParse(tome.Description, out var description, out _, TestContent.Types.TextColorNames));
        Assert.IsTrue(FormattedText.TryParse(tome.Summary, out var summary, out _));
        Assert.AreEqual("Teaches [b]Bolt.", summary.Text);
        Assert.IsFalse(summary.HasFormatting);
        StringAssert.Contains(description.Text, "\n[b]Bolt: " + FormattedText.Parse(spell.Description).Text);
        Assert.IsTrue(description.HasFormatting);
    }

    [TestMethod]
    public void EveryLootBoxesMarkup_IsCorrect()
    {
        var context = BuiltInTestModules.Build(GameBuildPass.CreatePlaceholderMap()).Context;
        foreach (var rarity in Enum.GetValues<ItemRarity>())
        {
            var item = context.Lootboxes.GetOrCreateItem(new LootboxKind(LootboxTypes.Adventurer.Id, rarity));

            Assert.IsEmpty(ChecksOf(context).ProblemsOf(item));
            Assert.IsTrue(FormattedText.Parse(item.Description).HasFormatting);
        }
    }

    [TestMethod]
    public void EveryColourName_IsDeclaredAndHasAColour_AndNothingElseDoes()
    {
        CollectionAssert.AreEquivalent(GameTextColorNames.All.ToArray(), TestContent.Types.TextColorNames.ToArray());
        CollectionAssert.AreEquivalent(GameTextColorNames.All.ToArray(), GameTextColors.ByName.Keys.ToArray());
    }

    [TestMethod]
    public void EveryDamageTypeButPhysical_HasAColourName()
    {
        var damageTypes = TestContent.Types.Tags.DeclaredTags.Where(static tag => tag != GameTags.Damage && !tag.IsSelfOrDescendantOf(GameTags.DamagePhysical) && tag.Name.StartsWith(GameTags.Damage.Name + ".", StringComparison.Ordinal)).ToList();

        Assert.IsNotEmpty(damageTypes);
        foreach (var damageType in damageTypes)
        {
            CollectionAssert.Contains(GameTextColorNames.All.ToArray(), damageType.Name[(GameTags.Damage.Name.Length + 1)..]);
        }
    }

    [TestMethod]
    public void AListOfMarkup_IsRefused()
    {
        Assert.ThrowsExactly<ArgumentException>(() => new ContentSchema("Test", [ContentField.ListOf<string>("t", "Texts", ContentFieldKind.Markup)]));
    }
}
