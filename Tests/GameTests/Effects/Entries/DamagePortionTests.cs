using System.Text;
using System.Text.Json;
using Engine.Content;
using Engine.Tags;
using Game.Bootstrap;
using Game.Content;
using Game.Effects;
using Game.Effects.Entries;
using Game.Modules.Actions;
using Game.Tags;

namespace Tests.GameTests.Effects.Entries;

/// <summary>A hit's typed portions: how they are written and read, the rules every list of them keeps, the tags they give what holds them, and a race's override of one.</summary>
[TestClass]
public sealed class DamagePortionTests
{
    private static readonly Lazy<GameBuildPassResult> Build = new(() => BuiltInTestModules.Build(GameBuildPass.CreatePlaceholderMap()));

    private static ContentTypeRegistry Types => TestContent.Types;

    private static DirectDamage TwoTypeHit { get; } = new([new DamagePortion(GameTags.DamageMagic, 3, 5), new DamagePortion(GameTags.DamageEnergy, 2, 2, 0.1f)], BodyPartTargeting.Random);

    private static string FireFanLine() => Encoding.UTF8.GetString(ContentWriter.WriteRecord(Types, TestContent.Action(BuiltInActionIds.FireFan)));

    private static ContentFailure ReadFailure(string line)
    {
        var failures = new List<ContentFailure>();
        var records = ContentTable.Read<ActionDefinition>(ContentTable.Header("Actions") + "\n" + line + "\n", "Actions.jsonl", "Actions", Types, NoContentReferences.Instance, failures).Records;

        Assert.IsEmpty(records.Where(record => record.Value is not null).ToList(), "The record should have failed.");
        Assert.HasCount(1, failures);
        return failures[0];
    }

    private static ContentChecks ChecksOf(Game.Modules.GameModuleContext context) =>
        new(context.GameplayTags, context.ContentTypes.TextColorNames, context.Auras, context.Terrain, context.StatusEffectAppliers, context.Immunities);

    [TestMethod]
    public void AHitOfSeveralTypes_IsWrittenAsItsPortionsInOrder_AndReadsBackEqual()
    {
        var bytes = ContentWriter.WriteRecord(Types, new Effect([TwoTypeHit]));

        Assert.AreEqual(
            "{\"e\":[{\"$\":\"DirectDamage\",\"p\":[{\"ty\":\"Damage.Magic\",\"mn\":3,\"mx\":5},{\"ty\":\"Damage.Energy\",\"mn\":2,\"mx\":2,\"pct\":0.1}],\"bp\":{\"k\":\"Random\"}}]}",
            Encoding.UTF8.GetString(bytes));

        using var document = JsonDocument.Parse(bytes);
        Assert.AreEqual(new Effect([TwoTypeHit]), ContentObject.Read<Effect>(document.RootElement, Types, NoContentReferences.Instance));
    }

    [TestMethod]
    public void TheSchema_IsThePortionList_AndEachPortionsTypeIsADamageType()
    {
        var directDamage = Types.MembersOf(typeof(IEffectEntry)).Single(member => member.Codec.ValueType == typeof(DirectDamage)).Codec.Schema;
        CollectionAssert.AreEqual(new[] { "p", "bp", "bm" }, directDamage.Fields.Select(field => field.Key).ToArray());

        var portion = Types.GetValueCodec(typeof(DamagePortion)).Schema;
        CollectionAssert.AreEqual(new[] { "ty", "mn", "mx", "pct" }, portion.Fields.Select(field => field.Key).ToArray());
        Assert.AreEqual(GameTagDomains.DamageType, portion.FieldOf("ty").TagDomain);
    }

    [TestMethod]
    [DataRow("\"ty\":\"Damage.Fire\"", "\"ty\":\"Damage\"", "\"Damage\"")]
    [DataRow("\"ty\":\"Damage.Fire\"", "\"ty\":\"Delivery.Melee\"", "\"Delivery.Melee\"")]
    [DataRow("\"ty\":\"Damage.Fire\",", "", "[{\"mn\"")]
    [DataRow("[{\"ty\":\"Damage.Fire\",\"mn\":10,\"mx\":14}]", "[]", "[]")]
    [DataRow("[{\"ty\":\"Damage.Fire\",\"mn\":10,\"mx\":14}]", "[{\"ty\":\"Damage.Fire\",\"mn\":10,\"mx\":14},{\"ty\":\"Damage.Fire\",\"mn\":1,\"mx\":1}]", "[{\"ty\"")]
    [DataRow("[{\"ty\":\"Damage.Fire\",\"mn\":10,\"mx\":14}]", "[{\"ty\":\"Damage.Fire\",\"mn\":14,\"mx\":10}]", "[{\"ty\"")]
    [DataRow("[{\"ty\":\"Damage.Fire\",\"mn\":10,\"mx\":14}]", "[{\"ty\":\"Damage.Fire\",\"mn\":-2}]", "[{\"ty\"")]
    [DataRow("[{\"ty\":\"Damage.Fire\",\"mn\":10,\"mx\":14}]", "[{\"ty\":\"Damage.Fire\",\"mx\":-3}]", "[{\"ty\"")]
    [DataRow("[{\"ty\":\"Damage.Fire\",\"mn\":10,\"mx\":14}]", "[{\"ty\":\"Damage.Fire\",\"mn\":1,\"pct\":-0.5}]", "[{\"ty\"")]
    public void APortionBreakingARule_FailsItsRecordAtTheValue(string original, string replacement, string failingText)
    {
        var line = FireFanLine();
        StringAssert.Contains(line, original);
        var broken = line.Replace(original, replacement);

        var failure = ReadFailure(broken);

        Assert.AreEqual(2, failure.Line);
        Assert.AreEqual(broken.IndexOf(failingText, StringComparison.Ordinal) + 1, failure.Column, failure.Reason);
    }

    [TestMethod]
    public void APortionListBreakingARule_CannotBeMadeInCodeEither()
    {
        Assert.Throws<ArgumentException>(() => new DirectDamage([]));
        Assert.Throws<ArgumentException>(() => new DirectDamage([new DamagePortion(GameplayTag.None, 1, 1)]));
        Assert.Throws<ArgumentException>(() => new DirectDamage([new DamagePortion(GameTags.DamageFire, 1, 1), new DamagePortion(GameTags.DamageFire, 2, 2)]));
        Assert.Throws<ArgumentException>(() => TwoTypeHit with { Portions = [] });
        Assert.Throws<ArgumentException>(() => new DirectDamage([new DamagePortion(GameTags.DamageFire, 5, 3)]));
        Assert.Throws<ArgumentException>(() => new DirectDamage([new DamagePortion(GameTags.DamageFire, -2, null)]));
        Assert.Throws<ArgumentException>(() => new DirectDamage([new DamagePortion(GameTags.DamageFire, null, -2)]));
        Assert.Throws<ArgumentException>(() => new DirectDamage([new DamagePortion(GameTags.DamageFire, 1, 1, -0.1f)]));
    }

    [TestMethod]
    public void AMaximumOfZero_IsZero_SoAMinimumAboveItIsRefused()
    {
        Assert.Throws<ArgumentException>(() => new DirectDamage([new DamagePortion(GameTags.DamageFire, 5, 0)]));

        var zero = new DamagePortion(GameTags.DamageFire, 0, 0, 0.1f);
        Assert.AreEqual((0, 0), ((int)zero.MinFlatDamage, (int)zero.MaxFlatDamage));
    }

    [TestMethod]
    public void TheBareDamageTag_OrATypeOutsideTheDomain_FailsADefinitionCodeMade()
    {
        var context = Build.Value.Context;
        var fireFan = context.Actions.Get(BuiltInActionIds.FireFan);

        var taggedDamage = fireFan with { Tags = fireFan.DeclaredTags.Union([GameTags.Damage]) };
        StringAssert.Contains(ChecksOf(context).ProblemsOf(taggedDamage).Single(), "never a type");

        var nonDamageType = fireFan with { Effects = [new Effect([new DirectDamage(GameTags.DeliveryMelee, 1, 1)])] };
        StringAssert.Contains(ChecksOf(context).ProblemsOf(nonDamageType).Single(), "Damage type");

        Assert.IsEmpty(ChecksOf(context).ProblemsOf(fireFan));
    }

    [TestMethod]
    public void AnActionOrItem_CarriesItsDamageTypesAsTags_BesideTheOnesItDeclares()
    {
        var fireball = TestContent.Action(BuiltInActionIds.Fireball);
        Assert.IsTrue(fireball.Tags.HasExact(GameTags.DamageFire));
        Assert.IsFalse(fireball.DeclaredTags.HasExact(GameTags.DamageFire));

        var quickAttack = TestContent.Action(BuiltInActionIds.QuickAttack);
        Assert.IsTrue(quickAttack.Tags.HasExact(GameTags.DamagePhysicalBlunt) && quickAttack.Tags.Has(GameTags.DamagePhysical));

        var ringOfLava = TestContent.Action(BuiltInActionIds.RingOfLava);
        Assert.IsTrue(ringOfLava.DeclaredTags.HasExact(GameTags.DamageFire), "Ring of Lava deals no damage and keeps the tag it declares.");

        var twoTypes = new ActionDefinition(Guid.NewGuid(), "Two Types", null, "#", default, [GameTags.ActionAttack], [new Effect([TwoTypeHit])], fireball.Activator);
        Assert.IsTrue(twoTypes.Tags.HasExact(GameTags.DamageMagic) && twoTypes.Tags.HasExact(GameTags.DamageEnergy));
        Assert.IsTrue(twoTypes.DeclaredTags.HasExact(GameTags.ActionAttack) && !twoTypes.DeclaredTags.HasExact(GameTags.DamageMagic));
    }

    [TestMethod]
    public void AnOverride_FixesOnlyThePortionOfItsType()
    {
        var fireball = TestContent.Action(BuiltInActionIds.Fireball);
        var twoTypes = fireball with { Effects = [new Effect([TwoTypeHit])] };

        var overridden = ActionOverrideEffects.OverrideFlatDamage(twoTypes, GameTags.DamageEnergy, 9);

        var portions = overridden.Effects.Single().Entries.OfType<DirectDamage>().Single().Portions;
        Assert.AreEqual(TwoTypeHit.Portions[0], portions[0]);
        Assert.AreEqual(new DamagePortion(GameTags.DamageEnergy, 9, 9, 0.1f), portions[1]);
    }

    [TestMethod]
    public void AnOverrideOfATypeTheActionDoesntDeal_IsRefused()
    {
        var fireball = TestContent.Action(BuiltInActionIds.Fireball);

        var failure = Assert.Throws<InvalidOperationException>(() => ActionOverrideEffects.OverrideFlatDamage(fireball, GameTags.DamagePhysical, 5));
        StringAssert.Contains(failure.Message, "Fireball");
    }

    [TestMethod]
    public void OneNumberAlone_IsASingleAmount_AndAHigherMaximum_IsARange()
    {
        var minimumAlone = new DamagePortion(GameTags.DamagePhysical, 2, null);
        Assert.AreEqual((2, 2), ((int)minimumAlone.MinFlatDamage, (int)minimumAlone.MaxFlatDamage));
        Assert.IsTrue(minimumAlone.IsSingleAmount);

        var maximumAlone = new DamagePortion(GameTags.DamagePhysical, null, 5);
        Assert.AreEqual((5, 5), ((int)maximumAlone.MinFlatDamage, (int)maximumAlone.MaxFlatDamage));

        var fromZero = new DamagePortion(GameTags.DamagePhysical, 0, 5);
        Assert.AreEqual((0, 5), ((int)fromZero.MinFlatDamage, (int)fromZero.MaxFlatDamage));
        Assert.IsFalse(fromZero.IsSingleAmount);

        Assert.IsTrue(new DamagePortion(GameTags.DamagePhysical, 4, 4).IsSingleAmount);
        Assert.AreEqual(0, (int)new DamagePortion(GameTags.DamagePhysical, null, null, 0.1f).MaxFlatDamage);
    }

    [TestMethod]
    public void AnEndLeftOut_IsWrittenAsNone_AndReadsBackAsNone()
    {
        var bytes = ContentWriter.WriteRecord(Types, new Effect([new DirectDamage([new DamagePortion(GameTags.DamagePhysicalBlunt, 2, null), new DamagePortion(GameTags.DamageFire, 0, 3)])]));

        StringAssert.Contains(Encoding.UTF8.GetString(bytes), "[{\"ty\":\"Damage.Physical.Blunt\",\"mn\":2},{\"ty\":\"Damage.Fire\",\"mn\":0,\"mx\":3}]");
        using var document = JsonDocument.Parse(bytes);
        var portions = ((DirectDamage)ContentObject.Read<Effect>(document.RootElement, Types, NoContentReferences.Instance).Entries[0]).Portions;
        Assert.IsNull(portions[0].Maximum);
        Assert.AreEqual((short)0, portions[1].Minimum);
    }
}
