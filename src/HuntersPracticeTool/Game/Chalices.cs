namespace HuntersPracticeTool.Game;

/// <summary>
/// Chalice dungeons (milestone 4).
/// - Free rituals: RitualRequiredMatParam (ParamRepository slot 0x37, row 0x2C bytes = Blood Echoes u32, 5 material
///   goods ids, 5 counts) holds what each chalice and each rite costs; zeroing a row makes that ritual free.
///   Original bytes are kept and put back when turned off.
/// - Dungeon lamps: ReturnPointParam rows 2902950..2902959 ("dungeon lamp 0..9", map m29) are the lamps of the
///   dungeon you are in (or last entered).
/// - Current altar: the debug menu shows "CurrentDungeonIndex" as event flags 9020..9026, one of them on
///   (eboot BN 0x17c19ac reads 7 flags from 9020).
/// </summary>
public sealed class Chalices
{
    public const int RitualParamSlot = 0x37;
    private const int RitualRowSize = 0x2C;
    public const int DungeonLampFirst = 2902950, DungeonLampCount = 10;
    public const uint DungeonIndexFlag = 9020;
    public const int DungeonIndexCount = 7;

    /// <summary>Every chalice: fixed chalices first, then root chalices (goods ids).</summary>
    public static readonly (int Id, string Name)[] AllChalices =
    [
        (6109, "Pthumeru Chalice"), (6209, "Central Pthumeru Chalice"), (6219, "Hintertomb Chalice"),
        (6309, "Lower Pthumeru Chalice"), (6319, "Lower Hintertomb Chalice"), (6409, "Defiled Chalice"),
        (6429, "Ailing Loran Chalice"), (6509, "Great Pthumeru Ihyll Chalice"), (6529, "Lower Loran Chalice"),
        (6539, "Great Isz Chalice"),
        (6100, "Pthumeru Root Chalice"), (6200, "Central Pthumeru Root Chalice"), (6210, "Hintertomb Root Chalice"),
        (6300, "Lower Pthumeru Root Chalice"), (6302, "Sinister Lower Pthumeru Root Chalice"),
        (6310, "Lower Hintertomb Root Chalice"), (6312, "Sinister Hintertomb Root Chalice"),
        (6401, "Cursed and Defiled Root Chalice"), (6420, "Ailing Loran Root Chalice"),
        (6500, "Pthumeru Ihyll Root Chalice"), (6502, "Sinister Pthumeru Ihyll Root Chalice"),
        (6520, "Lower Ailing Loran Root Chalice"), (6522, "Sinister Lower Loran Root Chalice"),
        (6530, "Isz Root Chalice"), (6532, "Sinister Isz Root Chalice"),
    ];

    /// <summary>Every ritual material and rite material the game's ritual cost table uses (goods ids), nothing cut.</summary>
    public static readonly int[] AllMaterials =
    [
        7000, 7001, 7002, 7003, 7004, 7012, 7013, 7014, 7020, 7021, 7022, 7023, 7024,
        7050, 7100, 7110, 7120, 7121, 7130, 7131, 7140, 7150, 7200,
    ];

    private readonly List<(ulong At, byte[] Original)> _freed = new();
    public bool FreeRitualsOn => _freed.Count > 0;

    /// <summary>Makes every ritual free (no Blood Echoes, no materials, no rite offerings). Null on success, else why not.</summary>
    public string? EnableFreeRituals(GameConnection game)
    {
        if (!game.IsAttached) return "game not attached";
        var m = game.Memory!;
        var tables = new ParamTables(m, game.ImageBase);
        var t = tables.FindSlot(RitualParamSlot);
        var rows = t is null ? null : tables.Rows(t.Value);
        if (rows is null || rows.Count < 2) return "ritual cost table not found (load a save first?)";
        if (rows[1].Data - rows[0].Data != RitualRowSize) return "ritual cost table layout not recognised";

        var done = 0;
        foreach (var r in rows)
        {
            if (_freed.Any(f => f.At == r.Data)) { done++; continue; }
            var buf = new byte[RitualRowSize];
            if (!m.Read(r.Data, buf)) continue;
            if (buf.All(b => b == 0)) continue;
            var cheap = Cheap(buf);
            if (cheap.AsSpan().SequenceEqual(buf)) continue;
            if (m.Write(r.Data, cheap)) { _freed.Add((r.Data, buf)); done++; }
        }
        return done > 0 || _freed.Count > 0 ? null : "could not write the ritual cost table";
    }

    /// <summary>
    /// The cheapest cost the ritual still accepts. A cost of nothing at all (0.2.281) showed an empty list but the
    /// ritual's "Yes" did nothing and the ritual system stayed stuck until a reload, so each ritual keeps 1 Blood Echo
    /// and 1 of its first material (the tool gives materials), everything else free.
    /// </summary>
    private static byte[] Cheap(byte[] row)
    {
        var c = new byte[RitualRowSize];
        var echoes = BitConverter.ToUInt32(row, 0);
        BitConverter.TryWriteBytes(c.AsSpan(0), echoes > 0 ? 1u : 0u);
        for (var i = 0; i < 5; i++)
        {
            var id = BitConverter.ToUInt32(row, 4 + 4 * i);
            var n = BitConverter.ToUInt32(row, 0x18 + 4 * i);
            if (id == 0 || n == 0) continue;
            BitConverter.TryWriteBytes(c.AsSpan(4), id);
            BitConverter.TryWriteBytes(c.AsSpan(0x18), 1u);
            break;
        }
        return c;
    }

    /// <summary>Puts the real costs back (only rows still as the tool left them).</summary>
    public void DisableFreeRituals(GameConnection game)
    {
        if (game.IsAttached)
        {
            var m = game.Memory!;
            var now = new byte[RitualRowSize];
            foreach (var (at, original) in _freed)
                if (m.Read(at, now) && now.AsSpan().SequenceEqual(Cheap(original))) m.Write(at, original);
        }
        _freed.Clear();
    }

    /// <summary>True when the rows we zeroed are still zero (the game hasn't reloaded its params).</summary>
    public bool StillFree(GameConnection game)
    {
        if (!game.IsAttached || _freed.Count == 0) return false;
        var buf = new byte[RitualRowSize];
        return game.Memory!.Read(_freed[0].At, buf) && buf.AsSpan().SequenceEqual(Cheap(_freed[0].Original));
    }

    public void Forget() => _freed.Clear();

    /// <summary>Which altar's dungeon is the current one (0..6), or null if none / unreadable.</summary>
    public static int? CurrentDungeonIndex(GameConnection game)
    {
        int? found = null;
        for (var i = 0; i < DungeonIndexCount; i++)
        {
            var v = game.ReadEventFlag(DungeonIndexFlag + (uint)i);
            if (v is null) return null;
            if (v == true) { if (found is not null) return null; found = i; }
        }
        return found;
    }

    /// <summary>
    /// Pulls every layer's boss lever of the current dungeon. Romain's flag watcher (0.2.285): pulling the layer L lever
    /// (L = 1..) turns on 12900191+L and 12900228+L, plus a gate flag around 129005xx that varies, and the same flags in the
    /// altar's own copy 14000000 + altar index * 100000 (altar 2 -> 141xxxxx, altar 3 -> 142xxxxx).
    /// The tool sets the lever flags for layers 1 to 4 in both; the gate follows when the layer loads again.
    /// Returns how many flags it could write, or -1 when no dungeon is current.
    /// </summary>
    public static int PullAllLevers(GameConnection game)
    {
        if (CurrentDungeonIndex(game) is not { } altar) return -1;
        var n = 0;
        foreach (var bank in new uint[] { 12900000, 14000000 + (uint)altar * 100000 })
            for (uint layer = 1; layer <= 4; layer++)
            {
                if (game.WriteEventFlag(bank + 191 + layer, true)) n++;
                if (game.WriteEventFlag(bank + 228 + layer, true)) n++;
            }
        return n;
    }

    public static bool SetCurrentDungeonIndex(GameConnection game, int index)
    {
        var ok = true;
        for (var i = 0; i < DungeonIndexCount; i++)
            ok &= game.WriteEventFlag(DungeonIndexFlag + (uint)i, i == index);
        return ok;
    }
}
