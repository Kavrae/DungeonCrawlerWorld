using Game;
using Game.Bootstrap;
using Game.Modules;
using Game.Modules.Actions;
using Game.Views;
using Microsoft.Xna.Framework;
using Presentation.UI;
using Presentation.UI.Chrome;
using Presentation.UI.Details;
using Presentation.UI.Inventory;
using Tests.UIEngine;
using UIEngine.Rendering;
using UIEngine.UI;

namespace Tests.Presentation;

/// <summary>How tall the Comparison window is for every pair of built-in items or actions it can compare, in both modes: each must fit the height a comparison keeps for it (ComparisonChrome.HeightBudget).</summary>
[TestClass]
[DoNotParallelize]
public sealed class ComparisonSizeMeasurementTests
{
    private static readonly float ColumnWidth = InventoryChrome.WindowWidth;

    private static readonly Lazy<GameBuildPassResult> Build = new(() => BuiltInTestModules.Build(GameBuildPass.CreatePlaceholderMap()));

    private static EffectTextNames NamesOf(GameModuleContext context) => new(context.GameplayTags, context.Terrain, context.StatusEffectDisplays);

    private static ElementPoolService CreateElementPool()
    {
        var context = Build.Value.Context;
        var fontService = TestFonts.Shared;
        var elementPool = TestElementPoolServiceFactory.Create(fontService);
        _ = new SpriteSheetService(null, "Spritesheets", TestSprites.Resolver);
        var actionStateView = TestActionStateViews.Over(Build.Value.EcsContext.ComponentManager, context.Actions, context.Items);
        var previews = new ActivationPreviews(context.EffectServices, context.SimulationClock);

        elementPool.RegisterFactory(() => new TextDivider(TestElementServices.For(elementPool, fontService)));
        elementPool.RegisterFactory(() => new global::Presentation.UI.Targeting.TargetSchematicElement(TestElementServices.For(elementPool, fontService)));
        elementPool.RegisterFactory(() => new ItemDetailsWindow(TestElementServices.For(elementPool, fontService), NamesOf(context), actionStateView, previews, TestPlayerQuery.NoPlayer));
        elementPool.RegisterFactory(() => new ActionDetailsWindow(TestElementServices.For(elementPool, fontService), NamesOf(context), previews, new ActionDetailsUser(actionStateView, TestPlayerQuery.NoPlayer)));
        elementPool.RegisterFactory(() => new ComparisonWindow(TestElementServices.For(elementPool, fontService), NamesOf(context)));
        return elementPool;
    }

    private static ElementOptions DetailsWindowOptions() => new()
    {
        Hierarchy = new ElementHierarchyOptions { CanContainChildren = true, ChildrenTileMode = ChildElementTileMode.Vertical },
        Layout = new ElementLayoutOptions { MaximumSize = new Vector2(ColumnWidth, 4000), DisplayMode = ElementDisplayMode.WrapContent },
        Chrome = new ElementChromeOptions { ShowTitle = false, ShowBorder = true },
    };

    /// <summary>One details window's height split by section, plus what the window adds around them (padding, border).</summary>
    private sealed record Measured(string Name, Type? ActivatorType, IReadOnlyDictionary<string, float> Sections, float Overhead)
    {
        public float Height => Sections.Values.Sum() + Overhead;
    }

    /// <summary>Splits window's rows into sections at each divider: labelled ones by their label (any other label is the Effects heading), the plain ones by their place -- the last is Tags, an item's one before it the gold row, any other the description.</summary>
    private static Measured Measure(Window window, string name, Type? activatorType, bool isItem)
    {
        var children = window.ChildElements.Where(static child => child.IsVisible).ToList();
        var starts = new List<(int Index, string Label)> { (0, "Header") };
        var plainCount = 0;
        for (var index = 0; index < children.Count; index++)
        {
            if (children[index] is TextDivider divider)
            {
                var label = divider.Text.Text;
                starts.Add((index, label));
                if (label.Length == 0)
                {
                    plainCount++;
                }
            }
        }

        var sections = new Dictionary<string, float>();
        var plainSeen = 0;
        for (var i = 0; i < starts.Count; i++)
        {
            var top = children[starts[i].Index].Rectangle.Top;
            var bottom = i + 1 < starts.Count ? children[starts[i + 1].Index].Rectangle.Top : children[^1].Rectangle.Bottom;
            var label = starts[i].Label;
            var section = label switch
            {
                "Header" or "Cost" or "Activation" or "Resources" or "Opens into" or "Shop" => label,
                "" => ++plainSeen == plainCount ? "Tags" : isItem && plainSeen == plainCount - 1 ? "Gold" : "Description",
                _ => "Effects",
            };
            sections[section] = sections.GetValueOrDefault(section) + (bottom - top);
        }

        var contentHeight = children[^1].Rectangle.Bottom - children[0].Rectangle.Top;
        return new Measured(name, activatorType, sections, window.CurrentSize.Y - contentHeight);
    }

    private static List<Measured> MeasureItems(DetailsMode mode)
    {
        var elementPool = CreateElementPool();
        var measured = new List<Measured>();
        foreach (var item in Build.Value.Context.Items.Definitions.Where(static item => item.Activator is not null))
        {
            var window = elementPool.CreateElement<ItemDetailsWindow>(null, DetailsWindowOptions());
            window.ChosenMode = () => mode;
            window.Configure(-1, ItemDetailsWindow.NoStackInstanceId, item, ColumnWidth);
            window.Initialize();
            measured.Add(Measure(window, item.Name, item.Activator!.GetType(), isItem: true));
            window.Close();
        }

        return measured;
    }

    private static List<Measured> MeasureActions(DetailsMode mode)
    {
        var elementPool = CreateElementPool();
        var measured = new List<Measured>();
        foreach (var action in Build.Value.Context.Actions.Definitions)
        {
            var window = elementPool.CreateElement<ActionDetailsWindow>(null, DetailsWindowOptions());
            window.ChosenMode = () => mode;
            window.Configure(action, ColumnWidth);
            window.Initialize();
            measured.Add(Measure(window, action.Name, action.Activator.GetType(), isItem: false));
            window.Close();
        }

        return measured;
    }

    /// <summary>The pair's sections lined up: each section as tall as the taller side's, plus the window's own overhead.</summary>
    private static float AlignedHeight(Measured left, Measured right) =>
        left.Sections.Keys.Union(right.Sections.Keys).Sum(section => System.Math.Max(left.Sections.GetValueOrDefault(section), right.Sections.GetValueOrDefault(section))) +
        System.Math.Max(left.Overhead, right.Overhead);

    private static void Report(string kind, DetailsMode mode, List<Measured> measured)
    {
        var pairs = new List<(Measured Left, Measured Right, float Height)>();
        foreach (var group in measured.GroupBy(static entry => entry.ActivatorType))
        {
            var members = group.ToList();
            for (var i = 0; i < members.Count; i++)
            {
                for (var j = i + 1; j < members.Count; j++)
                {
                    pairs.Add((members[i], members[j], AlignedHeight(members[i], members[j])));
                }
            }
        }

        var tallestSingle = measured.MaxBy(static entry => entry.Height)!;
        Console.WriteLine($"== {kind}, {mode}: {measured.Count} measured, {pairs.Count} comparable pairs; tallest single {tallestSingle.Name} {tallestSingle.Height:0}");
        foreach (var pair in pairs.OrderByDescending(static pair => pair.Height).Take(5))
        {
            Console.WriteLine($"   {pair.Height:0}  {pair.Left.Name} ({pair.Left.Height:0}) | {pair.Right.Name} ({pair.Right.Height:0})  [{pair.Left.ActivatorType?.Name}]");
        }

        foreach (var entry in measured.OrderByDescending(static entry => entry.Height).Take(3))
        {
            Console.WriteLine($"   single {entry.Name} {entry.Height:0}: {string.Join(", ", entry.Sections.Select(static section => $"{section.Key} {section.Value:0}"))}, overhead {entry.Overhead:0}");
        }
    }

    [TestMethod]
    public void ReportsTheTallestComparablePairs()
    {
        foreach (var mode in new[] { DetailsMode.Simple, DetailsMode.Advanced })
        {
            var items = MeasureItems(mode);
            var actions = MeasureActions(mode);
            Report("Items", mode, items);
            Report("Actions", mode, actions);
            Assert.IsNotEmpty(items);
            Assert.IsNotEmpty(actions);
        }
    }

    [TestMethod]
    public void EveryComparablePair_InBothModes_FitsTheComparisonHeightBudget()
    {
        var context = Build.Value.Context;
        var elementPool = CreateElementPool();
        var actionStateView = TestActionStateViews.Over(Build.Value.EcsContext.ComponentManager, context.Actions, context.Items);
        var contents = new DetailsContentFactory(TestElementServices.For(elementPool, TestFonts.Shared), NamesOf(context), actionStateView, new ActivationPreviews(context.EffectServices, context.SimulationClock), TestPlayerQuery.NoPlayer);
        var items = context.Items.Definitions.Where(static item => item.Activator is not null)
            .Select(item => (item.Name, ActivatorType: item.Activator!.GetType(), Content: (IDetailsContent)contents.Item(-1, ItemDetailsWindow.NoStackInstanceId, item, shopPricing: null)));
        var actions = context.Actions.Definitions
            .Select(action => (action.Name, ActivatorType: action.Activator.GetType(), Content: (IDetailsContent)contents.Action(action)));
        var tooTall = new List<string>();
        var pairs = 0;

        foreach (var mode in new[] { DetailsMode.Simple, DetailsMode.Advanced })
        {
            foreach (var group in items.Concat(actions).GroupBy(static entry => entry.ActivatorType))
            {
                var members = group.ToList();
                foreach (var baseline in members)
                {
                    var window = elementPool.CreateElement<ComparisonWindow>(null, new ElementOptions
                    {
                        Hierarchy = new ElementHierarchyOptions { CanContainChildren = true, ChildrenTileMode = ChildElementTileMode.Vertical },
                        Layout = new ElementLayoutOptions { MaximumSize = new Vector2(4000, 4000), DisplayMode = ElementDisplayMode.WrapContent },
                        Chrome = new ElementChromeOptions { ShowTitle = false, ShowBorder = true, CanUserClose = true },
                    });
                    window.ChosenMode = () => mode;
                    window.Configure(baseline.Content, compared: null, ColumnWidth);
                    window.Initialize();
                    foreach (var compared in members.Where(compared => !ReferenceEquals(compared.Content, baseline.Content)))
                    {
                        window.ShowCompared(compared.Content);
                        pairs++;
                        if (window.CurrentSize.Y > ComparisonChrome.HeightBudget)
                        {
                            tooTall.Add($"{mode} {baseline.Name} | {compared.Name}: {window.CurrentSize.Y:0}");
                        }
                    }

                    window.Close();
                }
            }
        }

        Assert.IsGreaterThan(0, pairs);
        Assert.IsEmpty(tooTall, string.Join(Environment.NewLine, tooTall));
    }
}
