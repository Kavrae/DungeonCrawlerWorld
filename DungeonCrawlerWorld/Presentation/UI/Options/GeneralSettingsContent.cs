using Engine.Settings;
using Game.Bootstrap;
using Microsoft.Xna.Framework;
using Presentation.UI.Chrome;
using UIEngine.Fonts;
using UIEngine.UI;
using UIEngine.UI.ColorPalettes;

namespace Presentation.UI.Options;

/// <summary>The Settings window's General tab: where the player's files are, moving the ones already there, and how long logs are kept.</summary>
/// <remarks>
/// Whatever touches a folder runs on a worker, one thing at a time, since a network folder can take seconds to answer; its
/// result is taken up in Update. A reset, or leaving the tab, drops it.
/// </remarks>
/// <param name="ask">Opens a question in front of the window.</param>
public sealed class GeneralSettingsContent(UserSettingsStore settings, PlayerSaveLocation saveLocation, Action<ModalDialogRequest> ask, ElementPoolService elementPoolService, FontService fontService)
    : SettingsTabContent(settings, PlayerStartupSettings.General, elementPoolService, fontService)
{
    private const string NextStart = "the next time the game starts";

    private readonly FontService _fontService = fontService;
    private TextWindow _note = null!;
    private Task<Action>? _work;
    private Task<string?>? _moveSourceSearch;
    private string? _moveSource;
    private string? _problem;

    public TextBox SaveLocation { get; private set; } = null!;

    /// <summary>"Move Existing...", or "Cancel Move" while a move is waiting for the next start.</summary>
    public Button MoveButton { get; private set; } = null!;

    public NumericField LogExpiration { get; private set; } = null!;

    /// <summary>What the tab says under the Save Location.</summary>
    internal string NoteText => _note.OriginalText;

    /// <summary>Whether a folder is being looked at.</summary>
    internal bool IsWorking => _work is not null || _moveSourceSearch is not null;

    public override void Update(GameTime gameTime)
    {
        base.Update(gameTime);
        if (_moveSourceSearch is { IsCompleted: true } search)
        {
            _moveSourceSearch = null;
            _moveSource = search.GetAwaiter().GetResult();
            ShowState();
        }

        if (_work is { IsCompleted: true } work)
        {
            _work = null;
            work.GetAwaiter().GetResult()();
            ShowState();
        }
    }

    protected override void AddRows()
    {
        AddHeading("Files");
        var top = NextRowTop;
        var saveLocationName = AddName("Save Location", $"The folder your characters, mods and logs are kept in. Press Enter to use a new one, {NextStart}.");
        SaveLocation = AddPart<TextBox>(0, top, new Vector2(ControlWidth, SettingsChrome.LineHeight), isBox: true);
        saveLocationName.NamedControl = SaveLocation;
        SaveLocation.TextSubmitted += Submit;
        SaveLocation.TextChanged += _ => ShowTyped();

        top += SettingsChrome.LineHeight + SettingsChrome.PartGap;
        MoveButton = AddPart<Button>(0, top, SettingsChrome.ResetButtonSize, isBox: true);
        MoveButton.SetContentColor(WindowPalette.ControlBackground);
        MoveButton.Clicked += _ => PressMove();

        top += SettingsChrome.ResetButtonSize.Y + SettingsChrome.PartGap;
        _note = AddPart<TextWindow>(0, top, new Vector2(ControlWidth, SettingsChrome.NoteHeight), isBox: false, note =>
        {
            note.ContentFont = _fontService.GetFont(SettingsChrome.NoteFontSize);
            note.CanUserFocus = false;
        });
        EndRow(top + SettingsChrome.NoteHeight);
        OnShowValues(ShowSaveLocation);

        LogExpiration = AddNumberRow(PlayerStartupSettings.LogExpirationDays, "Log File Expiration", $"Log files older than this are deleted when the game starts. A change takes effect {NextStart}.",
            PlayerStartupSettings.MinimumLogExpirationDays, PlayerStartupSettings.MaximumLogExpirationDays, "days");
    }

    private void ShowSaveLocation()
    {
        _work = null;
        _problem = null;
        SaveLocation.SetTextShowingStart(saveLocation.ChosenRoot);
        FindMoveSource();
        ShowState();
    }

    private void FindMoveSource()
    {
        _moveSource = null;
        var possibleSources = saveLocation.PossibleMoveSources();
        _moveSourceSearch = possibleSources.Count == 0
            ? null
            : Task.Run(() => possibleSources.FirstOrDefault(static root => PlayerFolderMove.HoldsFiles(new PlayerFolders(root))));
    }

    private void Submit(string text)
    {
        if (_work is not null)
        {
            return;
        }

        if (PlayerSaveLocation.TryRead(text, out var root) is { } problem)
        {
            _problem = problem;
            ShowState();
            return;
        }

        if (PlayerFolders.IsSameFolder(root, saveLocation.ChosenRoot))
        {
            ShowSaveLocation();
            return;
        }

        Work(() =>
        {
            var folderProblem = PlayerSaveLocation.ProblemWith(root);
            return () =>
            {
                if (folderProblem is not null)
                {
                    _problem = folderProblem;
                    return;
                }

                saveLocation.Choose(root);
                ShowSaveLocation();
                ShowResetAndSaveProblem();
            };
        });
    }

    private void PressMove()
    {
        if (saveLocation.IsMovePending)
        {
            saveLocation.CancelMove();
            ShowState();
            ShowResetAndSaveProblem();
            return;
        }

        if (_moveSource is not { } from)
        {
            return;
        }

        var to = saveLocation.ChosenRoot;
        var showChange = WhileShown(() =>
        {
            ShowState();
            ShowResetAndSaveProblem();
        });
        Work(() =>
        {
            var plan = new PlayerFolderMove(new PlayerFolders(from), new PlayerFolders(to)).Plan();
            return () =>
            {
                if (plan.Refusal is not null)
                {
                    _problem = plan.Refusal;
                    return;
                }

                ask(new ModalDialogRequest(
                    "Move Existing Files",
                    [
                        new DialogButton("Move at Next Start", () =>
                        {
                            saveLocation.MoveAtNextStart(from);
                            showChange();
                        }),
                        new DialogButton("Cancel", static () => { }),
                    ],
                    CancelButtonIndex: 1)
                {
                    Message = QuestionText(from, to, plan),
                    BodySize = SettingsChrome.MoveQuestionSize,
                });
            };
        });
    }

    private static string QuestionText(string from, string to, PlayerFolderMovePlan plan)
    {
        var text = $"From: {from}\nTo: {to}\n\n{PlayerStartup.CountsText(plan.CharacterCount, plan.ModCount, plan.LogFileCount)} ({PlayerFolderMove.FormatBytes(plan.ByteCount)}) will move {NextStart}, along with anything added before then.";
        return plan.Staying.Count == 0
            ? text
            : $"{text}\n\nThese stay where they are, because the new folder has something with the same name:\n{PlayerStartup.Listed(plan.Staying)}";
    }

    /// <summary>Runs look on a worker, then what it returns here.</summary>
    private void Work(Func<Action> look)
    {
        _problem = null;
        _work = Task.Run(look);
        ShowState();
    }

    private void ShowTyped()
    {
        _problem = null;
        ShowState();
    }

    private void ShowState()
    {
        var isMovePending = saveLocation.IsMovePending;
        SaveLocation.IsReadOnly = _work is not null;
        MoveButton.SetText(isMovePending ? "Cancel Move" : "Move Existing...");
        MoveButton.Enabled = _work is null && (isMovePending || _moveSource is not null);
        _note.UpdateText(Note(isMovePending));
    }

    private string Note(bool isMovePending)
    {
        if (_work is not null)
        {
            return "Checking...";
        }

        if (_problem is not null)
        {
            return _problem;
        }

        var chosenRoot = saveLocation.ChosenRoot;
        if (SaveLocation.OriginalText != chosenRoot)
        {
            return "Press Enter to use this folder.";
        }

        var change = isMovePending ? $"Files will move {NextStart}." : $"Takes effect {NextStart}.";
        return PlayerFolders.IsSameFolder(chosenRoot, saveLocation.RootInUse)
            ? isMovePending ? change : string.Empty
            : $"{change} In use now: {saveLocation.RootInUse}";
    }
}
