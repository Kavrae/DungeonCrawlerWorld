using Engine.Text;
using Game.Content;
using Presentation.Rendering;
using Presentation.UI;

namespace Tests.Presentation;

/// <summary>A summary or description gains an icon before each damage type or status effect named in its colour, and nothing else about it changes.</summary>
[TestClass]
public sealed class AuthoredTextTests
{
    [TestMethod]
    [DataRow("A cone of [color=Fire]fire[/color].", "A cone of 🔥 fire.")]
    [DataRow("[color=Fire]FIRE[/color] and [color=Toxic]Toxic[/color]", "🔥 FIRE and ☠ Toxic")]
    [DataRow("[color=Fire]fire damage[/color]", "🔥 fire damage")]
    [DataRow("[color=Toxic]Poison[/color], [color=Lightning]Paralysis[/color]", "☠ Poison, ⚡ Paralysis")]
    [DataRow("[b]Hot [color=Fire]fire[/color][/b]", "Hot 🔥 fire")]
    public void ANameInItsColour_GetsItsIcon(string markup, string expected)
    {
        Assert.AreEqual(expected, AuthoredText.Parse(markup).Text);
    }

    [TestMethod]
    [DataRow("[color=Fire]lava[/color]")]
    [DataRow("fire and Poison")]
    [DataRow("[color=Toxic]fire[/color]")]
    [DataRow("[color=Fire]fireball[/color]")]
    [DataRow("[color=Fire]fire[/color]ball")]
    [DataRow("camp[color=Fire]fire[/color]")]
    [DataRow("[color=#FF0000]fire[/color]")]
    public void AnythingElse_StaysAsItIs(string markup)
    {
        Assert.AreEqual(FormattedText.Parse(markup), AuthoredText.Parse(markup));
    }

    [TestMethod]
    public void TheIcon_TakesTheNamesColour_NeverBold_AndTheWordsKeepTheirStyles()
    {
        var text = AuthoredText.Parse("a [b][color=Fire]fire[/color][/b] b");
        var fire = TextColorReference.FromName(GameTextColorNames.Fire);

        Assert.AreEqual(new TextStyle(TextEmphasis.None, fire, PresentationSpriteIds.FireDamage), text.StyleAt(2));
        Assert.AreEqual(new TextStyle(TextEmphasis.Bold, fire), text.StyleAt(text.Text.IndexOf("fire", StringComparison.Ordinal)));
        Assert.IsTrue(text.StyleAt(text.Length - 1).IsPlain);
    }

    [TestMethod]
    public void EveryBuiltInSummaryAndDescription_KeepsEveryCharacter()
    {
        var markups = TestContent.Items.SelectMany(static item => new[] { item.Summary, item.Description })
            .Concat(TestContent.Actions.SelectMany(static action => new[] { action.Summary, action.Description }));
        var iconCount = 0;
        foreach (var markup in markups)
        {
            var parsed = FormattedText.Parse(markup).Text;
            var shown = AuthoredText.Parse(markup).Text;
            iconCount += shown == parsed ? 0 : 1;
            foreach (var icon in new[] { "🔥 ", "☠ ", "⚡ ", "☇ ", "✦ ", "✺ ", "💥 " })
            {
                shown = shown.Replace(icon, string.Empty, StringComparison.Ordinal);
            }

            Assert.AreEqual(parsed, shown);
        }

        Assert.IsGreaterThan(0, iconCount);
    }
}
