using System.Windows;
using System.Windows.Media;

namespace HuntersPracticeTool;

/// <summary>A colour scheme: one Themes/*.xaml file. All of them define the same brush keys.</summary>
public sealed class ColorScheme(string id, string name)
{
    /// <summary>File name in Themes, and the value saved in the settings.</summary>
    public string Id { get; } = id;
    public string Name { get; } = name;

    /// <summary>The first one is the default.</summary>
    public static IReadOnlyList<ColorScheme> All { get; } =
    [
        new("OldHunters", "Old Hunters"),
        new("HuntersDream", "Hunter's Dream"),
        new("Cosmos", "Cosmos"),
        new("Cainhurst", "Cainhurst"),
        new("BloodMoon", "Blood Moon"),
    ];

    /// <summary>The scheme with this id, or the default if there is none (first start, or an edited settings file).</summary>
    public static ColorScheme Find(string? id) => All.FirstOrDefault(s => s.Id == id) ?? All[0];

    public ResourceDictionary Load() => new() { Source = new Uri($"pack://application:,,,/Themes/{Id}.xaml") };

    /// <summary>Swaps the palette for the whole app. Everything using DynamicResource follows at once.</summary>
    public void Apply() => Application.Current.Resources.MergedDictionaries[0] = Load();
}
