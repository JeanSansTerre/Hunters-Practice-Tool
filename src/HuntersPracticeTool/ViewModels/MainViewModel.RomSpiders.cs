using HuntersPracticeTool.Game;

namespace HuntersPracticeTool.ViewModels;

/// <summary>Kills Rom's spiders as they land, one switch per phase. Rom herself isn't touched.</summary>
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

    // A spider lands 2 to 3 s into the phase, plus its drop. After this long, don't wait for the landed flags.
    private static readonly TimeSpan RomDropTime = TimeSpan.FromSeconds(8);
    private readonly DateTime?[] _romPhaseSince = new DateTime?[GameConnection.RomPhases];
    private readonly int[] _romKilled = new int[GameConnection.RomPhases];
    private readonly bool[] _romMissingReported = new bool[GameConnection.RomPhases];

    private void TickRomSpiders(IReadOnlyList<BossInfo> bosses)
    {
        var fighting = _killRomSpiders.Contains(true) && bosses.Any(b => b.NameId == GameConnection.RomBarNameId);
        for (var phase = 0; phase < GameConnection.RomPhases; phase++)
        {
            if (!fighting || !_killRomSpiders[phase] || !_game.RomPhaseStarted(phase))
            {
                _romPhaseSince[phase] = null;
                _romKilled[phase] = 0;
                _romMissingReported[phase] = false;
                continue;
            }
            var since = _romPhaseSince[phase] ??= DateTime.UtcNow;
            var late = DateTime.UtcNow - since > RomDropTime;
            var (found, killed) = _game.KillRomSpiders(phase, landedOrNot: late);
            if (killed > 0)
            {
                _romKilled[phase] += killed;
                LastAction = $"Rom, phase {phase + 1}: {_romKilled[phase]} spider{(_romKilled[phase] == 1 ? "" : "s")} killed";
            }
            else if (late && found == 0 && !_romMissingReported[phase])
            {
                _romMissingReported[phase] = true;
                LastAction = $"Rom, phase {phase + 1}: couldn't find the spiders";
            }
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
