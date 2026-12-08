using HuntersPracticeTool.Memory;

namespace HuntersPracticeTool.Game;

/// <summary>
/// Reads the game's param tables (EquipParamGoods etc.) through ParamRepository.
/// Layout from LanternEngine engine/gpu/shim/engine/engine_state.cpp (GPL-3.0).
/// </summary>
public sealed class ParamTables(ProcessMemory memory, ulong imageBase)
{
    private const ulong ParamRepository = 0x5540340;
    private const int Slots = 63, SlotBase = 0x70, SlotSize = 0x48;

    public readonly record struct Table(ulong File, ushort Rows, byte Format, byte Flags)
    {
        public bool Wide => Format > 3 && (Flags & 2) != 0;
        public int Stride => Wide ? 0x18 : 12;
        public ulong Records => File + (Format == 2 ? 0x34UL : 0x40UL);
    }

    public readonly record struct Row(uint Id, ulong Data);

    private ulong Follow(ulong at) => memory.TryRead(at, out ulong v) ? v : 0;

    private bool NameIs(ulong cap, string wanted)
    {
        if (!memory.TryRead(cap + 0x30, out ulong capacity)) return false;
        var text = capacity < 8 ? cap + 0x18 : Follow(cap + 0x18);
        if (text == 0) return false;
        var buf = new byte[(wanted.Length + 1) * 2];
        if (!memory.Read(text, buf)) return false;
        for (var i = 0; i <= wanted.Length; i++)
        {
            var c = (char)(buf[2 * i] | buf[2 * i + 1] << 8);
            if (c != (i < wanted.Length ? wanted[i] : '\0')) return false;
        }
        return true;
    }

    public Table? Find(string name)
    {
        var repo = Follow(imageBase + ParamRepository);
        if (repo == 0) return null;
        for (var s = 0; s < Slots; s++)
        {
            var slot = repo + SlotBase + (ulong)(SlotSize * s);
            if (!memory.TryRead(slot, out int count) || count <= 0) continue;
            for (var k = 0; k < count && k < 8; k++)
            {
                var cap = Follow(slot + 8 + (ulong)(8 * k));
                if (cap == 0 || !NameIs(cap, name)) continue;
                var holder = Follow(cap + 0x70);
                var file = holder == 0 ? 0 : Follow(holder + 0x70);
                if (file == 0 || !memory.TryRead(file + 0xA, out ushort rows) || rows == 0
                    || !memory.TryRead(file + 0x2D, out byte format) || !memory.TryRead(file + 0x2E, out byte flags))
                    return null;
                return new Table(file, rows, format, flags);
            }
        }
        return null;
    }

    /// <summary>The first table of a ParamRepository slot, by slot number (as the game's own lookups do).</summary>
    public Table? FindSlot(int slotIndex)
    {
        var repo = Follow(imageBase + ParamRepository);
        if (repo == 0) return null;
        var slot = repo + SlotBase + (ulong)(SlotSize * slotIndex);
        if (!memory.TryRead(slot, out int count) || count <= 0) return null;
        var cap = Follow(slot + 8);
        var holder = cap == 0 ? 0 : Follow(cap + 0x70);
        var file = holder == 0 ? 0 : Follow(holder + 0x70);
        if (file == 0 || !memory.TryRead(file + 0xA, out ushort rows) || rows == 0
            || !memory.TryRead(file + 0x2D, out byte format) || !memory.TryRead(file + 0x2E, out byte flags))
            return null;
        return new Table(file, rows, format, flags);
    }

    public List<Row>? Rows(Table t)
    {
        var bytes = new byte[t.Stride * t.Rows];
        if (!memory.Read(t.Records, bytes)) return null;
        var rows = new List<Row>(t.Rows);
        for (var i = 0; i < t.Rows; i++)
        {
            var r = i * t.Stride;
            var id = BitConverter.ToUInt32(bytes, r);
            var offset = t.Wide ? BitConverter.ToUInt64(bytes, r + 8) : BitConverter.ToUInt32(bytes, r + 4);
            if (offset < 0x34 || offset > 64u << 20) return null;
            rows.Add(new Row(id, t.File + offset));
        }
        return rows;
    }
}
