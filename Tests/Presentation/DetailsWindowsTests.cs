using Engine.Tags;
using Engine.Text;
using Game;
using Game.Effects;
using Game.Effects.Entries;
using Microsoft.Xna.Framework;
using Game.Bootstrap;
using Game.Modules;
using Game.Modules.Actions;
using Game.Modules.Inventory;
using Game.Views;
using Presentation.UI;
using Presentation.UI.Details;
using Presentation.UI.Inventory;
using Tests.UIEngine;
using UIEngine.Rendering;
using UIEngine.UI;

namespace Tests.Presentation;

/// <summary>Item Details, Action Details and Aura Details show every built-in item, action and aura with the sections they share, in the same order.</summary>
[TestClass]
[DoNotParallelize]
public sealed class DetailsWindowsTests
{
    private const float ContentWidth = 460f;

    private static readonly Lazy<GameBuildPassResult> Build = new(() => BuiltInTestModules.Build(GameBuildPass.CreatePlaceholderMap()));

    private static EffectTextNames NamesOf(GameModuleContext context) => new(context.GameplayTags, context.Terrain, context.StatusEffectDisplays);

    private static ElementPoolService CreateElementPool()
    {
        var context = Build.Value.Context;
        var fontService = TestFonts.Shared;
        var elementPool = TestElementPoolServiceFactory.Create(fontService);
        var spriteSheetService = new SpriteSheetService(null, "Spritesheets", TestSprites.Resolver);
        var actionStateView = TestActionStateViews.Over(Build.Value.EcsContext.ComponentManager, context.Actions, context.Items);

        elementPool.RegisterFactory(() => new TextDivider(TestElementServices.For(elementPool, fontService)));
        elementPool.RegisterFactory(() => new global::Presentation.UI.Targeting.TargetSchematicElement(TestElementServices.For(elementPool, fontService)));
        elementPool.RegisterFactory(() => new ItemDetailsWindow(TestElementServices.For(elementPool, fontService), NamesOf(context), actionStateView, new ActivationPreviews(context.EffectServices, context.SimulationClock), TestPlayerQuery.NoPlayer));
        elementPool.RegisterFactory(() => new ActionDetailsWindow(TestElementServices.For(elementPool, fontService), NamesOf(context)));
        elementPool.RegisterFactory(() => new AuraDetailsWindow(TestElementServices.For(elementPool, fontService), NamesOf(context)));
        return elementPool;
    }

    private static ElementOptions DetailsWindowOptions() => new()
    {
        Hierarchy = new ElementHierarchyOptions { CanContainChildren = true, ChildrenTileMode = ChildElementTileMode.Vertical },
        Layout = new ElementLayoutOptions { MaximumSize = new Vector2(ContentWidth, 2000), DisplayMode = ElementDisplayMode.WrapContent },
        Chrome = new ElementChromeOptions { ShowTitle = true, ShowBorder = true },
    };

    /// <summary>Every TextWindow's text under element, depth first in child order -- the order the window shows them in.</summary>
    private static List<string> TextsInOrder(Element element)
    {
        var texts = new List<string>();
        foreach (var child in element.ChildElements)
        {
            if (child is TextWindow textWindow)
            {
                texts.Add(textWindow.OriginalText);
            }

            texts.AddRange(TextsInOrder(child));
        }

        return texts;
    }

    private static string TagLine(ActivatableDefinition definition, GameplayTagRegistry gameplayTags)
    {
        var displayNames = new List<string>();
        foreach (var tag in definition.Tags)
        {
            var icon = HeldEffectIcons.DamageType(tag) is { } damageTypeIcon ? $"{damageTypeIcon.Glyph} " : string.Empty;
            displayNames.Add($"{icon}{gameplayTags.GetDisplayName(tag)}");
        }

        return string.Join(", ", displayNames);
    }

    /// <summary>Asserts the shared sections appear in texts in order -- name, effect lines, activation lines, description, tags -- and returns where the description (or, without one, the last activation line) sits.</summary>
    private static int AssertSharedSectionsInOrder(List<string> texts, ActivatableDefinition definition, IActionActivator? activator, DetailsMode detailsMode)
    {
        var context = Build.Value.Context;
        var expected = new List<string> { definition.Name };

        var effectLines = ItemComparisonStatExtraction.ExtractEffectStats(definition, NamesOf(context), detailsMode).Select(stat => stat.DisplayText.Text).ToList();
        expected.AddRange(effectLines.Count > 0 ? effectLines : ["None"]);

        if (activator is not null)
        {
            expected.AddRange(ItemComparisonStatExtraction.ExtractActivatorStats(activator, preview: null, detailsMode).Select(stat => stat.DisplayText.Text));
        }

        if (!string.IsNullOrWhiteSpace(definition.Description))
        {
            expected.Add(AuthoredText.Parse(definition.Description).Text);
        }

        var searchFrom = 0;
        var lastFound = -1;
        foreach (var line in expected)
        {
            var index = texts.IndexOf(line, searchFrom);
            Assert.IsGreaterThanOrEqualTo(0, index, $"{definition.Name}: \"{line}\" is missing or out of order in [{string.Join(" | ", texts)}].");
            lastFound = index;
            searchFrom = index + 1;
        }

        Assert.AreEqual(TagLine(definition, context.GameplayTags), texts[^1], $"{definition.Name}: the tags are not the last line.");
        return lastFound;
    }

    [TestMethod]
    [DataRow(DetailsMode.Simple, "Sell:")]
    [DataRow(DetailsMode.Advanced, "Buy:")]
    public void ItemDetails_ShowsEveryBuiltInItem_SharedSectionsInOrder_ThenGoldThenTags(DetailsMode mode, string firstPriceLabel)
    {
        var elementPool = CreateElementPool();
        foreach (var item in Build.Value.Context.Items.Definitions)
        {
            var window = elementPool.CreateElement<ItemDetailsWindow>(null, DetailsWindowOptions());
            window.ChosenMode = () => mode;
            window.Configure(-1, ItemDetailsWindow.NoStackInstanceId, item, ContentWidth);
            window.Initialize();

            var texts = TextsInOrder(window);
            var lastSharedLine = AssertSharedSectionsInOrder(texts, item, item.Activator, mode);
            var goldLine = texts.IndexOf(firstPriceLabel, lastSharedLine + 1);
            Assert.IsGreaterThan(lastSharedLine, goldLine, $"{item.Name}: the gold value is missing or comes before the shared sections.");
            Assert.AreEqual($"{item.GoldValue}g", texts[goldLine + 1], $"{item.Name}: the price is not beside its label.");
            if (mode == DetailsMode.Advanced)
            {
                CollectionAssert.AreEqual(new[] { "Sell:", $"{item.GoldValue}g" }, texts.Skip(goldLine + 2).Take(2).ToArray(), $"{item.Name}: the sell price is not on the line under the buy price.");
            }

            window.Close();
        }
    }

    [TestMethod]
    public void ItemDetails_AToggleCost_IsListedUnderItsTurnOnAndUpkeepLabels_WithNoPrefixOnTheLines()
    {
        var elementPool = CreateElementPool();
        var item = TestContent.Item(BuiltInItemIds.ToxicIdol) with
        {
            ActivationEffects = [new Effect([new ManaDrain(5)])],
            Toggle = new ToggleSpec(new TogglePeriodicEffects([new Effect([new ManaDrain(1)])], IntervalFrames: (ushort)GameFrameRate.FramesPerSecond)),
        };
        var window = elementPool.CreateElement<ItemDetailsWindow>(null, DetailsWindowOptions());
        window.ChosenMode = () => DetailsMode.Simple;
        window.Configure(-1, ItemDetailsWindow.NoStackInstanceId, item, ContentWidth);
        window.Initialize();

        var texts = TextsInOrder(window);
        var cost = texts.IndexOf("To turn on:");

        Assert.IsGreaterThanOrEqualTo(0, cost, $"No turn-on label in [{string.Join(" | ", texts)}].");
        CollectionAssert.AreEqual(new[] { "To turn on:", "Mana Drain 5", "Each second:", "Mana Drain 1" }, texts.Skip(cost).Take(4).ToArray());
        var lines = DescendantTextWindows(window).Where(static line => line.OriginalText is "Mana Drain 5" or "Each second:" or "Mana Drain 1").ToDictionary(static line => line.OriginalText, static line => line.AbsolutePosition.X);
        Assert.AreEqual(lines["Each second:"] + ActivatableDetailsSections.GroupIndent, lines["Mana Drain 1"], 0.01f, "The upkeep's lines sit indented under its label.");
        Assert.AreEqual(lines["Each second:"], lines["Mana Drain 5"], 0.01f, "What turning it on takes isn't indented.");
        window.Close();
    }

    [TestMethod]
    public void ItemDetails_SimpleMode_DrawsNoSchematic_LeavesOutShapeLines_AndShowsTimingAsOneWordUnlessImmediate()
    {
        var elementPool = CreateElementPool();
        foreach (var item in Build.Value.Context.Items.Definitions.Where(static item => item.Activator is not null))
        {
            var window = elementPool.CreateElement<ItemDetailsWindow>(null, DetailsWindowOptions());
            window.ChosenMode = () => DetailsMode.Simple;
            window.Configure(-1, ItemDetailsWindow.NoStackInstanceId, item, ContentWidth);
            window.Initialize();

            var texts = TextsInOrder(window);
            Assert.IsFalse(texts.Any(static text => text.StartsWith("Shape:") || text.StartsWith("Range:") || text.StartsWith("Area Size:") || text.StartsWith("Timing:")), $"{item.Name}: [{string.Join(" | ", texts)}]");
            var timingWord = TimingText.Word(item.Activator!.Timing.Category);
            Assert.AreEqual(item.Activator.Timing.Category != ActionTimingCategory.Immediate, texts.Contains(timingWord), $"{item.Name}: \"{timingWord}\".");
            Assert.IsFalse(HasSchematic(window), $"{item.Name}: Simple draws no target schematic.");

            window.Close();
        }
    }

    [TestMethod]
    public void ItemDetails_AdvancedMode_HasTimingWithItsTooltip_AndTheRangeOnTheSchematic_NotAsALine()
    {
        var elementPool = CreateElementPool();
        var wand = Build.Value.Context.Items.Get(BuiltInItemIds.WandOfFireball);
        var window = elementPool.CreateElement<ItemDetailsWindow>(null, DetailsWindowOptions());
        window.ChosenMode = () => DetailsMode.Advanced;
        window.Configure(-1, ItemDetailsWindow.NoStackInstanceId, wand, ContentWidth);
        window.Initialize();

        var timing = DescendantTextWindows(window).Single(static line => line.OriginalText.StartsWith("Timing:"));
        Assert.AreEqual($"Timing: {TimingText.Word(wand.Activator!.Timing.Category)}", timing.OriginalText);
        Assert.AreEqual(TimingText.Tooltip(wand.Activator.Timing.Category), timing.TooltipText);
        Assert.AreEqual(timing.OriginalText, timing.TooltipTitle?.Text);
        Assert.IsFalse(TextsInOrder(window).Any(static text => text.StartsWith("Shape:") || text.StartsWith("Range:") || text.StartsWith("Area Size:")));

        var schematic = Descendants(window).OfType<global::Presentation.UI.Targeting.TargetSchematicElement>().Single();
        var rangeTitle = $"{TargetPathText.Word(wand.Activator.Targeting)} {wand.Activator.Targeting.MaximumRange}";
        var range = DescendantTextWindows(window).Single(line => line.TooltipTitle?.Text == rangeTitle);
        Assert.AreEqual(wand.Activator.Targeting.MaximumRange.ToString(), range.OriginalText);
        Assert.AreSame(schematic.ParentElement, range.ParentElement, "The range label sits in the schematic's row.");
    }

    private static IEnumerable<Element> Descendants(Element element)
    {
        foreach (var child in element.ChildElements)
        {
            yield return child;
            foreach (var descendant in Descendants(child))
            {
                yield return descendant;
            }
        }
    }

    private static bool HasSchematic(Element element) =>
        element.ChildElements.Any(static child => child is global::Presentation.UI.Targeting.TargetSchematicElement || HasSchematic(child));

    private static IEnumerable<TextWindow> DescendantTextWindows(Element element)
    {
        foreach (var child in element.ChildElements)
        {
            if (child is TextWindow textWindow)
            {
                yield return textWindow;
            }

            foreach (var descendant in DescendantTextWindows(child))
            {
                yield return descendant;
            }
        }
    }

    [TestMethod]
    public void ActionDetails_ShowsEveryBuiltInAction_SharedSectionsInOrder_WithNoGold()
    {
        var elementPool = CreateElementPool();
        foreach (var action in Build.Value.Context.Actions.Definitions)
        {
            var window = elementPool.CreateElement<ActionDetailsWindow>(null, DetailsWindowOptions());
            window.Configure(action, ContentWidth);
            window.Initialize();

            var texts = TextsInOrder(window);
            AssertSharedSectionsInOrder(texts, action, action.Activator, DetailsMode.Advanced);
            Assert.IsFalse(texts.Any(text => text.EndsWith('G') && int.TryParse(text[..^1], out _)), $"{action.Name}: an action shows a gold value.");

            window.Close();
        }
    }

    [TestMethod]
    public void AuraDetailsContent_ComparedWithAnEditOfItself_LinesUpEveryLine_AndNeverRanksItsStrength()
    {
        var context = Build.Value.Context;
        var services = TestElementServices.For(CreateElementPool(), TestFonts.Shared);
        var master = TestContent.Aura(Game.Modules.Auras.BuiltInAuraIds.ToxicIdolPoison);
        var baseline = new AuraDetailsContent(services, NamesOf(context));
        baseline.Configure(master);
        var edited = new AuraDetailsContent(services, NamesOf(context));
        edited.Configure(master with { Falloff = Engine.Tiles.AuraFalloff.None, Magnitude = Game.Modules.Auras.AuraMagnitude.Flat });
        var styles = new ComparisonLineStyles(NamesOf(context));
        styles.SetBaseline(baseline.ComparisonStats(DetailsMode.Advanced));

        var compared = edited.ComparisonStats(DetailsMode.Advanced);

        Assert.IsNotEmpty(compared);
        Assert.IsTrue(compared.All(stat => styles.Resolve(stat).Mark == ComparisonMark.None), string.Join(" | ", compared.Select(stat => $"{stat.Key}: {styles.Resolve(stat).Mark}")));
        CollectionAssert.IsSubsetOf(compared.Where(static stat => stat.Key.StartsWith("effect", StringComparison.Ordinal)).Select(static stat => stat.Key).ToList(), baseline.ComparisonStats(DetailsMode.Advanced).Select(static stat => stat.Key).ToList(), "Each tick's lines line up with the baseline's.");
    }

    [TestMethod]
    public void AuraDetails_ShowsEveryAura_NameStrengthEffectsThenTags()
    {
        var context = Build.Value.Context;
        var elementPool = CreateElementPool();
        Assert.IsGreaterThan(0, context.Auras.Count);

        for (var auraId = 0; auraId < context.Auras.Count; auraId++)
        {
            var aura = context.Auras.Get((byte)auraId);
            var window = elementPool.CreateElement<AuraDetailsWindow>(null, DetailsWindowOptions());
            window.Configure(aura, ContentWidth);
            window.Initialize();

            var texts = TextsInOrder(window);
            var effectLines = ItemComparisonStatExtraction.ExtractEffectStats(aura.Effects, NamesOf(context), DetailsMode.Advanced).Select(stat => stat.DisplayText.Text).ToList();
            List<string> expected = [aura.Name, .. AuraDetailsContent.StrengthLines(aura), .. effectLines.Count > 0 ? effectLines : ["None"]];

            var searchFrom = 0;
            foreach (var line in expected)
            {
                var index = texts.IndexOf(line, searchFrom);
                Assert.IsGreaterThanOrEqualTo(0, index, $"{aura.Name}: \"{line}\" is missing or out of order in [{string.Join(" | ", texts)}].");
                searchFrom = index + 1;
            }

            var tagNames = new List<string>();
            foreach (var tag in aura.Tags)
            {
                tagNames.Add(context.GameplayTags.GetDisplayName(tag));
            }

            Assert.AreEqual(string.Join(", ", tagNames), texts[^1], $"{aura.Name}: the tags are not the last line.");
            window.Close();
        }
    }

    [TestMethod]
    public void ActionDetails_ReconfiguredWithAnotherAction_ShowsOnlyTheNewOne()
    {
        var elementPool = CreateElementPool();
        var actions = Build.Value.Context.Actions.Definitions.ToList();
        var window = elementPool.CreateElement<ActionDetailsWindow>(null, DetailsWindowOptions());
        window.Configure(actions[0], ContentWidth);
        window.Initialize();

        window.Configure(actions[1], ContentWidth);

        var texts = TextsInOrder(window);
        Assert.AreEqual(actions[1].Name, texts[0]);
        CollectionAssert.DoesNotContain(texts, actions[0].Name);
    }
}
