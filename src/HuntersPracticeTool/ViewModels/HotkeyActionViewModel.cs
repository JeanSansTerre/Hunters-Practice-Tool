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
        Index = Array.IndexOf(CheatsOrder, id) is var i and >= 0 ? i : CheatsOrder.Length + _next++;
    }

    /// <summary>The Cheats page lists its hotkeys in the order of the Cheats tab.</summary>
    private static readonly string[] CheatsOrder =
    {
        "Toggle.PlayerNoDead", "Toggle.NoDamage", "Toggle.PlayerExterminate", "Toggle.PlayerNoStamina", "Toggle.PlayerNoArrow", "Toggle.InfinitePoise", "Toggle.InfiniteItems",
        "Toggle.PlayerHide", "Toggle.PlayerSilence", "Toggle.AllNoDead", "Toggle.AllNoDamage", "Toggle.AllNoHit",
        "Toggle.AllNoAttack", "Toggle.AllNoMove", "Toggle.AllNoUpdateAI",
        "Toggle.NoClip", "NoClip.Up", "NoClip.Down", "Toggle.GameSpeed", "GameSpeed.Up", "GameSpeed.Down", "GameSpeed.Reset",
        "Toggle.CharSpeed", "CharSpeed.Up", "CharSpeed.Down", "Toggle.EnemySpeed", "EnemySpeed.Up", "EnemySpeed.Down",
        "Toggle.L3Jump", "Toggle.NoEvade", "Toggle.ImmuneSlowPoison", "Toggle.ImmuneRapidPoison", "Toggle.ImmuneFrenzy",
    };
    private static int _next;
    public int Index { get; }
    /// <summary>Same order as the main tabs.</summary>
    public int CategoryOrder => Array.IndexOf(Order, Category) is var i and >= 0 ? i : Order.Length;
    public static IReadOnlyList<string> Categories => Order;
    private static readonly string[] Order = { "Cheats", "Player", "Enemies", "Warps", "Items", "Menus", "Debug", "Chalices", "Game" };

    public string Id { get; }
    public string Name { get; }

    /// <summary>The main tab the action's control sits on, for grouping the Hotkeys tab.</summary>
    public string Category => Id switch
    {
        "Toggle.InfiniteItems" or "Toggle.NoEvade" or "Toggle.L3Jump" or "Toggle.InfinitePoise" or "Toggle.NoDamage"
            or "Toggle.ImmuneSlowPoison" or "Toggle.ImmuneFrenzy" or "Toggle.ImmuneRapidPoison" => "Cheats",
        _ when Id.StartsWith("Toggle.Player") || Id.StartsWith("Toggle.All") => "Cheats",
        "RefillHp" or "SetHp" or "GiveBloodBullets" or "RepairWeapon" or "BreakWeapon" or "RepairLeftWeapon" or "BreakLeftWeapon"
            or "SavePosition" or "LoadPosition" => "Player",
        _ when Id.StartsWith("BossHp.") || Id.Contains("Boss") || Id is "Toggle.TargetWindow" or "Toggle.Limbs" => "Enemies",
        "WarpCustom" or "WarpLastBoss" => "Warps",
        "GiveItem" => "Items",
        _ when Id.StartsWith("Menu.") => "Menus",
        _ when Id.StartsWith("NoClip.") || Id.StartsWith("GameSpeed.") || Id.StartsWith("CharSpeed.") || Id.StartsWith("EnemySpeed.")
            || Id is "Toggle.NoClip" or "Toggle.GameSpeed" or "Toggle.CharSpeed" or "Toggle.EnemySpeed" => "Cheats",
        "Toggle.HitboxView" => "Debug",
        "Toggle.FreeRituals" or "Chalice.OpenGates" => "Chalices",
        _ => "Game",
    };

    /// <summary>Switches and speeds, which are kept for the next run of the game. The rest needs a running game.</summary>
    public bool WorksWithGameOff => Id == "AllFlagsOff" || Id.StartsWith("Toggle.")
        || Id.StartsWith("GameSpeed.") || Id.StartsWith("CharSpeed.") || Id.StartsWith("EnemySpeed.");

    private string _conflict = "";
    /// <summary>Names of other actions on the same key ("" when none), shown in red on the Hotkeys tab.</summary>
    public string Conflict { get => _conflict; set { if (Set(ref _conflict, value)) OnPropertyChanged(nameof(HasConflict)); } }
    public bool HasConflict => _conflict.Length > 0;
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
