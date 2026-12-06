namespace HuntersPracticeTool.Game;

/// <summary>
/// "Infinite items": clears the isConsume bit of usable items in EquipParamGoods, so using them
/// doesn't lower their count. Same method as LanternEngine's "Infinite consumables" cheat, plus Blood Vials.
/// Original bytes are remembered and put back when turned off.
/// </summary>
public sealed class InfiniteItems
{
    private const int RowSize = 0x6C, MaxNum = 0x36, GoodsType = 0x3A, ConsumeByte = 0x44;
    private const byte IsConsume = 0x80;

    // Blood Vial, then LanternEngine's consumables list (Molotovs, knives, pebbles, oil urns, antidotes,
    // sedatives, elixirs, papers, Numbing Mist, Shining Coins, ...).
    private static readonly uint[] Items =
    [
        1000,
        1100, 1101, 1110, 1120, 1200, 1201, 1250, 1251, 1210, 1240, 1230,
        1220, 1260, 1270, 1300, 1320, 1330, 1410, 2030, 2090,
    ];

    private readonly List<(ulong At, byte Original)> _patched = new();

    public bool IsOn => _patched.Count > 0;

    /// <summary>Turns it on. Returns null on success, or why it failed.</summary>
    public string? Enable(GameConnection game)
    {
        if (!game.IsAttached) return "game not attached";
        var m = game.Memory!;
        var tables = new ParamTables(m, game.ImageBase);
        var t = tables.Find("EquipParamGoods");
        if (t is null) return "item table not found (load a save first?)";
        var rows = tables.Rows(t.Value);
        if (rows is null || rows.Count < 2 || rows[1].Data - rows[0].Data != RowSize) return "item table layout not recognised";

        var todo = new List<(ulong, byte)>();
        foreach (var r in rows.Where(r => Items.Contains(r.Id)))
        {
            if (!m.TryRead(r.Data + GoodsType, out byte type) || type != 0) continue;
            if (!m.TryRead(r.Data + MaxNum, out short max) || max < 1 || max > 999) continue;
            if (!m.TryRead(r.Data + ConsumeByte, out byte b) || (b & IsConsume) == 0) continue;
            todo.Add((r.Data + ConsumeByte, b));
        }
        if (todo.Count == 0) return "no usable items found in the item table";

        foreach (var (at, b) in todo)
            if (m.TryWrite(at, (byte)(b & ~IsConsume))) _patched.Add((at, b));
        return _patched.Count > 0 ? null : "could not write the item table";
    }

    /// <summary>Puts the original bytes back (only where nobody else changed them since).</summary>
    public void Disable(GameConnection game)
    {
        if (game.IsAttached)
        {
            var m = game.Memory!;
            foreach (var (at, original) in _patched)
                if (m.TryRead(at, out byte now) && now == (byte)(original & ~IsConsume))
                    m.TryWrite(at, original);
        }
        _patched.Clear();
    }

    /// <summary>Called when the game closes: nothing to restore.</summary>
    public void Forget() => _patched.Clear();
}
