namespace HuntersPracticeTool.Game;

/// <summary>Item categories as the game's inventory code takes them (high bits of the item id).</summary>
public enum ItemCategory : uint
{
    Weapon = 0x00000000,
    Armor = 0x10000000,
    Rune = 0x20000000,
    Consumable = 0x40000000,
}

/// <summary>
/// Gives items with the game's own "add to inventory" function (image 0x14CDFD0: EquipGameData, category, id, count,
/// 1, 1, 0; the same call LanternEngine's cheats and bbhost's boss rush make). The function must run on the game's
/// main thread, so the tool redirects one call the game makes once per frame (image 0x2018E22, the frame pacer
/// update) to a small stub in its own memory: the stub calls the pacer as before, then, when the tool has left a
/// request, calls the add function once. Game files are never touched; the redirect is undone when the tool closes.
/// </summary>
public sealed class ItemSpawner
{
    private const ulong CallSite = 0x2018E22;      // E8 rel32 -> pacer update
    private const ulong PacerUpdate = 0x2034770;
    private const ulong AddItemFn = 0x14CDFD0;
    private const int Flag = 0x100, Equip = 0x108, Category = 0x110, Id = 0x114, Count = 0x118,
        Orig = 0x120, AddFn = 0x128, Result = 0x130, Frames = 0x138,
        WarpFlag = 0x140, WarpRes = 0x148, WarpFn = 0x168, WarpBlock = 0x180, WarpPos = 0x190, WarpRot = 0x1A0, CaveSize = 0x1000;
    // bbhost's player warp (src/engine/world_chr.cpp): PreparePlayerWarp(WorldRes*, const int* block, const vec4* pos,
    // const vec4* rot), WorldRes = [image+0x553B148]. Moves the player inside a map the way the game's own warps do.
    private const ulong PreparePlayerWarpFn = 0x154B110;
    private const ulong WorldResPtr = 0x553B148;
    // LanternEngine reserves the address space around the game, so memory within 2 GB of its code may not be free
    // (Romain: "couldn't get memory near the game's code"). Then the call goes through a 14-byte jump placed in the
    // zero padding after the end of the game's code segment (code ends at image 0x50D96DC, its page at 0x50DA000).
    private const ulong Trampoline = 0x50D9F00;

    // push rdi; call [orig]; pop rdi; inc [frames];
    // if [flag]: add item (SysV args, 7th on the stack); flag = 0;
    // if [warpFlag]: PreparePlayerWarp(WorldRes, &block, &pos, &rot); warpFlag = 0; ret   (source: /tmp/stub/stub.asm, nasm)
    private static readonly byte[] Stub =
    [
        0x57, 0xFF, 0x15, 0x19, 0x01, 0x00, 0x00, 0x5F, 0x48, 0xFF, 0x05, 0x29, 0x01, 0x00, 0x00, 0x48, 0x83, 0x3D,
        0xE9, 0x00, 0x00, 0x00, 0x00, 0x74, 0x4F, 0x53, 0x48, 0x83, 0xEC, 0x10, 0x48, 0xC7, 0x04, 0x24, 0x00, 0x00,
        0x00, 0x00, 0x48, 0x8B, 0x3D, 0xDB, 0x00, 0x00, 0x00, 0x8B, 0x35, 0xDD, 0x00, 0x00, 0x00, 0x8B, 0x15, 0xDB,
        0x00, 0x00, 0x00, 0x8B, 0x0D, 0xD9, 0x00, 0x00, 0x00, 0x41, 0xB8, 0x01, 0x00, 0x00, 0x00, 0x41, 0xB9, 0x01,
        0x00, 0x00, 0x00, 0xFF, 0x15, 0xD7, 0x00, 0x00, 0x00, 0x48, 0x89, 0x05, 0xD8, 0x00, 0x00, 0x00, 0x48, 0x83,
        0xC4, 0x10, 0x5B, 0x48, 0xC7, 0x05, 0x98, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x48, 0x83, 0x3D, 0xD0,
        0x00, 0x00, 0x00, 0x00, 0x74, 0x35, 0x48, 0x83, 0xEC, 0x08, 0x48, 0x8B, 0x3D, 0xCB, 0x00, 0x00, 0x00, 0x48,
        0x8D, 0x35, 0xFC, 0x00, 0x00, 0x00, 0x48, 0x8D, 0x15, 0x05, 0x01, 0x00, 0x00, 0x48, 0x8D, 0x0D, 0x0E, 0x01,
        0x00, 0x00, 0xFF, 0x15, 0xD0, 0x00, 0x00, 0x00, 0x48, 0x83, 0xC4, 0x08, 0x48, 0xC7, 0x05, 0x99, 0x00, 0x00,
        0x00, 0x00, 0x00, 0x00, 0x00, 0xC3,
    ];

    // The first helper (0.1.90 to 0.1.123), items only: recognised so a running game can move to the new one.
    private static readonly byte[] LegacyStub =
    [
        0x57, 0xFF, 0x15, 0x19, 0x01, 0x00, 0x00, 0x5F, 0x48, 0xFF, 0x05, 0x29, 0x01, 0x00, 0x00, 0x48, 0x83, 0x3D,
        0xE9, 0x00, 0x00, 0x00, 0x00, 0x74, 0x4F, 0x53, 0x48, 0x83, 0xEC, 0x10, 0x48, 0xC7, 0x04, 0x24, 0x00, 0x00,
        0x00, 0x00, 0x48, 0x8B, 0x3D, 0xDB, 0x00, 0x00, 0x00, 0x8B, 0x35, 0xDD, 0x00, 0x00, 0x00, 0x8B, 0x15, 0xDB,
        0x00, 0x00, 0x00, 0x8B, 0x0D, 0xD9, 0x00, 0x00, 0x00, 0x41, 0xB8, 0x01, 0x00, 0x00, 0x00, 0x41, 0xB9, 0x01,
        0x00, 0x00, 0x00, 0xFF, 0x15, 0xD7, 0x00, 0x00, 0x00, 0x48, 0x89, 0x05, 0xD8, 0x00, 0x00, 0x00, 0x48, 0x83,
        0xC4, 0x10, 0x5B, 0x48, 0xC7, 0x05, 0x98, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x5C, 0x78, 0x43, 0x33,
    ];

    private readonly GameConnection _game;
    private ulong _cave;

    public ItemSpawner(GameConnection game) => _game = game;

    public string Status { get; private set; } = "Not set up yet (it is set up the first time you give an item).";

    public void Reset() => _cave = 0;

    private bool Install()
    {
        var m = _game.Memory;
        if (m is null || !_game.IsAttached) { Status = "Waiting for the game."; return false; }
        var site = _game.Abs(CallSite);
        var bytes = new byte[5];
        if (!m.Read(site, bytes) || bytes[0] != 0xE8) { Status = "The game's code isn't what the tool expects here (other version or port?)."; return false; }
        var target = site + 5 + (ulong)(long)BitConverter.ToInt32(bytes, 1);
        var pacer = _game.Abs(PacerUpdate);
        var current = new byte[Stub.Length];
        var readable = m.Read(target, current);
        bool legacy = readable && current.AsSpan(0, LegacyStub.Length).SequenceEqual(LegacyStub);
        if (target == pacer || legacy)
        {
            var cave = m.AllocExecutableNear(site, CaveSize);
            var jump = 0UL;
            if (cave == 0)
            {
                cave = m.AllocExecutable(CaveSize);
                if (cave == 0) { Status = "Couldn't get memory in the game for the helper."; return false; }
                jump = _game.Abs(Trampoline);
                var pad = new byte[14];
                if (!m.Read(jump, pad)) { Status = "The game's code padding can't be read (other version or port?)."; return false; }
                if (pad.Any(b => b != 0) && !IsOurJump(pad)) { Status = "The game's code padding isn't empty (other version or port?)."; return false; }
            }
            if (!m.Write(cave, Stub) || !m.TryWrite(cave + Orig, pacer) || !m.TryWrite(cave + AddFn, _game.Abs(AddItemFn))
                || !m.TryWrite(cave + Flag, 0UL) || !m.TryWrite(cave + WarpFlag, 0UL) || !m.TryWrite(cave + WarpFn, _game.Abs(PreparePlayerWarpFn)))
            { Status = "Couldn't write the helper."; return false; }
            m.FlushCode(cave, Stub.Length);
            var dest = cave;
            if (jump != 0)
            {
                // jmp [rip+0]; dq cave
                var code = new byte[14];
                code[0] = 0xFF; code[1] = 0x25;
                BitConverter.TryWriteBytes(code.AsSpan(6), cave);
                if (!m.Write(jump, code)) { Status = "Couldn't write the jump to the helper."; return false; }
                m.FlushCode(jump, code.Length);
                dest = jump;
            }
            var rel = (long)dest - (long)(site + 5);
            if (rel is < int.MinValue or > int.MaxValue) { Status = "Helper memory too far from the game's code."; return false; }
            if (!m.TryWrite(site + 1, (int)rel)) { Status = "Couldn't redirect the frame call."; return false; }
            m.FlushCode(site, 5);
            _cave = cave;
        }
        else
        {
            // Already redirected (the tool was restarted): reuse the helper if it's ours.
            if (readable && IsOurJump(current))
            {
                target = BitConverter.ToUInt64(current, 6);
                readable = m.Read(target, current);
            }
            if (!readable || !current.AsSpan().SequenceEqual(Stub)) { Status = "Another program changed this part of the game's code; items are off."; return false; }
            _cave = target;
        }
        Status = "Ready.";
        return true;
    }

    private static bool IsOurJump(byte[] b) => b.Length >= 14 && b[0] == 0xFF && b[1] == 0x25 && b[2] == 0 && b[3] == 0 && b[4] == 0 && b[5] == 0;

    /// <summary>Puts the frame call back (the helper memory stays, unused).</summary>
    public void Uninstall()
    {
        var m = _game.Memory;
        if (_cave == 0 || m is null || !_game.IsAttached) return;
        var site = _game.Abs(CallSite);
        var rel = (long)_game.Abs(PacerUpdate) - (long)(site + 5);
        // Wait until no request is pending so the stub isn't left half-way.
        m.TryWrite(site + 1, (int)rel);
        m.FlushCode(site, 5);
        _cave = 0;
    }

    /// <summary>
    /// Asks the game to move the player to a spot in the current map, on its own thread, with the function bbhost's
    /// boss rush uses for its fog gate warps. Returns false when the helper can't be set up or a move is still pending.
    /// </summary>
    public bool RequestWarp(uint block, float x, float y, float z, float yaw)
    {
        if (_cave == 0 && !Install()) return false;
        var m = _game.Memory!;
        if (!m.TryRead(_cave + WarpFlag, out ulong busy)) { _cave = 0; return false; }
        if (busy != 0) return false;
        var res = m.ResolvePointerChain(_game.Abs(WorldResPtr));
        if (res == 0) return false;
        var data = new byte[0x30];
        BitConverter.TryWriteBytes(data.AsSpan(0x00), block);
        BitConverter.TryWriteBytes(data.AsSpan(0x10), x);
        BitConverter.TryWriteBytes(data.AsSpan(0x14), y);
        BitConverter.TryWriteBytes(data.AsSpan(0x18), z);
        BitConverter.TryWriteBytes(data.AsSpan(0x24), yaw);
        if (!m.Write(_cave + WarpBlock, data) || !m.TryWrite(_cave + WarpRes, res)) return false;
        return m.TryWrite(_cave + WarpFlag, 1UL);
    }

    /// <summary>Gives <paramref name="count"/> of an item. Returns an error message, or null when it worked.</summary>
    public async Task<string?> GiveAsync(ItemCategory category, int id, int count)
    {
        if (_cave == 0 && !Install()) return Status;
        var m = _game.Memory!;
        var player = m.ResolvePointerChain(_game.Abs(Offsets.GameDataMan), 0x8);
        if (player == 0) return "No character loaded.";
        if (!m.TryRead(_cave + Frames, out ulong frames0)) { _cave = 0; return "Helper lost (game restarted?). Try again."; }

        // One request at a time.
        for (var i = 0; i < 40 && m.TryRead(_cave + Flag, out ulong busy) && busy != 0; i++) await Task.Delay(25);
        m.TryWrite(_cave + Equip, player + 0x1D0);
        m.TryWrite(_cave + Category, (uint)category);
        m.TryWrite(_cave + Id, id);
        m.TryWrite(_cave + Count, count);
        m.TryWrite(_cave + Result, 0UL);
        m.TryWrite(_cave + Flag, 1UL);

        for (var i = 0; i < 80; i++)
        {
            await Task.Delay(25);
            if (m.TryRead(_cave + Flag, out ulong f) && f == 0) return null;
        }
        m.TryRead(_cave + Frames, out ulong frames1);
        m.TryWrite(_cave + Flag, 0UL);
        return frames1 == frames0
            ? "The game isn't running its frames (paused, loading or in a menu?). Nothing was given."
            : "The game didn't take the item in time.";
    }
}
