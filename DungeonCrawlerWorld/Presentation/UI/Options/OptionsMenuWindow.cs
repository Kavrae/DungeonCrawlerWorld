using UIEngine.Input;
using Engine.Text;
using Game.Views;
using Game.World;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Presentation.Input;
using Presentation.UI.Chrome;
using Presentation.UI.ColorPalettes;
using Presentation.UI.Menus;
using UIEngine.UI;

namespace Presentation.UI.Options;

/// <summary>The options menu's column of buttons: Settings, every menu command under a "Menu" heading with the key it is bound to, and Exit Game.</summary>
/// <remarks>
/// The commands are MenuCommandCatalog's, in its order, so a command added later appears by itself, whether or not a hotkey
/// slot holds it. As tall as its rows, and never scrolls. Up and Down move the focus between the entries that can be
/// chosen; Enter or a click chooses one.
/// </remarks>
public sealed class OptionsMenuWindow(ElementServices services, MenuCommandCatalog menuCommands, HotkeyBindingView hotkeyBindingView, InputActionMap inputActions, World world)
    : Window(services)
{
    private const string GearGlyph = "⚙";
    private const float HeadingWidthFraction = 1f;
    private const float HeadingTextPosition = 0.05f;

    private readonly BoundHotkeyLabels _keyLabels = new(hotkeyBindingView, inputActions);
    private readonly List<Button> _entries = [];
    private readonly List<(MenuCommand Command, Button Entry, Label KeyLabel)> _commandRows = [];
    private Action _exitGame = static () => { };
    private Action _toggleSettings = static () => { };
    private Action<Element> _focusElement = static _ => { };

    /// <summary>Every entry, top to bottom.</summary>
    public IReadOnlyList<Button> Entries => _entries;

    public Button SettingsEntry { get; private set; } = null!;

    public Button ExitEntry { get; private set; } = null!;

    /// <summary>The entry whose window is open beside the menu, highlighted; null for none.</summary>
    public Button? OpenEntry
    {
        get;
        set
        {
            field = value;
            foreach (var entry in _entries)
            {
                var isOpen = ReferenceEquals(entry, value);
                entry.IsSelected = isOpen;
                entry.SetContentColor(isOpen ? OptionsMenuChrome.OpenRowColor : OptionsMenuChrome.RowColor);
            }
        }
    }

    /// <param name="toggleSettings">Opens the Settings window, or closes it while it is open.</param>
    /// <param name="focusElement">Gives an element keyboard focus.</param>
    public void Configure(Action exitGame, Action toggleSettings, Action<Element> focusElement)
    {
        _exitGame = exitGame;
        _toggleSettings = toggleSettings;
        _focusElement = focusElement;
    }

    /// <summary>The entry that runs commandId, or null when the menu lists no such command.</summary>
    public Button? EntryOf(Guid commandId)
    {
        foreach (var row in _commandRows)
        {
            if (row.Command.Id == commandId)
            {
                return row.Entry;
            }
        }

        return null;
    }

    /// <summary>The key shown on commandId's entry; empty when nothing is bound to it.</summary>
    internal string KeyTextOf(Guid commandId) => _commandRows.First(row => row.Command.Id == commandId).KeyLabel.Text;

    protected override void OnChildrenInitialized()
    {
        base.OnChildrenInitialized();

        _entries.Clear();
        _commandRows.Clear();

        (SettingsEntry, _) = AddEntry("Settings", null, GearGlyph, GameWindowPalette.SlotGlyphColor);
        SettingsEntry.Clicked += _ => _toggleSettings();

        AddDivider("Menu");
        foreach (var command in menuCommands.Commands)
        {
            var (entry, keyLabel) = AddEntry(command.Name, command.SpriteId, command.Glyph, command.GlyphColor);
            entry.Clicked += _ => menuCommands.TryRun(command.Id);
            _commandRows.Add((command, entry, keyLabel));
        }

        AddDivider(FormattedText.Empty);
        (ExitEntry, _) = AddEntry("Exit Game", null, string.Empty, GameWindowPalette.SlotGlyphColor);
        ExitEntry.Clicked += _ => _exitGame();

        OpenEntry = null;
        RefreshCommandRows();
    }

    public override void Update(GameTime gameTime)
    {
        base.Update(gameTime);
        RefreshCommandRows();
    }

    /// <summary>A command's key and whether it can run change while the menu is open: the hotbar and sidebar stay usable.</summary>
    private void RefreshCommandRows()
    {
        _keyLabels.Refresh(world.PlayerEntityId);
        foreach (var row in _commandRows)
        {
            row.Entry.Enabled = row.Command.CanRun();
            row.KeyLabel.SetText(_keyLabels.ForMenuCommand(row.Command.Id) ?? string.Empty);
        }
    }

    protected override bool OnKeyPressAction(Keys key)
    {
        var choosable = _entries.FindAll(static entry => entry.Enabled);
        if (!ListKeyNavigation.TryMove(key, choosable.FindIndex(static entry => entry.IsFocused), choosable.Count, choosable.Count, out var targetIndex))
        {
            return base.OnKeyPressAction(key);
        }

        if (targetIndex >= 0)
        {
            _focusElement(choosable[targetIndex]);
        }

        return true;
    }

    private (Button Entry, Label KeyLabel) AddEntry(string name, Guid? spriteId, string glyph, Color glyphColor)
    {
        var entry = ElementPoolService.CreateElement<Button>(this, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { ChildrenTileMode = ChildElementTileMode.Horizontal, ChildCrossAlignment = ChildCrossAlignment.Center },
            Layout = new ElementLayoutOptions { Size = OptionsMenuChrome.RowSize, DisplayMode = ElementDisplayMode.Fixed },
            Content = new ElementContentOptions { ContentColor = OptionsMenuChrome.RowColor },
        });
        entry.ContentPadding = new Vector2(OptionsMenuChrome.RowPadding, 0);
        AddChild(entry);
        _entries.Add(entry);

        var iconSize = new Vector2(OptionsMenuChrome.IconSide);
        var icon = ElementPoolService.CreateElement<IconElement>(entry, new ElementOptions
        {
            Layout = new ElementLayoutOptions { Size = iconSize, DisplayMode = ElementDisplayMode.Fixed, IsTransparent = true, SpacingAfter = OptionsMenuChrome.IconGap },
        });
        icon.Configure(spriteId, glyph, glyphColor, iconSize);
        entry.AddChild(icon);

        AddLabel(entry, name, fillsRemaining: true, OptionsMenuChrome.KeyGap);
        return (entry, AddLabel(entry, FormattedText.Empty, fillsRemaining: false, spacingAfter: 0f));
    }

    private Label AddLabel(Button entry, FormattedText text, bool fillsRemaining, float spacingAfter)
    {
        var label = ElementPoolService.CreateElement<Label>(entry, new ElementOptions
        {
            Layout = new ElementLayoutOptions { FillsRemaining = fillsRemaining, SpacingAfter = spacingAfter },
            Text = new TextOptions { Text = text },
        });
        label.SetFont(FontService.GetFont(OptionsMenuChrome.FontSize));
        entry.AddChild(label);
        return label;
    }

    private void AddDivider(FormattedText heading)
    {
        var divider = ElementPoolService.CreateElement<TextDivider>(this, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = false },
            Layout = new ElementLayoutOptions { Size = new Vector2(OptionsMenuChrome.RowSize.X, OptionsMenuChrome.DividerHeight), DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowBorder = false, CanUserFocus = false },
            Content = new ElementContentOptions { ContentColor = Color.Transparent },
        });
        AddChild(divider);
        divider.Configure(heading, GameWindowPalette.HeaderTextColor, HeadingWidthFraction, HeadingTextPosition, OptionsMenuChrome.FontSize);
    }
}
