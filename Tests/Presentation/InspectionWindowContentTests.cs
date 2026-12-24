using Engine.Math;
using Game.Blueprints.Classes;
using Game.Blueprints.Races;
using Game.Bootstrap;
using Game.Modules.Core.Components;
using Game.Spawning;
using Game.World;
using Microsoft.Xna.Framework;
using Presentation.UI;
using Presentation.UI.Looting;
using Presentation.UI.Characteristics;
using Presentation.UI.Content;
using Tests.UIEngine;
using UIEngine.Rendering;
using UIEngine.UI;

namespace Tests.Presentation;

/// <summary>The inspector's header follows what the inspected entity is: every race and class it has, gained ones included, without selecting it again.</summary>
[TestClass]
[DoNotParallelize]
public sealed class InspectionWindowContentTests
{
    private static readonly Vector3Int Tile = new(5, 5, (int)MapLayer.Ground);

    private sealed record Harness(GameSession Session, Window Window, InspectionWindowContent Content, int EntityId)
    {
        public void Apply(Guid blueprintId) => Session.Internals.Factory.Apply(EntityId, Session.Catalogs.Definitions.GetId(blueprintId));

        public List<string> Lines()
        {
            Content.Update(new GameTime());
            var lines = new List<string>();
            Collect(Window, lines);
            return lines;
        }

        private static void Collect(Element element, List<string> lines)
        {
            foreach (var child in element.ChildElements)
            {
                if (child is Label label)
                {
                    lines.Add(label.Text);
                }

                Collect(child, lines);
            }
        }
    }

    private static Harness Inspect(InspectionMode mode)
    {
        var session = GameBootstrapper.Build(ValidatedMods.None, new Map(new Vector3Int(20, 20, 3)), TestContent.Layers, sessionSeed: 1, initialEntityCapacity: 100, initialComponentCapacity: 50);
        session.Internals.ProcessingTierResolver.SetReferencePosition(Tile);
        var entityId = session.Internals.Factory.Spawn(SpawnRequest.At(session.Catalogs.Definitions.GetId(Goblin.Id), Tile));

        var pool = TestElementPoolServiceFactory.Create(TestFonts.Shared);
        var services = TestElementServices.For(pool, TestFonts.Shared);
        pool.RegisterFactory(() => new TextDivider(services));
        pool.RegisterFactory(() => new FractionBarElement(services));
        pool.RegisterFactory(() => new FootprintIconElement(services));
        pool.RegisterFactory(() => new EntityIconElement(services, new SpriteSheetService(null, "Spritesheets", TestSprites.Resolver), session.Views.MapView));

        var mapViewState = new MapViewState { SelectedMapNodePosition = new Point(Tile.X, Tile.Y), InspectedEntityId = entityId, InspectionMode = mode };
        var content = new InspectionWindowContent(session.World, session.Views.MapView, mapViewState, session.EcsContext.ComponentManager, session.EcsContext.EntityManager, pool,
            session.Catalogs.Definitions, session.Internals.SpawnRecordRebuilder, session.Internals.Skeletons, session.Views.AuraView, session.Views.SightView,
            session.Views.ActionSourceNaming, session.Views.NpcDecisions, session.Views.ComponentInspection, TestAdminTools.Create(session).ComponentPropertyEdits);
        var window = pool.CreateElement<Window>(null, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true, ChildrenTileMode = ChildElementTileMode.Vertical },
            Layout = new ElementLayoutOptions { Size = new Vector2(400, 600), DisplayMode = ElementDisplayMode.Fixed },
        });
        window.SetContent(content);
        window.Initialize();
        return new Harness(session, window, content, entityId);
    }

    [TestMethod]
    [DataRow(InspectionMode.Basic)]
    [DataRow(InspectionMode.Detail)]
    public void ARaceGainedWhileInspected_JoinsTheRaceLine(InspectionMode mode)
    {
        var harness = Inspect(mode);
        CollectionAssert.Contains(harness.Lines(), "Race: Goblin");

        harness.Apply(Human.Id);

        var lines = harness.Lines();
        CollectionAssert.Contains(lines, "Race: Goblin, Human");
        CollectionAssert.DoesNotContain(lines, "Race: Goblin");
    }

    [TestMethod]
    [DataRow(InspectionMode.Basic)]
    [DataRow(InspectionMode.Detail)]
    public void ClassesGainedWhileInspected_AreAllListed(InspectionMode mode)
    {
        var harness = Inspect(mode);
        Assert.IsFalse(harness.Lines().Any(line => line.StartsWith("Class:", StringComparison.Ordinal)));

        harness.Apply(Engineer.Id);
        CollectionAssert.Contains(harness.Lines(), "Class: Engineer");

        harness.Apply(Tank.Id);
        CollectionAssert.Contains(harness.Lines(), "Class: Engineer, Tank");
    }

    [TestMethod]
    [DataRow(InspectionMode.Basic)]
    [DataRow(InspectionMode.Detail)]
    public void AGrownCreature_ShowsItsNewFootprint(InspectionMode mode)
    {
        var harness = Inspect(mode);
        harness.Lines();
        Assert.AreEqual(new Vector2Byte(1, 1), FootprintOf(harness.Window)!.Value);

        Assert.IsTrue(harness.Session.Internals.Factory.SizeChanges.TryChange(harness.EntityId, SizeChangeDirection.Grow, expiresAtFrame: 600));
        harness.Lines();

        Assert.AreEqual(new Vector2Byte(2, 2), FootprintOf(harness.Window)!.Value);
    }

    [TestMethod]
    [DataRow(InspectionMode.Basic)]
    [DataRow(InspectionMode.Detail)]
    public void ACreatureShrunkToTiny_ShowsTheTinySymbolInPlaceOfItsFootprint(InspectionMode mode)
    {
        var harness = Inspect(mode);
        harness.Lines();

        Assert.IsTrue(harness.Session.Internals.Factory.SizeChanges.TryChange(harness.EntityId, SizeChangeDirection.Shrink, expiresAtFrame: 600));
        harness.Lines();

        Assert.IsNull(FootprintOf(harness.Window));
    }

    private static Vector2Byte? FootprintOf(Element element) =>
        element is FootprintIconElement icon ? icon.Footprint : element.ChildElements.Select(FootprintOf).FirstOrDefault(footprint => footprint is not null);

    [TestMethod]
    [DataRow(InspectionMode.Basic)]
    [DataRow(InspectionMode.Detail)]
    public void NothingGained_KeepsTheSameHeader(InspectionMode mode)
    {
        var harness = Inspect(mode);
        harness.Content.Update(new GameTime());
        var before = harness.Window.ChildElements.SelectMany(child => child.ChildElements).ToList();

        harness.Content.Update(new GameTime());

        Assert.IsNotEmpty(before);
        CollectionAssert.AreEqual(before, harness.Window.ChildElements.SelectMany(child => child.ChildElements).ToList());
    }
}
