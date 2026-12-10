using System.Collections.Generic;
using System.Linq;
using HuntersPracticeTool.Game;

namespace HuntersPracticeTool.ViewModels;

// Repeat last action (Romain 2026-12-09): the boss (and the enemy you lock on to) keeps doing the attack it did last.
// The AI's own debug hook: ForceAct byte = the LastAct byte at the moment it is picked up.
public sealed partial class MainViewModel
{
    private bool _repeatAction;
    public bool RepeatAction
    {
        get => _repeatAction;
        set
        {
            if (!Set(ref _repeatAction, value)) return;
            if (!value) ReleaseRepeat();
            else TickRepeatAction(true);
            LastAction = value ? "Repeat last action on" : "Repeat last action off";
        }
    }

    private string _repeatStatus = "";
    public string RepeatStatus { get => _repeatStatus; private set => Set(ref _repeatStatus, value); }

    // ai object -> act forced on it
    private readonly Dictionary<ulong, int> _repeatForced = new();
    private DateTime _repeatLast;
    private RelayCommand? _repeatNext;
    /// <summary>Forget the forced acts: each AI repeats whatever it does next.</summary>
    public RelayCommand RepeatPickAgainCommand => _repeatNext ??= new RelayCommand(RepeatPickAgain, () => IsAttached);

    private void RepeatPickAgain()
    {
        foreach (var ai in _repeatForced.Keys) _game.ForceAiAct(ai, 0);
        _repeatForced.Clear();
        _repeatWaitUntil = DateTime.UtcNow.AddSeconds(0.1);
        RepeatStatus = "Picking up the next attack each enemy does...";
    }

    private DateTime _repeatWaitUntil;
    // Last act seen per AI when nothing is forced, to pick up the first NEW choice after a re-pick.
    private readonly Dictionary<ulong, int> _repeatSeen = new();

    private IEnumerable<(string Name, ulong Chr)> RepeatTargets()
    {
        var seen = new HashSet<ulong>();
        foreach (var b in _game.ReadBossBars())
        {
            var chr = _game.ChrOfHandle(b.Handle);
            if (chr != 0 && seen.Add(chr)) yield return (b.Name, chr);
        }
        _game.ReadLockOnTarget();
        var t = _game.LastLockOnChr;
        if (t != 0 && seen.Add(t)) yield return ("Lock-on target", t);
    }

    private void TickRepeatAction(bool now = false)
    {
        if (!_repeatAction || !IsAttached) return;
        if (!now && (DateTime.UtcNow - _repeatLast).TotalMilliseconds < 100) return;
        _repeatLast = DateTime.UtcNow;
        if (_game.IsLoading()) { _repeatForced.Clear(); _repeatSeen.Clear(); RepeatStatus = "Waiting for the game to finish loading."; return; }

        var lines = new List<string>();
        foreach (var (name, chr) in RepeatTargets())
        {
            var ai = _game.AiThink(chr, out var why);
            if (ai == 0 || _game.ReadAiActs(ai) is not { } acts) { lines.Add($"{name}: no AI found ({why})"); continue; }
            if (_repeatForced.TryGetValue(ai, out var forced))
            {
                if (acts.Forced != forced) _game.ForceAiAct(ai, forced);
                lines.Add($"{name}: repeating action {forced} (game reads last {acts.Last}, forced {acts.Forced})");
                continue;
            }
            // After "Pick again", wait for the AI to choose a new act (LastAct changes) before locking it.
            if (DateTime.UtcNow < _repeatWaitUntil) { _repeatSeen[ai] = acts.Last; lines.Add($"{name}: waiting"); continue; }
            var fresh = _repeatSeen.TryGetValue(ai, out var before) ? acts.Last != before : acts.Last > 0;
            if (acts.Last > 0 && fresh)
            {
                _game.ForceAiAct(ai, acts.Last);
                _repeatForced[ai] = acts.Last;
                lines.Add($"{name}: repeating action {acts.Last}");
            }
            else
            {
                _repeatSeen[ai] = acts.Last;
                lines.Add($"{name}: waiting for its next attack (last {acts.Last}, forced {acts.Forced})");
            }
        }
        RepeatStatus = lines.Count == 0 ? "No boss bar and no lock-on target." : string.Join("\n", lines);
    }

    private void ReleaseRepeat()
    {
        if (IsAttached)
            foreach (var ai in _repeatForced.Keys)
                if (_game.ReadAiActs(ai) is { } a && _repeatForced[ai] == a.Forced) _game.ForceAiAct(ai, 0);
        _repeatForced.Clear();
        _repeatSeen.Clear();
        RepeatStatus = "";
    }

    private void DetachRepeat()
    {
        _repeatForced.Clear();
        _repeatSeen.Clear();
        _repeatAction = false;
        OnPropertyChanged(nameof(RepeatAction));
        RepeatStatus = "";
    }
}
