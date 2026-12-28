using System.Runtime.CompilerServices;
using Builders.Editing;
using DungeonCrawlerWorld.Workshop;
using Engine.Content;
using Engine.Tags;
using Game.Bootstrap;
using Game.Content;
using Game.Effects;
using Game.Modules.Actions;
using Game.Modules.Auras;
using Game.Modules.Inventory;
using Game.Tags;
using Game.Terrain;
using Workshop.Editing;

namespace Workshop.Tests.Editing;

/// <summary>The choices the Workshop offers are exactly those the content checks accept.</summary>
[TestClass]
public sealed class GameChoiceRulesTests
{
    private static readonly Lazy<GameSession> Session = new(() => ContentSession.Build(ContentSession.ValidateMods(Path.Combine(AppContext.BaseDirectory, "NoMods"), WorkshopTestContent.Master, []), WorkshopTestContent.Master, [], TextWriter.Null));

    private static ContentTypeRegistry Types => Session.Value.Catalogs.ContentTypes;

    private static ContentPath OwnEffect => ContentPath.Root.Key("fx").Element(0);

    private static ContentPath NestedEffect => OwnEffect.Key(EffectRecordKeys.Entries).Element(0).Key("fx").Element(0);

    private static bool OffersEntry(string tableName, Type recordType, ContentPath effectPath, string entryType)
    {
        var record = new EditableContentRecord(tableName, recordType, $"{{\"id\":\"{ContentGuid.Format(Guid.NewGuid())}\",\"n\":\"Test\"}}");
        var schema = Types.GetValueCodec(typeof(Effect)).Schema;
        return GameChoiceRules.Offers(new ContentInspectorPlace(record, effectPath, schema, schema.FieldOf(EffectRecordKeys.Entries)), entryType, Types);
    }

    private static IEffectEntry EntryOf(Type entryType) => entryType == typeof(AuraSourceGrant)
        ? new AuraSourceGrant(Session.Value.Content.Auras.First(), 1, 1, null)
        : (IEffectEntry)RuntimeHelpers.GetUninitializedObject(entryType);

    [TestMethod]
    public void AnAuraIsOfferedAnEntryType_ExactlyWhenItsCheckPasses()
    {
        var aura = Session.Value.Content.Auras.First();
        foreach (var (name, codec) in Types.MembersOf(typeof(IEffectEntry)))
        {
            var passes = AuraContentValidation.ProblemsOf(aura with { Effects = [new Effect([EntryOf(codec.ValueType)])] }).Count == 0;

            Assert.AreEqual(passes, OffersEntry(GameContent.AurasTable, typeof(AuraDefinition), OwnEffect, name), name);
        }
    }

    [TestMethod]
    public void ATerrainIsOfferedAnEntryType_ExactlyWhenItsCheckPasses()
    {
        var terrain = Session.Value.Content.Terrain.First().Value;
        foreach (var (name, codec) in Types.MembersOf(typeof(IEffectEntry)))
        {
            var passes = TerrainContentValidation.ProblemsOf(terrain with { Effects = [new Effect([EntryOf(codec.ValueType)])] }).Count == 0;

            Assert.AreEqual(passes, OffersEntry(GameContent.TerrainTable, typeof(TerrainDefinition), OwnEffect, name), name);
        }
    }

    [TestMethod]
    public void AnActionsEntries_AndOnesNestedInAnAura_AreNotLimited()
    {
        foreach (var (name, _) in Types.MembersOf(typeof(IEffectEntry)))
        {
            Assert.IsTrue(OffersEntry(GameContent.ActionsTable, typeof(ActionDefinition), OwnEffect, name), name);
            Assert.IsTrue(OffersEntry(GameContent.AurasTable, typeof(AuraDefinition), NestedEffect, name), name);
        }
    }

    [TestMethod]
    public void EveryActivationTagIsOffered_ExactlyWhenItsCheckPasses()
    {
        var aura = Session.Value.Content.Auras.First();
        var schema = Types.GetValueCodec(typeof(AuraDefinition)).Schema;
        var record = new EditableContentRecord(GameContent.AurasTable, typeof(AuraDefinition), $"{{\"id\":\"{ContentGuid.Format(aura.Id)}\"}}");
        var place = new ContentInspectorPlace(record, ContentPath.Root, schema, schema.FieldOf("t"));
        foreach (var name in ContentSchemas.TagNames(Types, GameTagDomains.Activation))
        {
            var passes = ContentTagValidation.ProblemsOf(Types.Tags, aura with { Effects = [], Tags = [GameplayTag.Get(name)] }, "Test").Count == 0;

            Assert.AreEqual(passes, GameChoiceRules.Offers(place, name, Types), name);
        }
    }

    [TestMethod]
    public void AnItemIsNotOfferedTheJunkTag()
    {
        var schema = Types.GetValueCodec(typeof(ItemDefinition)).Schema;
        var record = new EditableContentRecord(GameContent.ItemsTable, typeof(ItemDefinition), $"{{\"id\":\"{ContentGuid.Format(Guid.NewGuid())}\"}}");
        var place = new ContentInspectorPlace(record, ContentPath.Root, schema, schema.FieldOf("t"));

        Assert.IsFalse(GameChoiceRules.Offers(place, GameTags.ItemJunk.Name, Types));
        Assert.IsTrue(GameChoiceRules.Offers(place, GameTags.ItemConsumable.Name, Types));
    }
}
