using HuntersPracticeTool.Game;

namespace HuntersPracticeTool.ViewModels;

public sealed class FlagViewModel : ViewModelBase
{
    private readonly Func<DebugFlagInfo, bool, bool> _write;
    private bool _isChecked;
    private bool _isAvailable;

    public FlagViewModel(DebugFlagInfo info, Func<DebugFlagInfo, bool, bool> write)
    {
        Info = info;
        _write = write;
    }

    public DebugFlagInfo Info { get; }
    public string Label => Info.Verified ? Info.Name : Info.Name + " (?)";
    public string ToolTip => Info.Description + (Info.Verified
        ? "\nConfirmed working on LanternEngine."
        : "\nNot confirmed yet in Bloodborne: please report what it does.");

    /// <summary>Bound to the checkbox. Changing it writes to the game.</summary>
    public bool IsChecked
    {
        get => _isChecked;
        set
        {
            if (_isChecked == value) return;
            if (!_write(Info, value)) { OnPropertyChanged(); return; } // write failed: snap back
            _isChecked = value;
            OnPropertyChanged();
        }
    }

    public bool IsAvailable
    {
        get => _isAvailable;
        set => Set(ref _isAvailable, value);
    }

    /// <summary>Update from the game's actual value without writing (e.g. changed from the debug menu).</summary>
    public void SyncFromGame(bool value)
    {
        if (_isChecked == value) return;
        _isChecked = value;
        OnPropertyChanged(nameof(IsChecked));
    }
}
