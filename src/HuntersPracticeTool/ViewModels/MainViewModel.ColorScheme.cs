namespace HuntersPracticeTool.ViewModels;

/// <summary>Settings > Skins.</summary>
public sealed partial class MainViewModel
{
    public IReadOnlyList<ColorScheme> ColorSchemes => ColorScheme.All;

    public ColorScheme SelectedColorScheme
    {
        get => ColorScheme.Find(Settings.ColorScheme);
        set
        {
            if (value is null || value == SelectedColorScheme) return;
            Settings.ColorScheme = value.Id;
            Settings.Save();
            value.Apply();
            _bossWindow?.ApplyColors();
            _targetWindow?.ApplyColors();
            OnPropertyChanged();
        }
    }
}
