using System.Globalization;
using System.IO;
using System.Reflection;

namespace HuntersPracticeTool.Game;

/// <summary>A blood gem or Caryll rune the game hands out: its GemGenParam row, shape bit and GemeffectParam rows.</summary>
public sealed record GemEntry(int GenId, string Name, int ShapeMask, int[] Effects, string EffectText, bool IsRune);

/// <summary>One value a gem effect can take: a GemeffectParam row as the game defines it.</summary>
public sealed record GemEffectValue(string Type, double Value, int Id, int ExclusiveGroup, bool Negative, string Text)
{
    // The value alone ("+37.5", "+12.6%"): the effect's name is already picked above it (Romain).
    public string Short => Text.StartsWith(Type) ? Text[Type.Length..].Trim() : Text;
    public override string ToString() => Short;
}

/// <summary>
/// Gem lists built into the tool, generated from the game's GemGenParam, GemeffectParam, GemCategoryParam, ItemLotParam
/// and menu text (gem names and effects): fixed blood gems, Caryll runes (the game's body gems, what pickups give), and
/// every weapon gem effect value the game defines (the Gem maker only offers those).
/// </summary>
public static class GemCatalog
{
    public const int Radial = 1, Triangle = 2, Waning = 4, Circle = 8, Droplet = 63;

    // A plain weapon gem row (no name or effects of its own) that custom gems are made from.
    public const int MakerGenId = 124000;

    public static IReadOnlyList<GemEntry> FixedGems { get; } = LoadGems("gems_fixed.txt", rune: false);
    public static IReadOnlyList<GemEntry> Runes { get; } = LoadGems("runes.txt", rune: true);
    public static IReadOnlyList<GemEffectValue> Effects { get; } = LoadEffects();

    private static IEnumerable<string[]> Lines(string file)
    {
        var asm = Assembly.GetExecutingAssembly();
        var res = asm.GetManifestResourceNames().FirstOrDefault(n => n.EndsWith("." + file));
        if (res is null) yield break;
        using var s = new StreamReader(asm.GetManifestResourceStream(res)!);
        while (s.ReadLine() is { } line)
            if (line.Length > 0 && line[0] != '#') yield return line.Split('\t');
    }

    private static int[] Ids(string s) => s.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToArray();

    private static List<GemEntry> LoadGems(string file, bool rune)
    {
        var list = new List<GemEntry>();
        foreach (var f in Lines(file))
        {
            // gems: id, name, shape, bit, effect ids, text   runes: id, name, bit, effect ids, text
            if (rune && f.Length >= 5)
                list.Add(new GemEntry(int.Parse(f[0]), f[1], int.Parse(f[2]), Ids(f[3]), f[4], true));
            else if (!rune && f.Length >= 6)
                list.Add(new GemEntry(int.Parse(f[0]), f[1], int.Parse(f[3]), Ids(f[4]), f[5], false));
        }
        return list;
    }

    private static List<GemEffectValue> LoadEffects()
    {
        var list = new List<GemEffectValue>();
        foreach (var f in Lines("gem_effects.txt"))
            if (f.Length >= 6)
                list.Add(new GemEffectValue(f[0], double.Parse(f[1], CultureInfo.InvariantCulture), int.Parse(f[2]),
                    int.Parse(f[3]), f[4] == "1", f[5]));
        return list;
    }
}
