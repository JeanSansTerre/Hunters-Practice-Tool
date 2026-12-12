namespace HuntersPracticeTool.Game;

/// <summary>
/// Stops chosen special effects (SpEffectParam ids) from being applied to the player, in memory only. Every effect is
/// added through the character's virtual "add special effect" (vtable slot 0x3F0, BN 0x1CC6DB0; the chr debug page's
/// "apply to self" uses it too). The player's vtable (image 0x538F310) slot is pointed at a small stub that returns
/// "not added" when rdi is the player and the id is in its list, and otherwise jumps to the game's function. Enemies use another vtable and are never affected.
/// </summary>
public sealed class SpEffectBlock
{
    private const ulong PlayerVtable = 0x538F310, AddSlot = 0x3F0;
    private const int PlayerAt = 0x40, OrigAt = 0x48, ListAt = 0x50, MaxIds = 63;

    // cmp rdi,[player]; jne orig; lea r10,[list]; loop: mov r11d,[r10]; test; jz orig; cmp esi,r11d; je block;
    // add r10,4; jmp loop; block: xor eax,eax; ret; orig: jmp [orig]
    private static readonly byte[] Stub =
    [
        0x48, 0x3B, 0x3D, 0x39, 0x00, 0x00, 0x00, 0x75, 0x1D, 0x4C, 0x8D, 0x15, 0x40, 0x00, 0x00, 0x00, 0x45, 0x8B, 0x1A,
        0x45, 0x85, 0xDB, 0x74, 0x0E, 0x44, 0x39, 0xDE, 0x74, 0x06, 0x49, 0x83, 0xC2, 0x04, 0xEB, 0xED, 0x31, 0xC0, 0xC3,
        0xFF, 0x25, 0x1C, 0x00, 0x00, 0x00
    ];

    private readonly GameConnection _game;
    private ulong _stub, _player;

    public SpEffectBlock(GameConnection game) => _game = game;

    public void Reset() { _stub = 0; _player = 0; }

    /// <summary>Sets the blocked ids (empty = block nothing). Returns an error, or null.</summary>
    public string? SetIds(IReadOnlyList<int> ids)
    {
        if (_stub == 0)
        {
            if (ids.Count == 0) return null;
            var error = Install();
            if (error is not null) return error;
        }
        var list = new byte[(MaxIds + 1) * 4];
        for (var i = 0; i < ids.Count && i < MaxIds; i++) BitConverter.TryWriteBytes(list.AsSpan(i * 4), ids[i]);
        return _game.Memory!.Write(_stub + ListAt, list) ? null : "couldn't write the list";
    }

    /// <summary>Keeps the stub pointed at the current player character (it changes on every load).</summary>
    public void SetPlayer(ulong chr)
    {
        if (_stub == 0 || chr == _player) return;
        if (_game.Memory!.TryWrite(_stub + PlayerAt, chr)) _player = chr;
    }

    private string? Install()
    {
        var m = _game.Memory;
        if (m is null || !_game.IsAttached) return "not attached";
        var slot = _game.Abs(PlayerVtable) + AddSlot;
        if (!m.TryRead(slot, out ulong cur) || cur == 0) return "couldn't read the game's table";
        var head = new byte[Stub.Length];
        if (cur < _game.Abs(0) || cur >= _game.Abs(0x6000000))
        {
            // Already hooked (tool restarted): reuse our stub.
            if (!m.Read(cur, head) || !head.AsSpan().SequenceEqual(Stub)) return "another program changed this table";
            _stub = cur;
            return null;
        }
        if (cur != _game.Abs(0x18C6DB0)) return "the game's table isn't what the tool expects (other version or port?)";
        var mem = m.AllocExecutable(0x1000);
        if (mem == 0) return "couldn't get memory in the game";
        var data = new byte[ListAt + (MaxIds + 1) * 4];
        Stub.CopyTo(data, 0);
        BitConverter.TryWriteBytes(data.AsSpan(OrigAt), cur);
        if (!m.Write(mem, data)) return "couldn't write the stub";
        m.FlushCode(mem, data.Length);
        if (!m.TryWrite(slot, mem)) return "couldn't hook the game's table";
        _stub = mem;
        _player = 0;
        return null;
    }
}
