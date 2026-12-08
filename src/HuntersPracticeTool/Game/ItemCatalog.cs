using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Text;

namespace HuntersPracticeTool.Game;

public sealed record ItemEntry(ItemCategory Category, int Id, string Name)
{
    public override string ToString() => Category switch
    {
        // Names only (Romain); the tag tells weapons and armor apart in a search over every tab.
        ItemCategory.Weapon => $"{Name}  (weapon)",
        ItemCategory.Armor => $"{Name}  (armor)",
        _ => Name,
    };
}

/// <summary>
/// The item lists for the Items tab. Names come from the game's own text (dvdroot_ps4/msg/engus/item.msgbnd.dcx in the
/// game folder, read only) when it can be read; otherwise from the same English names built in (taken from the game's item names; the
/// game folder is only needed for another language or version).
/// </summary>
public static class ItemCatalog
{
    public static string Source { get; private set; } = "";

    public static Dictionary<ItemCategory, List<ItemEntry>> Load(string? gameFolder)
    {
        var lists = new Dictionary<ItemCategory, List<ItemEntry>>
        {
            [ItemCategory.Consumable] = Embedded("goods.txt", ItemCategory.Consumable),
            [ItemCategory.Weapon] = Embedded("weapons.txt", ItemCategory.Weapon),
            [ItemCategory.Armor] = Embedded("armor.txt", ItemCategory.Armor),
        };
        Source = "Names: built-in English names.";
        if (gameFolder is null) return lists;
        try
        {
            var game = GameNames(gameFolder, out var file);
            if (game is null)
            {
                Source = file.Length > 0
                    ? $"Names: built-in English names (no item names found in {file})."
                    : $"Names: built-in English names (no dvdroot_ps4\\msg folder in {gameFolder}).";
                return lists;
            }
            // With the game's names, list exactly what the game names (its own list is the reliable one).
            var used = 0;
            foreach (var (cat, names) in game)
            {
                var list = new List<ItemEntry>();
                foreach (var (id, n) in names.OrderBy(x => x.Key))
                {
                    if (!Usable(n)) continue;
                    if (cat == ItemCategory.Consumable && id is >= 800 and < 900) continue; // gestures
                    if (cat == ItemCategory.Weapon && id % 10000 != 0) continue;           // upgrade levels: chosen apart
                    if (cat == ItemCategory.Armor && id < 10000) continue;                 // hair styles
                    list.Add(new ItemEntry(cat, id, n.Trim()));
                }
                if (list.Count == 0) continue;
                lists[cat] = list;
                used += list.Count;
            }
            Source = $"Names: the game's own ({Path.GetFileName(file)}, {used} names).";
        }
        catch (Exception e)
        {
            Source = "Names: built-in English names (couldn't read the game's names: " + e.Message + ")";
        }
        return lists;
    }

    private static bool Usable(string n) =>
        !string.IsNullOrWhiteSpace(n) && n != "*" && !n.Contains("NOT NEEDED")
        && !(n.StartsWith("en") && n.Length > 2 && n[2..].All(char.IsDigit));

    private static List<ItemEntry> Embedded(string file, ItemCategory cat)
    {
        var asm = Assembly.GetExecutingAssembly();
        var res = asm.GetManifestResourceNames().FirstOrDefault(n => n.EndsWith("." + file));
        var list = new List<ItemEntry>();
        if (res is null) return list;
        using var s = new StreamReader(asm.GetManifestResourceStream(res)!);
        while (s.ReadLine() is { } line)
        {
            var tab = line.IndexOf('\t');
            if (tab > 0 && int.TryParse(line[..tab], out var id)) list.Add(new ItemEntry(cat, id, line[(tab + 1)..]));
        }
        return list;
    }

    // ---------- Reading the game's item names (DCX -> BND4 -> FMG), read only ----------

    private static Dictionary<ItemCategory, Dictionary<int, string>>? GameNames(string gameFolder, out string file)
    {
        file = "";
        var msg = Path.Combine(gameFolder, "dvdroot_ps4", "msg");
        if (!Directory.Exists(msg)) return null;
        var candidates = Directory.GetFiles(msg, "item*.msgbnd.dcx", SearchOption.AllDirectories)
            .OrderByDescending(f => f.Contains("engus", StringComparison.OrdinalIgnoreCase))
            .ThenBy(f => f.Length).ToList();
        if (candidates.Count == 0) { file = msg; return null; }
        file = candidates[0];
        var bnd = Dcx(File.ReadAllBytes(file));
        var result = new Dictionary<ItemCategory, Dictionary<int, string>>();
        foreach (var (name, data) in Bnd4(bnd))
        {
            var lower = name.ToLowerInvariant();
            // Japanese file names in the archive (as in DS3): アイテム名 / 武器名 / 防具名.
            ItemCategory? cat = name.Contains("アイテム名") || lower.Contains("goodsname") ? ItemCategory.Consumable
                : name.Contains("武器名") || lower.Contains("weaponname") ? ItemCategory.Weapon
                : name.Contains("防具名") || lower.Contains("protectorname") ? ItemCategory.Armor
                : null;
            if (cat is null || result.ContainsKey(cat.Value)) continue;
            result[cat.Value] = Fmg(data);
        }
        return result.Count > 0 ? result : null;
    }

    private static int BE32(byte[] b, int o) => (b[o] << 24) | (b[o + 1] << 16) | (b[o + 2] << 8) | b[o + 3];

    private static byte[] Dcx(byte[] b)
    {
        if (Encoding.ASCII.GetString(b, 0, 4) != "DCX\0") return b;
        var size = BE32(b, 0x1C);
        // The zlib stream follows the "DCA" header; find its start rather than trusting one layout.
        var dca = IndexOf(b, "DCA\0"u8.ToArray(), 0);
        var start = dca >= 0 ? dca + BE32(b, dca + 4) : 0x4C;
        using var z = new ZLibStream(new MemoryStream(b, start, b.Length - start), CompressionMode.Decompress);
        var outBuf = new byte[size];
        var read = 0;
        while (read < size)
        {
            var n = z.Read(outBuf, read, size - read);
            if (n <= 0) break;
            read += n;
        }
        return outBuf;
    }

    private static int IndexOf(byte[] b, byte[] pat, int from)
    {
        for (var i = from; i <= b.Length - pat.Length && i < 0x200; i++)
            if (b.AsSpan(i, pat.Length).SequenceEqual(pat)) return i;
        return -1;
    }

    private static IEnumerable<(string Name, byte[] Data)> Bnd4(byte[] b)
    {
        if (Encoding.ASCII.GetString(b, 0, 4) != "BND4") yield break;
        var count = BitConverter.ToInt32(b, 0x0C);
        var headerSize = (int)BitConverter.ToInt64(b, 0x20);
        var unicode = b[0x30] != 0;
        var format = b[0x31];
        for (var i = 0; i < count; i++)
        {
            var h = 0x40 + i * headerSize;
            var size = BitConverter.ToInt64(b, h + 8);
            // Layout by header size: flags(4) -1(4) size(8) [uncompressed size(8)] offset(4) [id(4)] [name(4)]
            var hasUncompressed = (format & 0x20) != 0;
            var p = h + 0x10 + (hasUncompressed ? 8 : 0);
            var offset = BitConverter.ToInt32(b, p); p += 4;
            if ((format & 0x02) != 0) p += 4; // id
            var nameOff = (format & 0x0C) != 0 ? BitConverter.ToInt32(b, p) : 0;
            var name = nameOff > 0 ? ReadString(b, nameOff, unicode) : "";
            if (offset <= 0 || size <= 0 || offset + size > b.Length) continue;
            yield return (name, b.AsSpan(offset, (int)size).ToArray());
        }
    }

    private static string ReadString(byte[] b, int o, bool unicode)
    {
        var sb = new StringBuilder();
        if (unicode)
            for (; o + 1 < b.Length; o += 2) { var c = (char)BitConverter.ToUInt16(b, o); if (c == 0) break; sb.Append(c); }
        else
            for (; o < b.Length && b[o] != 0; o++) sb.Append((char)b[o]);
        return sb.ToString();
    }

    /// <summary>FMG version 2 (64-bit): groups {index, first id, last id} and a table of string offsets.</summary>
    private static Dictionary<int, string> Fmg(byte[] b)
    {
        var d = new Dictionary<int, string>();
        var version = b[2];
        var groupCount = BitConverter.ToInt32(b, 0x0C);
        if (version >= 2)
        {
            var offsets = (int)BitConverter.ToInt64(b, 0x18);
            for (var g = 0; g < groupCount; g++)
            {
                var gh = 0x28 + g * 16;
                int index = BitConverter.ToInt32(b, gh), first = BitConverter.ToInt32(b, gh + 4), last = BitConverter.ToInt32(b, gh + 8);
                for (var id = first; id <= last; id++)
                {
                    var so = (int)BitConverter.ToInt64(b, offsets + (index + id - first) * 8);
                    if (so > 0) d[id] = ReadString(b, so, true);
                }
            }
        }
        else
        {
            var offsets = BitConverter.ToInt32(b, 0x14);
            for (var g = 0; g < groupCount; g++)
            {
                var gh = 0x1C + g * 12;
                int index = BitConverter.ToInt32(b, gh), first = BitConverter.ToInt32(b, gh + 4), last = BitConverter.ToInt32(b, gh + 8);
                for (var id = first; id <= last; id++)
                {
                    var so = BitConverter.ToInt32(b, offsets + (index + id - first) * 4);
                    if (so > 0) d[id] = ReadString(b, so, true);
                }
            }
        }
        return d;
    }
}
