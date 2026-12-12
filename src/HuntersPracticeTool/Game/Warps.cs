namespace HuntersPracticeTool.Game;

/// <summary>A boss fog gate: the return point (lamp) of its block, and where its fog wall stands.</summary>
/// <summary>The two fights of the Hunter's Dream's last night: no fog gate, they start from story flags (DreamFights.cs).</summary>
public enum DreamFight { None, Gehrman, MoonPresence }

public sealed record BossWarp(string Name, int ReturnPoint, float X, float Y, float Z, float FogYawDegrees, bool Dlc,
    DreamFight Dream = DreamFight.None)
{
    /// <summary>Just outside the fog, facing into the arena (as bbhost's boss rush places the player).</summary>
    public (float X, float Y, float Z, float Yaw) StandSpot()
    {
        var t = FogYawDegrees * MathF.PI / 180f;
        return (X + MathF.Sin(t) * 1.0f, Y + 0.05f, Z + MathF.Cos(t) * 1.0f, t);
    }
}

/// <summary>A position the user saved by name (Warps > Custom). Kept in the settings file.</summary>
public sealed class CustomWarp
{
    public string Name { get; set; } = "";
    public uint Block { get; set; }
    public float X { get; set; }
    public float Y { get; set; }
    public float Z { get; set; }
    public float Yaw { get; set; }

    public string MapText => WarpTable.AreaName(Block);
    public override string ToString() => Name;
}

public readonly record struct SavedPosition(uint Block, float X, float Y, float Z, float Yaw);

public sealed record LampWarpInfo(string Name, int Lamp)
{
    /// <summary>The return point the warp goes to: the lamp entity + 1000.</summary>
    public int ReturnPoint => Lamp + 1000;
}

public sealed record WarpArea(string Name, LampWarpInfo[] Lamps);

public static class WarpTable
{
    public const int HuntersDream = 2102950;

    /// <summary>A lamp in the map of a block, to load that map before moving inside it. Null if none is known.</summary>
    /// <summary>Name of the warp area a map block belongs to, for display.</summary>
    public static string AreaName(uint block)
    {
        if ((block >> 24) == 29) return "Chalice Dungeon";
        var lamp = LampInMap(block);
        return lamp is null ? "other area" : Areas.First(a => a.Lamps.Contains(lamp)).Name;
    }

    public static LampWarpInfo? LampInMap(uint block)
    {
        var area = (int)(block >> 24);
        var b = (int)((block >> 16) & 0xFF);
        return Areas.SelectMany(a => a.Lamps).FirstOrDefault(l => l.Lamp / 100000 == area && l.Lamp / 10000 % 10 == b);
    }

    // Lamp entities per map from droogie/bbhost src/engine/world_chr.cpp (GPL-3.0); names checked against the
    // Hunter's Dream headstones by Romain (2026-12-07).
    public static readonly WarpArea[] Areas =
    [
        new("Hunter's Dream", [new("Hunter's Dream", 2101950)]),
        new("Central Yharnam", [new("1st Floor Sickroom", 2411950), new("Central Yharnam", 2411951), new("Great Bridge", 2411952), new("Tomb of Oedon", 2411953)]),
        new("Cathedral Ward", [new("Cathedral Ward", 2401950), new("Grand Cathedral", 2401951)]),
        new("Upper Cathedral Ward", [new("Upper Cathedral Ward", 2421950), new("Altar of Despair", 2421951), new("Lumenflower Gardens", 2421952)]),
        new("Old Yharnam", [new("Old Yharnam", 2301950), new("Church of the Good Chalice", 2301951), new("Graveyard of the Darkbeast", 2301952)]),
        new("Hemwick Charnel Lane", [new("Hemwick Charnel Lane", 2201950), new("Witch's Abode", 2201951)]),
        new("Forbidden Woods", [new("Forbidden Woods", 2701950), new("Forbidden Grave", 2701951)]),
        new("Byrgenwerth", [new("Byrgenwerth", 3201950), new("Moonside Lake", 3201952)]),
        // Same map as Byrgenwerth, but its own headstone in the Dream: its own entry (Romain, M5).
        new("Lecture Building", [new("Lecture Building", 3201951), new("Lecture Building 2nd Floor", 3201953)]),
        new("Yahar'gul, Unseen Village", [new("Yahar'gul, Unseen Village", 2801950), new("Advent Plaza", 2801951), new("Hypogean Gaol", 2801952), new("Yahar'gul Chapel", 2801953)]),
        new("Forsaken Castle Cainhurst", [new("Forsaken Castle Cainhurst", 2501950), new("Vileblood Queen's Chamber", 2501951), new("Logarius' Seat", 2501952)]),
        new("Abandoned Old Workshop", [new("Abandoned Old Workshop", 2111950)]),
        new("Nightmare Frontier", [new("Nightmare Frontier", 3301950), new("Amygdala's Chamber", 3301951)]),
        new("Nightmare of Mensis", [new("Nightmare of Mensis", 2601950), new("Wet Nurse's Lunarium", 2601951), new("Mergo's Loft: Middle", 2601952), new("Mergo's Loft: Base", 2601953)]),
        new("Hunter's Nightmare (DLC)", [new("Hunter's Nightmare", 3401950), new("Nightmare Church", 3401951), new("Underground Corpse Pile", 3401952), new("Nightmare Grand Cathedral", 3401953)]),
        new("Research Hall (DLC)", [new("Research Hall", 3501950), new("Lumenwood Garden", 3501951), new("Astral Clocktower", 3501952)]),
        new("Fishing Hamlet (DLC)", [new("Fishing Hamlet", 3601950), new("Lighthouse Hut", 3601951), new("Coast", 3601952)]),
    ];

    /// <summary>Each lamp's flag base (its lit flag is base + 10), from droogie/bbhost src/engine/world_chr.cpp kLamps
    /// (GPL-3.0), extracted from the maps' event scripts.</summary>
    public static readonly (int Lamp, int FlagBase)[] LampFlags =
    [
        (2111950, 12117800),
        (2201950, 12207800), (2201951, 12207820),
        (2301950, 12307800), (2301951, 12307820), (2301952, 12307840),
        (2401950, 12407800), (2401951, 12407820),
        (2411950, 12417800), (2411951, 12417820), (2411952, 12417840), (2411953, 12417860),
        (2421950, 12427800), (2421951, 12427820), (2421952, 12427840),
        (2501950, 12507800), (2501951, 12507820), (2501952, 12507840),
        (2601950, 12607800), (2601951, 12607820), (2601952, 12607840), (2601953, 12607860),
        (2701950, 12707800), (2701951, 12707820),
        (2801950, 12807800), (2801951, 12807820), (2801952, 12807840), (2801953, 12807860),
        (3201950, 13207800), (3201951, 13207820), (3201952, 13207840), (3201953, 13207860),
        (3301950, 13307800), (3301951, 13307820),
        (3401950, 13407800), (3401951, 13407820), (3401952, 13407840), (3401953, 13407860),
        (3501950, 13507800), (3501951, 13507820), (3501952, 13507840),
        (3601950, 13607800), (3601951, 13607820), (3601952, 13607840),
    ];

    /// <summary>Fog positions and lamps from droogie/bbhost plugins/boss_rush (GPL-3.0). Story order.</summary>
    public static readonly BossWarp[] Bosses =
    [
        new("Cleric Beast", 2412951, -154.14f, -27.02f, 35.16f, -135f, false),
        new("Father Gascoigne", 2412951, -50.18f, -40.82f, 71.02f, -135f, false),
        new("Blood-starved Beast", 2302950, -87.654f, -126.44f, 13.512f, 129.825f, false),
        new("Vicar Amelia", 2402950, 51.51f, 35.71f, 311.57f, -150f, false),
        new("The Witch of Hemwick", 2202950, -329.75f, 2.466f, 698.21f, 180f, false),
        new("Darkbeast Paarl", 2302950, 135.444f, -119.83f, -85.772f, 113.5f, false),
        new("Shadow of Yharnam", 2702950, -322.923f, -185.868f, 494.393f, 44.779f, false),
        new("Rom, the Vacuous Spider", 3202950, -452.874f, -175.03f, 392.65f, 70f, false),
        new("The One Reborn", 2802950, 381.167f, -122.49f, -215.583f, -45f, false),
        new("Martyr Logarius", 2502950, 33.93f, 112.32f, -330.56f, -35f, false),
        new("Amygdala", 3302950, -47.183f, 1461.853f, -69.041f, 112f, false),
        new("Celestial Emissary", 2422950, -5.47f, 55.336f, 293.41f, -60f, false),
        new("Ebrietas, Daughter of the Cosmos", 2422950, 94f, 4.2f, 387f, -150.741f, false),
        new("Mergo's Wet Nurse", 2602950, 122.14f, 1125.184f, -37.839f, -90f, false),
        // The Dream's flower field (warp point 2102808, the spot Gehrman's fight starts from): NightwatchCoop
        // docs/party/split_travel.md (GPL-3.0). These two set story flags first: see DreamFights.cs.
        new("Gehrman, the First Hunter", WarpTable.HuntersDream, 28.4f, -9.2f, 5.6f, 0f, false, DreamFight.Gehrman),
        new("Moon Presence", WarpTable.HuntersDream, 28.4f, -9.2f, 5.6f, 0f, false, DreamFight.MoonPresence),
        new("Ludwig, the Holy Blade", 3402950, -407.93f, 1503.8f, -716.45f, 0f, true),
        new("Living Failures", 3502950, -378.54f, 1592.9f, -824.55f, 90f, true),
        new("Lady Maria of the Astral Clocktower", 3502950, -452f, 1595.51f, -824.41f, 90f, true),
        new("Laurence, the First Vicar", 3402950, -450.9f, 1535.71f, -292.69f, -150f, true),
        new("Orphan of Kos", 3602950, -700.2f, 1580.5f, -906.2f, 0f, true),
    ];
}

public sealed partial class GameConnection
{
    private ulong PlayerChr()
    {
        if (!IsAttached) return 0;
        return Memory!.ResolvePointerChain(Abs(Offsets.WorldChrMan), Offsets.WorldChrMan_PlayerChr);
    }

    /// <summary>The player character's address (changes on every load), or 0.</summary>
    public ulong PlayerChrAddress => PlayerChr();

    /// <summary>The map block the player is in (area&lt;&lt;24 | block&lt;&lt;16 | ...), or null.</summary>
    public uint? PlayerBlock()
    {
        var chr = PlayerChr();
        if (chr == 0 || !Memory!.TryRead(chr + Offsets.ChrIns_Block, out uint b) || b == 0xFFFFFFFF) return null;
        return b;
    }

    public static uint MapOf(uint block) => block & 0xFFFF0000;

    /// <summary>True while a loading screen is up.</summary>
    public bool IsLoading()
    {
        if (!IsAttached) return false;
        var m = Memory!;
        if (!m.TryRead(Abs(Offsets.LoadAsked), out byte asked) || asked == 0) return false;
        var helper = m.ResolvePointerChain(Abs(Offsets.NowLoadingHelper));
        if (helper == 0) return true;
        m.TryRead(helper + 0x50, out byte a);
        m.TryRead(helper + 0x51, out byte b);
        return a == 0 && b == 0;
    }

    /// <summary>True when a stage change was asked and not yet taken by the game.</summary>
    public bool StageRequestPending()
    {
        if (!IsAttached) return false;
        var m = Memory!;
        return m.TryRead(Abs(Offsets.GameStateMan), out ulong gsm) && gsm != 0
               && m.TryRead(gsm + Offsets.Gsm_StageRequest, out byte b) && b != 0;
    }

    /// <summary>
    /// Starts lamp travel to a return point, with the same writes as the game's own lamp warp (eboot BN 0x17cdf30).
    /// Returns the target map (area&lt;&lt;24 | block&lt;&lt;16), or null with a reason.
    /// </summary>
    public uint? LampWarp(int returnPoint, out string? error)
    {
        error = null;
        if (!IsAttached) { error = "game not attached"; return null; }
        if (PlayerChr() == 0) { error = "no character loaded"; return null; }
        var m = Memory!;
        if (!m.TryRead(Abs(Offsets.GameStateMan), out ulong gsm) || gsm == 0) { error = "game state not found"; return null; }
        if (m.TryRead(gsm + Offsets.Gsm_StageRequest, out byte busy) && busy != 0) { error = "a load is already under way"; return null; }

        var tables = new ParamTables(m, ImageBase);
        var table = tables.FindSlot(Offsets.LampParamSlot);
        var rows = table is { } t ? tables.Rows(t) : null;
        var row = rows?.FirstOrDefault(r => r.Id == (uint)returnPoint);
        if (row is not { Data: not 0 } found) { error = $"lamp {returnPoint} not found in the game's data"; return null; }

        var raw = new byte[0x10];
        if (!m.Read(found.Data, raw)) { error = "could not read the lamp"; return null; }
        var area = BitConverter.ToUInt16(raw, 0);
        var block = BitConverter.ToUInt16(raw, 2);
        var target = (uint)area << 24 | ((uint)block & 0xFF) << 16;
        var point = BitConverter.ToUInt32(raw, 4) | (ulong)BitConverter.ToUInt32(raw, 8) << 32;
        var kind = raw[0xC] != 0 ? 1 : 2;

        var ok = m.TryWrite(gsm + Offsets.Gsm_TargetMap, target)
                 && m.TryWrite(gsm + Offsets.Gsm_ReturnKind, kind)
                 && m.TryWrite(gsm + Offsets.Gsm_ReturnPoint, point)
                 && m.TryWrite(gsm + Offsets.Gsm_StageRequest, (byte)1);
        if (!ok) { error = "could not write the warp request"; return null; }
        return target;
    }

    public SavedPosition? ReadPosition()
    {
        var chr = PlayerChr();
        var m = Memory;
        if (chr == 0 || m is null) return null;
        var phys = m.ResolvePointerChain(chr + Offsets.ChrIns_Modules, Offsets.Modules_Physics);
        if (phys == 0 || !m.TryRead(chr + Offsets.ChrIns_Block, out uint block)) return null;
        if (!m.TryRead(phys + Offsets.Physics_Position, out float x) || !m.TryRead(phys + Offsets.Physics_Position + 4, out float y)
            || !m.TryRead(phys + Offsets.Physics_Position + 8, out float z) || !m.TryRead(phys + Offsets.Physics_Rotation + 4, out float yaw))
            return null;
        if (!float.IsFinite(x) || !float.IsFinite(y) || !float.IsFinite(z)) return null;
        return new SavedPosition(block, x, y, z, yaw);
    }

    /// <summary>
    /// Moves the player inside the loaded map, with the same writes as the game's own "set position"
    /// (eboot BN 0x1cc16a0: position twice + two flags), then sets the facing.
    /// </summary>
    public bool Teleport(float x, float y, float z, float yaw)
    {
        var chr = PlayerChr();
        var m = Memory;
        if (chr == 0 || m is null) return false;
        var phys = m.ResolvePointerChain(chr + Offsets.ChrIns_Modules, Offsets.Modules_Physics);
        if (phys == 0) return false;
        m.TryRead(phys + Offsets.Physics_Position + 12, out float w);
        var vec = new byte[16];
        BitConverter.TryWriteBytes(vec.AsSpan(0), x);
        BitConverter.TryWriteBytes(vec.AsSpan(4), y);
        BitConverter.TryWriteBytes(vec.AsSpan(8), z);
        BitConverter.TryWriteBytes(vec.AsSpan(12), w);
        var ok = m.Write(phys + Offsets.Physics_Position, vec) && m.Write(phys + Offsets.Physics_Position2, vec);
        if (!ok) return false;
        if (float.IsFinite(yaw)) m.TryWrite(phys + Offsets.Physics_Rotation + 4, yaw);
        m.TryWrite(phys + Offsets.Physics_WarpFlags, (ushort)0x101);
        m.TryWrite(phys + Offsets.Physics_WarpFlag2, (byte)1);
        return true;
    }

    /// <summary>The player's current action requests (ChrActionRequestModule +0x10), one bit per requested action.</summary>
    public ulong? ReadActionRequests()
    {
        try
        {
            var chr = PlayerChr();
            var m = Memory;
            if (chr == 0 || m is null) return null;
            var module = m.ResolvePointerChain(chr + Offsets.ChrIns_Modules, 0x80);
            if (module == 0 || !m.TryRead(module + 0x10, out ulong v)) return null;
            return v;
        }
        catch (ObjectDisposedException) { return null; }
    }

    // ---------- Blood Echoes ----------

    private ulong PlayerGameData()
    {
        if (!IsAttached) return 0;
        return Memory!.ResolvePointerChain(Abs(Offsets.GameDataMan), 8);
    }

    public int? ReadBloodEchoes()
    {
        var pgd = PlayerGameData();
        if (pgd == 0 || PlayerChr() == 0 || !Memory!.TryRead(pgd + Offsets.PlayerGameData_BloodEchoes, out int v)) return null;
        return v;
    }

    public bool WriteBloodEchoes(int value)
    {
        var pgd = PlayerGameData();
        if (pgd == 0 || PlayerChr() == 0) return false;
        return Memory!.TryWrite(pgd + Offsets.PlayerGameData_BloodEchoes, Math.Clamp(value, 0, 999_999_999));
    }
}
