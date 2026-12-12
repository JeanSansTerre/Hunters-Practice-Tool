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
        // The controller offset differs by class: enemy ChrIns +0x3B8, player-class characters (NPC hunters such as the
        // Forgotten Madman, Romain 0.2.319) +0x3C8. Read it from the class's own getter (vtable slot 0x160:
        // mov rax, [rdi + disp32]; ret).
        var ctrlOff = CtrlOffset(chr);
        if (!m.TryRead(chr + ctrlOff, out ulong ctrl) || ctrl < 0x10000) { why = $"chr {chr:X} +{ctrlOff:X} = {ctrl:X}"; return 0; }
        if (!m.TryRead(ctrl + 0xB0, out ulong ai) || ai < 0x10000)
        {
            // Hunter-type bosses (Forgotten Madman, Romain 0.2.313: +B0 = 0) keep their AI elsewhere: look for an object
            // with the same class (vtable) as an AI found the normal way, near the controller.
            var found = FindAiNear(ctrl, chr);
            if (found != 0) return found;
            why = $"ctrl {ctrl:X} +B0 = {ai:X}" + (_aiVtable == 0 ? ", lock on to a beast boss or enemy first so the tool learns what an AI looks like" : $", no AI near it (owner link {_aiOwnerKind})");
            return 0;
        }
        if (!m.TryRead(ai + Ai_ForceAct, out byte f) || !m.TryRead(ai + Ai_LastAct, out byte l)) { why = $"ai {ai:X} unreadable"; return 0; }
        if (_aiVtable == 0 && m.TryRead(ai, out ulong vt) && vt > 0x10000)
        {
            _aiVtable = vt;
            // What the AI's +8 points to (its owner), to recognise AIs of other classes (hunters) by the same link.
            m.TryRead(ai + 8, out ulong owner);
            _aiOwnerKind = owner == ctrl ? 1 : owner == chr ? 2 : 0;
        }
        return ai;
    }

    private ulong _aiVtable;
    private readonly Dictionary<ulong, ulong> _aiNear = new();

    private int _aiOwnerKind;
    private readonly Dictionary<ulong, uint> _ctrlOffsets = new();

    private uint CtrlOffset(ulong chr)
    {
        var m = Memory!;
        if (!m.TryRead(chr, out ulong vt) || vt < 0x10000) return 0x3B8;
        if (_ctrlOffsets.TryGetValue(vt, out var off)) return off;
        off = 0x3B8;
        var code = new byte[8];
        if (m.TryRead(vt + 0x160, out ulong fn) && m.Read(fn, code)
            && code[0] == 0x48 && code[1] == 0x8B && code[2] == 0x87 && code[7] == 0xC3)
        {
            var d = BitConverter.ToUInt32(code, 3);
            if (d is >= 0x100 and < 0x2000) off = d;
        }
        _ctrlOffsets[vt] = off;
        return off;
    }

    private ulong FindAiNear(ulong ctrl, ulong chr)
    {
        if (_aiVtable == 0) return 0;
        if (_aiNear.TryGetValue(ctrl, out var cached)) return cached;
        var m = Memory!;
        ulong hit = 0;
        bool InImage(ulong v) => v >= ImageBase && v < ImageBase + 0x6000000;
        bool IsAi(ulong p)
        {
            if (p < 0x10000 || (p & 7) != 0 || !m.TryRead(p, out ulong vt)) return false;
            if (vt == _aiVtable) return true;
            // Another AI class (Forgotten Madman, Romain 0.2.317): same owner link and a vtable in the game's code.
            if (_aiOwnerKind == 0 || !InImage(vt) || !m.TryRead(p + 8, out ulong owner)) return false;
            if (owner != (_aiOwnerKind == 1 ? ctrl : chr)) return false;
            return m.TryRead(p + Ai_ForceAct, out sbyte f) && m.TryRead(p + Ai_LastAct, out sbyte l) && f >= 0 && l >= 0;
        }
        foreach (var (start, size) in new[] { (ctrl, 0x400), (chr, 0x1000) })
        {
            var outer = new byte[size];
            if (!m.Read(start, outer)) continue;
            for (var o = 0; o < outer.Length && hit == 0; o += 8)
            {
                var p = BitConverter.ToUInt64(outer, o);
                if (p < 0x10000 || (p & 7) != 0 || p == ctrl || p == chr) continue;
                if (IsAi(p)) { hit = p; break; }
                if (start != ctrl) continue;
                var inner = new byte[0x200];
                if (!m.Read(p, inner)) continue;
                for (var i = 0; i < inner.Length; i += 8)
                {
                    var q = BitConverter.ToUInt64(inner, i);
                    if (q != ctrl && q != chr && IsAi(q)) { hit = q; break; }
                }
            }
            if (hit != 0) break;
        }
        _aiNear[ctrl] = hit;
        return hit;
    }

    public (int Last, int Forced)? ReadAiActs(ulong ai)
    {
        if (ai == 0 || !Memory!.TryRead(ai + Ai_ForceAct, out sbyte f) || !Memory.TryRead(ai + Ai_LastAct, out sbyte l)) return null;
        return (l, f);
    }

    public bool ForceAiAct(ulong ai, int act) =>
        ai != 0 && Memory!.TryWrite(ai + Ai_ForceAct, (sbyte)Math.Clamp(act, 0, 127));
}
