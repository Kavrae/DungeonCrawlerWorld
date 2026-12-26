using System.Text.Json;
using System.Text.Json.Nodes;
using Builders.Editing;
using DungeonCrawlerWorld.Workshop;
using Engine.Content;
using Engine.Tiles;
using Game.Bootstrap;
using Game.Content;
using Game.Modules.Actions;
using Game.Modules.Inventory;
using Workshop.Editing;

namespace Workshop.Tests.Editing;

/// <summary>What the Workshop offers for an action's or item's activator and targeting: never a choice its checks refuse, and never a setting that can't be reached.</summary>
[TestClass]
public sealed class ActivatableRecordRulesTests
{
    private sealed record Use(string Name, string TableName, string Activator, string? Tag = null, bool HasToggle = false)
    {
        public override string ToString() => Name;
    }

    private readonly record struct State(TargetShape Shape, TargetPath Path, TargetAnchor Anchor, TargetingModes Modes, PathWallRule PathWalls);

    private static readonly Lazy<GameSession> Session = new(() => ContentSession.Build(ContentSession.ValidateMods(Path.Combine(AppContext.BaseDirectory, "NoMods"), WorkshopTestContent.Master, []), WorkshopTestContent.Master, [], TextWriter.Null));

    private static readonly TargetShape[] Shapes = [TargetShape.Self, TargetShape.SingleTarget, TargetShape.Adjacent, TargetShape.Circle];

    private static readonly string[] LimitedKeys = [TargetingKeys.Shape, TargetingKeys.Path, TargetingKeys.Anchor, TargetingKeys.Modes, TargetingKeys.PathWalls];

    private static readonly Use[] Uses =
    [
        new("Action", GameContent.ActionsTable, "Direct"),
        new("Melee action", GameContent.ActionsTable, "Direct", Tag: "Delivery.Melee"),
        new("Toggle action", GameContent.ActionsTable, "Spell", HasToggle: true),
        new("Potion", GameContent.ItemsTable, "Potion"),
        new("Consumable", GameContent.ItemsTable, "Consumable"),
    ];

    public static IEnumerable<object[]> UseNames => Uses.Select(static use => new object[] { use.Name });

    private static ContentTypeRegistry Types => Session.Value.Catalogs.ContentTypes;

    private static ContentPath ActivatorPath => ContentPath.Root.Key(ActivatableContent.ActivatorKey);

    private static ContentPath TargetingPath => ActivatorPath.Key(ActivatableContent.TargetingKey);

    private static Type TypeOf(string tableName) => tableName == GameContent.ItemsTable ? typeof(ItemDefinition) : typeof(ActionDefinition);

    private static EditableContentRecord RecordWith(string tableName, JsonNode activator, string? tag = null, bool hasToggle = false)
    {
        var json = new JsonObject { [ContentTable.IdKey] = ContentGuid.Format(Guid.NewGuid()), [ActivatableContent.NameKey] = "Test", [ActivatableContent.GlyphKey] = "?", [ActivatableContent.ActivatorKey] = activator };
        if (tag is not null)
        {
            json[ActivatableContent.TagsKey] = new JsonArray(tag);
        }

        if (hasToggle)
        {
            json[ActivatableContent.ToggleKey] = new JsonObject();
        }

        return new EditableContentRecord(tableName, TypeOf(tableName), json.ToJsonString());
    }

    private static EditableContentRecord RecordOf(Use use, State state) => RecordWith(use.TableName, new JsonObject
    {
        [ContentWriter.DiscriminatorKey] = use.Activator,
        [ActivatableContent.TargetingKey] = new JsonObject
        {
            [TargetingKeys.Shape] = state.Shape.ToString(),
            [TargetingKeys.Path] = state.Path.ToString(),
            [TargetingKeys.Anchor] = state.Anchor.ToString(),
            [TargetingKeys.Modes] = state.Modes.ToString(),
            [TargetingKeys.PathWalls] = state.PathWalls.ToString(),
        },
        [ActivatableContent.TimingKey] = new JsonObject(),
    }, use.Tag, use.HasToggle);

    private static bool Offers(EditableContentRecord record, string key, string choice)
    {
        var schema = Types.GetValueCodec(typeof(TargetingSpec)).Schema;
        return GameChoiceRules.Offers(new ContentInspectorPlace(record, TargetingPath, schema, schema.FieldOf(key)!), choice, Types);
    }

    private static IEnumerable<State> StatesOver(IEnumerable<TargetShape> shapes) =>
        from shape in shapes
        from path in Enum.GetValues<TargetPath>()
        from anchor in Enum.GetValues<TargetAnchor>()
        from modes in Enum.GetValues<TargetingModes>()
        from pathWalls in Enum.GetValues<PathWallRule>()
        select new State(shape, path, anchor, modes, pathWalls);

    /// <summary>Each state one change of one field away, through what its list offers; a shape held can always be unticked.</summary>
    private static IEnumerable<State> NextFrom(Use use, State state)
    {
        var record = RecordOf(use, state);
        foreach (var shape in Shapes)
        {
            if ((state.Shape & shape) != 0 || Offers(record, TargetingKeys.Shape, shape.ToString()))
            {
                yield return state with { Shape = state.Shape ^ shape };
            }
        }

        foreach (var path in Enum.GetValues<TargetPath>().Where(path => Offers(record, TargetingKeys.Path, path.ToString())))
        {
            yield return state with { Path = path };
        }

        foreach (var anchor in Enum.GetValues<TargetAnchor>().Where(anchor => Offers(record, TargetingKeys.Anchor, anchor.ToString())))
        {
            yield return state with { Anchor = anchor };
        }

        foreach (var modes in Enum.GetValues<TargetingModes>().Where(modes => Offers(record, TargetingKeys.Modes, modes.ToString())))
        {
            yield return state with { Modes = modes };
        }

        foreach (var pathWalls in Enum.GetValues<PathWallRule>().Where(pathWalls => Offers(record, TargetingKeys.PathWalls, pathWalls.ToString())))
        {
            yield return state with { PathWalls = pathWalls };
        }
    }

    private static HashSet<State> ReachedFrom(State start, IReadOnlyDictionary<State, List<State>> steps)
    {
        var reached = new HashSet<State> { start };
        var toVisit = new Queue<State>(reached);
        while (toVisit.TryDequeue(out var state))
        {
            foreach (var next in steps[state].Where(reached.Add))
            {
                toVisit.Enqueue(next);
            }
        }

        return reached;
    }

    [TestMethod]
    [DynamicData(nameof(UseNames))]
    public void EveryValidTargeting_CanBeReachedFromEveryOther_ThroughOfferedChoicesAlone(string useName)
    {
        var use = Uses.Single(each => each.Name == useName);
        var states = StatesOver(Enumerable.Range(0, 1 << Shapes.Length).Select(static bits => Shapes.Where((_, index) => (bits & (1 << index)) != 0).Aggregate(TargetShape.None, static (all, shape) => all | shape))).ToList();
        var steps = states.ToDictionary(static state => state, state => NextFrom(use, state).ToList());
        var stepsBack = states.ToDictionary(static state => state, static _ => new List<State>());
        foreach (var (state, nextStates) in steps)
        {
            nextStates.ForEach(next => stepsBack[next].Add(state));
        }

        var limitedPaths = LimitedKeys.Select(static key => TargetingPath.Key(key).Text).ToHashSet();
        var valid = states.Where(state => state.Shape != TargetShape.None && !ActivatableRecordRules.ProblemsOf(RecordOf(use, state), Types).Any(problem => limitedPaths.Contains(problem.Path.Text))).ToList();
        Assert.IsNotEmpty(valid);

        var reached = ReachedFrom(valid[0], steps);
        var reaches = ReachedFrom(valid[0], stepsBack);

        Assert.IsEmpty(valid.Where(state => !reached.Contains(state)), $"Not reached from {valid[0]}.");
        Assert.IsEmpty(valid.Where(state => !reaches.Contains(state)), $"Stuck short of {valid[0]}.");
    }

    [TestMethod]
    [DynamicData(nameof(UseNames))]
    public void EveryChoiceLeftOut_IsRefusedAtItsField_AndByTheContentChecks(string useName)
    {
        var use = Uses.Single(each => each.Name == useName);
        var schema = Types.GetValueCodec(typeof(TargetingSpec)).Schema;
        var leftOut = 0;
        foreach (var state in StatesOver(Shapes))
        {
            foreach (var key in LimitedKeys)
            {
                var names = key == TargetingKeys.Shape ? Shapes.Select(static shape => shape.ToString()) : Enum.GetNames(schema.FieldOf(key)!.ValueType!);
                foreach (var choice in names.Where(name => !Offers(RecordOf(use, state), key, name)))
                {
                    leftOut++;
                    var record = RecordOf(use, state);
                    record.SetField(TargetingPath, schema, key, JsonValue.Create(choice));

                    var blamed = ActivatableRecordRules.ProblemsOf(record, Types).Where(problem => problem.Path.Text == TargetingPath.Key(key).Text).ToList();

                    Assert.IsNotEmpty(blamed, $"{state} {key}={choice}");
                    CollectionAssert.IsSubsetOf(blamed.Select(static problem => problem.Message).ToList(), CheckProblemsOf(record).ToList(), $"{state} {key}={choice}");
                }
            }
        }

        Assert.IsGreaterThan(0, leftOut);
    }

    private static IReadOnlyList<string> CheckProblemsOf(EditableContentRecord record)
    {
        using var json = JsonDocument.Parse(record.Json);
        var references = new ContentWorkspace(Session.Value);
        return record.TableName == GameContent.ItemsTable
            ? Session.Value.ContentChecks.ProblemsOf(ContentObject.Read<ItemDefinition>(json.RootElement, Types, references))
            : Session.Value.ContentChecks.ProblemsOf(ContentObject.Read<ActionDefinition>(json.RootElement, Types, references));
    }

    [TestMethod]
    [DataRow(GameContent.ActionsTable)]
    [DataRow(GameContent.ItemsTable)]
    public void AnActivatorIsOffered_ExactlyWhenItsCheckPasses(string tableName)
    {
        var spell = Session.Value.Catalogs.ActionCatalog.Definitions.First(static action => action.Activator is Game.Modules.Actions.Activators.SpellActivator && action.Toggle is null);
        var recordSchema = Types.GetValueCodec(TypeOf(tableName)).Schema;
        var activatorField = recordSchema.FieldOf(ActivatableContent.ActivatorKey)!;
        var offered = new List<string>();
        foreach (var (name, codec) in Types.MembersOf(typeof(IActionActivator)))
        {
            var activator = new JsonObject { [ContentWriter.DiscriminatorKey] = name };
            foreach (var field in codec.Schema.Fields.Where(static field => field.IsRequired))
            {
                activator[field.Key] = field.Key switch
                {
                    ActivatableContent.HeldSpellKey => JsonValue.Create(ContentGuid.Format(spell.Id)),
                    ActivatableContent.TargetingKey => new JsonObject { [TargetingKeys.Shape] = nameof(TargetShape.SingleTarget) },
                    _ => new JsonObject(),
                };
            }

            var record = RecordWith(tableName, activator);
            var passes = !CheckProblemsOf(record).Any(static problem => problem.Contains(", which only an ", StringComparison.Ordinal));
            var isOffered = GameChoiceRules.Offers(new ContentInspectorPlace(record, ContentPath.Root, recordSchema, activatorField), name, Types);

            Assert.AreEqual(passes, isOffered, name);
            Assert.AreEqual(passes, !ActivatableRecordRules.ProblemsOf(record, Types).Any(static problem => problem.Path.Text == ActivatableContent.ActivatorKey), name);
            if (isOffered)
            {
                offered.Add(name);
            }
        }

        CollectionAssert.AreEquivalent(tableName == GameContent.ItemsTable ? new[] { "Potion", "Scroll", "Wand", "ToggleItem", "Consumable" } : ["Direct", "Spell"], offered);
    }

    [TestMethod]
    public void ATimingThatDoesntDecode_HasItsProblemAtTheFieldItBlames()
    {
        var activator = ActivatablePlaceholder.SelfActivator();
        activator[ActivatableContent.TimingKey] = new JsonObject { [ActionTimingKeys.Category] = nameof(ActionTimingCategory.Delayed), [ActionTimingKeys.Cooldown] = nameof(ActionCooldownKind.CostsMovement) };

        var problem = Assert.ContainsSingle(ActivatableRecordRules.ProblemsOf(RecordWith(GameContent.ActionsTable, activator), Types));

        Assert.AreEqual("ac.tm.ck", problem.Path.Text);
    }

    [TestMethod]
    [DataRow(GameContent.ActionsTable, "Direct")]
    [DataRow(GameContent.ItemsTable, "Potion")]
    [DataRow(GameContent.ItemsTable, "Consumable")]
    [DataRow(GameContent.ItemsTable, "ToggleItem")]
    [DataRow(GameContent.ItemsTable, "Wand")]
    public void ACooldownIsOffered_ExactlyWhereItsCheckAcceptsIt(string tableName, string activatorName)
    {
        var isUsedUp = activatorName is "Potion" or "Consumable";
        var timingSchema = Types.GetValueCodec(typeof(ActionTiming)).Schema;
        foreach (var category in Enum.GetValues<ActionTimingCategory>())
        {
            var activator = new JsonObject { ["$"] = activatorName, [ActivatableContent.TimingKey] = new JsonObject { [ActionTimingKeys.Category] = category.ToString() } };
            var record = RecordWith(tableName, activator);
            var place = new ContentInspectorPlace(record, ActivatorPath.Key(ActivatableContent.TimingKey), timingSchema, timingSchema.FieldOf(ActionTimingKeys.Cooldown));
            foreach (var cooldown in Enum.GetValues<ActionCooldownKind>())
            {
                var isOffered = GameChoiceRules.Offers(place, cooldown.ToString(), Types);
                Assert.AreEqual(cooldown == ActionCooldownKind.None || (!isUsedUp && (cooldown == ActionCooldownKind.NumberOfFrames || category == ActionTimingCategory.FreeCast)), isOffered, $"{category} {cooldown}");

                activator[ActivatableContent.TimingKey]![ActionTimingKeys.Cooldown] = cooldown.ToString();
                Assert.AreEqual(!isOffered, ActivatableRecordRules.ProblemsOf(RecordWith(tableName, activator.DeepClone()), Types).Any(static problem => problem.Path.Text == "ac.tm.ck"), $"{category} {cooldown}");
            }
        }
    }

    [TestMethod]
    public void EveryLayerToReachIsOffered_AndEveryChoice_WhereTheTargetingDoesntDecode()
    {
        var melee = RecordOf(Uses[1], new State(TargetShape.SingleTarget, TargetPath.Placed, TargetAnchor.PathEnd, TargetingModes.GroundOnly, PathWallRule.StopsAtWall));
        Assert.IsTrue(Offers(melee, TargetingKeys.CrossLayers, "Ground"));
        Assert.IsFalse(Offers(melee, TargetingKeys.Modes, nameof(TargetingModes.Both)));

        melee.SetField(TargetingPath, Types.GetValueCodec(typeof(TargetingSpec)).Schema, TargetingKeys.MaximumRange, JsonValue.Create("far"));

        Assert.IsTrue(Offers(melee, TargetingKeys.Modes, nameof(TargetingModes.Both)));
    }

    [TestMethod]
    [DataRow(GameContent.ActionsTable)]
    [DataRow(GameContent.ItemsTable)]
    public void TagsAreShownBetweenTheGlyphColour_AndTheActivatorTheyLimit(string tableName)
    {
        var source = new GameInspectorSource(new ContentWorkspace(Session.Value), new UIEngine.UI.ElementPoolService());
        var schema = Types.GetValueCodec(TypeOf(tableName)).Schema;

        var keys = source.FieldsInDisplayOrder(schema).Select(static field => field.Key).ToList();

        CollectionAssert.AreEquivalent(schema.Fields.Select(static field => field.Key).ToList(), keys);
        CollectionAssert.AreEqual(
            new[] { ActivatableContent.GlyphColorKey, ActivatableContent.TagsKey, ActivatableContent.ActivatorKey },
            keys.GetRange(keys.IndexOf(ActivatableContent.GlyphColorKey), 3));
    }

    /// <summary>A value of each targeting setting that isn't its default.</summary>
    private static readonly Dictionary<string, JsonNode> SetValues = new()
    {
        [TargetingKeys.MaximumRange] = 1,
        [TargetingKeys.AreaSize] = 1,
        [TargetingKeys.MinimumRange] = 1,
        [TargetingKeys.TargetModeAffects] = nameof(TargetModeAffects.MarkedOnly),
        [TargetingKeys.PathEnd] = nameof(ProjectilePathEnd.AtMaximumRange),
        [TargetingKeys.ProjectileHitCount] = 1,
        [TargetingKeys.WallBounceCount] = 1,
        [TargetingKeys.CrossLayers] = "Ground, Flying",
        [TargetingKeys.NeverMarksUser] = true,
    };

    [TestMethod]
    [DynamicData(nameof(UseNames))]
    public void EverySettingNothingReads_IsRefusedAtItsField_WhenSet(string useName)
    {
        var use = Uses.Single(each => each.Name == useName);
        var schema = Types.GetValueCodec(typeof(TargetingSpec)).Schema;
        var unreadCount = 0;
        foreach (var state in StatesOver(Shapes))
        {
            foreach (var key in ActivatableRecordRules.UnreadKeysOf(RecordOf(use, state), TargetingPath, Types).Where(SetValues.ContainsKey))
            {
                unreadCount++;
                var record = RecordOf(use, state);
                record.SetField(TargetingPath, schema, key, SetValues[key].DeepClone());

                Assert.Contains(key, ActivatableRecordRules.UnreadKeysOf(record, TargetingPath, Types), $"{state} {key}");
                Assert.IsTrue(ActivatableRecordRules.ProblemsOf(record, Types).Any(problem => problem.Path.Text == TargetingPath.Key(key).Text), $"{state} {key}");
            }
        }

        Assert.IsGreaterThan(0, unreadCount);
    }

    [TestMethod]
    [DataRow("Action", TargetShape.Self, TargetPath.Placed, TargetAnchor.Caster, TargetingModes.Both, PathWallRule.StopsAtWall, "r a mn pe ph pw wb nu cl")]
    [DataRow("Action", TargetShape.SingleTarget, TargetPath.Placed, TargetAnchor.PathEnd, TargetingModes.Both, PathWallRule.StopsAtWall, "a pe ph pw wb")]
    [DataRow("Action", TargetShape.Circle, TargetPath.Placed, TargetAnchor.Caster, TargetingModes.Both, PathWallRule.StopsAtWall, "r pe ph pw wb cl")]
    [DataRow("Action", TargetShape.Circle, TargetPath.Projectile, TargetAnchor.PathEnd, TargetingModes.Both, PathWallRule.StopsAtWall, "wb")]
    [DataRow("Action", TargetShape.Circle, TargetPath.Projectile, TargetAnchor.PathEnd, TargetingModes.GroundOnly, PathWallRule.BouncesOffWalls, "ta nu")]
    [DataRow("Melee action", TargetShape.SingleTarget, TargetPath.Placed, TargetAnchor.PathEnd, TargetingModes.GroundOnly, PathWallRule.StopsAtWall, "a ta pe ph pw wb nu cl")]
    [DataRow("Potion", TargetShape.Circle, TargetPath.Lobbed, TargetAnchor.PathEnd, TargetingModes.Both, PathWallRule.StopsAtWall, "mn pe ph wb")]
    public void WhatATargetingReads_FollowsItsPathShapeAnchorModesAndUse(string useName, TargetShape shape, TargetPath path, TargetAnchor anchor, TargetingModes modes, PathWallRule pathWalls, string expectedUnread)
    {
        var record = RecordOf(Uses.Single(use => use.Name == useName), new State(shape, path, anchor, modes, pathWalls));

        CollectionAssert.AreEquivalent(expectedUnread.Split(' '), ActivatableRecordRules.UnreadKeysOf(record, TargetingPath, Types).ToArray());
    }

    private static ContentSchema EntrySchemaOf(Type entryType) => Types.MembersOf(typeof(Game.Effects.IEffectEntry)).Select(static member => member.Codec.Schema).Single(schema => schema.TypeName == entryType.Name);

    private static IReadOnlySet<string> UnreadOf(string tableName, Type recordType, ContentPath path, JsonObject json, Type valueType)
    {
        var record = new EditableContentRecord(tableName, recordType, new JsonObject().ToJsonString());
        using var document = JsonDocument.Parse(json.ToJsonString());
        return GameChoiceRules.UnreadKeysOf(record, path, EntrySchemaOf(valueType), document.RootElement, Types, Session.Value.ContentChecks);
    }

    [TestMethod]
    public void AStatusEffectsDuration_IsUnread_ExactlyForAnEffectThatTakesNone()
    {
        var path = ContentPath.Root.Key(ActivatableContent.EffectsKey).Element(0).Key(Game.Effects.EffectRecordKeys.Entries).Element(0);
        foreach (var type in Enum.GetValues<Game.Modules.StatusEffects.StatusEffectType>())
        {
            var unread = UnreadOf(GameContent.ItemsTable, typeof(ItemDefinition), path, new JsonObject { [Game.Effects.Entries.StatusEffectGrantContent.TypeKey] = type.ToString() }, typeof(Game.Effects.Entries.StatusEffectGrant));

            Assert.AreEqual(!Session.Value.ContentChecks.TakesDuration(type), unread.Contains(Game.Effects.Entries.StatusEffectGrantContent.DurationKey), type.ToString());
        }

        Assert.IsFalse(Session.Value.ContentChecks.TakesDuration(Game.Modules.StatusEffects.StatusEffectType.Burning));
    }

    [TestMethod]
    [DataRow(GameContent.TerrainTable, typeof(Game.Terrain.TerrainDefinition), true)]
    [DataRow(GameContent.ItemsTable, typeof(ItemDefinition), false)]
    public void AnAuraGrantsDuration_IsUnread_OnlyOnATerrain(string tableName, Type recordType, bool isUnread)
    {
        var path = ContentPath.Root.Key(Game.Terrain.TerrainContentCodecs.EffectsKey).Element(0).Key(Game.Effects.EffectRecordKeys.Entries).Element(0);

        var unread = UnreadOf(tableName, recordType, path, [], typeof(Game.Modules.Auras.AuraSourceGrant));

        Assert.AreEqual(isUnread, unread.Contains(Game.Modules.Auras.AuraContentCodecs.SourceGrantDurationKey));
    }

    [TestMethod]
    [DataRow(typeof(Game.Effects.Entries.DirectDamage), "{}", true)]
    [DataRow(typeof(Game.Effects.Entries.DirectDamage), "{\"bm\":\"All\"}", false)]
    [DataRow(typeof(Game.Effects.Entries.DirectHeal), "{}", false)]
    [DataRow(typeof(Game.Effects.Entries.DirectHeal), "{\"bm\":\"SingleTarget\"}", true)]
    public void AnEntrysBodyPart_IsReadOnlyWhereItLandsOnOneChosenPart(Type entryType, string json, bool isRead)
    {
        var schema = EntrySchemaOf(entryType);
        using var document = JsonDocument.Parse(json);

        Assert.AreEqual(isRead, schema.IsRead(schema.FieldOf(Game.Effects.BodyPartTargetingContent.Key)!, document.RootElement));
    }
}
