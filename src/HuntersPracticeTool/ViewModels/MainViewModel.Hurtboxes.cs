using HuntersPracticeTool.Game;

namespace HuntersPracticeTool.ViewModels;

// Hurtboxes (per body part) = each character's ragdoll bodies. RagdollIns (vtable image 0x538D440, ctor near BN 0x1C0C304)
// sits at [manipulator+0x20]; its debug menu (BN 0x1C13180) has +0x1E0 "Draw Ragdoll" and +0x1E2 "Draw Ragdoll Bone".
// The draw (BN 0x1C136F0) allocates a display object at +0x1D0 while +0x1E0 is set, so +0x1D0 != 0 tells us the game
// runs the draw at all. It is called from manipulator vtable slot 0x2F8 (BN 0x1918330 / 0x191ED00 / 0x192B800).
// 0.2.239 wrote +0x1E0 without checking the objects: this test checks both vtables and reports what it sees.
public sealed partial class MainViewModel
{
    private const ulong RagdollVtable = 0x538D440;
    private static readonly ulong[] ManipVtables = [0x536F720, 0x536FCA0, 0x5370430];
    private bool _hurtboxes;
    private DateTime _hurtboxLast;

    private void InitHurtboxes()
    {
        DebugViews.Add(new("Hurtboxes (test)", "Test: the game's ragdoll draw (each body part's shape that takes hits). The line below reports what it finds.",
            () => _game.IsAttached ? 1UL : 0, (_, on) => { _hurtboxes = on; DebugViewStatus = ApplyHurtboxes(on); return true; }, synced: false));
    }

    private void TickHurtboxes()
    {
        if (!_hurtboxes || (DateTime.UtcNow - _hurtboxLast).TotalMilliseconds < 1000) return;
        DebugViewStatus = ApplyHurtboxes(true);
    }

    private string ApplyHurtboxes(bool on)
    {
        _hurtboxLast = DateTime.UtcNow;
        if (_game.Memory is not { } m || !_game.IsAttached) return "Hurtboxes: not attached.";
        if (_game.IsLoading()) return "Hurtboxes: waiting for the game to finish loading.";
        int chrs = 0, manips = 0, rags = 0, drawing = 0, badRag = 0;
        string? sample = null;
        foreach (var chr in _game.EnumerateChrs())
        {
            chrs++;
            if (!m.TryRead(chr + 0x58, out ulong ctrl) || ctrl == 0) continue;
            foreach (var off in new ulong[] { 0x280, 0x80 })
            {
                if (!m.TryRead(ctrl + off, out ulong man) || man == 0 || !m.TryRead(man, out ulong mvt)) continue;
                if (Array.IndexOf(ManipVtables, mvt - _game.Abs(0)) < 0) continue;
                manips++;
                if (!m.TryRead(man + 0x20, out ulong rag) || rag == 0 || !m.TryRead(rag, out ulong rvt)) continue;
                if (rvt != _game.Abs(RagdollVtable)) { badRag++; sample ??= $"ragdoll vtable img+{rvt - _game.Abs(0):X}"; continue; }
                rags++;
                if (m.TryRead(rag + 0x1E0, out byte cur) && (cur != 0) != on) m.TryWrite(rag + 0x1E0, (byte)(on ? 1 : 0));
                if (m.TryRead(rag + 0x1D0, out ulong disp) && disp != 0) drawing++;
                break;
            }
        }
        if (!on) return $"Hurtboxes off ({rags} ragdolls).";
        return $"Hurtboxes test: {chrs} characters, {manips} manipulators, {rags} ragdolls switched on, {drawing} drawing"
             + (badRag > 0 ? $", {badRag} other ({sample})" : "") + ".";
    }
}
