using System.Collections.Generic;
using System.Collections.ObjectModel;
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
            if (!value) { ReleaseRepeat(); _selectedAction = null; OnPropertyChanged(nameof(SelectedAction)); RepeatingNow = ""; }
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
        _selectedAction = null; OnPropertyChanged(nameof(SelectedAction)); RepeatingNow = "";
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
            // A boss bar can point at a part of the boss whose AI never chooses (Romain 0.2.285: last 0): leave it out.
            if (name != "Lock-on target" && acts.Last == 0 && acts.Forced == 0 && !_repeatForced.ContainsKey(ai)) continue;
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
        RepeatStatus = lines.Count == 0 ? "Lock on to the boss (or an enemy) once." : string.Join("\n", lines);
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

    // ---------- Action list (Romain: pick the action to repeat, like SilkySouls) ----------

    /// <summary>Actions the lock-on target has chosen so far (its AI act numbers), to pick one to repeat.</summary>
    public ObservableCollection<int> SeenActions { get; } = new();
    private ulong _seenFor;
    private DateTime _seenLast;
    /// <summary>Picking a number switches the attack at once (Romain 0.2.295: having to press the button again was confusing).</summary>
    private int? _selectedAction;
    public int? SelectedAction
    {
        get => _selectedAction;
        set
        {
            if (value is null) return; // the list was refilled for a new target: keep showing the last pick
            if (!Set(ref _selectedAction, value)) return;
            RepeatChosen();
        }
    }

    private string _repeatingNow = "";
    /// <summary>The action being repeated, shown big next to the list.</summary>
    public string RepeatingNow { get => _repeatingNow; private set => Set(ref _repeatingNow, value); }

    private RelayCommand? _repeatChosen;
    public RelayCommand RepeatChosenCommand => _repeatChosen ??= new RelayCommand(RepeatChosen, () => IsAttached);

    /// <summary>Records each new act the lock-on target chooses (only while nothing is forced on it).</summary>
    private void TickActionLearning()
    {
        if (!IsAttached || (DateTime.UtcNow - _seenLast).TotalMilliseconds < 100) return;
        _seenLast = DateTime.UtcNow;
        if (_game.IsLoading()) return;
        _game.ReadLockOnTarget();
        var chr = _game.LastLockOnChr;
        var ai = chr == 0 ? 0 : _game.AiThink(chr, out _);
        if (ai != _seenFor) { _seenFor = ai; SeenActions.Clear(); }
        if (ai == 0 || _game.ReadAiActs(ai) is not { } acts) return;
        if (acts.Forced != 0 || acts.Last <= 0 || SeenActions.Contains(acts.Last)) return;
        var i = 0;
        while (i < SeenActions.Count && SeenActions[i] < acts.Last) i++;
        SeenActions.Insert(i, acts.Last);
    }

    private void RepeatChosen()
    {
        if (_selectedAction is not { } act || act is < 1 or > 127)
        { RepeatStatus = "Pick an action from the list."; return; }
        _game.ReadLockOnTarget();
        var chr = _game.LastLockOnChr;
        var ai = chr == 0 ? 0 : _game.AiThink(chr, out var why);
        if (ai == 0) { RepeatStatus = "Lock on to the boss (or an enemy) first."; return; }
        _repeatForced[ai] = act;
        _game.ForceAiAct(ai, act);
        if (!_repeatAction) { _repeatAction = true; OnPropertyChanged(nameof(RepeatAction)); }
        RepeatStatus = $"Lock-on target: repeating action {act}";
        RepeatingNow = $"Repeating {act}";
        LastAction = $"Repeating action {act}";
    }
}
