using HuntersPracticeTool.Game;

namespace HuntersPracticeTool.ViewModels;

/// <summary>Shadows of Yharnam practice (Romain): while ticked, each fight starts with the top and bottom bars just
/// above 30% HP (1 HP over). Set once per fight, so hits count as usual afterwards.</summary>
public sealed partial class MainViewModel
{
    private static readonly int[] ShadowNameIds = [212010, 212020, 212030];
    // A bar can be missed for a moment: only this long without any Shadow bar means the fight is over.
    private static readonly TimeSpan ShadowsFightOver = TimeSpan.FromSeconds(1.5);

    private bool _shadowsHpSetup;
    private bool _shadowsSet;      // done for the fight on screen
    private bool _shadowsMayRaise; // just ticked: set the HP exactly, even if it is already lower
    private DateTime _shadowsSeen;

    public bool ShadowsHpSetup
    {
        get => _shadowsHpSetup;
        set
        {
            if (!Set(ref _shadowsHpSetup, value)) return;
            _shadowsSet = false;
            _shadowsMayRaise = value;
            LastAction = "Shadows HP set up: " + (value ? "ON" : "OFF") + WhenGameRuns;
        }
    }

    /// <summary>Runs after TickRefillHp: that one still sees the HP from before, and forgets it here.</summary>
    private void TickShadows(IReadOnlyList<BossInfo> bosses)
    {
        if (!_shadowsHpSetup) return;
        if (bosses.Any(b => ShadowNameIds.Contains(b.NameId))) _shadowsSeen = DateTime.UtcNow;
        else if (DateTime.UtcNow - _shadowsSeen > ShadowsFightOver) _shadowsSet = false;

        if (_shadowsSet || bosses.Count < 3 || !bosses.All(b => ShadowNameIds.Contains(b.NameId) && b.MaxHp > 0)) return;
        var ok = true;
        foreach (var b in new[] { bosses[0], bosses[2] })
        {
            var hp = (int)Math.Floor(b.MaxHp * 0.3) + 1;
            if (b.Hp <= 0 || b.Hp == hp || (b.Hp < hp && !_shadowsMayRaise)) continue;
            ok &= _game.WriteBossHp(b.Slot, hp);
        }
        _hpHold.Clear(); _linkedHold.Clear(); // "no damage" holds the new HP from now on
        if (!ok) return; // tried again on the next tick
        _shadowsSet = true;
        _shadowsMayRaise = false;
        LastAction = "Shadows: top and bottom bars set just above 30% HP";
    }

    private void DetachShadows() => _shadowsSet = false;
}
