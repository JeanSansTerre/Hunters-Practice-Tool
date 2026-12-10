namespace HuntersPracticeTool.Game;

/// <summary>
/// "Repeat last action" (milestone 4): the AI think object of an enemy ChrIns is [[chr+0x3B8]+0xB0]
/// (enemy ChrIns vtable slot 0x160 returns chr+0x3B8; BN 0x1CE7CE8 resets it through +0xB0).
/// Its Lua battle scripts call DbgSetLastActIdx (writes byte +0xA62 = the act just chosen) and DbgGetForceActIdx
/// (reads byte +0xA61: when not 0, the script plays that act instead of choosing one). The debug menu's
/// "LastAction:%d ForceAction:%d" line shows the same two bytes (BN 0x1698B9B), ForceAction editable 0..127.
/// </summary>
public sealed partial class GameConnection
{
    public const int Ai_ForceAct = 0xA61, Ai_LastAct = 0xA62;

    public ulong ChrOfHandle(int handle) => IsAttached ? FindChrByHandle(handle) : 0;

    /// <summary>The character's AI think object, or 0 (player, no AI).</summary>
    public ulong AiThink(ulong chr)
    {
        if (chr == 0 || !IsAttached) return 0;
        var m = Memory!;
        if (chr == PlayerChr()) return 0;
        if (!m.TryRead(chr + 0x3B8, out ulong ctrl) || ctrl < 0x10000 || (ctrl & 7) != 0) return 0;
        if (!m.TryRead(ctrl + 0xB0, out ulong ai) || ai < 0x10000 || (ai & 7) != 0) return 0;
        return m.TryRead(ai, out ulong vt) && vt > ImageBase && vt < ImageBase + 0x6000000 ? ai : 0;
    }

    public (int Last, int Forced)? ReadAiActs(ulong ai)
    {
        if (ai == 0 || !Memory!.TryRead(ai + Ai_ForceAct, out sbyte f) || !Memory.TryRead(ai + Ai_LastAct, out sbyte l)) return null;
        return (l, f);
    }

    public bool ForceAiAct(ulong ai, int act) =>
        ai != 0 && Memory!.TryWrite(ai + Ai_ForceAct, (sbyte)Math.Clamp(act, 0, 127));
}
