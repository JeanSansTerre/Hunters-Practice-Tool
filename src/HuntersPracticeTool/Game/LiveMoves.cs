using HuntersPracticeTool.Memory;

namespace HuntersPracticeTool.Game;

/// <summary>
/// Live move tweaks: patches the player's action script (c0000.hks, Havok Script bytecode) where the game keeps it
/// in memory, so they switch on and off at once, like No death, with no file change and no restart.
///
/// Act_Move in the 1.09 script asks env("アクションリクエスト", X) for each move:
///  - Arm_Rolling (17) while sprinting = jump. Jump on L3 asks for Arm_L3 (13) there instead and drops the sprint
///    condition (LanternEngine's patch, engine/start/assets.cpp PrepareJumpKey, GPL-3.0).
///  - Arm_Rolling (17) = roll / dash, Arm_Backstep (16) = backstep. No roll asks for Arm_DushRolling (18) instead,
///    which the script never uses, so B only runs (and jumps while sprinting, unless Jump on L3 is on).
/// The id is built as LOADK 10 + ADD k, so each patch is two instructions in place of GETGLOBAL_MEM + its DATA word.
/// </summary>
public sealed class LiveMoves
{
    // Instructions from word 703 of Act_Move; null = not checked (global loads and their DATA words, and the
    // L3 jump sites, which may hold LanternEngine's patch already). Unique in the 1.09 script.
    private static readonly uint?[] Anchor =
    [
        null, null, 0x32000301, null, null, 0x04060200, null, null, 0x08000100, 0x39001400, null, null, 0x32002701,
        0x32005002, 0x04060200, null, null, 0x08000100, null, null, null, 0x32000B01, 0x04040100, null, null,
        0x32005101, 0x04040100, null, null, 0x12040000, 0x39032D00, null, null, 0x32000301, null, null, 0x04060200,
        null,
    ];

    // Words 1012..1024 (backstep check), 309 words after the anchor.
    private static readonly uint?[] BackstepCheck =
        [0x04060100, null, null, 0x12040000, 0x39021200, null, null, 0x32000301, null, null, 0x04060200, null, null];

    private const int BackstepCheckAt = (1012 - 703) * 4;
    private const int L3At = (706 - 703) * 4, L3SprintJumpAt = (721 - 703) * 4;
    private const int RollAt = (737 - 703) * 4, BackstepAt = (1020 - 703) * 4;

    private const uint LoadK10 = 0x32001A02;   // LOADK r2, 10
    private const uint Add3 = 0x50052602;      // ADD r2, r2, 3   -> 13 Arm_L3
    private const uint Add8 = 0x50056602;      // ADD r2, r2, 8   -> 18 Arm_DushRolling
    private const uint JmpNone = 0x38FFFF00;   // JMP +0
    private const uint SprintJmp = 0x39000B00; // original JMP +11 (skip the jump when not sprinting)
    private static readonly (uint, uint) RollingLoad = (0xB6004D02, 0x98004E14);  // GETGLOBAL_MEM Arm_Rolling + DATA
    private static readonly (uint, uint) BackstepLoad = (0xB6006802, 0x98006914); // GETGLOBAL_MEM Arm_Backstep + DATA

    private readonly GameConnection _game;
    private readonly Dictionary<ulong, (uint, uint)> _originals = new();
    private List<ulong> _hits = new();
    private Task? _scan;
    private DateTime _nextScan = DateTime.MinValue;
    private int _misses; // searches in a row that found nothing: wait longer after each

    public LiveMoves(GameConnection game) => _game = game;

    public bool Found => _hits.Count > 0;
    public int Misses => _misses;
    public bool Searching => _scan is { IsCompleted: false };
    public string? LastScanResult { get; private set; }

    public void Reset()
    {
        _hits = new();
        _originals.Clear();
        _nextScan = DateTime.MinValue;
        _misses = 0;
        LastScanResult = null;
    }

    private uint? ReadWord(ulong addr)
    {
        if (_game.Memory is not { } m || !m.TryRead(addr, out uint v)) return null;
        return v;
    }

    private bool WritePair(ulong addr, uint a, uint b)
    {
        if (_game.Memory is not { } m) return false;
        Span<byte> buf = stackalloc byte[8];
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(buf, a);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(buf[4..], b);
        return m.Write(addr, buf);
    }

    private bool WriteWord(ulong addr, uint a)
    {
        if (_game.Memory is not { } m) return false;
        Span<byte> buf = stackalloc byte[4];
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(buf, a);
        return m.Write(addr, buf);
    }

    private bool Matches(ulong addr, uint?[] words)
    {
        for (var i = 0; i < words.Length; i++)
        {
            if (words[i] is not { } w) continue;
            if ((ReadWord(addr + (ulong)(i * 4)) & 0xFFFFFF) != (w & 0xFFFFFF)) return false;
        }
        return true;
    }

    // One read per copy: this runs on every tick while a box is ticked.
    private bool StillThere()
    {
        if (_game.Memory is not { } m) return false;
        var code = new byte[BackstepCheckAt + BackstepCheck.Length * 4];
        return _hits.Count > 0 && _hits.All(h => m.Read(h, code) && Matches(code, 0, Anchor) && Matches(code, BackstepCheckAt, BackstepCheck));
    }

    private static bool Matches(byte[] code, int at, uint?[] words)
    {
        for (var i = 0; i < words.Length; i++)
            if (words[i] is { } w && (BitConverter.ToUInt32(code, at + i * 4) & 0xFFFFFF) != (w & 0xFFFFFF)) return false;
        return true;
    }

    private static string PatternText(uint?[] words) => string.Join(" ", words.Select(w =>
    {
        if (w is not { } v) return "?? ?? ?? ??";
        // Low 3 bytes only (operands): the top byte is mostly the opcode, which the VM may specialise at run time.
        var b = BitConverter.GetBytes(v).Select(x => x.ToString("X2")).ToArray();
        if (v >> 25 != 25) b[3] = "??"; // LOADK stays LOADK; it also gives the search a longer fixed run
        return string.Join(" ", b);
    }));

    /// <summary>Call often (UI tick). Finds the script when needed, in the background. True when it is ready.</summary>
    public bool EnsureFound()
    {
        if (!_game.IsAttached) return false;
        if (Searching) return false;
        if (_hits.Count > 0)
        {
            if (StillThere()) return true;
            _hits = new();
            _originals.Clear();
        }
        if (DateTime.UtcNow < _nextScan || _game.IsLoading()) return false;
        var memory = _game.Memory!;
        _scan = Task.Run(() =>
        {
            var thread = Thread.CurrentThread;
            try
            {
                thread.Priority = ThreadPriority.BelowNormal; // the game comes first
                // Every readable region except code: the port may keep game memory read-only (to track writes),
                // and WriteProcessMemory can still write there.
                var regions = memory.EnumerateRegions().Where(r => !r.IsExecutable).ToList();
                var mb = regions.Sum(r => (double)r.Size) / (1024 * 1024);
                var sw = System.Diagnostics.Stopwatch.StartNew();
                // The game keeps the loaded script in its own (little-endian) order; a copy in file order (big-endian)
                // is only the file's bytes and is not what runs, so it isn't looked for.
                var hits = AobScanner.Scan(memory, new AobPattern(PatternText(Anchor)), regions, 64);
                var good = hits.Where(h => Matches(h + BackstepCheckAt, BackstepCheck)).ToList();
                _misses = good.Count > 0 ? 0 : _misses + 1;
                _hits = good;
                Diagnostics = $"{good.Count} loaded cop{(good.Count == 1 ? "y" : "ies")}"
                              + (good.Count > 0 ? " at " + string.Join(", ", good.Take(4).Select(h => "0x" + h.ToString("X"))) : "")
                              + $", {hits.Count - good.Count} partial"
                              + $"; {regions.Count} regions, {mb:N0} MB, {sw.Elapsed.TotalSeconds:0.0} s";
                LastScanResult = good.Count > 0 ? null : "action script not found in memory (" + Diagnostics + ")";
            }
            catch (Exception ex) { LastScanResult = "search failed: " + ex.Message; Diagnostics = LastScanResult; _misses++; }
            finally
            {
                thread.Priority = ThreadPriority.Normal; // a pool thread: give it back as it was
                _nextScan = DateTime.UtcNow.AddSeconds(Math.Min(10 << Math.Min(_misses, 3), 60)); // 10 s, then 20, 40, 60
            }
        });
        return false;
    }

    /// <summary>What the last search found, for test reports.</summary>
    public string Diagnostics { get; private set; } = "";

    public bool? L3Jump => _hits.Count == 0 ? null : ReadWord(_hits[0] + L3At) == LoadK10;
    public bool? NoEvade => _hits.Count == 0 ? null : ReadWord(_hits[0] + RollAt) == LoadK10;

    private (uint, uint) Pair(ulong addr) => (ReadWord(addr) ?? 0, ReadWord(addr + 4) ?? 0);

    /// <summary>Patches one GETGLOBAL_MEM + DATA site, keeping what was there to put it back.</summary>
    private bool SetSite(ulong addr, bool on, uint add, (uint, uint) restore)
    {
        var cur = Pair(addr);
        var isOn = cur.Item1 == LoadK10;
        if (on == isOn) return true;
        if (on)
        {
            _originals[addr] = cur;
            return WritePair(addr, LoadK10, add) && Pair(addr) == (LoadK10, add);
        }
        var orig = _originals.TryGetValue(addr, out var o) ? o : restore;
        return WritePair(addr, orig.Item1, orig.Item2) && Pair(addr) == orig;
    }

    public bool SetL3Jump(bool on)
    {
        if (_hits.Count == 0) return false;
        var ok = true;
        foreach (var h in _hits)
        {
            // Put Arm_Rolling's load back the way the game has it at the roll check, when that one is untouched.
            var restore = ReadWord(h + RollAt) == LoadK10 ? RollingLoad : Pair(h + RollAt);
            ok &= SetSite(h + L3At, on, Add3, restore);
            ok &= WriteWord(h + L3SprintJumpAt, on ? JmpNone : SprintJmp);
        }
        return ok;
    }

    public bool SetNoEvade(bool on)
    {
        if (_hits.Count == 0) return false;
        var ok = true;
        foreach (var h in _hits)
        {
            var restore = ReadWord(h + L3At) == LoadK10 ? RollingLoad : Pair(h + L3At);
            ok &= SetSite(h + RollAt, on, Add8, restore);
            ok &= SetSite(h + BackstepAt, on, Add8, BackstepLoad);
        }
        return ok;
    }
}
