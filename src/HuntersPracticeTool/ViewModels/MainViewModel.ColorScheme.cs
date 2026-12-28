using System.Windows.Media;

namespace HuntersPracticeTool.ViewModels;

/// <summary>One choice in Settings > Color scheme.</summary>
public sealed class ColorSchemeViewModel : ViewModelBase
{
    private readonly Action<ColorScheme> _choose;
    private bool _isSelected;

    public ColorSchemeViewModel(ColorScheme scheme, bool selected, Action<ColorScheme> choose)
    {
        Scheme = scheme;
        _isSelected = selected;
        _choose = choose;
        var colors = scheme.Load();
        Swatches = new[] { "Bg", "Blood", "Teal", "ActiveTab", "Accent" }.Select(k => (Brush)colors[k]).ToList();
    }

    public ColorScheme Scheme { get; }
    public string Name => Scheme.Name;
    public IReadOnlyList<Brush> Swatches { get; }

    public bool IsSelected
    {
        get => _isSelected;
        set { if (Set(ref _isSelected, value) && value) _choose(Scheme); }
    }
}

public sealed partial class MainViewModel
{
    public IReadOnlyList<ColorSchemeViewModel> ColorSchemes { get; private set; } = [];

    private void InitColorScheme()
    {
        var current = ColorScheme.Find(Settings.ColorScheme);
        current.Apply();
        ColorSchemes = ColorScheme.All.Select(s => new ColorSchemeViewModel(s, s == current, ChooseColorScheme)).ToList();
    }

    private void ChooseColorScheme(ColorScheme scheme)
    {
        Settings.ColorScheme = scheme.Id;
        Settings.Save();
        scheme.Apply();
        _bossWindow?.ApplyColors();
        _targetWindow?.ApplyColors();
    }
}
