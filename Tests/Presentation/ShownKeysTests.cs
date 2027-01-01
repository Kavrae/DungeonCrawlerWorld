using FontStashSharp;
using Game.Modules.Actions;
using Microsoft.Xna.Framework.Input;
using Presentation.Input;
using Presentation.UI;
using Presentation.UI.Content;
using UIEngine.Input;

namespace Tests.Presentation;

/// <summary>Whatever names a key names the one the player has for it.</summary>
[TestClass]
[DoNotParallelize]
public sealed class ShownKeysTests
{
    [TestMethod]
    public void ASlot_ShowsTheKeyThePlayerChose_AndNoneWhenItHasNone()
    {
        var inputActions = TestInputActions.With((GameInputActions.ForSlot(HotkeySlot.Slot1)!, "Key.PageUp"), (GameInputActions.ForSlot(HotkeySlot.Slot2)!, "None"));

        Assert.AreEqual("PgUp", HotkeySlotLayout.GetKeyLabel(HotkeySlot.Slot1, inputActions));
        Assert.IsNull(HotkeySlotLayout.GetKeyLabel(HotkeySlot.Slot2, inputActions));
        Assert.AreEqual("3", HotkeySlotLayout.GetKeyLabel(HotkeySlot.Slot3, inputActions));
        Assert.AreEqual("⬉", HotkeySlotLayout.GetKeyLabel(HotkeySlot.DefaultAttack, inputActions));
    }

    [TestMethod]
    [DataRow("Key.K", "Key.J", "K and J change the layer you aim at.")]
    [DataRow("Key.K", "None", "K aims at the layer above.")]
    [DataRow("None", "Key.J", "J aims at the layer below.")]
    [DataRow("None", "None", "wherever you can sense creatures.")]
    public void TheLayersTooltip_EndsWithTheKeysThereAre(string layerUp, string layerDown, string expectedEnding)
    {
        var inputActions = TestInputActions.With((GameInputActions.LayerUp, layerUp), (GameInputActions.LayerDown, layerDown));

        Assert.EndsWith(expectedEnding, MapLayerText.ReachesTooltip(inputActions));
    }

    [TestMethod]
    public void EveryKeyASlotCanHave_FitsTheSmallestIconItIsDrawnOn()
    {
        var keyLabel = new HotkeyKeyLabel(TestFonts.Shared);
        var iconWidth = (int)InventoryGridContent.CellSize.X - 2;
        var slotSetting = GameInputActions.ForSlot(HotkeySlot.Slot1)!.Setting;
        KeyModifiers[] modifierChoices = [KeyModifiers.None, KeyModifiers.Control, KeyModifiers.Shift, KeyModifiers.Control | KeyModifiers.Shift];
        string[] names = [.. Enum.GetValues<Keys>().Distinct().Where(static key => key != Keys.None)
            .SelectMany(key => modifierChoices.Select(modifiers => InputBinding.Of(key, modifiers)))
            .Where(binding => slotSetting.Validate(binding) is null)
            .Select(InputBindingText.ShortNameOf)];

        var tooWide = names.Where(name => keyLabel.FitTo(name, iconWidth) is var (text, font) && font.MeasureString(text).X > iconWidth - HotkeyKeyLabel.Padding.X).ToArray();

        Assert.IsEmpty(tooWide, string.Join(", ", tooWide));
    }

    [TestMethod]
    public void AKeysName_IsShrunkBeforeItIsCut_AndNeitherWhereItFits()
    {
        const string name = "^⬆PgUp";
        var keyLabel = new HotkeyKeyLabel(TestFonts.Shared);
        var ordinaryFont = HotkeyKeyLabel.FontFrom(TestFonts.Shared);
        var smallestFont = TestFonts.Shared.GetFont(HotkeyKeyLabel.SmallestFontSize);

        var whereItFits = keyLabel.FitTo(name, WidthFor(ordinaryFont));
        Assert.AreEqual(name, whereItFits.Text);
        Assert.AreEqual(ordinaryFont.LineHeight, whereItFits.Font.LineHeight);

        var whereOnlyTheSmallestFits = keyLabel.FitTo(name, WidthFor(smallestFont));
        Assert.AreEqual(name, whereOnlyTheSmallestFits.Text);
        Assert.IsLessThan(ordinaryFont.LineHeight, whereOnlyTheSmallestFits.Font.LineHeight);

        var whereNothingFits = keyLabel.FitTo(name, WidthFor(smallestFont) / 2);
        Assert.StartsWith(whereNothingFits.Text, name);
        Assert.IsLessThan(name.Length, whereNothingFits.Text.Length);
        Assert.AreEqual(smallestFont.LineHeight, whereNothingFits.Font.LineHeight);

        static int WidthFor(SpriteFontBase font) => (int)MathF.Ceiling(font.MeasureString(name).X + HotkeyKeyLabel.Padding.X);
    }
}
