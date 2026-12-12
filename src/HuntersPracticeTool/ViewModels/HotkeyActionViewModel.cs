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
        Index = _next++;
    }

    private static int _next;
    public int Index { get; }
    public int CategoryOrder => Category switch { "Player" => 0, "Enemies and bosses" => 1, "Utility" => 2, "Chalices" => 3, "Warps" => 4, _ => 5 };

    public string Id { get; }
    public string Name { get; }

    /// <summary>The tab the action belongs to, for grouping the Hotkeys tab.</summary>
    public string Category => Id switch
    {
        "RefillHp" or "SetHp" or "Toggle.InfiniteItems" or "Toggle.NoEvade" or "Toggle.L3Jump" or "Toggle.InfinitePoise" or "Toggle.NoDamage" or "Toggle.ImmuneSlowPoison" or "Toggle.ImmuneFrenzy" or "Toggle.ImmuneRapidPoison" or "RepairLeftWeapon" or "BreakLeftWeapon" => "Player",
        _ when Id.StartsWith("Toggle.Player") => "Player",
        _ when Id.StartsWith("Toggle.All") || Id.StartsWith("BossHp.") || Id.Contains("Boss") || Id == "Toggle.TargetWindow" || Id == "Toggle.Limbs" || Id == "Toggle.HitboxView" => "Enemies and bosses",
        "SavePosition" or "LoadPosition" or "WarpCustom" or "WarpLastBoss" => "Warps",
        "GiveItem" => "Items",
        "GiveBloodBullets" or "RepairWeapon" or "BreakWeapon" => "Player",
        "GameSpeed.Up" or "GameSpeed.Down" or "GameSpeed.Reset" or "Menu.MessengerShop" or "Menu.InsightShop" or "Menu.SellShop" or "Menu.Storage" or "Menu.UpgradeWeapon" => "Utility",
        _ when Id.StartsWith("Menu.") || Id.StartsWith("NoClip.") || Id == "Toggle.NoClip" || Id == "Toggle.GameSpeed" || Id == "Toggle.CharSpeed" || Id.StartsWith("CharSpeed.") || Id == "Toggle.EnemySpeed" || Id.StartsWith("EnemySpeed.") => "Utility",
        "Toggle.FreeRituals" or "Chalice.OpenGates" or "FlagWatch.Start" or "FlagWatch.Show" => "Chalices",
        _ => "Game",
    };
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
