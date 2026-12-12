using HuntersPracticeTool.Game;

namespace HuntersPracticeTool.ViewModels;

/// <summary>
/// Warps to Gehrman and the Moon Presence. Their fights only exist in the burning Dream of the last night, so the warp
/// first writes the story flags (DreamFights.cs), keeping the save's own values in the settings file. The values go
/// back as soon as you leave the Dream (any load that doesn't end in the Dream, or the tool finding you elsewhere,
/// even after a restart), or with the "Put the Dream back" button.
/// </summary>
public sealed partial class MainViewModel
{
    private bool _allowDreamEnding;
    private string _dreamStatus = "";
    private DateTime? _dreamArrivingSince;
    private bool _dreamSawLoad;
    private bool _wasInDream;
    private bool _wasLoading;

    public RelayCommand RestoreDreamCommand { get; private set; } = null!;

    /// <summary>Off (default): the Moon Presence can't die, because her death plays the ending and starts the next NG cycle.</summary>
    public bool AllowDreamEnding
    {
        get => _allowDreamEnding;
        set
        {
            if (!Set(ref _allowDreamEnding, value)) return;
            LastAction = value
                ? "Moon Presence can die: killing her plays the ending and starts the next NG cycle on this save."
                : "Moon Presence can't die (ending blocked).";
            if (value && IsAttached && !_bossesCantDie) _game.SetBossesCantDie(false, DreamFights.MoonPresenceBar);
        }
    }

    public string DreamStatus { get => _dreamStatus; private set => Set(ref _dreamStatus, value); }

    private void WarpToDreamFight(BossWarp boss)
    {
        var fight = boss.Dream;
        // Keep the save's own values once: a second warp mustn't save the practice values as the "real" ones.
        if (Settings.DreamFlagsSnapshot is null)
        {
            var snap = new Dictionary<uint, bool>();
            foreach (var f in DreamFights.Touched)
                if (_game.ReadEventFlag(f) is { } v) snap[f] = v;
            if (snap.Count != DreamFights.Touched.Length)
            {
                LastAction = $"Warp to {boss.Name}: couldn't read the Dream's story flags (no character loaded?)";
                return;
            }
            Settings.DreamFlagsSnapshot = snap;
            Settings.Save();
        }
        var failed = DreamFights.Setup(fight).Where(s => !_game.WriteEventFlag(s.Flag, s.On)).Select(s => s.Flag).ToList();
        if (failed.Count > 0)
        {
            RestoreDreamFlags("warp cancelled");
            LastAction = $"Warp to {boss.Name}: couldn't write flags {string.Join(", ", failed)}; nothing changed.";
            return;
        }
        _dreamArrivingSince = DateTime.UtcNow;
        _dreamSawLoad = false;
        if (fight == DreamFight.Gehrman)
        {
            // His intro moves you to the flower field itself: just load the Dream.
            var target = _game.LampWarp(boss.ReturnPoint, out var error);
            if (target is null) { _dreamArrivingSince = null; RestoreDreamFlags("warp failed"); LastAction = $"Warp to {boss.Name} failed: {error}"; return; }
            _pending = null;
            LastAction = "Warping to Gehrman: the Dream loads burning, his intro should start on arrival "
                + "(if it doesn't, talk to him at the tree and refuse his offer).";
        }
        else
        {
            WarpAndMove(boss.ReturnPoint, boss.X, boss.Y, boss.Z, boss.FogYawDegrees, "the Moon Presence's flower field");
            if (_pending is null) { _dreamArrivingSince = null; RestoreDreamFlags("warp failed"); return; }
            LastAction = "Warping to the Moon Presence: she comes down 3 s after you stand in the flower field.";
        }
        CommandManagerInvalidate();
    }

    private void TickDreamFights()
    {
        var loading = _game.IsLoading() || _game.StageRequestPending();
        var block = _game.PlayerBlock();
        var inDream = block is { } b && GameConnection.MapOf(b) == DreamFights.DreamMap;

        if (Settings.DreamFlagsSnapshot is null)
        {
            DreamStatus = "";
        }
        else if (_dreamArrivingSince is { } since)
        {
            // Our own warp into the Dream: its load must not count as leaving.
            if (loading || block is null) _dreamSawLoad = true;
            if ((_dreamSawLoad && inDream && !loading) || DateTime.UtcNow - since > TimeSpan.FromSeconds(120)) _dreamArrivingSince = null;
            DreamStatus = "Dream story flags changed for the fight: they go back when you leave the Dream.";
        }
        else if (loading && !_wasLoading && _wasInDream)
        {
            // Leaving the Dream (bell, headstone, quit, another warp): put the flags back before the next map reads them.
            RestoreDreamFlags("you left the Dream");
        }
        else if (!loading && block is not null && !inDream)
        {
            // Found outside the Dream with changed flags (e.g. the tool or game was restarted): put them back.
            RestoreDreamFlags("you're not in the Dream");
        }
        else
        {
            DreamStatus = "Dream story flags changed for the fight: they go back when you leave the Dream.";
            // Ending guard: the Moon Presence's death plays the ending and starts the next NG cycle.
            if (inDream && !_allowDreamEnding) _game.SetBossesCantDie(true, DreamFights.MoonPresenceBar);
        }
        _wasLoading = loading;
        if (block is not null) _wasInDream = inDream;
    }

    private void RestoreDreamFlags(string why)
    {
        if (Settings.DreamFlagsSnapshot is not { } snap) return;
        if (!IsAttached) return;
        var bad = 0;
        foreach (var f in DreamFights.Touched)
            if (snap.TryGetValue(f, out var v) && !_game.WriteEventFlag(f, v)) bad++;
        if (bad > 0) { LastAction = $"Putting the Dream's story flags back failed for {bad} flags; will retry."; return; }
        Settings.DreamFlagsSnapshot = null;
        Settings.Save();
        DreamStatus = "";
        LastAction = $"Dream story flags put back to your save's own values ({why}).";
        CommandManagerInvalidate();
    }
}
