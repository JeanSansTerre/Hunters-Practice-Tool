namespace HuntersPracticeTool.Game;

/// <summary>
/// Changes what the character's move script (c0000.hks) hears about your buttons, in memory only and at once: the script
/// itself doesn't have to be found. The script's env("アクションリクエスト", n) (env id 0, handler image 0x1A137B5) loads the
/// request word and tests bit n; env("特殊効果IDを取得", n) (env id 56, image 0x1A142C9) looks for a special effect. Each gets a
/// jump to a small helper (actionmask.asm) that
///  - hides the requests in a mask (No clip: L2 / R2),
///  - answers the questions of Act_Move so that B doesn't roll, dash or backstep, or L3 jumps instead of B.
/// Arm ids (from the script): R1 0, R2 1, L1 2, L2 3, L3 13, backstep 16, roll or jump 17.
/// </summary>
public sealed class ActionMask
{
    private const ulong Site = 0x1A13807, Back = 0x1A13843, Trampoline = 0x50D9F20;
    private const ulong EffectSite = 0x1A142F1, EffectBack = 0x1A142F8, EffectAnswer = 0x1A1574A, EffectResult = 0x53E3BE0;
    private const ulong EffectTrampoline = 0x50D9F40;
    private static readonly byte[] Original = { 0x48, 0x8B, 0x00, 0xEB, 0x37 };                   // mov rax,[rax]; jmp Back
    private static readonly byte[] EffectOriginal = { 0x48, 0x8B, 0x8B, 0xC8, 0x01, 0x00, 0x00 }; // mov rcx,[rbx+0x1C8]
    private const int MaskAt = 0x18, OptionsAt = 0x20, MagicAt = 0x28, ManAt = 0x30, EffectAt = 0x100;
    private const byte OptionNoRoll = 1, OptionL3Jump = 2;

    // actionmask.asm
    private static readonly byte[] Helper = Convert.FromHexString(
        "488B00EB5B00000000000000000000000000000000000000FFFFFFFFFFFFFFFF0000000000000000484D4F56455645320000000000000000" +
        "00000000000000000000000000000000000000000000000000000000000000000000000000000000482305B1FFFFFF803DB2FFFFFF000F84" +
        "84000000488B15B5FFFFFF488B124885D27475488B5260483B13756C0FB6158DFFFFFF0FB63587FFFFFFC60580FFFFFF0083F911742183F9" +
        "0D7509C6056FFFFFFF01EB4483F910740583F912753AF6C201743531C0EB3185F675F3C6054FFFFFFF01F6C20274210FBAE00D730E0D0000" +
        "0200C60538FFFFFF02EB0D0FBAE0117307C60529FFFFFF03FF253AFFFFFF00000FB60D1AFFFFFF83F90272453D8601000074073D87010000" +
        "7537488B150FFFFFFF488B124885D27428483B5A60752231F683F902400F94C67507C605E0FEFFFF00488B3D08FFFFFF488B3FFF25F7FEFF" +
        "FF488B8BC8010000FF25E2FEFFFF");

    private readonly GameConnection _game;
    private ulong _stub;
    private byte _options;
    private bool _looked;       // for a helper left by an earlier run of the tool
    private string? _error;     // why the last try failed, and when to try again
    private DateTime _retryAt;

    public ActionMask(GameConnection game) => _game = game;

    public void Reset()
    {
        _stub = 0;
        _options = 0;
        _looked = false;
        _error = null;
    }

    /// <summary>Sets which requests the script can see (bit n = Arm id n). ~0 = all, the game's normal behaviour.</summary>
    public string? SetMask(ulong mask)
    {
        if (_stub == 0 && mask == ulong.MaxValue) return null; // nothing to hide, nothing to install
        if (Ready() is { } error) return error;
        return _game.Memory!.TryWrite(_stub + MaskAt, mask) ? null : "Couldn't write the action mask.";
    }

    /// <summary>No roll, dash or backstep; jump on L3 instead of B. Call on every tick: it only writes what changed.
    /// Returns null when it is as asked.</summary>
    public string? SetMoves(bool noRoll, bool l3Jump)
    {
        var options = (byte)((noRoll ? OptionNoRoll : 0) | (l3Jump ? OptionL3Jump : 0));
        if (_stub == 0 && options == 0)
        {
            // Nothing to install, unless the tool was restarted and the helper is still in the game with its old options.
            if (_looked || _game.Memory is not { } m || !m.TryRead(_game.Abs(Site), out byte first)) return null;
            _looked = true;
            if (first == Original[0]) return null;
        }
        if (Ready() is { } error) return error;
        if (_options == options) return null;
        if (!_game.Memory!.TryWrite(_stub + OptionsAt, options)) return "couldn't write to the game";
        _options = options;
        return null;
    }

    private string? Ready()
    {
        if (_stub != 0) return null;
        if (_error is not null && DateTime.UtcNow < _retryAt) return _error;
        _error = Install();
        _retryAt = DateTime.UtcNow.AddSeconds(5);
        return _error;
    }

    private string? Install()
    {
        var m = _game.Memory;
        if (m is null || !_game.IsAttached) return "not attached";
        ulong site = _game.Abs(Site), effectSite = _game.Abs(EffectSite);
        var cur = new byte[Original.Length];
        var effect = new byte[EffectOriginal.Length];
        if (!m.Read(site, cur) || !m.Read(effectSite, effect)) return "couldn't read the game's code";

        if (cur[0] == 0xE9)
        {
            // Already changed (tool restarted): follow the jump, maybe through the trampoline, to our helper.
            var found = Follow(site, cur);
            var head = new byte[ManAt];
            if (!m.Read(found, head) || head[0] != 0x48 || head[1] != 0x8B || head[2] != 0x00) return "another program changed this code";
            if (effect[0] == 0xE9 && head.AsSpan(MagicAt, 8).SequenceEqual(Helper.AsSpan(MagicAt, 8)))
            {
                _options = head[OptionsAt];
                _stub = found;
                return null;
            }
            // The helper of an earlier version: put the new one in its place.
        }
        else if (!cur.AsSpan().SequenceEqual(Original)) return "the game's code isn't what the tool expects (other version or port?)";
        if (effect[0] != 0xE9 && !effect.AsSpan().SequenceEqual(EffectOriginal)) return "the game's code isn't what the tool expects (other version or port?)";

        var helper = (byte[])Helper.Clone();
        ulong[] places = { _game.Abs(Offsets.WorldChrMan), _game.Abs(Back), _game.Abs(EffectBack), _game.Abs(EffectAnswer), _game.Abs(EffectResult) };
        for (var i = 0; i < places.Length; i++) BitConverter.TryWriteBytes(helper.AsSpan(ManAt + i * 8), places[i]);

        ulong to, effectTo;
        var stub = m.AllocExecutableNear(site, 0x1000);
        if (stub != 0) { to = stub; effectTo = stub + EffectAt; }
        else
        {
            // No free memory close enough for a jump: go through the empty bytes after the game's code.
            stub = m.AllocExecutable(0x1000);
            if (stub == 0) return "couldn't get memory in the game";
            to = _game.Abs(Trampoline);
            effectTo = _game.Abs(EffectTrampoline);
            if (!FreeOrOurs(to) || !FreeOrOurs(effectTo)) return "the game's code padding isn't empty";
        }
        if (!m.Write(stub, helper)) return "couldn't write the helper";
        m.FlushCode(stub, helper.Length);
        if (to != stub && (!WriteFarJump(effectTo, stub + EffectAt) || !WriteFarJump(to, stub))) return "couldn't write the jump";
        if (!PatchJump(effectSite, effectTo, EffectOriginal.Length) || !PatchJump(site, to, Original.Length)) return "couldn't patch the game's code";
        _options = 0;
        _stub = stub;
        return null;
    }

    private ulong Follow(ulong at, byte[] jump)
    {
        var to = at + 5 + (ulong)(long)BitConverter.ToInt32(jump, 1);
        var far = new byte[14];
        return _game.Memory!.Read(to, far) && far[0] == 0xFF && far[1] == 0x25 ? BitConverter.ToUInt64(far, 6) : to;
    }

    private bool FreeOrOurs(ulong at)
    {
        var pad = new byte[14];
        return _game.Memory!.Read(at, pad) && (pad.All(b => b == 0) || (pad[0] == 0xFF && pad[1] == 0x25));
    }

    // The address is changed in one write, so a far jump that is in use already never points halfway.
    private bool WriteFarJump(ulong at, ulong to)
    {
        var m = _game.Memory!;
        if (!m.TryWrite(at + 6, to) || !m.Write(at, new byte[] { 0xFF, 0x25, 0, 0, 0, 0 })) return false;
        m.FlushCode(at, 14);
        return true;
    }

    private bool PatchJump(ulong at, ulong to, int length)
    {
        var rel = (long)to - (long)(at + 5);
        if (rel is < int.MinValue or > int.MaxValue) return false;
        var patch = new byte[length];
        Array.Fill(patch, (byte)0x90);
        patch[0] = 0xE9;
        BitConverter.TryWriteBytes(patch.AsSpan(1), (int)rel);
        if (!_game.Memory!.Write(at, patch)) return false;
        _game.Memory.FlushCode(at, length);
        return true;
    }
}
