namespace HuntersPracticeTool.Game;

/// <summary>
/// Event flags, read and written as data (layout from droogie/bbhost src/decomp/events/flag_store.h, GPL-3.0).
/// The manager splits flag ids into blocks of (u32 +0x1C) flags; blocks sit in a std::map at +0x38
/// (node: left +0, right +0x10, is-nil +0x19, block number +0x20, storage kind +0x28, storage +0x30).
/// Kind 2 stores a pointer; kind 1 an index into the pool (+0x28) of (u32 +0x20) bytes each.
/// A flag is a bit of its block, the first flag of each byte its most significant bit.
/// </summary>
public sealed partial class GameConnection
{
    private ulong BlockData(ulong man, uint block)
    {
        var m = Memory!;
        if (!m.TryRead(man + 0x38, out ulong head) || !m.TryRead(head + 8, out ulong node)) return 0;
        var found = head;
        for (var depth = 0; depth < 64; depth++)
        {
            if (!m.TryRead(node + 0x19, out byte nil) || nil != 0 || !m.TryRead(node + 0x20, out uint key)) break;
            if (key < block) { if (!m.TryRead(node + 0x10, out node)) return 0; }
            else { found = node; if (!m.TryRead(node, out node)) return 0; }
        }
        if (found == head || !m.TryRead(found + 0x20, out uint k) || k > block || !m.TryRead(found + 0x28, out uint kind)) return 0;
        if (kind == 2) return m.TryRead(found + 0x30, out ulong data) ? data : 0;
        if (kind == 1)
        {
            if (!m.TryRead(man + 0x20, out uint stride) || !m.TryRead(found + 0x30, out uint index) || !m.TryRead(man + 0x28, out ulong pool)) return 0;
            return pool + (uint)(stride * index);
        }
        return 0;
    }

    private bool LocateFlag(uint id, out ulong at, out byte mask)
    {
        at = 0; mask = 0;
        if (!IsAttached || !Memory!.TryRead(Abs(Offsets.EventFlagMan), out ulong man) || man == 0) return false;
        if (!Memory.TryRead(man + 0x1C, out uint size) || size == 0) return false;
        uint block = id / size, bit = id - block * size;
        var data = BlockData(man, block);
        if (data == 0) return false;
        at = data + (bit >> 3);
        mask = (byte)(0x80 >> (int)(bit & 7));
        return true;
    }

    /// <summary>The flag's value, or null when its block isn't in this save.</summary>
    public bool? ReadEventFlag(uint id) =>
        LocateFlag(id, out var at, out var mask) && Memory!.TryRead(at, out byte v) ? (v & mask) != 0 : null;

    public bool WriteEventFlag(uint id, bool on)
    {
        if (!LocateFlag(id, out var at, out var mask) || !Memory!.TryRead(at, out byte v)) return false;
        var nv = on ? (byte)(v | mask) : (byte)(v & ~mask);
        return nv == v || Memory.TryWrite(at, nv);
    }

    /// <summary>
    /// Copies every event flag block (block number -> bytes), walking the manager's std::map in order.
    /// Used by the flag watcher to find which flags a lever, door or lamp changes.
    /// </summary>
    public Dictionary<uint, byte[]>? SnapshotEventFlags()
    {
        if (!IsAttached || !Memory!.TryRead(Abs(Offsets.EventFlagMan), out ulong man) || man == 0) return null;
        var m = Memory;
        if (!m.TryRead(man + 0x1C, out uint size) || size == 0 || size > 1_000_000) return null;
        if (!m.TryRead(man + 0x38, out ulong head) || !m.TryRead(head + 8, out ulong root)) return null;
        m.TryRead(man + 0x20, out uint stride);
        m.TryRead(man + 0x28, out ulong pool);
        var bytes = (int)((size + 7) / 8);
        var result = new Dictionary<uint, byte[]>();
        var stack = new Stack<(ulong Node, int Depth)>();
        stack.Push((root, 0));
        while (stack.Count > 0 && result.Count < 50_000)
        {
            var (node, depth) = stack.Pop();
            if (node == 0 || node == head || depth > 64) continue;
            if (!m.TryRead(node + 0x19, out byte nil) || nil != 0) continue;
            if (!m.TryRead(node + 0x20, out uint block) || !m.TryRead(node + 0x28, out uint kind)) continue;
            ulong data = 0;
            if (kind == 2) m.TryRead(node + 0x30, out data);
            else if (kind == 1 && pool != 0 && m.TryRead(node + 0x30, out uint index)) data = pool + (ulong)stride * index;
            if (data != 0)
            {
                var buf = new byte[bytes];
                if (m.Read(data, buf)) result[block] = buf;
            }
            if (m.TryRead(node, out ulong left)) stack.Push((left, depth + 1));
            if (m.TryRead(node + 0x10, out ulong right)) stack.Push((right, depth + 1));
        }
        return result;
    }

    /// <summary>Flags per block, as the snapshot's block numbers count them.</summary>
    public uint EventFlagBlockSize() =>
        IsAttached && Memory!.TryRead(Abs(Offsets.EventFlagMan), out ulong man) && man != 0 && Memory.TryRead(man + 0x1C, out uint size) ? size : 0;

    /// <summary>Lights every lamp (its "lit" flag = the flag base its map's event script registers + 10;
    /// bases from bbhost's world_chr.cpp kLamps, from the maps' event scripts). Returns (lit now, were lit, missing).</summary>
    public (int Lit, int Already, int Missing) UnlockAllLamps()
    {
        int lit = 0, already = 0, missing = 0;
        foreach (var (lamp, flagBase) in WarpTable.LampFlags)
        {
            // Vileblood Queen's Chamber: its area only loads after Logarius's crown event; lit early, it warps into the void.
            if (lamp == 2501951) continue;
            var id = (uint)(flagBase + 10);
            var cur = ReadEventFlag(id);
            if (cur is null) { missing++; continue; }
            if (cur == true) { already++; continue; }
            if (WriteEventFlag(id, true)) lit++;
            else missing++;
        }
        return (lit, already, missing);
    }
}
