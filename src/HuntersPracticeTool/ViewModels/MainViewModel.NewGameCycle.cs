using HuntersPracticeTool.Game;

namespace HuntersPracticeTool.ViewModels;

// Romain's ask (2026-12-12): with the box ticked, a newly created character starts in NG+7.
public sealed partial class MainViewModel
{
    private const int StartCycle = 7;

    public bool StartInNgPlus7
    {
        get => Settings.StartInNgPlus7;
        set
        {
            if (Settings.StartInNgPlus7 == value) return;
            Settings.StartInNgPlus7 = value; Settings.Save(); OnPropertyChanged();
            UtilityStatus = ApplyNewGameCycle(true) ?? UtilityStatus;
        }
    }

    private string _currentCycleText = "-";
    public string CurrentCycleText { get => _currentCycleText; private set => Set(ref _currentCycleText, value); }

    /// <summary>Patches (or puts back) the game's new-character reset. Returns a status line when <paramref name="say"/>.</summary>
    private string? ApplyNewGameCycle(bool say)
    {
        if (!_game.IsAttached) return say ? (StartInNgPlus7 ? "NG+7 start saved: it applies once the game is attached." : null) : null;
        var error = NewGameCycle.SetStartCycle(_game, StartInNgPlus7 ? StartCycle : 0);
        if (!say) return null;
        if (error is not null) return $"NG+7 start: {error}.";
        return StartInNgPlus7 ? "NG+7 start on: the next character you create starts in NG+7 (saves you load keep their own cycle)."
                              : "NG+7 start off: new characters start in NG again.";
    }

    private void TickNewGameCycle()
    {
        if (ActiveTab != "Cheats") return;
        var c = NewGameCycle.Current(_game);
        CurrentCycleText = c is null ? "-" : c == 0 ? "NG" : $"NG+{c}";
    }

    private void DisposeNewGameCycle()
    {
        if (StartInNgPlus7 && _game.IsAttached) NewGameCycle.SetStartCycle(_game, 0);
    }
}
