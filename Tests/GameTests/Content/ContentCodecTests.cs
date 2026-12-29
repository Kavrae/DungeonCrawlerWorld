using System.Diagnostics.CodeAnalysis;
using System.Text;
using System.Text.Json;
using Engine.Content;
using Engine.Tiles;
using Game.Bootstrap;
using Game.Effects;
using Game.Effects.Entries;
using Game.Modules.Actions;
using Game.Modules.Auras;
using Game.Modules.Inventory;
using Game.Tags;

namespace Tests.GameTests.Content;

/// <summary>Every built-in action, item and aura survives being written and read back, and the format refuses what it can't mean.</summary>
[TestClass]
public sealed class ContentCodecTests
{
    private static readonly Lazy<GameBuildPassResult> Build = new(() => BuiltInTestModules.Build(GameBuildPass.CreatePlaceholderMap()));

    private static ContentTypeRegistry Types => Build.Value.Context.ContentTypes;

    private sealed class SessionReferences(IEnumerable<AuraDefinition> auras, ActionCatalog actions) : IContentReferences
    {
        private readonly Dictionary<Guid, AuraDefinition> _aurasById = auras.ToDictionary(aura => aura.Id);

        public bool TryResolve<T>(Guid id, [MaybeNullWhen(false)] out T value)
            where T : class
        {
            if (typeof(T) == typeof(AuraDefinition) && _aurasById.TryGetValue(id, out var aura))
            {
                value = (T)(object)aura;
                return true;
            }

            if (typeof(T) == typeof(ActionDefinition) && actions.TryGet(id, out var action))
            {
                value = (T)(object)action;
                return true;
            }

            value = null;
            return false;
        }
    }

    private static List<AuraDefinition> AllAuras()
    {
        var auras = Build.Value.Context.Auras;
        return [.. Enumerable.Range(0, auras.Count).Select(auraId => auras.Get((byte)auraId))];
    }

    private static IContentReferences References { get; } = new SessionReferences(AllAuras(), Build.Value.Context.Actions);

    private static T ReadBack<T>(byte[] bytes)
        where T : notnull
    {
        using var document = JsonDocument.Parse(bytes);
        return ContentObject.Read<T>(document.RootElement, Types, References);
    }

    private static void AssertRoundTrips<T>(IEnumerable<T> values, Func<T, string> nameOf)
        where T : notnull
    {
        var checkedAny = false;
        foreach (var value in values)
        {
            checkedAny = true;
            var written = ContentWriter.WriteRecord(Types, value);
            var rewritten = ContentWriter.WriteRecord(Types, ReadBack<T>(written));
            Assert.AreEqual(Encoding.UTF8.GetString(written), Encoding.UTF8.GetString(rewritten), $"{nameOf(value)} doesn't round-trip.");
        }

        Assert.IsTrue(checkedAny, $"No {typeof(T).Name} to check.");
    }

    private static string TableText(string tableName, params string[] recordLines) =>
        ContentTable.Header(tableName) + "\n" + string.Concat(recordLines.Select(line => line + "\n"));

    private static string ActionLine(ActionDefinition action) => Encoding.UTF8.GetString(ContentWriter.WriteRecord(Types, action));

    [TestMethod]
    public void EveryBuiltInAction_RoundTripsToTheSameBytes() =>
        AssertRoundTrips(Build.Value.Context.Actions.Definitions, action => action.Name);

    [TestMethod]
    public void EveryBuiltInItem_RoundTripsToTheSameBytes() =>
        AssertRoundTrips(Build.Value.Context.Items.Definitions, item => item.Name);

    [TestMethod]
    public void EveryAura_RoundTripsToTheSameBytes() =>
        AssertRoundTrips(AllAuras(), aura => aura.Name);

    [TestMethod]
    public void ATomeOfEveryBuiltInAction_RoundTripsToTheSameBytes() =>
        AssertRoundTrips(Build.Value.Context.Actions.Definitions.Select(Tomes.Create), tome => tome.Name);

    [TestMethod]
    public void ReadingBack_KeepsDeclaredTags_AndAddsTheActivatorsImpliedTagsAgain()
    {
        foreach (var item in Build.Value.Context.Items.Definitions)
        {
            var readBack = ReadBack<ItemDefinition>(ContentWriter.WriteRecord(Types, item));

            Assert.IsTrue(readBack.DeclaredTags.HasAllExact(item.DeclaredTags) && item.DeclaredTags.HasAllExact(readBack.DeclaredTags), $"{item.Name}'s declared tags changed.");
            Assert.IsTrue(readBack.Tags.HasAllExact(item.Tags) && item.Tags.HasAllExact(readBack.Tags), $"{item.Name}'s tags changed.");
        }
    }

    [TestMethod]
    public void EveryConcreteEntryActivatorAndContentsType_HasACodec()
    {
        var gameAssembly = typeof(ActionDefinition).Assembly;
        foreach (var family in new[] { typeof(IEffectEntry), typeof(IActionActivator), typeof(IItemContents) })
        {
            var registered = Types.MembersOf(family).Select(member => member.Codec.ValueType).ToHashSet();
            var concreteTypes = gameAssembly.GetTypes().Where(type => family.IsAssignableFrom(type) && type is { IsAbstract: false, IsInterface: false });
            foreach (var concreteType in concreteTypes)
            {
                Assert.Contains(concreteType, registered, $"{concreteType.Name} is a {family.Name} with no content codec.");
            }
        }
    }

    [TestMethod]
    public void FieldsAtTheirDefault_AreOmitted()
    {
        var text = Encoding.UTF8.GetString(ContentWriter.WriteRecord(Types, new Effect([new DirectDamage(GameTags.DamagePhysical, 3, 5)])));

        Assert.AreEqual("{\"e\":[{\"$\":\"DirectDamage\",\"p\":[{\"ty\":\"Damage.Physical\",\"mn\":3,\"mx\":5}]}]}", text);
    }

    [TestMethod]
    public void AnActionsCoreFlag_IsWrittenLastWhenSet_AndOmittedOtherwise()
    {
        var powerAttack = Build.Value.Context.Actions.Get(BuiltInActionIds.PowerAttack);
        var fireball = Build.Value.Context.Actions.Get(BuiltInActionIds.Fireball);

        Assert.IsTrue(powerAttack.Core);
        Assert.EndsWith(",\"core\":true}", ActionLine(powerAttack));
        Assert.IsFalse(fireball.Core);
        Assert.DoesNotContain("\"core\"", ActionLine(fireball));
    }

    [TestMethod]
    public void AnItemsMapSprite_RoundTripsWhenSet_AndIsOmittedOtherwise()
    {
        var unset = Build.Value.Context.Items.Get(BuiltInItemIds.HealthPotion) with { MapSpriteId = null };
        var set = unset with { MapSpriteId = Game.Content.BuiltInSpriteIds.Chest };

        Assert.AreEqual(Game.Content.BuiltInSpriteIds.Chest, ReadBack<ItemDefinition>(ContentWriter.WriteRecord(Types, set)).MapSpriteId);
        Assert.DoesNotContain("\"msp\"", Encoding.UTF8.GetString(ContentWriter.WriteRecord(Types, unset)));
        Assert.IsNull(ReadBack<ItemDefinition>(ContentWriter.WriteRecord(Types, unset)).MapSpriteId);
    }

    [TestMethod]
    public void NeverMarksUser_RoundTripsWhenSet_AndIsOmittedOtherwise()
    {
        var unset = new TargetingSpec(TargetShape.SingleTarget, MaximumRange: 5);
        var set = unset with { NeverMarksUser = true };

        var written = ContentWriter.WriteRecord(Types, set);

        Assert.EndsWith(",\"nu\":true}", Encoding.UTF8.GetString(written));
        Assert.AreEqual(set, ReadBack<TargetingSpec>(written));
        Assert.DoesNotContain("\"nu\"", Encoding.UTF8.GetString(ContentWriter.WriteRecord(Types, unset)));
    }

    [TestMethod]
    public void AnUnknownDiscriminator_FailsOnlyItsRecord()
    {
        var actions = Build.Value.Context.Actions.Definitions.Take(2).ToList();
        var broken = ActionLine(actions[0]).Replace("\"$\":\"Direct\"", "\"$\":\"NoSuchActivator\"").Replace("\"$\":\"Spell\"", "\"$\":\"NoSuchActivator\"");
        var failures = new List<ContentFailure>();

        var records = ContentTable.Read<ActionDefinition>(TableText("Actions", broken, ActionLine(actions[1])), "Actions.jsonl", "Actions", Types, References, failures).Records;

        Assert.HasCount(1, records);
        Assert.AreEqual(actions[1].Id, records[0].Id);
        Assert.HasCount(1, failures);
        Assert.AreEqual(actions[0].Id, failures[0].RecordId);
        StringAssert.Contains(failures[0].Reason, "NoSuchActivator");
    }

    [TestMethod]
    public void AnUnknownKey_FailsTheRecord()
    {
        var action = Build.Value.Context.Actions.Definitions.First();
        var withUnknownKey = ActionLine(action).TrimEnd('}') + ",\"zz\":1}";
        var failures = new List<ContentFailure>();

        var records = ContentTable.Read<ActionDefinition>(TableText("Actions", withUnknownKey), "Actions.jsonl", "Actions", Types, References, failures).Records;

        Assert.IsEmpty(records);
        Assert.HasCount(1, failures);
        StringAssert.Contains(failures[0].Reason, "zz");
    }

    [TestMethod]
    public void ATruncatedLastLine_IsIgnored_ButATruncatedMiddleLineIsReported()
    {
        var actions = Build.Value.Context.Actions.Definitions.Take(2).ToList();
        var whole = ActionLine(actions[0]);
        var cut = ActionLine(actions[1])[..20];

        var lastLineFailures = new List<ContentFailure>();
        var lastLineRecords = ContentTable.Read<ActionDefinition>(ContentTable.Header("Actions") + "\n" + whole + "\n" + cut, "Actions.jsonl", "Actions", Types, References, lastLineFailures).Records;
        Assert.HasCount(1, lastLineRecords);
        Assert.IsEmpty(lastLineFailures);

        var middleLineFailures = new List<ContentFailure>();
        var middleLineRecords = ContentTable.Read<ActionDefinition>(TableText("Actions", cut, whole), "Actions.jsonl", "Actions", Types, References, middleLineFailures).Records;
        Assert.HasCount(1, middleLineRecords);
        Assert.HasCount(1, middleLineFailures);
        Assert.AreEqual(2, middleLineFailures[0].Line);
    }

    [TestMethod]
    public void AnActivationDisableGrantNamingNoTag_FailsTheRecord()
    {
        var text = "{\"e\":[{\"$\":\"ActivationDisableGrant\",\"d\":90}]}";
        using var document = JsonDocument.Parse(text);

        Assert.Throws<ContentFormatException>(() => ContentObject.Read<Effect>(document.RootElement, Types, References));
    }

    [TestMethod]
    [DataRow("{\"c\":\"FreeCast\",\"ck\":\"CostsMovement\",\"cd\":60}", "\"cd\" is read only when")]
    [DataRow("{\"cd\":60}", "\"cd\" is read only when")]
    [DataRow("{\"ck\":\"NumberOfFrames\"}", "needs \"cd\"")]
    [DataRow("{\"c\":\"Immediate\",\"ck\":\"CostsMovement\"}", "Only a FreeCast timing")]
    [DataRow("{\"c\":\"Delayed\",\"ck\":\"CostsMovement\"}", "Only a FreeCast timing")]
    [DataRow("{\"c\":\"FreeCast\",\"mc\":true}", "\"mc\"")]
    public void ACooldownWhoseNumberDoesntFitIt_OrThatItsCategoryCantHave_FailsTheRecord(string text, string expectedMessage)
    {
        using var document = JsonDocument.Parse(text);

        var failure = Assert.Throws<ContentFormatException>(() => ContentObject.Read<ActionTiming>(document.RootElement, Types, References));
        StringAssert.Contains(failure.Message, expectedMessage);
    }

    [TestMethod]
    [DataRow("{\"$\":\"StatModifierGrant\",\"tg\":\"IncomingDamage\",\"pol\":\"Buff\",\"d\":60}", "\"d\" is read only when")]
    [DataRow("{\"$\":\"StatModifierGrant\",\"tg\":\"IncomingDamage\",\"pol\":\"Buff\",\"dk\":\"NumberOfFrames\"}", "needs \"d\"")]
    [DataRow("{\"$\":\"StatModifierGrant\",\"tg\":\"IncomingDamage\",\"pol\":\"Buff\",\"dk\":\"NumberOfFrames\",\"d\":60,\"fd\":true}", "\"fd\"")]
    [DataRow("{\"$\":\"StatusEffectGrant\",\"ty\":\"Burning\",\"bp\":{\"k\":\"Type\"}}", "\"k\" is \"Type\"")]
    [DataRow("{\"$\":\"StatusEffectGrant\",\"ty\":\"Burning\",\"bp\":{\"k\":\"Head\",\"pt\":\"Head\"}}", "\"pt\"")]
    [DataRow("{\"$\":\"StatusEffectGrant\",\"ty\":\"Burning\",\"bp\":{\"k\":\"Random\",\"fb\":\"Bottommost\"}}", "\"fb\" is read only when")]
    public void AnEntrysDurationOrBodyPart_InItsOldForm_OrWithAValueNothingReads_FailsTheRecord_NamingTheKey(string entry, string expectedMessage)
    {
        using var document = JsonDocument.Parse($"{{\"e\":[{entry}]}}");

        var failure = Assert.Throws<ContentFormatException>(() => ContentObject.Read<Effect>(document.RootElement, Types, References));
        StringAssert.Contains(failure.Message, expectedMessage);
    }

    [TestMethod]
    public void EveryCooldown_ReadsBackAsItWasWritten()
    {
        ActionTiming[] timings = [new(ActionTimingCategory.Immediate), new(ActionTimingCategory.Delayed, CooldownFrames: 60), new(ActionTimingCategory.FreeCast, CooldownFrames: 0), new(ActionTimingCategory.FreeCast, UsesMovementCooldown: true)];

        foreach (var timing in timings)
        {
            Assert.AreEqual(timing, ReadBack<ActionTiming>(ContentWriter.WriteRecord(Types, timing)));
        }

        CollectionAssert.AreEquivalent(Enum.GetValues<ActionCooldownKind>(), timings.Select(static timing => timing.Cooldown).Distinct().ToArray());
    }

    [TestMethod]
    public void EveryModifierDuration_ReadsBackAsItWasWritten()
    {
        StatModifierGrant[] grants = [Granting(null, false), Granting(60, false), Granting(60, true)];

        foreach (var grant in grants)
        {
            var read = ReadBack<Effect>(ContentWriter.WriteRecord(Types, new Effect([grant])));
            Assert.AreEqual(grant, Assert.ContainsSingle(read.Entries));
        }

        CollectionAssert.AreEquivalent(Enum.GetValues<StatModifierDurationKind>(), grants.Select(static grant => grant.DurationKind).ToArray());

        static StatModifierGrant Granting(int? durationFrames, bool isFixed) =>
            new(Game.Modules.StatModifiers.StatModifierTarget.IncomingDamage, Game.Modules.StatModifiers.StatModifierOperation.Multiplicative, Game.Modules.StatModifiers.StatModifierPolarity.Buff, false, 0.5f, (ushort?)durationFrames, FixedDuration: isFixed);
    }

    [TestMethod]
    public void EveryBodyPart_HasAChoice_ThatReadsBackAsItWasWritten()
    {
        var partTypes = Enum.GetValues<Game.Modules.Health.Components.BodyPartType>();
        BodyPartTargeting[] targetings =
        [
            BodyPartTargeting.Unspecified, BodyPartTargeting.GroundContact, BodyPartTargeting.Random,
            .. partTypes.SelectMany(static partType => Enum.GetValues<Game.Modules.Health.BodyPartFallback>().Select(fallback => BodyPartTargeting.Of(partType, fallback))),
        ];

        foreach (var targeting in targetings)
        {
            Assert.AreEqual(targeting, ReadBack<BodyPartTargeting>(ContentWriter.WriteRecord(Types, targeting)));
        }

        CollectionAssert.AreEquivalent(Enum.GetValues<BodyPartChoice>(), targetings.Select(BodyPartChoices.Of).Distinct().ToArray());
    }

    [TestMethod]
    public void ABodyPartItsTargetModeNeverReads_IsLeftOut_AndTheRecordReadsBack()
    {
        var head = BodyPartTargeting.Of(Game.Modules.Health.Components.BodyPartType.Head);
        foreach (var mode in Enum.GetValues<Game.Modules.Health.BodyPartTargetMode>())
        {
            var expected = mode == Game.Modules.Health.BodyPartTargetMode.SingleTarget ? head : BodyPartTargeting.Unspecified;

            var read = ReadBack<Effect>(ContentWriter.WriteRecord(Types, new Effect([new DirectHeal(0.5f, BodyPart: head, BodyPartTargetMode: mode), new DirectDamage([new DamagePortion(GameTags.DamageFire, 1, 2)], head, mode)])));

            Assert.AreEqual(new DirectHeal(0.5f, BodyPart: expected, BodyPartTargetMode: mode), read.Entries[0], mode.ToString());
            Assert.AreEqual(expected, ((DirectDamage)read.Entries[1]).BodyPart, mode.ToString());
        }
    }

    [TestMethod]
    [DataRow(BodyPartTargetingKind.GroundContact)]
    [DataRow(BodyPartTargetingKind.Random)]
    public void AFallbackOnABodyPartWithNoType_IsLeftOut_AndTheRecordReadsBack(BodyPartTargetingKind kind)
    {
        var targeting = BodyPartTargeting.Random with { Kind = kind, Fallback = Game.Modules.Health.BodyPartFallback.Bottommost };

        var read = ReadBack<BodyPartTargeting>(ContentWriter.WriteRecord(Types, targeting));

        Assert.AreEqual(kind, read.Kind);
        Assert.AreEqual(Game.Modules.Health.BodyPartFallback.Random, read.Fallback);
    }

    [TestMethod]
    public void AnOutOfRangeNumber_FailsTheRecord()
    {
        var text = "{\"e\":[{\"$\":\"DirectDamage\",\"p\":[{\"ty\":\"Damage.Fire\",\"mn\":3,\"mx\":40000}]}]}";
        using var document = JsonDocument.Parse(text);

        Assert.Throws<ContentFormatException>(() => ContentObject.Read<Effect>(document.RootElement, Types, References));
    }

    [TestMethod]
    public void AHeaderForAnotherTable_FailsTheWholeFile()
    {
        var failures = new List<ContentFailure>();

        var records = ContentTable.Read<ActionDefinition>(TableText("Items", ActionLine(Build.Value.Context.Actions.Definitions.First())), "Actions.jsonl", "Actions", Types, References, failures).Records;

        Assert.IsEmpty(records);
        Assert.HasCount(1, failures);
    }

    [TestMethod]
    public void ADisabledRecord_IsNotDecoded_AndKeepsItsReplacement()
    {
        var actions = Build.Value.Context.Actions.Definitions.Take(2).ToList();
        var disabledLine = ContentTable.WriteDisabled(actions[0], actions[1].Id, Types);
        var failures = new List<ContentFailure>();

        var records = ContentTable.Read<ActionDefinition>(TableText("Actions", disabledLine), "Actions.jsonl", "Actions", Types, References, failures).Records;

        Assert.IsEmpty(failures);
        Assert.HasCount(1, records);
        Assert.IsTrue(records[0].IsDisabled);
        Assert.IsNull(records[0].Value);
        Assert.AreEqual(actions[1].Id, records[0].Replacement);
    }

    [TestMethod]
    public void AReplacementOnARecordThatIsNotDisabled_FailsTheRecord()
    {
        var action = Build.Value.Context.Actions.Definitions.First();
        var line = ActionLine(action).TrimEnd('}') + $",\"rep\":\"{ContentGuid.Format(Guid.NewGuid())}\"}}";
        var failures = new List<ContentFailure>();

        ContentTable.Read<ActionDefinition>(TableText("Actions", line), "Actions.jsonl", "Actions", Types, References, failures);

        Assert.HasCount(1, failures);
    }

    [TestMethod]
    public void Guids_AreTwentyTwoCharacterBase64Url_AndParseBack()
    {
        for (var index = 0; index < 50; index++)
        {
            var id = Guid.NewGuid();
            var text = ContentGuid.Format(id);

            Assert.AreEqual(22, text.Length);
            Assert.IsFalse(text.Contains('+') || text.Contains('/') || text.Contains('='));
            Assert.IsTrue(ContentGuid.TryParse(text, out var parsed));
            Assert.AreEqual(id, parsed);
        }
    }

    [TestMethod]
    public void AnAuraReferenceToNothing_FailsTheRecord()
    {
        var text = $"{{\"e\":[{{\"$\":\"AuraSourceGrant\",\"au\":\"{ContentGuid.Format(Guid.NewGuid())}\",\"p\":1,\"s\":1}}]}}";
        using var document = JsonDocument.Parse(text);

        Assert.Throws<ContentFormatException>(() => ContentObject.Read<Effect>(document.RootElement, Types, References));
    }
}
