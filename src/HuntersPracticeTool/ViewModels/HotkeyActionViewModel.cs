using HuntersPracticeTool.Hotkeys;
using HuntersPracticeTool.Settings;

namespace HuntersPracticeTool.ViewModels;

public sealed class HotkeyActionViewModel : ViewModelBase
{
    private HotkeyBinding? _binding;
    private bool _isRecording;

    public HotkeyActionViewModel(string id, string name, Action run)
    {
        Id = id;
        Name = name;
        Run = run;
    }

    public string Id { get; }
    public string Name { get; }
    public Action Run { get; }

    public HotkeyBinding? Binding
    {
        get => _binding;
        set
        {
            _binding = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(BindingText));
        }
    }

    public bool IsRecording
    {
        get => _isRecording;
        set
        {
            if (Set(ref _isRecording, value)) OnPropertyChanged(nameof(BindingText));
        }
    }

    public string BindingText => IsRecording ? "Press a key... (Esc cancels)" : KeyNames.Describe(Binding);

    public bool Matches(KeyChord c) =>
        Binding is { Key: > 0 } b && b.Key == c.Key && b.Ctrl == c.Ctrl && b.Alt == c.Alt && b.Shift == c.Shift;
}
