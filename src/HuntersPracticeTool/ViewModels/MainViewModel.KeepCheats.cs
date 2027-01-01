using HuntersPracticeTool.Game;

namespace HuntersPracticeTool.ViewModels;

/// <summary>
/// The ticked cheats belong to the tool, not to the running game (Romain): they can be set with the game off, stay
/// ticked when it closes, and are put on again once a character is loaded in the next run. Closing the tool clears them.
/// Cheats written on every tick need nothing here; this covers the ones written once (flags, tables, code patches).
/// </summary>
public sealed partial class MainViewModel
{
    // After the first load of a run, the tool's ticks still win over the game's values for this long. Then the
    // game's values are shown, so a change made in the debug menu is followed.
    private static readonly TimeSpan StartGrace = TimeSpan.FromSeconds(3);
    private const int KeepMaxTries = 5;

    /// <summary>When a character was first loaded in this run of the game; null before that and with the game off.</summary>
    private DateTime? _firstLoad;
    private bool _keepDone;
    private int _keepTries;
    private DateTime _keepLast;

    private bool FirstLoadDone => _firstLoad is not null;
    private bool StartingUp => _firstLoad is not { } t || DateTime.UtcNow - t < StartGrace;
    /// <summary>Ending for status lines while there is no game to write to.</summary>
    private string WhenGameRuns => IsAttached ? "" : " (applies when the game runs)";

    private void ResetKeepCheats()
    {
        _firstLoad = null;
        _keepDone = false;
        _keepTries = 0;
    }

    private void TickKeepCheats(bool characterLoaded)
    {
        if (_firstLoad is null && characterLoaded && !_game.IsLoading()) _firstLoad = DateTime.UtcNow;

        var flags = _game.ReadFlags();
        foreach (var f in AllFlags)
        {
            if (flags is null) break;
            var on = flags[f.Info.Offset - Offsets.DebugFlagsStart] != 0;
            if (f.IsChecked && !on && StartingUp) { if (FirstLoadDone) _game.WriteFlag(f.Info, true); }
            else f.SyncFromGame(on);
        }

        if (_keepDone || !FirstLoadDone || _game.IsLoading()) return;
        if ((DateTime.UtcNow - _keepLast).TotalMilliseconds < 1000) return;
        _keepLast = DateTime.UtcNow;

        var errors = new List<string>();
        void Apply(bool wanted, string name, Func<string?> apply)
        {
            if (wanted && apply() is { } error) errors.Add($"{name}: {error}");
        }
        Apply(_infiniteItemsOn && !_infiniteItems.IsOn, "Infinite items", () => _infiniteItems.Enable(_game));
        Apply(_gameSpeedOn, "Game speed", () => _items.SetGameSpeed(_gameSpeed) ? null : _items.Status);
        Apply(_immuneFrenzy, "Immune to frenzy", BlockFrenzySources);
        Apply(_noClip, "No clip", HideTriggersForNoClip);

        if (errors.Count == 0)
        {
            _keepDone = true;
            if (LastAction.Contains("(applies ")) LastAction = "Cheats applied";
            if (UtilityStatus.Contains("(applies ")) UtilityStatus = "";
            return;
        }
        if (++_keepTries < KeepMaxTries) return;
        _keepDone = true;
        if (_infiniteItemsOn && !_infiniteItems.IsOn) { _infiniteItemsOn = false; OnPropertyChanged(nameof(InfiniteItemsOn)); }
        LastAction = "Couldn't put back " + string.Join("; ", errors);
    }
}
