using Game.Bootstrap;
using Game.Effects;
using Game.Effects.Entries;
using Game.Modules.Auras;
using Game.Modules.Inventory;
using Game.Modules.Lootboxes;
using Game.Modules.StatModifiers;
using Game.Views;
using Microsoft.Xna.Framework;
using Presentation.UI;
using Presentation.UI.Content;
using Presentation.UI.Details;
using Presentation.UI.Inventory;
using Tests.UIEngine;
using UIEngine.Rendering;
using UIEngine.UI;

namespace Tests.Presentation;

/// <summary>Advanced mode's change after a line, and Item Details Comparison's difference on the better side only.</summary>
[TestClass]
[DoNotParallelize]
public sealed class ItemDetailsModeTests
{
    private const float ContentWidth = 460f;

    private static readonly Lazy<GameBuildPassResult> Build = new(() => BuiltInTestModules.Build(GameBuildPass.CreatePlaceholderMap()));

    private static PreviewedValue Value(float baseValue, float value) => new(baseValue, value, []);

    private static ShownValue Shown(float baseValue, float value) => new("Value", Value(baseValue, value), static amount => $"{amount:0.#}");

    [TestMethod]
    public void OneChangedValue_ShowsItsSignedDifference()
    {
        Assert.AreEqual(("(+7)", true), PreviewedValueText.Change([Shown(6, 13)]));
        Assert.AreEqual(("(-2)", false), PreviewedValueText.Change([Shown(6, 4)]));
        Assert.IsNull(PreviewedValueText.Change([Shown(6, 6)]));
    }

    [TestMethod]
    public void SeveralChangedValues_ShareTheirDifference_ElseTheirMultiplier_ElseListEach()
    {
        Assert.AreEqual(("(+13)", true), PreviewedValueText.Change([Shown(35, 48), Shown(40, 53)]));
        Assert.AreEqual(("(x2)", true), PreviewedValueText.Change([Shown(35, 70), Shown(40, 80)]));
        Assert.AreEqual(("(+1, +5)", true), PreviewedValueText.Change([Shown(4, 5), Shown(16, 21)]));
    }

    [TestMethod]
    public void TheTooltip_ListsBaseAndEachStep_WithNoTotal_HeadedByLabelWhenSeveralChanged()
    {
        var doubled = new PreviewedValue(7, 14, [new ValueContribution(ValueContributionKind.Modifier, StatModifierOperation.Multiplicative, 1f)]);

        Assert.AreEqual("Base: 7\nModifier: x2", PreviewedValueText.Tooltip([new ShownValue("Highest", doubled, static amount => $"{amount:0.#}")], EffectTextNames.None));
        Assert.IsNull(PreviewedValueText.Tooltip([Shown(6, 6)], EffectTextNames.None));
    }

    [TestMethod]
    public void ARangesTooltip_IsOneList_BaseAsARangeThenEachStep_WithNoTotal()
    {
        List<ValueContribution> plusTwo = [new ValueContribution(ValueContributionKind.Modifier, StatModifierOperation.Additive, 2f)];
        static string Format(float amount) => $"{amount:0.#}";

        Assert.AreEqual(
            "Base: 10-14\nModifier: +2",
            PreviewedValueText.Tooltip([new ShownValue("Lowest", new PreviewedValue(10, 12, plusTwo), Format), new ShownValue("Highest", new PreviewedValue(14, 16, plusTwo), Format)], EffectTextNames.None));
    }

    [TestMethod]
    [DataRow(53.0, StatUnit.Number, "(+53)")]
    [DataRow(25.0, StatUnit.Percent, "(+25%)")]
    [DataRow(-180.0, StatUnit.Frames, "(-3s)")]
    public void AComparisonDifference_IsWrittenInItsUnit(double difference, StatUnit unit, string expected)
    {
        Assert.AreEqual(expected, ComparisonLineStyles.DifferenceText(difference, unit));
    }

    [TestMethod]
    public void AComparison_ShowsTheDifferenceOnTheBetterSideOnly()
    {
        var context = Build.Value.Context;
        var stronger = context.Items.Get(BuiltInItemIds.HealthPotion);
        var weaker = stronger with { Id = Guid.NewGuid(), Effects = [new Effect([new DirectHeal(0.25f)])] };
        var elementPool = CreateElementPool();

        var strongerTexts = TextsOf(Open(elementPool, stronger, weaker));
        var weakerTexts = TextsOf(Open(elementPool, weaker, stronger));

        Assert.ContainsSingle(static text => text.EndsWith(" (+25%)", StringComparison.Ordinal), strongerTexts);
        Assert.IsFalse(weakerTexts.Any(static text => text.Contains("(+") || text.Contains("(-")), string.Join(" | ", weakerTexts));
    }

    /// <summary>A tag in a stat's text or suffix is shown as written: neither is markup.</summary>
    [TestMethod]
    public void AStatLine_IsOneElement_ItsSuffixInItsOwnColour_WithOneTooltip()
    {
        var elementPool = CreateElementPool();
        var parent = elementPool.CreateElement<Window>(null, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true },
            Layout = new ElementLayoutOptions { Size = new Vector2(ContentWidth, 100), DisplayMode = ElementDisplayMode.Fixed },
        });
        parent.Initialize();
        var stat = new ItemComparisonStat("key", "[b]Fire[/b] damage: 13", 13, HigherIsBetter: true, TooltipText: "Base: 6");
        var sections = new ActivatableDetailsSections(elementPool, TestFonts.Shared, EffectTextNames.None);

        sections.AddStatLine(parent, Vector2.Zero, ContentWidth, stat, new LineStyle(Color.Wheat, "([i]+7[/i])", Color.Tomato));

        var line = (TextWindow)Assert.ContainsSingle(parent.ChildElements);
        Assert.AreEqual("[b]Fire[/b] damage: 13 ([i]+7[/i])", line.OriginalText);
        Assert.AreEqual(Color.Wheat, line.TextColor);
        Assert.IsTrue(line.FormattedText.StyleAt(stat.DisplayText.Length - 1).IsPlain);
        Assert.AreEqual(Color.Tomato.PackedValue, line.FormattedText.StyleAt(stat.DisplayText.Length + 1).Color.PackedRgba);
        Assert.AreEqual("Base: 6", line.TooltipText?.Text);
        Assert.IsTrue(line.ShowsTooltipIndicator);
    }

    [TestMethod]
    public void ItemDetails_FormatsTheDescription_AndShowsANameAsWritten()
    {
        var item = Build.Value.Context.Items.Get(BuiltInItemIds.HealthPotion) with { Name = "[b]Potion", Description = "Tastes of [color=Fire]fire[/color]" };

        var lines = Descendants(Open(CreateElementPool(), item, DetailsMode.Simple)).OfType<TextWindow>().ToList();

        Assert.IsFalse(lines.Single(static line => line.OriginalText == "[b]Potion").FormattedText.HasFormatting);
        var description = lines.Single(static line => line.OriginalText == "Tastes of fire").FormattedText;
        Assert.AreEqual("Fire", description.StyleAt(description.Length - 1).Color.Name);
    }

    [TestMethod]
    [DataRow(DetailsMode.Simple)]
    [DataRow(DetailsMode.Advanced)]
    public void TheToxicIdol_ShowsItsAurasSection_AndNoSelfShape(DetailsMode mode)
    {
        var idol = Build.Value.Context.Items.Get(BuiltInItemIds.ToxicIdol);
        var window = Open(CreateElementPool(), idol, mode);

        var texts = TextsOf(window);
        var grantLine = texts.IndexOf("● Size 4 Poison Aura");
        Assert.IsGreaterThanOrEqualTo(0, grantLine, string.Join(" | ", texts));
        CollectionAssert.DoesNotContain(texts, "Poison aura", "The grant line names the aura; no heading repeats it.");
        Assert.IsFalse(texts.Any(static text => text.StartsWith("Shape:") || text.StartsWith("Range:")), string.Join(" | ", texts));
        Assert.AreEqual(mode == DetailsMode.Advanced ? 1 : 0, Descendants(window).OfType<global::Presentation.UI.Targeting.TargetSchematicElement>().Count(), "Only Advanced draws the aura's reach; a toggle has no activation schematic.");

        if (mode == DetailsMode.Simple)
        {
            CollectionAssert.DoesNotContain(texts, "Each second:");
            Assert.IsFalse(texts.Any(static text => text.Contains("(max ")), "A topped-up status is summed up by the grant line: " + string.Join(" | ", texts));
            return;
        }

        Assert.IsFalse(texts.Any(static text => text.StartsWith("Strength") || text.EndsWith(" Effect")), "The lines each second say how strong it is where: " + string.Join(" | ", texts));
        var eachSecond = texts.IndexOf(ActivatableDetailsSections.EachSecondLabel);
        CollectionAssert.AreEqual(new[] { ActivatableDetailsSections.EachSecondLabel, "+16 ☠ Poison (max 16) at the source", "+4 ☠ Poison (max 4) at the edge" }, texts.Skip(eachSecond).Take(3).ToArray());
        var lines = Descendants(window).OfType<TextWindow>().ToList();
        var labelX = lines.Single(static line => line.OriginalText == ActivatableDetailsSections.EachSecondLabel).AbsolutePosition.X;
        Assert.AreEqual(labelX + ActivatableDetailsSections.GroupIndent, lines.Single(static line => line.OriginalText == "+16 ☠ Poison (max 16) at the source").AbsolutePosition.X, 0.01f);
    }

    [TestMethod]
    [DataRow(DetailsMode.Simple)]
    [DataRow(DetailsMode.Advanced)]
    public void AnAurasDescription_ShowsInBothModes(DetailsMode mode)
    {
        var texts = TextsOf(Open(CreateElementPool(), Build.Value.Context.Items.Get(BuiltInItemIds.ToxicIdol), mode));

        CollectionAssert.Contains(texts, TestContent.Aura(BuiltInAuraIds.ToxicIdolPoison).Description, string.Join(" | ", texts));
    }

    [TestMethod]
    [DataRow(DetailsMode.Simple)]
    [DataRow(DetailsMode.Advanced)]
    public void AToggleItemsPlacementLine_EndsItsActivationLines(DetailsMode mode)
    {
        var texts = TextsOf(Open(CreateElementPool(), Build.Value.Context.Items.Get(BuiltInItemIds.ToxicIdol), mode));
        var placementIndex = texts.IndexOf(ToggleText.ItemPlacement);

        Assert.IsTrue(placementIndex > 0, string.Join(" | ", texts));
        Assert.IsTrue(placementIndex > texts.IndexOf(TestContent.Aura(BuiltInAuraIds.ToxicIdolPoison).Description), string.Join(" | ", texts));
        StringAssert.Contains(texts[placementIndex - 1], "Delayed", string.Join(" | ", texts));
    }

    [TestMethod]
    public void TheScrollOfTorch_ShowsItsGlowOnlyAura_ByItsGrantLineAlone_WithNoEffects()
    {
        var torch = Build.Value.Context.Items.Get(BuiltInItemIds.ScrollOfTorch);
        var texts = TextsOf(Open(CreateElementPool(), torch, DetailsMode.Advanced));

        var grantLine = texts.FindIndex(static text => text.StartsWith("● Size 3 Light Aura"));
        Assert.IsGreaterThanOrEqualTo(0, grantLine, string.Join(" | ", texts));
        CollectionAssert.DoesNotContain(texts, "Light aura", "The grant line names the aura; no heading repeats it.");
        Assert.IsFalse(texts.Any(static text => text.StartsWith("Strength")), string.Join(" | ", texts));
        CollectionAssert.DoesNotContain(texts, "Each second:");
    }

    [TestMethod]
    public void AFlatAura_ReadsTheSameAtTheSourceAndTheEdge()
    {
        var dreadIdol = Build.Value.Context.Items.Get(BuiltInItemIds.DreadIdol);
        var texts = TextsOf(Open(CreateElementPool(), dreadIdol, DetailsMode.Advanced));

        Assert.IsFalse(texts.Any(static text => text.StartsWith("Strength") || text.EndsWith(" Effect")), "A flat aura has no indicator: " + string.Join(" | ", texts));
        CollectionAssert.Contains(texts, "x4 😨 Caution (2s)");
        Assert.IsFalse(texts.Any(static text => text.EndsWith(" at the edge") && !text.StartsWith("Strength")), string.Join(" | ", texts));
    }

    [TestMethod]
    public void InSimple_AnAurasEffectsFollowItsGrantLine_WithNoStrengthOrEachSecondLines()
    {
        var texts = TextsOf(Open(CreateElementPool(), Build.Value.Context.Items.Get(BuiltInItemIds.DreadIdol), DetailsMode.Simple));

        var grantLine = texts.FindIndex(static text => text.StartsWith("● Size"));
        Assert.IsGreaterThanOrEqualTo(0, grantLine, string.Join(" | ", texts));
        Assert.AreEqual("x4 😨 Caution (2s)", texts[grantLine + 1], string.Join(" | ", texts));
        Assert.IsFalse(texts.Any(static text => text.StartsWith("Strength") || text == "Each second:"), string.Join(" | ", texts));
    }

    [TestMethod]
    public void InSimple_AGlowOnlyAura_IsItsGrantLineAndItsDescription()
    {
        var texts = TextsOf(Open(CreateElementPool(), Build.Value.Context.Items.Get(BuiltInItemIds.ScrollOfTorch), DetailsMode.Simple));

        var grantLine = texts.FindIndex(static text => text.StartsWith("● Size 3 Light Aura"));
        Assert.IsGreaterThanOrEqualTo(0, grantLine, string.Join(" | ", texts));
        CollectionAssert.AreEqual(new[] { TestContent.Aura(BuiltInAuraIds.TorchLight).Description, "Range 6" }, texts.Skip(grantLine + 1).Take(2).ToArray(), string.Join(" | ", texts));
    }
    [TestMethod]
    [DataRow(DetailsMode.Simple)]
    [DataRow(DetailsMode.Advanced)]
    public void ALootBox_ShowsWhatItOpensInto_AndUntradableAboveItsTags(DetailsMode mode)
    {
        var lootbox = Build.Value.Context.Lootboxes.GetOrCreateItem(new LootboxKind(LootboxTypes.Adventurer.Id, LootboxRarity.Bronze));
        var window = Open(CreateElementPool(), lootbox, mode);

        var texts = TextsOf(window);
        CollectionAssert.Contains(texts, "1-10 of one random item");
        Assert.AreEqual("Untradable", texts[^2], string.Join(" | ", texts));
        Assert.AreEqual(ItemFactsText.DescriptionOf(ItemRestriction.Untradable), Descendants(window).OfType<TextWindow>().Single(static line => line.OriginalText == "Untradable").TooltipText);
    }

    [TestMethod]
    public void ATradableItem_HasNoRestrictionLine_AndNoContents()
    {
        var texts = TextsOf(Open(CreateElementPool(), Build.Value.Context.Items.Get(BuiltInItemIds.HealthPotion), DetailsMode.Advanced));

        CollectionAssert.DoesNotContain(texts, "Untradable");
        Assert.IsFalse(texts.Any(static text => text.Contains("random item")));
    }

    [TestMethod]
    public void EveryContentsKind_IsDescribed()
    {
        var kinds = typeof(IItemContents).Assembly.GetTypes().Where(static type => typeof(IItemContents).IsAssignableFrom(type) && type is { IsInterface: false, IsAbstract: false });

        foreach (var kind in kinds)
        {
            Assert.Contains(kind, ItemFactsText.DescribedContentsKinds, $"{kind.Name} has no \"Opens into\" text.");
        }
    }

    [TestMethod]
    public void SetContents_ListEachItemByName_WithItsQuantity()
    {
        var names = new EffectTextNames(Items: Build.Value.Context.Items);
        var contents = new SetItemContents([new ItemContentsEntry(BuiltInItemIds.HealthPotion, 3)]);

        CollectionAssert.AreEqual(new[] { $"{Build.Value.Context.Items.Get(BuiltInItemIds.HealthPotion).Name} x3" }, ItemFactsText.Contents(contents, names).ToList());
    }

    private static ItemDetailsWindow Open(ElementPoolService elementPool, ItemDefinition shown, DetailsMode mode)
    {
        var window = elementPool.CreateElement<ItemDetailsWindow>(null, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true, ChildrenTileMode = ChildElementTileMode.Vertical },
            Layout = new ElementLayoutOptions { MaximumSize = new Vector2(ContentWidth, 2000), DisplayMode = ElementDisplayMode.WrapContent },
            Chrome = new ElementChromeOptions { ShowTitle = true, ShowBorder = true },
        });
        window.ChosenMode = () => mode;
        window.Configure(-1, ItemDetailsWindow.NoStackInstanceId, shown, ContentWidth);
        window.Initialize();
        return window;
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

    private static ElementPoolService CreateElementPool()
    {
        var context = Build.Value.Context;
        var fontService = TestFonts.Shared;
        var elementPool = TestElementPoolServiceFactory.Create(fontService);
        var actionStateView = TestActionStateViews.Over(Build.Value.EcsContext.ComponentManager, context.Actions, context.Items);
        elementPool.RegisterFactory(() => new TextDivider(TestElementServices.For(elementPool, fontService)));
        elementPool.RegisterFactory(() => new global::Presentation.UI.Targeting.TargetSchematicElement(TestElementServices.For(elementPool, fontService)));
        elementPool.RegisterFactory(() => new ItemDetailsWindow(TestElementServices.For(elementPool, fontService), new EffectTextNames(context.GameplayTags, context.Terrain, context.StatusEffectDisplays), actionStateView, new ActivationPreviews(context.EffectServices, context.SimulationClock), TestPlayerQuery.NoPlayer));
        return elementPool;
    }

    private static ItemDetailsWindow Open(ElementPoolService elementPool, ItemDefinition shown, ItemDefinition comparedAgainst)
    {
        var window = elementPool.CreateElement<ItemDetailsWindow>(null, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true, ChildrenTileMode = ChildElementTileMode.Vertical },
            Layout = new ElementLayoutOptions { MaximumSize = new Vector2(ContentWidth, 2000), DisplayMode = ElementDisplayMode.WrapContent },
            Chrome = new ElementChromeOptions { ShowTitle = true, ShowBorder = true },
        });
        window.AlwaysSimple = true;
        window.Configure(-1, ItemDetailsWindow.NoStackInstanceId, shown, ContentWidth, [comparedAgainst]);
        window.Initialize();
        return window;
    }

    private static List<string> TextsOf(Element element)
    {
        var texts = new List<string>();
        foreach (var child in element.ChildElements)
        {
            if (child is TextWindow textWindow)
            {
                texts.Add(textWindow.OriginalText);
            }

            texts.AddRange(TextsOf(child));
        }

        return texts;
    }
}
