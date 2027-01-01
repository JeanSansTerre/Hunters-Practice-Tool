using System.IO;

namespace HuntersPracticeTool.Game;

/// <summary>One status buildup gauge of a character (poison, frenzy...).</summary>
public readonly record struct StatusGauge(string Name, int Current, int Limit);

/// <summary>What the tool shows for one boss health bar.</summary>
public sealed record BossInfo(
    int Slot, int NameId, string Name, int Hp, int MaxHp,
    StatusGauge[] Gauges, float Poise, float MaxPoise, float PoiseTimer, bool CantDie, PartInfo[] Parts)
{
    public int Handle { get; init; }
}

/// <summary>
/// Reads the boss health bars the game is showing. The bar manager (the same object that holds the quit request)
/// keeps 3 slots of {NpcName id, target handle}; the handle is the boss ChrIns's +8 (eboot: image 0x131ef30 fills
/// them, lookup 0x13c97a0 resolves a handle through WorldChrMan).
/// </summary>
public sealed partial class GameConnection
{
    private readonly Dictionary<int, ulong> _chrByHandle = new();
    private DateTime _chrCacheTime;

    private ulong FindChrByHandle(int handle)
    {
        var m = Memory!;
        if (_chrByHandle.TryGetValue(handle, out var cached)
            && m.TryRead(cached + Offsets.ChrIns_Handle, out int h) && h == handle)
            return cached;

        // Rebuild at most a few times a second: walking every character is a few thousand reads.
        if ((DateTime.UtcNow - _chrCacheTime).TotalMilliseconds < 400) return 0;
        _chrCacheTime = DateTime.UtcNow;
        _chrByHandle.Clear();
        foreach (var chr in EnumerateChrs())
            if (m.TryRead(chr + Offsets.ChrIns_Handle, out int hh)) _chrByHandle[hh] = chr;
        return _chrByHandle.GetValueOrDefault(handle);
    }

    /// <summary>Every loaded character (enemies, NPCs, player), from WorldChrMan's per-block and global lists.</summary>
    public IEnumerable<ulong> EnumerateChrs()
    {
        var m = Memory!;
        if (!m.TryRead(Abs(Offsets.WorldChrMan), out ulong wcm) || wcm == 0) yield break;

        if (m.TryRead(wcm + 0x20, out int areaCount) && m.TryRead(wcm + 0x28, out ulong areas) && areas != 0
            && areaCount is > 0 and < 64)
        {
            for (var a = 0; a < areaCount; a++)
            {
                var area = areas + (ulong)(a * 0x160);
                if (!m.TryRead(area + 0xB8, out int n) || n is <= 0 or > 4096) continue;
                if (!m.TryRead(area + 0xC0, out ulong entries) || entries == 0) continue;
                var buf = new byte[n * 0x38];
                if (!m.Read(entries, buf)) continue;
                for (var i = 0; i < n; i++)
                {
                    var chr = BitConverter.ToUInt64(buf, i * 0x38);
                    if (chr != 0) yield return chr;
                }
            }
        }

        if (m.TryRead(wcm + 0x30, out int globalCount) && m.TryRead(wcm + 0x38, out ulong global) && global != 0
            && globalCount is > 0 and <= 4096)
        {
            var buf = new byte[globalCount * 0x38];
            if (m.Read(global, buf))
                for (var i = 0; i < globalCount; i++)
                {
                    var chr = BitConverter.ToUInt64(buf, i * 0x38);
                    if (chr != 0) yield return chr;
                }
        }
    }

    // The game's 5 resistance slots, labelled in its debug display 毒 (poison), 猛毒 (rapid poison), 出血 (bleed),
    // 呪 (curse) and 獣化 (beasthood). Bloodborne's rapid poison is the bleed slot (出血): it bursts for a chunk of HP
    // like bleed does, and Chikage fills it (Romain, Mergo's Wet Nurse). The 猛毒 (toxic) slot is unused in this game.
    // Beasthood is the player's and frenzy can't be inflicted on enemies (Romain), so only two rows are shown.
    private static readonly string[] GaugeNames = ["Slow poison", "Toxic (unused)", "Rapid poison", "Frenzy", "Beasthood"];
    private static readonly int[] ShownGauges = [0, 2];

    /// <summary>Reads up to 3 boss bars. Empty when no boss bar is up. Breakable parts cost more reads: ask only to show them.</summary>
    public List<BossInfo> ReadBossBars(bool withParts = false)
    {
        var list = new List<BossInfo>();
        if (!IsAttached) return list;
        var m = Memory!;
        if (!m.TryRead(Abs(Offsets.QuitMan), out ulong man) || man == 0) return list;

        for (var slot = 0; slot < 3; slot++)
        {
            var at = man + Offsets.BossBar_First + (ulong)(slot * Offsets.BossBar_Stride);
            if (!m.TryRead(at, out int nameId) || !m.TryRead(at + 4, out int handle)) continue;
            if (nameId <= 0 || handle is -1 or 0) continue;
            var chr = FindChrByHandle(handle);
            if (chr == 0) continue;
            var info = ReadBoss(chr, slot, nameId, withParts);
            if (info is not null) list.Add(info);
        }
        // The game draws slot 0 at the bottom: list them top to bottom as on screen.
        list.Reverse();
        return list;
    }

    private BossInfo? ReadBoss(ulong chr, int slot, int nameId, bool withParts)
    {
        var m = Memory!;
        if (!m.TryRead(chr + Offsets.ChrIns_Modules, out ulong modules) || modules == 0) return null;
        if (!m.TryRead(modules + Offsets.Modules_Data, out ulong data) || data == 0) return null;
        m.TryRead(data + Offsets.Data_Hp, out int hp);
        m.TryRead(data + Offsets.Data_MaxHp, out int maxHp);
        m.TryRead(data + Offsets.Data_Flags, out ushort flags);

        var gauges = Array.Empty<StatusGauge>();
        if (m.TryRead(modules + Offsets.Modules_Resist, out ulong resist) && resist != 0)
        {
            var buf = new byte[40];
            if (m.Read(resist + Offsets.Resist_Current, buf))
            {
                gauges = ShownGauges.Select(i => new StatusGauge(GaugeNames[i], BitConverter.ToInt32(buf, i * 4), BitConverter.ToInt32(buf, 20 + i * 4))).ToArray();
            }
        }

        float poise = 0, maxPoise = 0, timer = 0;
        if (m.TryRead(modules + Offsets.Modules_SuperArmor, out ulong armor) && armor != 0)
        {
            m.TryRead(armor + Offsets.SuperArmor_Current, out poise);
            m.TryRead(armor + Offsets.SuperArmor_Max, out maxPoise);
            m.TryRead(armor + Offsets.SuperArmor_RecoveryTimer, out timer);
        }

        return new BossInfo(slot, nameId, BossNames.Get(nameId), hp, maxHp, gauges, poise, maxPoise, timer,
            (flags & Offsets.DataFlag_NoDead) != 0, withParts ? ReadParts(chr) : []) { Handle = m.TryRead(chr + Offsets.ChrIns_Handle, out int hd) ? hd : 0 };
    }

    /// <summary>Sets the HP of every boss whose bar is up to a fraction of its max (0 kills it). Returns how many.</summary>
    public int SetBossHp(double fraction, int barFromTop = -1, bool justAbove = false)
    {
        if (!IsAttached) return 0;
        var m = Memory!;
        if (!m.TryRead(Abs(Offsets.QuitMan), out ulong man) || man == 0) return 0;
        var onlySlot = -1;
        if (barFromTop >= 0)
        {
            var bars = ReadBossBars();
            if (barFromTop >= bars.Count) return 0;
            onlySlot = bars[barFromTop].Slot;
        }
        var done = 0;
        for (var slot = 0; slot < 3; slot++)
        {
            if (onlySlot >= 0 && slot != onlySlot) continue;
            var at = man + Offsets.BossBar_First + (ulong)(slot * Offsets.BossBar_Stride);
            if (!m.TryRead(at, out int nameId) || !m.TryRead(at + 4, out int handle) || nameId <= 0 || handle is -1 or 0) continue;
            var chr = FindChrByHandle(handle);
            if (chr == 0) continue;
            var data = m.ResolvePointerChain(chr + Offsets.ChrIns_Modules, Offsets.Modules_Data);
            if (data == 0 || !m.TryRead(data + Offsets.Data_MaxHp, out int max) || max <= 0 || max > 1_000_000) continue;
            if (!m.TryRead(data + Offsets.Data_Hp, out int hp) || hp <= 0) continue; // already dead
            var v = fraction <= 0 ? 0 : justAbove ? Math.Min(max, (int)Math.Floor(max * fraction) + 1) : Math.Max(1, (int)Math.Round(max * fraction));
            if (m.TryWrite(data + Offsets.Data_Hp, v)) done++;
        }
        return done;
    }

    /// <summary>Writes one bar's boss HP (no checks on the value beyond the bar being there).</summary>
    public bool WriteBossHp(int slot, int hp)
    {
        if (!IsAttached) return false;
        var m = Memory!;
        if (!m.TryRead(Abs(Offsets.QuitMan), out ulong man) || man == 0) return false;
        var at = man + Offsets.BossBar_First + (ulong)(slot * Offsets.BossBar_Stride);
        if (!m.TryRead(at, out int nameId) || !m.TryRead(at + 4, out int handle) || nameId <= 0 || handle is -1 or 0) return false;
        var chr = FindChrByHandle(handle);
        if (chr == 0) return false;
        var data = m.ResolvePointerChain(chr + Offsets.ChrIns_Modules, Offsets.Modules_Data);
        return data != 0 && m.TryWrite(data + Offsets.Data_Hp, hp);
    }

    /// <summary>Turns per-character "can't die" on or off for the bosses whose bars are up.</summary>
    public int SetBossesCantDie(bool on) => SetBossesCantDie(on, null);

    /// <summary>Same, for the bars of one boss only (by bar NpcName id), or every bar when null.</summary>
    public int SetBossesCantDie(bool on, int? onlyNameId)
    {
        if (!IsAttached) return 0;
        var m = Memory!;
        if (!m.TryRead(Abs(Offsets.QuitMan), out ulong man) || man == 0) return 0;
        var done = 0;
        for (var slot = 0; slot < 3; slot++)
        {
            var at = man + Offsets.BossBar_First + (ulong)(slot * Offsets.BossBar_Stride);
            if (!m.TryRead(at, out int nameId) || !m.TryRead(at + 4, out int handle) || nameId <= 0 || handle is -1 or 0) continue;
            if (onlyNameId is { } only && nameId != only) continue;
            var chr = FindChrByHandle(handle);
            if (chr == 0) continue;
            var data = m.ResolvePointerChain(chr + Offsets.ChrIns_Modules, Offsets.Modules_Data);
            if (data == 0 || !m.TryRead(data + Offsets.Data_Flags, out ushort flags)) continue;
            var want = on ? (ushort)(flags | Offsets.DataFlag_NoDead) : (ushort)(flags & ~Offsets.DataFlag_NoDead);
            if (want != flags && m.TryWrite(data + Offsets.Data_Flags, want)) done++;
        }
        return done;
    }
}

/// <summary>Boss bar names by NpcName id, exactly as the game's own text names them (dvdroot_ps4/msg/engUS/item.msgbnd.dcx,
/// NPC名.fmg, game 1.09 with the DLC). Every name in that file is listed. Bars use these ids; characters carry their NpcParam
/// row's name id, which differs for a few bosses (75000, 212000, 306000, 504000), so those are added too.</summary>
public static class BossNames
{
    private static readonly Dictionary<int, string> Names = new()
    {
        [500000] = "Cleric Beast",
        [271000] = "Father Gascoigne",
        [272000] = "Father Gascoigne", // beast form
        [209000] = "Blood-starved Beast",
        [209010] = "Blood-starved Beast", // chalice dungeon
        [502000] = "Vicar Amelia",
        [210000] = "The Witch of Hemwick",
        [508000] = "Darkbeast Paarl",
        [508010] = "Loran Darkbeast", // chalice dungeon
        [212010] = "Shadow of Yharnam",
        [212020] = "Shadow of Yharnam",
        [212030] = "Shadow of Yharnam",
        [212000] = "Shadow of Yharnam", // the Shadows' own NpcParam name id (bars use 212010/20/30)
        [510000] = "Rom, the Vacuous Spider",
        [510010] = "Rom, the Vacuous Spider", // chalice dungeon
        [507000] = "The One Reborn",
        [232000] = "Martyr Logarius",
        [512000] = "Amygdala",
        [512010] = "Amygdala", // chalice dungeon
        [257000] = "Celestial Emissary",
        [257010] = "Celestial Emissary",
        [251000] = "Ebrietas, Daughter of the Cosmos",
        [251010] = "Ebrietas, Daughter of the Cosmos", // chalice dungeon
        [899000] = "Micolash, Host of the Nightmare",
        [551000] = "Mergo's Wet Nurse",
        [551010] = "Mergo's Wet Nurse", // chalice dungeon
        [804000] = "Gehrman, the First Hunter",
        [805000] = "Gehrman, the First Hunter",
        [540000] = "Moon Presence",
        // The Old Hunters
        [451000] = "Ludwig the Accursed",
        [451005] = "Ludwig, the Holy Blade", // phase 2
        [403000] = "Living Failures",
        [452000] = "Lady Maria of the Astral Clocktower",
        [450000] = "Laurence, the First Vicar",
        [453000] = "Orphan of Kos",
        [454000] = "Orphan of Kos",
        // Chalice dungeons
        [313000] = "Undead Giant",
        [304000] = "Merciless Watcher",
        [304001] = "Watcher Chieftain",
        [304002] = "Merciless Watcher",
        [304003] = "Merciless Watcher",
        [501000] = "Watchdog of the Old Lords",
        [750000] = "Beast-possessed Soul",
        [75000] = "Beast-possessed Soul", // its NpcParam rows carry 75000 (game data typo); the bar uses 750000
        [216000] = "Keeper of the Old Lords",
        [305000] = "Pthumerian Descendant",
        [305001] = "Pthumerian Descendant",
        [305002] = "Pthumerian Elder",
        [509000] = "Bloodletting Beast",
        [509010] = "Bloodletting Beast",
        [504000] = "Abhorrent Beast", // its NpcParam rows carry 504000; the game text's "Loran Darkbeast" here is a leftover, the bar uses 504010
        [504010] = "Abhorrent Beast",
        [306001] = "Yharnam, Pthumerian Queen",
        [306000] = "Yharnam, Pthumerian Queen", // her NpcParam rows carry 306000 (game text: unused "Pthumerian Bride")
        [1000] = "Madman's Escort",
        [1010] = "Forgotten Madman",
    };

    /// <summary>Hunters, NPCs and unused names from the same file: named on a bar or in the target window, but not
    /// treated as bosses (no "boss can't die" on them, target window still allowed), since friendly NPCs share these names.</summary>
    private static readonly Dictionary<int, string> Others = new()
    {
        // Chalice bosses that are also regular enemies in the main game (Maneater Boar in Central Yharnam...):
        // not bosses here, so they still get the target window when no bar is up.
        [101000] = "Degenerate Beast",
        [106000] = "Brainsucker",
        [127000] = "Maneater Boar",
        [218000] = "Loran Silverbeast",
        // Hunters and NPCs with a boss bar
        [6400] = "Old Hunter Henryk",
        [6500] = "Valtr, Master of the League",
        [6505] = "Valtr, Beast Eater",
        [6530] = "Yamamura the Wanderer",
        [6540] = "Younger Madaras Twin",
        [6550] = "Mensis Scholar Damian",
        [6600] = "Henriett",
        [6640] = "Defector Antal",
        [7040] = "Tomb Prospector Olek",
        [7045] = "Tomb Prospector Gremia",
        [7060] = "Beastclaw Jozef",
        [7160] = "Queen Killer",
        [7300] = "Vitus",
        [7310] = "Madman Wallar",
        [899010] = "Vileblood Hunter Alfred",
        [900020] = "The Vileblood",
        [900030] = "The Executioners",
        [900040] = "Hunter of Hunters",
        [901040] = "Nameless Tomb Prospector",
        [901060] = "Izzy's Admirer",
        [901070] = "Nameless Madman",
        [901110] = "Bone Ash Hunter Carla",
        [901150] = "Drifting Vileblood Leo",
        [901160] = "Ardeo Man",
        [901170] = "Defeated Hunter",
        [901180] = "Choir Intelligencer Edgar",
        // In the game's text but unused or never fought (kept so a bar never shows a bare number)
        [511000] = "Great One Beast",
        [802000] = "Slug Princess",
        [803000] = "Heroine Doll",
    };

    public static bool IsBoss(int nameId) => nameId > 0 && Names.ContainsKey(nameId);

    public static bool HasName(int nameId) => Names.ContainsKey(nameId) || Others.ContainsKey(nameId);

    public static string Get(int nameId) => Names.TryGetValue(nameId, out var n) || Others.TryGetValue(nameId, out n) ? n : $"Boss (name {nameId})";
}

/// <summary>Regular enemy and NPC names for the target window, keyed by NpcParam row id (Data/enemies.txt).</summary>
public static class EnemyNames
{
    private static readonly Dictionary<int, string> Names = Load();

    private static Dictionary<int, string> Load()
    {
        var map = new Dictionary<int, string>();
        var asm = System.Reflection.Assembly.GetExecutingAssembly();
        var res = asm.GetManifestResourceNames().FirstOrDefault(n => n.EndsWith(".enemies.txt"));
        if (res is null) return map;
        using var s = new StreamReader(asm.GetManifestResourceStream(res)!);
        while (s.ReadLine() is { } line)
        {
            if (line.StartsWith('#')) continue;
            var tab = line.IndexOf('\t');
            if (tab > 0 && int.TryParse(line[..tab], out var id)) map[id] = line[(tab + 1)..].Trim();
        }
        return map;
    }

    /// <summary>Name for a character: the game's own text by name id first, then the row id (exact, then rounded
    /// to 10 / 100 / 1000 after stripping chalice/map prefixes such as 310xxxxxx, then the nearest listed row of the
    /// same thousand), then the name id.</summary>
    public static string? Find(int rowId, int nameId)
    {
        if (BossNames.HasName(nameId)) return BossNames.Get(nameId);
        if (rowId > 0)
        {
            var r = rowId >= 1_000_000 ? rowId % 1_000_000 : rowId;
            foreach (var key in new[] { r, r / 10 * 10, r / 100 * 100, r / 1000 * 1000 })
                if (key > 0 && Names.TryGetValue(key, out var n)) return n;
            // Variants of a listed row in the same thousand (100020 -> the page's 100010 Scourge Beast): the nearest
            // listed row at or below it, else the first one above it.
            if (r >= 100000)
            {
                var family = r / 1000;
                var near = Names.Keys.Where(k => k / 1000 == family && k >= 100000).OrderBy(k => k <= r ? r - k : 1000 + k - r);
                foreach (var k in near) return Names[k];
            }
        }
        return nameId > 0 && Names.TryGetValue(nameId, out var byName) ? byName : null;
    }
}
