namespace HuntersPracticeTool.Game;

/// <summary>
/// Hides some action requests from the character's move script (c0000.hks), in memory only. The script's
/// env("アクションリクエスト", n) (env id 0, handler image 0x1A137B5) loads the request word from the action request module
/// and tests bit n at image 0x1A13843. This patches the load at image 0x1A13807 (mov rax,[rax]; jmp 0x1A13843) into a
/// jump to a small stub that ANDs the word with a mask the tool controls, then jumps back to the bit test.
/// Arm ids (from the script): R1 0, R2 1, L1 2, L2 3.
/// </summary>
public sealed class ActionMask
{
    private const ulong Site = 0x1A13807, Back = 0x1A13843, Trampoline = 0x50D9F20;
    private static readonly byte[] Original = { 0x48, 0x8B, 0x00, 0xEB, 0x37 };
    private const int MaskAt = 24;

    private readonly GameConnection _game;
    private ulong _stub;

    public ActionMask(GameConnection game) => _game = game;

    public void Reset() => _stub = 0;

    /// <summary>Sets which requests the script can see (bit n = Arm id n). ~0 = all, the game's normal behaviour.</summary>
    public string? SetMask(ulong mask)
    {
        if (_stub == 0)
        {
            if (mask == ulong.MaxValue) return null; // nothing to hide, nothing to install
            var error = Install();
            if (error is not null) return error;
        }
        return _game.Memory!.TryWrite(_stub + MaskAt, mask) ? null : "Couldn't write the action mask.";
    }

    private string? Install()
    {
        var m = _game.Memory;
        if (m is null || !_game.IsAttached) return "not attached";
        var site = _game.Abs(Site);
        var cur = new byte[5];
        if (!m.Read(site, cur)) return "couldn't read the game's code";
        if (cur[0] == 0xE9)
        {
            // Already patched (tool restarted): follow the jump (maybe through the trampoline) to our stub.
            var dest = site + 5 + (ulong)(long)BitConverter.ToInt32(cur, 1);
            var tramp = new byte[14];
            if (m.Read(dest, tramp) && tramp[0] == 0xFF && tramp[1] == 0x25) dest = BitConverter.ToUInt64(tramp, 6);
            var head = new byte[3];
            if (!m.Read(dest, head) || head[0] != 0x48 || head[1] != 0x8B || head[2] != 0x00) return "another program changed this code";
            _stub = dest;
            return null;
        }
        if (!cur.AsSpan().SequenceEqual(Original)) return "the game's code isn't what the tool expects (other version or port?)";

        var stub = new byte[32];
        stub[0] = 0x48; stub[1] = 0x8B; stub[2] = 0x00;                       // mov rax, [rax]
        stub[3] = 0x48; stub[4] = 0x23; stub[5] = 0x05;                       // and rax, [rip + disp]
        BitConverter.TryWriteBytes(stub.AsSpan(6), MaskAt - 10);
        stub[10] = 0xFF; stub[11] = 0x25;                                     // jmp [rip + 0]
        BitConverter.TryWriteBytes(stub.AsSpan(16), _game.Abs(Back));
        BitConverter.TryWriteBytes(stub.AsSpan(MaskAt), ulong.MaxValue);

        ulong jumpTo;
        var near = m.AllocExecutableNear(site, 0x1000);
        if (near != 0) { _stub = near; jumpTo = near; }
        else
        {
            _stub = m.AllocExecutable(0x1000);
            if (_stub == 0) return "couldn't get memory in the game";
            jumpTo = _game.Abs(Trampoline);
            var pad = new byte[14];
            if (!m.Read(jumpTo, pad) || pad.Any(b => b != 0)) { _stub = 0; return "the game's code padding isn't empty"; }
        }
        if (!m.Write(_stub, stub)) { _stub = 0; return "couldn't write the stub"; }
        m.FlushCode(_stub, stub.Length);
        if (jumpTo != _stub)
        {
            var code = new byte[14];
            code[0] = 0xFF; code[1] = 0x25;
            BitConverter.TryWriteBytes(code.AsSpan(6), _stub);
            if (!m.Write(jumpTo, code)) { _stub = 0; return "couldn't write the jump"; }
            m.FlushCode(jumpTo, code.Length);
        }
        var rel = (long)jumpTo - (long)(site + 5);
        if (rel is < int.MinValue or > int.MaxValue) { _stub = 0; return "stub too far from the game's code"; }
        var patch = new byte[5];
        patch[0] = 0xE9;
        BitConverter.TryWriteBytes(patch.AsSpan(1), (int)rel);
        if (!m.Write(site, patch)) { _stub = 0; return "couldn't patch the game's code"; }
        m.FlushCode(site, 5);
        return null;
    }
}
