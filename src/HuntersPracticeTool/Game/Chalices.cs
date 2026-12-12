using System.Linq;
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

    /// <summary>The game's own ritual costs (RitualRequiredMatParam 1.09, nonzero rows), so the real costs can be put back
    /// even when the tool was closed or restarted while cheap rituals were on (Romain 0.2.294).</summary>
    private static readonly Dictionary<uint, string> OriginalRows = new()
    {
        [109] = "e8030000581b0000000000000000000000000000000000000200000000000000000000000000000000000000",
        [209] = "08070000591b0000000000000000000000000000000000000600000000000000000000000000000000000000",
        [219] = "08070000591b0000ee1b00000000000000000000000000000300000003000000000000000000000000000000",
        [309] = "800c00005a1b0000000000000000000000000000000000000900000000000000000000000000000000000000",
        [319] = "800c00005a1b0000ee1b00000000000000000000000000000600000006000000000000000000000000000000",
        [409] = "7c1500005b1b0000e41b00008a1b000000000000000000000900000002000000160000000000000000000000",
        [429] = "7c1500005b1b0000641b00000000000000000000000000000900000004000000000000000000000000000000",
        [509] = "ec2c00005c1b0000c61b00008a1b0000201c0000000000000900000004000000190000000100000000000000",
        [529] = "ec2c00005c1b0000661b00000000000000000000000000000900000004000000000000000000000000000000",
        [539] = "ec2c00005c1b0000bc1b00008a1b000000000000000000000900000003000000190000000000000000000000",
        [629] = "2c01000000000000000000000000000000000000000000000000000000000000000000000000000000000000",
        [639] = "2c01000000000000000000000000000000000000000000000000000000000000000000000000000000000000",
        [809] = "2c01000000000000000000000000000000000000000000000000000000000000000000000000000000000000",
        [1809] = "2c01000000000000000000000000000000000000000000000000000000000000000000000000000000000000",
        [10000] = "e8030000581b00006c1b00000000000000000000000000000200000003000000000000000000000000000000",
        [20000] = "08070000591b00006d1b00000000000000000000000000000800000006000000000000000000000000000000",
        [20010] = "00000000d01b0000000000000000000000000000000000000200000000000000000000000000000000000000",
        [21000] = "08070000591b00006d1b0000ee1b00000000000000000000080000000a000000030000000000000000000000",
        [21010] = "00000000d01b0000000000000000000000000000000000000200000000000000000000000000000000000000",
        [30000] = "800c00005a1b00006e1b00000000000000000000000000000c00000008000000000000000000000000000000",
        [30010] = "00000000d01b0000000000000000000000000000000000000400000000000000000000000000000000000000",
        [30020] = "00000000da1b0000000000000000000000000000000000000300000000000000000000000000000000000000",
        [30200] = "800c00005a1b00006e1b00000000000000000000000000000c00000008000000000000000000000000000000",
        [30240] = "000000008a1b0000000000000000000000000000000000001300000000000000000000000000000000000000",
        [31000] = "800c00005a1b00006e1b0000ee1b000000000000000000000c00000003000000060000000000000000000000",
        [31010] = "00000000d01b0000000000000000000000000000000000000400000000000000000000000000000000000000",
        [31020] = "00000000da1b0000000000000000000000000000000000000300000000000000000000000000000000000000",
        [31200] = "800c00005a1b00006e1b0000ee1b000000000000000000000c00000003000000060000000000000000000000",
        [31240] = "000000008a1b0000000000000000000000000000000000001300000000000000000000000000000000000000",
        [40100] = "7c1500005b1b00006f1b00000000000000000000000000000a00000006000000000000000000000000000000",
        [40110] = "00000000d11b0000000000000000000000000000000000000300000000000000000000000000000000000000",
        [40120] = "00000000da1b0000000000000000000000000000000000000500000000000000000000000000000000000000",
        [40170] = "00000000e41b0000000000000000000000000000000000000300000000000000000000000000000000000000",
        [42000] = "7c1500005b1b0000651b00006f1b000000000000000000000e00000003000000030000000000000000000000",
        [42010] = "00000000d11b0000000000000000000000000000000000000300000000000000000000000000000000000000",
        [42020] = "00000000da1b0000000000000000000000000000000000000500000000000000000000000000000000000000",
        [50000] = "ec2c00005c1b0000701b0000c61b000000000000000000000f0000000f000000020000000000000000000000",
        [50010] = "00000000d11b0000000000000000000000000000000000000600000000000000000000000000000000000000",
        [50020] = "00000000db1b0000000000000000000000000000000000000600000000000000000000000000000000000000",
        [50070] = "00000000e41b0000000000000000000000000000000000000300000000000000000000000000000000000000",
        [50200] = "ec2c00005c1b0000701b0000c61b000000000000000000000f0000000f000000020000000000000000000000",
        [50240] = "000000008a1b0000000000000000000000000000000000002000000000000000000000000000000000000000",
        [52000] = "ec2c00005c1b0000661b0000701b0000c61b0000000000000d00000004000000050000000100000000000000",
        [52010] = "00000000d11b0000000000000000000000000000000000000600000000000000000000000000000000000000",
        [52020] = "00000000db1b0000000000000000000000000000000000000600000000000000000000000000000000000000",
        [52070] = "00000000e41b0000000000000000000000000000000000000300000000000000000000000000000000000000",
        [52200] = "ec2c00005c1b0000661b0000701b0000c61b0000000000000d00000004000000050000000100000000000000",
        [52240] = "000000008a1b0000000000000000000000000000000000002000000000000000000000000000000000000000",
        [53000] = "ec2c00005c1b0000701b0000bc1b0000c61b0000000000000d00000005000000030000000100000000000000",
        [53010] = "00000000d11b0000000000000000000000000000000000000600000000000000000000000000000000000000",
        [53020] = "00000000db1b0000000000000000000000000000000000000600000000000000000000000000000000000000",
        [53070] = "00000000e41b0000000000000000000000000000000000000300000000000000000000000000000000000000",
        [53200] = "ec2c00005c1b0000701b0000bc1b0000c61b0000000000000d00000005000000030000000100000000000000",
        [53240] = "000000008a1b0000000000000000000000000000000000002000000000000000000000000000000000000000",
        [60100] = "0a000000581b0000000000000000000000000000000000000100000000000000000000000000000000000000",
        [60110] = "0a000000581b0000000000000000000000000000000000000100000000000000000000000000000000000000",
        [60120] = "0a000000581b0000000000000000000000000000000000000100000000000000000000000000000000000000",
        [60170] = "0a000000581b0000000000000000000000000000000000000100000000000000000000000000000000000000",
        [62100] = "0a000000581b0000000000000000000000000000000000000100000000000000000000000000000000000000",
        [62110] = "0a000000581b0000000000000000000000000000000000000100000000000000000000000000000000000000",
        [62120] = "0a000000581b0000000000000000000000000000000000000100000000000000000000000000000000000000",
        [62170] = "0a000000581b0000000000000000000000000000000000000100000000000000000000000000000000000000",
        [63100] = "0a000000581b0000000000000000000000000000000000000100000000000000000000000000000000000000",
        [63110] = "0a000000581b0000000000000000000000000000000000000100000000000000000000000000000000000000",
        [63120] = "0a000000581b0000000000000000000000000000000000000100000000000000000000000000000000000000",
        [63170] = "0a000000581b0000000000000000000000000000000000000100000000000000000000000000000000000000",
        [70100] = "0a000000581b0000000000000000000000000000000000000100000000000000000000000000000000000000",
        [70110] = "0a000000581b0000000000000000000000000000000000000100000000000000000000000000000000000000",
        [70120] = "0a000000581b0000000000000000000000000000000000000100000000000000000000000000000000000000",
        [70170] = "0a000000581b0000000000000000000000000000000000000100000000000000000000000000000000000000",
        [70200] = "0a000000581b0000000000000000000000000000000000000100000000000000000000000000000000000000",
        [70240] = "0a000000581b0000000000000000000000000000000000000100000000000000000000000000000000000000",
        [70300] = "0a000000581b0000000000000000000000000000000000000100000000000000000000000000000000000000",
        [70310] = "0a000000581b0000000000000000000000000000000000000100000000000000000000000000000000000000",
        [70320] = "0a000000581b0000000000000000000000000000000000000100000000000000000000000000000000000000",
        [70370] = "0a000000581b0000000000000000000000000000000000000100000000000000000000000000000000000000",
        [70380] = "0a000000581b0000000000000000000000000000000000000100000000000000000000000000000000000000",
        [72100] = "0a000000581b0000000000000000000000000000000000000100000000000000000000000000000000000000",
        [72110] = "0a000000581b0000000000000000000000000000000000000100000000000000000000000000000000000000",
        [72120] = "0a000000581b0000000000000000000000000000000000000100000000000000000000000000000000000000",
        [72170] = "0a000000581b0000000000000000000000000000000000000100000000000000000000000000000000000000",
        [72200] = "0a000000581b0000000000000000000000000000000000000100000000000000000000000000000000000000",
        [72240] = "0a000000581b0000000000000000000000000000000000000100000000000000000000000000000000000000",
        [72300] = "0a000000581b0000000000000000000000000000000000000100000000000000000000000000000000000000",
        [72310] = "0a000000581b0000000000000000000000000000000000000100000000000000000000000000000000000000",
        [72320] = "0a000000581b0000000000000000000000000000000000000100000000000000000000000000000000000000",
        [72370] = "0a000000581b0000000000000000000000000000000000000100000000000000000000000000000000000000",
        [72380] = "0a000000581b0000000000000000000000000000000000000100000000000000000000000000000000000000",
        [73100] = "0a000000581b0000000000000000000000000000000000000100000000000000000000000000000000000000",
        [73110] = "0a000000581b0000000000000000000000000000000000000100000000000000000000000000000000000000",
        [73120] = "0a000000581b0000000000000000000000000000000000000100000000000000000000000000000000000000",
        [73170] = "0a000000581b0000000000000000000000000000000000000100000000000000000000000000000000000000",
        [73200] = "0a000000581b0000000000000000000000000000000000000100000000000000000000000000000000000000",
        [73240] = "0a000000581b0000000000000000000000000000000000000100000000000000000000000000000000000000",
        [73300] = "0a000000581b0000000000000000000000000000000000000100000000000000000000000000000000000000",
        [73310] = "0a000000581b0000000000000000000000000000000000000100000000000000000000000000000000000000",
        [73320] = "0a000000581b0000000000000000000000000000000000000100000000000000000000000000000000000000",
        [73370] = "0a000000581b0000000000000000000000000000000000000100000000000000000000000000000000000000",
        [73380] = "0a000000581b0000000000000000000000000000000000000100000000000000000000000000000000000000",
    };

    private static byte[]? Original(uint id) => OriginalRows.TryGetValue(id, out var hex) ? Convert.FromHexString(hex) : null;

    private static List<ParamTables.Row>? RitualRows(GameConnection game, out string? error)
    {
        error = null;
        if (!game.IsAttached) { error = "game not attached"; return null; }
        var tables = new ParamTables(game.Memory!, game.ImageBase);
        var t = tables.FindSlot(RitualParamSlot);
        var rows = t is null ? null : tables.Rows(t.Value);
        if (rows is null || rows.Count < 2) { error = "ritual cost table not found (load a save first?)"; return null; }
        if (rows[1].Data - rows[0].Data != RitualRowSize) { error = "ritual cost table layout not recognised"; return null; }
        return rows;
    }

    /// <summary>Makes every ritual cheap (1 Blood Echo + 1 of its first material). Null on success, else why not.</summary>
    public string? EnableFreeRituals(GameConnection game)
    {
        var rows = RitualRows(game, out var error);
        if (rows is null) return error;
        var m = game.Memory!;
        var done = 0;
        foreach (var r in rows)
        {
            if (_freed.Any(f => f.At == r.Data)) { done++; continue; }
            var buf = new byte[RitualRowSize];
            if (!m.Read(r.Data, buf)) continue;
            var original = Original(r.Id) ?? buf;
            if (original.All(b => b == 0)) continue;
            var cheap = Cheap(original);
            // Already cheap (left so by an earlier run of the tool): count it as done.
            if (cheap.AsSpan().SequenceEqual(buf) || m.Write(r.Data, cheap)) { _freed.Add((r.Data, original)); done++; }
        }
        return done > 0 ? null : "could not write the ritual cost table";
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

    /// <summary>Puts the real costs back: every row the tool made cheap, including rows left cheap by an earlier run.</summary>
    public bool DisableFreeRituals(GameConnection game)
    {
        _freed.Clear();
        var rows = RitualRows(game, out _);
        if (rows is null) return false;
        var m = game.Memory!;
        var now = new byte[RitualRowSize];
        foreach (var r in rows)
            if (Original(r.Id) is { } original && m.Read(r.Data, now) && !now.AsSpan().SequenceEqual(original)
                && now.AsSpan().SequenceEqual(Cheap(original)))
                m.Write(r.Data, original);
        return true;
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
                // Boss door already opened (test, from one capture on layer 1: 89, 197, 202, 1447 turned on when the
                // door opened after "Locked by a device"; assumed to step by layer like the lever flags).
                foreach (var b in new uint[] { 88, 196, 201, 1446 }) game.WriteEventFlag(bank + b + layer, true);
            }
        // The lever/door "device" flags of the loaded dungeon: without them the door says "Locked by a device" once
        // before opening. They are only known from the dungeon's event data (see FindDeviceFlags), found by a memory
        // scan in the background the first time; until it ends only the flags above are set.
        if (KnownDeviceFlags(game, altar) is { } devices)
            foreach (var f in devices)
            {
                if (game.WriteEventFlag(f, true)) n++;
                game.WriteEventFlag(14000000 + (uint)altar * 100000 + f % 100000, true);
            }
        return n;
    }

    private static readonly object DeviceLock = new();
    private static readonly Dictionary<string, List<uint>> DeviceCache = [];
    private static readonly Dictionary<string, int> DeviceTries = [];
    private static ulong _lastDeviceRegion;
    /// <summary>The running background scan, if any (Open boss gates waits for it).</summary>
    public static Task<List<uint>?>? DeviceScan { get; private set; }

    /// <summary>
    /// The device flags (lever + boss door) of the loaded dungeon if already found, else null; starts the background
    /// scan when needed. Romain's device-links.txt (0.2.336): the dungeon's generated event data holds, per boss block
    /// door D, the init args "12900229 D leverFlag doorFlag layer" (e.g. 12900229 2901027 12900529 12900528 1).
    /// </summary>
    public static List<uint>? KnownDeviceFlags(GameConnection game, int altar)
    {
        var doors = BossDoorEntities(game);
        if (doors.Count == 0) return null;
        var key = altar + ":" + string.Join(",", doors.OrderBy(x => x));
        lock (DeviceLock)
        {
            if (DeviceCache.TryGetValue(key, out var known)) return known;
            if (DeviceScan is { IsCompleted: false }) return null;
            DeviceTries.TryGetValue(key, out var tries);
            if (tries >= 3) return null;
            DeviceTries[key] = tries + 1;
            DeviceScan = Task.Run(() =>
            {
                var found = FindDeviceFlags(game, doors);
                if (found is { Count: > 0 }) lock (DeviceLock) DeviceCache[key] = found;
                return found;
            });
            return null;
        }
    }

    /// <summary>Entity ids of the loaded dungeon's boss block doors (o29111x, e.g. o291110 Pthumeru / o291112 Loran, with ObjAct 2900100).</summary>
    public static HashSet<int> BossDoorEntities(GameConnection game)
    {
        var set = new HashSet<int>();
        var m = game.Memory;
        if (m is null || !m.TryRead(game.Abs(WorldObjActMan), out ulong man) || man == 0) return set;
        if (!m.TryRead(man + 0x20, out int areas) || !m.TryRead(man + 0x28, out ulong areaArr) || areaArr == 0 || areas is < 0 or > 64) return set;
        for (var a = 0; a < areas; a++)
        {
            var area = areaArr + (ulong)a * 0xD8;
            if (!m.TryRead(area + 0x90, out ulong recs) || !m.TryRead(area + 0x98, out int count) || recs == 0 || count is <= 0 or > 4096) continue;
            for (var i = 0; i < count; i++)
            {
                var r = recs + (ulong)i * 0x140;
                if (!m.TryRead(r + 0x80, out int prm) || prm != BossDoorOpenObjAct) continue;
                if (!m.TryRead(r + 0x58, out int h) || !(ObjectName(game, h)?.StartsWith("o29111") ?? false)) continue;
                if (PartOf(game, h) is { } part && m.TryRead(part + 0x10C, out int ent) && ent is >= 2900000 and < 3000000) set.Add(ent);
            }
        }
        return set;
    }

    /// <summary>Scans the game's writable memory for "12900229 door leverFlag doorFlag" (the boss door events' init args)
    /// for the given doors. Returns the lever and door flags found, or null if none.</summary>
    private static List<uint>? FindDeviceFlags(GameConnection game, HashSet<int> doors)
    {
        var m = game.Memory;
        if (m is null) return null;
        var img = game.ImageBase;
        var last = _lastDeviceRegion;
        var regions = m.EnumerateRegions().Where(r => (r.Protect & 0xCC) != 0 && r.Size <= 0x4000_0000)
            .OrderBy(r => last != 0 && last >= r.Start && last < r.Start + r.Size ? 0 : r.Start >= img ? 1 : 2).ThenBy(r => r.Start).ToList();
        var flags = new List<uint>();
        var seen = new HashSet<int>();
        ulong scanned = 0;
        var buf = new byte[0x100000];
        foreach (var r in regions)
        {
            if (scanned > 24UL << 30 || seen.Count == doors.Count) break;
            for (ulong off = 0; off < r.Size; off += (ulong)buf.Length - 16)
            {
                var len = (int)Math.Min((ulong)buf.Length, r.Size - off);
                var chunk = len == buf.Length ? buf : new byte[len];
                if (!m.Read(r.Start + off, chunk)) continue;
                scanned += (ulong)len;
                for (var i = 0; i + 16 <= len; i += 4)
                {
                    if (BitConverter.ToInt32(chunk, i) != 12900229) continue;
                    var door = BitConverter.ToInt32(chunk, i + 4);
                    if (!doors.Contains(door)) continue;
                    var lever = BitConverter.ToUInt32(chunk, i + 8);
                    var doorFlag = BitConverter.ToUInt32(chunk, i + 12);
                    if (lever / 100000 != 129 || doorFlag / 100000 != 129) continue;
                    if (seen.Add(door)) { flags.Add(lever); flags.Add(doorFlag); _lastDeviceRegion = r.Start + off; }
                }
                if (seen.Count == doors.Count || len < buf.Length) break;
            }
        }
        return flags.Count > 0 ? flags : null;
    }

    // WorldObjActMan (debug menu [GAME] > [WorldObjActMan]): [img 0x553B0F0] -> areas array +0x28 (count +0x20), stride 0xD8;
    // each area's ObjAct records at +0x90 (count +0x98), stride 0x140. Record: +0 WldIdx, +8 MyIdx, +0x58 map object handle,
    // +0x5C state (0 Ob, 1 Req, 2 Chr, 3 Run, 4 End), +0x80 ObjActParam id. The menu's "Force Change Tri State to Run"
    // (handler BN 0x17A5EB0) only writes 3 to +0x5C. Romain's capture (altar 2, layer 1): the boss lever is ObjActParam
    // 2902000 (o290020_000x, four per dungeon) and goes Ob -> End when pulled.
    private const ulong WorldObjActMan = 0x553B0F0;

    // Boss door ObjActs: 2900100 front / 2900101 back of o291110_000x (one door per layer); boss lever 2902000 (o290020).
    public const int BossDoorOpenObjAct = 2900100;
    public const int BossLeverObjAct = 2902000;
    private const ulong WorldObjMan = 0x553B168; // map objects: areas +0x28 (count +0x20) stride 0x1F8; objs +0xD0 (count +0xC8) stride 0x2E0

    private static ulong? PartOf(GameConnection game, int handle)
    {
        var m = game.Memory!;
        if (handle == -1 || !m.TryRead(game.Abs(WorldObjMan), out ulong om) || om == 0) return null;
        var area = (handle >> 20) & 0xFF;
        var idx = handle & 0xFFFFF;
        if (!m.TryRead(om + 0x20, out int areasN) || area >= areasN || !m.TryRead(om + 0x28, out ulong arr) || arr == 0) return null;
        var ar = arr + (ulong)area * 0x1F8;
        if (!m.TryRead(ar + 0xC8, out int cnt) || idx >= cnt || !m.TryRead(ar + 0xD0, out ulong objs) || objs == 0) return null;
        return m.TryRead(objs + (ulong)idx * 0x2E0 + 0x28, out ulong part) && part != 0 ? part : null;
    }

    /// <summary>Entity ids of the loaded dungeon's boss levers (2902000) and their door objects (2901920 small boss doors,
    /// o291110 block doors), for the Find device links scan.</summary>
    public static HashSet<int> BossEntities(GameConnection game)
    {
        var set = new HashSet<int>();
        var m = game.Memory;
        if (m is null || !m.TryRead(game.Abs(WorldObjActMan), out ulong man) || man == 0) return set;
        if (!m.TryRead(man + 0x20, out int areas) || !m.TryRead(man + 0x28, out ulong areaArr) || areaArr == 0 || areas is < 0 or > 64) return set;
        for (var a = 0; a < areas; a++)
        {
            var area = areaArr + (ulong)a * 0xD8;
            if (!m.TryRead(area + 0x90, out ulong recs) || !m.TryRead(area + 0x98, out int count) || recs == 0 || count is <= 0 or > 4096) continue;
            for (var i = 0; i < count; i++)
            {
                var r = recs + (ulong)i * 0x140;
                if (!m.TryRead(r + 0x80, out int prm) || prm is not (BossLeverObjAct or 2901920 or 2901910 or BossDoorOpenObjAct)) continue;
                if (!m.TryRead(r + 0x58, out int h) || PartOf(game, h) is not { } part || !m.TryRead(part + 0x10C, out int ent)) continue;
                if (prm == BossDoorOpenObjAct && !(ObjectName(game, h)?.StartsWith("o29111") ?? false)) continue;
                set.Add(ent);
            }
        }
        return set;
    }

    /// <summary>For Claude: every map object of the loaded areas with an entity id 2900000-2999999 (sorted), with the ObjAct
    /// params and event ids attached to it, plus the 12900500-12900699 flags that are on. Used to learn how the dungeon
    /// generator gives levers and doors their "device" flags.</summary>
    public static string DumpDungeonObjects(GameConnection game)
    {
        var m = game.Memory;
        var sb = new System.Text.StringBuilder();
        if (m is null) return "not attached";
        var acts = new Dictionary<int, List<string>>();
        var rawHandles = new List<string>();
        var dumps = new List<string>();
        var partDumps = new List<string>();
        if (m.TryRead(game.Abs(WorldObjActMan), out ulong man) && man != 0 && m.TryRead(man + 0x20, out int areas)
            && m.TryRead(man + 0x28, out ulong areaArr) && areaArr != 0 && areas is > 0 and <= 64)
            for (var a = 0; a < areas; a++)
            {
                var area = areaArr + (ulong)a * 0xD8;
                if (!m.TryRead(area + 0x90, out ulong recs) || !m.TryRead(area + 0x98, out int count) || recs == 0 || count is <= 0 or > 4096) continue;
                for (var i = 0; i < count; i++)
                {
                    var r = recs + (ulong)i * 0x140;
                    if (!m.TryRead(r + 0x58, out int h) || !m.TryRead(r + 0x80, out int prm) || !m.TryRead(r + 0xC, out int ev)) continue;
                    m.TryRead(r + 0x5C, out int st);
                    if (!acts.TryGetValue(h & 0x0FFFFFFF, out var l)) acts[h & 0x0FFFFFFF] = l = [];
                    l.Add($"{prm}/ev{ev - 12900000}/s{st}");
                    if (rawHandles.Count < 3) rawHandles.Add(h.ToString("X"));
                    if ((prm is BossLeverObjAct or 2901920 or 2901910 || prm == BossDoorOpenObjAct) && dumps.Count < 12)
                    {
                        var raw = new byte[0x140];
                        if (m.Read(r, raw))
                        {
                            var ints = Enumerable.Range(0, 0x50).Select(k => BitConverter.ToInt32(raw, k * 4))
                                .Select((v, k) => v is > 0 and < 5000 ? $"{k * 4:X}={v}" : null).Where(x => x is not null);
                            dumps.Add($"ev{ev - 12900000} {prm}: " + string.Join(" ", ints));
                        }
                    }
                }
            }
        var rows = new List<(int Ent, string Line)>();
        if (m.TryRead(game.Abs(WorldObjMan), out ulong om) && om != 0 && m.TryRead(om + 0x20, out int oareas)
            && m.TryRead(om + 0x28, out ulong arr) && arr != 0 && oareas is > 0 and <= 256)
            for (var a = 0; a < oareas; a++)
            {
                var ar = arr + (ulong)a * 0x1F8;
                if (!m.TryRead(ar + 0xC8, out int cnt) || !m.TryRead(ar + 0xD0, out ulong objs) || objs == 0 || cnt is <= 0 or > 20000) continue;
                for (var i = 0; i < cnt; i++)
                {
                    var h = (a << 20) | i;
                    var obj = objs + (ulong)i * 0x2E0;
                    if (!m.TryRead(obj + 0x28, out ulong part) || part == 0 || !m.TryRead(part + 0x10C, out int ent)) continue;
                    if (ent is < 2900000 or > 2999999) continue;
                    var name = ObjectName(game, h) ?? "?";
                    var act = acts.TryGetValue(h, out var l) ? " " + string.Join(" ", l) : "";
                    if (l is not null && l.Any(x => x.StartsWith("2902000") || x.StartsWith("29019") || x.StartsWith("2900100")) && partDumps.Count < 12)
                    {
                        var raw = new byte[0x200];
                        if (m.Read(part, raw))
                        {
                            var ints = Enumerable.Range(0, 0x80).Select(k => BitConverter.ToInt32(raw, k * 4))
                                .Select((v, k) => v is > 0 and < 5000 ? $"{k * 4:X}={v}" : null).Where(x => x is not null);
                            partDumps.Add($"{ent} {name}: " + string.Join(" ", ints));
                        }
                    }
                    rows.Add((ent, $"{ent} {name}{act}"));
                }
            }
        sb.AppendLine($"Dungeon objects ({rows.Count}), altar index {CurrentDungeonIndex(game)?.ToString() ?? "?"}:");
        foreach (var row in rows.OrderBy(r => r.Ent)) sb.AppendLine(row.Line);
        foreach (var d in dumps) sb.AppendLine("rec " + d);
        foreach (var d in partDumps) sb.AppendLine("part " + d);
        sb.AppendLine("ObjAct handles (sample): " + string.Join(",", rawHandles) + $"; matched objects: {rows.Count(r => r.Line.Contains('/'))}");
        var altar = CurrentDungeonIndex(game);
        foreach (var bank in new uint[] { 12900000, altar is { } al ? 14000000 + (uint)al * 100000 : 0 })
        {
            if (bank == 0) continue;
            var on = new List<uint>();
            int unread = 0;
            for (uint f = bank + 1; f < bank + 2000; f++)
            {
                var v = game.ReadEventFlag(f);
                if (v == true) on.Add(f - bank); else if (v is null) unread++;
            }
            sb.AppendLine($"Flags {bank}+ on (1..1999): " + string.Join(",", on) + (unread > 0 ? $" ({unread} unreadable)" : ""));
        }
        return sb.ToString();
    }

    /// <summary>Name of a map object (e.g. "o291110_0000") from an ObjAct record's handle (area index in bits 20+, object
    /// index in the low 20 bits), read the way the debug menu's ObjAct list does (BN 0x17A6AC4).</summary>
    private static string? ObjectName(GameConnection game, int handle)
    {
        var m = game.Memory!;
        if (handle == -1 || !m.TryRead(game.Abs(WorldObjMan), out ulong om) || om == 0) return null;
        var area = (handle >> 20) & 0xFF;
        var idx = handle & 0xFFFFF;
        if (!m.TryRead(om + 0x20, out int areas) || area >= areas || !m.TryRead(om + 0x28, out ulong arr) || arr == 0) return null;
        var ar = arr + (ulong)area * 0x1F8;
        if (!m.TryRead(ar + 0xC8, out int cnt) || idx >= cnt || !m.TryRead(ar + 0xD0, out ulong objs) || objs == 0) return null;
        var obj = objs + (ulong)idx * 0x2E0;
        if (!m.TryRead(obj + 0x20, out ulong res) || !m.TryRead(obj + 0x28, out ulong nameBox) || res == 0 || nameBox == 0) return null;
        if (!m.TryRead(res + 0x88, out ulong ver) || ver == 0 || !m.TryRead(ver, out uint kind)) return null;
        if (!m.TryRead(nameBox + (kind >= 3 ? 8UL : 0UL), out ulong str) || str == 0) return null;
        Span<byte> buf = stackalloc byte[64];
        if (!m.Read(str, buf)) return null;
        var text = System.Text.Encoding.Unicode.GetString(buf);
        var end = text.IndexOf('\0');
        return end >= 0 ? text[..end] : text;
    }

    public static bool SetCurrentDungeonIndex(GameConnection game, int index)
    {
        var ok = true;
        for (var i = 0; i < DungeonIndexCount; i++)
            ok &= game.WriteEventFlag(DungeonIndexFlag + (uint)i, i == index);
        return ok;
    }
}
