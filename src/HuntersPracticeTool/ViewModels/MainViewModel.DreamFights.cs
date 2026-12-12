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
    private bool _keepMoonAt1Hp;
    private string _dreamStatus = "";
    private DateTime? _dreamArrivingSince;
    private bool _dreamSawLoad;
    private bool _wasInDream;
    private bool _wasLoading;

    public RelayCommand RestoreDreamCommand { get; private set; } = null!;

    /// <summary>Off (default): she can die, and the tool takes you out of the Dream the moment she does, the way runners
    /// use a Hunter's Mark, so the ending never plays. On: she stops at 1 HP (the safest choice).</summary>
    public bool KeepMoonAt1Hp
    {
        get => _keepMoonAt1Hp;
        set
        {
            if (!Set(ref _keepMoonAt1Hp, value)) return;
            LastAction = value
                ? "Moon Presence kept at 1 HP."
                : "Moon Presence can die: you'll be warped out right away, before the ending.";
            if (!value && IsAttached && !_bossesCantDie) _game.SetBossesCantDie(false, DreamFights.MoonPresenceBar);
        }
    }

    private bool _moonEscapeDone;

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
        _moonEscapeDone = false;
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
            // Ending guard: the Moon Presence's death plays the ending (5 s after, while you stand in the flower field) and
            // starts the next NG cycle. Runners leave with a Hunter's Mark at once; the tool does the same: back to the
            // Dream lamp, flags put back as the load starts (so the ending event never sees her death on the way in).
            if (inDream && _keepMoonAt1Hp) _game.SetBossesCantDie(true, DreamFights.MoonPresenceBar);
            else if (inDream && !_moonEscapeDone && _game.ReadEventFlag(DreamFights.MoonDead) == true) EscapeAfterMoonPresence();
        }
        _wasLoading = loading;
        if (block is not null) _wasInDream = inDream;
    }

    private void EscapeAfterMoonPresence()
    {
        _moonEscapeDone = true;
        _pending = null;
        var target = _game.LampWarp(WarpTable.HuntersDream, out var error);
        // Put her death back to the save's value right away too, in case the ending's wait hasn't started yet.
        RestoreDreamFlags("the Moon Presence died: warped you out before the ending");
        if (target is null) LastAction = $"The Moon Presence died but the warp out failed ({error}): use a Hunter's Mark NOW, and don't walk back into the flower field.";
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
