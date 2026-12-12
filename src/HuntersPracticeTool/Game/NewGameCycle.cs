namespace HuntersPracticeTool.Game;

/// <summary>
/// Makes new characters start in a later game cycle (NG+N). The cycle is the int at [GameDataMan]+0x68 (ClearCount:
/// 0 = NG, 7 = NG+7, the last one that scales). The game's GameDataMan reset (image 0x14E5E90, run with mode 0 by
/// character creation, origin 2000+i) clears it with "mov dword [rax+0x68], 0" at image 0x14E5FD2. The tool only
/// changes that instruction's immediate, so the reset writes N instead. Loading a save sets the saved cycle afterwards,
/// so existing characters keep theirs.
/// </summary>
public static class NewGameCycle
{
    private const ulong Site = 0x14E5FD2;
    private static readonly byte[] Head = { 0xC7, 0x40, 0x68 };
    public const int ClearCount = 0x68;

    /// <summary>Sets the cycle new characters start in (0 = the game's normal NG). Null on success, else the reason.</summary>
    public static string? SetStartCycle(GameConnection game, int cycle)
    {
        var m = game.Memory;
        if (m is null || !game.IsAttached) return "not attached";
        var site = game.Abs(Site);
        var cur = new byte[7];
        if (!m.Read(site, cur)) return "couldn't read the game's code";
        if (!cur.AsSpan(0, 3).SequenceEqual(Head)) return "the game's code isn't what the tool expects (other version or port?)";
        var now = BitConverter.ToInt32(cur, 3);
        if (now == cycle) return null;
        if (now is < 0 or > 100) return "the game's code isn't what the tool expects (other version or port?)";
        if (!m.TryWrite(site + 3, cycle)) return "couldn't patch the game's code";
        m.FlushCode(site, 7);
        return null;
    }

    /// <summary>The loaded character's cycle (0 = NG), or null when none is loaded.</summary>
    public static int? Current(GameConnection game)
    {
        var m = game.Memory;
        if (m is null || !game.IsAttached) return null;
        if (!m.TryRead(game.Abs(Offsets.GameDataMan), out ulong gdm) || gdm == 0) return null;
        if (!m.TryRead(gdm + 8, out ulong player) || player == 0) return null;
        return m.TryRead(gdm + ClearCount, out int c) && c is >= 0 and < 100 ? c : null;
    }
}
