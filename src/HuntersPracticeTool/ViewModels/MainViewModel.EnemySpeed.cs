using System.Collections.Generic;
using HuntersPracticeTool.Game;

namespace HuntersPracticeTool.ViewModels;

// Enemy speed (Romain's ask): the same animation PlaySpeed as Character speed ([[chr+0x3B0]+0x30]+0x374), written on
// every loaded character except you, or only on the enemy you last locked on to.
public sealed partial class MainViewModel
{
    private SpeedSpin? _enemySpeedSpin;
    public SpeedSpin EnemySpeedSpin
    {
        get
        {
            if (_enemySpeedSpin is null)
            {
                _enemySpeedSpin = new SpeedSpin([0.1f, 0.25f, 0.5f, 0.75f, 1f, 1.5f, 2f, 2.5f, 3f, 3.5f, 4f, 4.5f, 5f], 0.05f, 5f, 0.5f);
                _enemySpeedSpin.Changed += () =>
                    UtilityStatus = _enemySpeedOn ? ApplyEnemySpeed(true) : $"Enemy speed set to {EnemySpeedSpin.Text}x: tick Enemy speed to use it.";
            }
            return _enemySpeedSpin;
        }
    }

    private bool _enemySpeedOn, _enemySpeedTargetOnly;
    public bool EnemySpeedOn
    {
        get => _enemySpeedOn;
        set { if (Set(ref _enemySpeedOn, value)) UtilityStatus = ApplyEnemySpeed(true); }
    }
    /// <summary>Only the enemy you last locked on to (it keeps the speed after you unlock, until you lock on to another).</summary>
    public bool EnemySpeedTargetOnly
    {
        get => _enemySpeedTargetOnly;
        set { if (Set(ref _enemySpeedTargetOnly, value) && _enemySpeedOn) UtilityStatus = ApplyEnemySpeed(true); }
    }

    private readonly HashSet<ulong> _enemiesSped = new();
    private ulong _enemySpeedTarget;
    private DateTime _enemySpeedLast;

    private void TickEnemySpeed()
    {
        if (!_enemySpeedOn) return;
        if ((DateTime.UtcNow - _enemySpeedLast).TotalMilliseconds < 400) return;
        ApplyEnemySpeed(false);
    }

    private bool WritePlaySpeed(ulong chr, float speed)
    {
        if (_game.Memory is not { } m) return false;
        if (!m.TryRead(chr + 0x3B0, out ulong mods) || mods == 0) return false;
        if (!m.TryRead(mods + AnimModule, out ulong anim) || anim == 0 || !m.TryRead(anim, out ulong vt)) return false;
        if (vt != _game.Abs(AnimModuleVtable)) return false;
        if (!m.TryRead(anim + AnimPlaySpeed, out float cur)) return false;
        return cur == speed || m.TryWrite(anim + AnimPlaySpeed, speed);
    }

    private string ApplyEnemySpeed(bool report)
    {
        _enemySpeedLast = DateTime.UtcNow;
        if (_game.Memory is not { } m || !_game.IsAttached) return _enemySpeedOn ? $"Enemy speed {EnemySpeedSpin.Text}x{WhenGameRuns}." : "Enemy speed normal.";
        if (_game.IsLoading()) { _enemiesSped.Clear(); _enemySpeedTarget = 0; return "Enemy speed: waiting for the game to finish loading."; }
        var player = m.ResolvePointerChain(_game.Abs(Offsets.WorldChrMan), Offsets.WorldChrMan_PlayerChr);

        var want = new HashSet<ulong>();
        if (_enemySpeedOn)
        {
            if (_enemySpeedTargetOnly)
            {
                _game.ReadLockOnTarget();
                if (_game.LastLockOnChr != 0) _enemySpeedTarget = _game.LastLockOnChr;
                if (_enemySpeedTarget != 0 && _enemySpeedTarget != player) want.Add(_enemySpeedTarget);
            }
            else
                foreach (var chr in _game.EnumerateChrs())
                    if (chr != player) want.Add(chr);
        }

        // Put back the ones no longer chosen (still checked by their module's vtable, in case they were unloaded).
        foreach (var chr in _enemiesSped)
            if (!want.Contains(chr)) WritePlaySpeed(chr, 1f);
        _enemiesSped.Clear();
        var n = 0;
        foreach (var chr in want)
            if (WritePlaySpeed(chr, EnemySpeedSpin.Value)) { _enemiesSped.Add(chr); n++; }

        if (!_enemySpeedOn) return "Enemy speed normal.";
        if (_enemySpeedTargetOnly)
            return n > 0 ? $"Enemy speed {EnemySpeedSpin.Text}x on your lock-on target." : "Enemy speed: lock on to an enemy.";
        return $"Enemy speed {EnemySpeedSpin.Text}x on {n} characters.";
    }
}
