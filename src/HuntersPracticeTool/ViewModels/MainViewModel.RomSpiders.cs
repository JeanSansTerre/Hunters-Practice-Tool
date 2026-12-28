using HuntersPracticeTool.Game;

namespace HuntersPracticeTool.ViewModels;

/// <summary>Kills Rom's spiders as each phase begins, one switch per phase. Rom herself isn't touched.</summary>
public sealed partial class MainViewModel
{
    private readonly bool[] _killRomSpiders = new bool[GameConnection.RomPhases];

    public bool KillRomSpiders1 { get => _killRomSpiders[0]; set => SetKillRomSpiders(0, value); }
    public bool KillRomSpiders2 { get => _killRomSpiders[1]; set => SetKillRomSpiders(1, value); }
    public bool KillRomSpiders3 { get => _killRomSpiders[2]; set => SetKillRomSpiders(2, value); }

    private void AddRomSpiderHotkeys()
    {
        for (var i = 0; i < GameConnection.RomPhases; i++)
        {
            var phase = i;
            HotkeyActions.Add(new HotkeyActionViewModel($"Toggle.BossRomSpiders{phase + 1}", $"Toggle: Kill Rom's spiders, phase {phase + 1}",
                () => { if (IsAttached) SetKillRomSpiders(phase, !_killRomSpiders[phase]); }));
        }
    }

    private void SetKillRomSpiders(int phase, bool on)
    {
        if (_killRomSpiders[phase] == on) return;
        _killRomSpiders[phase] = on;
        LastAction = $"Kill Rom's spiders, phase {phase + 1}: " + (on ? "ON" : "OFF");
        OnPropertyChanged($"KillRomSpiders{phase + 1}");
    }

    private void TickRomSpiders(IReadOnlyList<BossInfo> bosses)
    {
        if (!_killRomSpiders.Contains(true) || !bosses.Any(b => b.NameId == GameConnection.RomBarNameId)) return;
        for (var phase = 0; phase < GameConnection.RomPhases; phase++)
        {
            if (!_killRomSpiders[phase] || !_game.RomPhaseStarted(phase)) continue;
            var killed = _game.KillRomSpiders(phase);
            if (killed > 0) LastAction = $"Rom, phase {phase + 1}: {killed} spider{(killed == 1 ? "" : "s")} killed";
        }
    }

    private void DetachRomSpiders()
    {
        for (var i = 0; i < GameConnection.RomPhases; i++)
        {
            _killRomSpiders[i] = false;
            OnPropertyChanged($"KillRomSpiders{i + 1}");
        }
    }
}
