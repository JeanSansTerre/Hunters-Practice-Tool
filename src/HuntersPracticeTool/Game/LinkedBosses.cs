namespace HuntersPracticeTool.Game;

/// <summary>
/// Bosses with a second character that shares their damage (event 2004[33], "refer damage"): Gascoigne's beast,
/// the Celestial Emissary's giant form, Ludwig's Holy Blade, the Orphan's second form. The second character waits
/// hidden and loses HP with every hit on the first; when it reaches 0 the fight's victory runs, whatever the
/// first one's HP. So the boss cheats are applied to it too. (Entities from the maps' event scripts; Gascoigne's
/// checked in m24_01_00_00.emevd, events 12411800 / 12414802.)
/// </summary>
public sealed partial class GameConnection
{
    private static readonly int[][] LinkedForms =
    [
        [2410810, 2410811], // Father Gascoigne / beast
        [2420810, 2420811], // Celestial Emissary / giant
        [3400800, 3400801], // Ludwig / Holy Blade
        [3600800, 3600801], // Orphan of Kos / second form
    ];

    /// <summary>The character with this map entity id, or 0. Same steps as the lookup the game's event scripts use (image
    /// 0x13C97A0 and 0x191A440): each loaded block keeps a sorted {entity, handle} list (WorldBlockChr +0xE0 count, +0xE8
    /// array). A handle is the block's number (bits 14 to 19) and the character's place in it (bits 0 to 13).
    /// A second list of the same shape (+0xF0, +0xF8; lookup 0x191A540) holds another id that only some characters have:
    /// it is tried last, since breakable parts were matched to their owners with it.</summary>
    public ulong FindChrByEntity(int entity) =>
        FindChrInLists(entity, 0xE0) is var chr and not 0 ? chr : FindChrInLists(entity, 0xF0);

    private ulong FindChrInLists(int entity, ulong list)
    {
        if (!IsAttached) return 0;
        var m = Memory!;
        if (!m.TryRead(Abs(Offsets.WorldChrMan), out ulong wcm) || wcm == 0) return 0;
        if (!m.TryRead(wcm + 0x90, out int loaded) || loaded is <= 0 or > 60) return 0;
        for (var b = 0; b < loaded; b++)
        {
            if (!m.TryRead(wcm + 0x98 + (ulong)(b * 8), out ulong block) || block == 0) continue;
            if (!m.TryRead(block + list, out int n) || n is <= 0 or > 65536) continue;
            if (!m.TryRead(block + list + 8, out ulong map) || map == 0) continue;
            int lo = 0, hi = n;
            while (lo < hi)
            {
                var mid = (lo + hi) / 2;
                if (!m.TryRead(map + (ulong)(mid * 8), out int key)) break;
                if (key == entity)
                {
                    if (!m.TryRead(map + (ulong)(mid * 8) + 4, out int handle) || handle < 0) break; // not loaded here
                    return ChrInBlock(wcm, handle);
                }
                if (key < entity) lo = mid + 1; else hi = mid;
            }
        }
        return 0;
    }

    private ulong ChrInBlock(ulong wcm, int handle)
    {
        var m = Memory!;
        int number = (handle >> 14) & 0x3F, place = handle & 0x3FFF;
        if (!m.TryRead(wcm + 0x20, out int blockCount) || number >= blockCount) return 0;
        if (!m.TryRead(wcm + 0x28, out ulong blocks) || blocks == 0) return 0;
        var block = blocks + (ulong)(number * 0x160);
        if (!m.TryRead(block + 0xB8, out int capacity) || place >= capacity) return 0;
        if (!m.TryRead(block + 0xC0, out ulong entries) || entries == 0) return 0;
        return m.TryRead(entries + (ulong)(place * 0x38), out ulong chr) ? chr : 0;
    }

    /// <summary>The NpcParam name id of a (non-player) character: NpcIns +0x3C8 -> {id, row}; row +0x8 nameId
    /// (bbhost plugins.cpp fill_chr, params.hpp). -1 if unknown.</summary>
    /// <summary>The NpcParam row id of a (non-player) character: NpcIns +0x3C8 -> {id, row}. -1 if unknown.</summary>
    public int NpcParamId(ulong chr)
    {
        var m = Memory!;
        if (!m.TryRead(chr + 0x3C8, out ulong reference) || reference == 0) return -1;
        return m.TryRead(reference, out int id) ? id : -1;
    }

    public int NpcNameId(ulong chr)
    {
        var m = Memory!;
        if (!m.TryRead(chr + 0x3C8, out ulong reference) || reference == 0) return -1;
        if (!m.TryRead(reference + 8, out ulong row) || row == 0) return -1;
        return m.TryRead(row + 8, out int nameId) ? nameId : -1;
    }

    /// <summary>Data modules (HP, flags) of every loaded boss character, bar or not: the linked second forms by
    /// entity, and any character whose NpcParam names a boss (hidden forms carry their boss's name).</summary>
    public List<ulong> LinkedBossData()
    {
        var list = new List<ulong>();
        if (!IsAttached) return list;
        var chrs = new HashSet<ulong>();
        foreach (var group in LinkedForms)
            foreach (var e in group)
            {
                var chr = FindChrByEntity(e);
                if (chr != 0) chrs.Add(chr);
            }
        var player = Memory!.ResolvePointerChain(Abs(Offsets.WorldChrMan), Offsets.WorldChrMan_PlayerChr);
        foreach (var chr in EnumerateChrs())
            if (chr != player && BossNames.IsBoss(NpcNameId(chr))) chrs.Add(chr);
        foreach (var chr in chrs)
        {
            var data = Memory!.ResolvePointerChain(chr + Offsets.ChrIns_Modules, Offsets.Modules_Data);
            if (data != 0) list.Add(data);
        }
        return list;
    }

    public (int Hp, int MaxHp) ReadHp(ulong data)
    {
        Memory!.TryRead(data + Offsets.Data_Hp, out int hp);
        Memory.TryRead(data + Offsets.Data_MaxHp, out int max);
        return (hp, max);
    }

    public bool WriteHp(ulong data, int hp) => Memory!.TryWrite(data + Offsets.Data_Hp, hp);

    public void SetNoDead(ulong data, bool on)
    {
        if (!Memory!.TryRead(data + Offsets.Data_Flags, out ushort flags)) return;
        var want = on ? (ushort)(flags | Offsets.DataFlag_NoDead) : (ushort)(flags & ~Offsets.DataFlag_NoDead);
        if (want != flags) Memory.TryWrite(data + Offsets.Data_Flags, want);
    }
}
