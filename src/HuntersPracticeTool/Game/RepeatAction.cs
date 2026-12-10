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

    /// <summary>The character's AI think object, or 0 (player, no AI). <paramref name="why"/> says where it stopped.</summary>
    public ulong AiThink(ulong chr, out string why)
    {
        why = "";
        if (chr == 0 || !IsAttached) { why = "no character"; return 0; }
        var m = Memory!;
        if (chr == PlayerChr()) { why = "that's you"; return 0; }
        if (!m.TryRead(chr + 0x3B8, out ulong ctrl) || ctrl < 0x10000) { why = $"chr {chr:X} +3B8 = {ctrl:X}"; return 0; }
        if (!m.TryRead(ctrl + 0xB0, out ulong ai) || ai < 0x10000) { why = $"ctrl {ctrl:X} +B0 = {ai:X}"; return 0; }
        if (!m.TryRead(ai + Ai_ForceAct, out byte f) || !m.TryRead(ai + Ai_LastAct, out byte l)) { why = $"ai {ai:X} unreadable"; return 0; }
        return ai;
    }

    public (int Last, int Forced)? ReadAiActs(ulong ai)
    {
        if (ai == 0 || !Memory!.TryRead(ai + Ai_ForceAct, out sbyte f) || !Memory.TryRead(ai + Ai_LastAct, out sbyte l)) return null;
        return (l, f);
    }

    public bool ForceAiAct(ulong ai, int act) =>
        ai != 0 && Memory!.TryWrite(ai + Ai_ForceAct, (sbyte)Math.Clamp(act, 0, 127));
}
