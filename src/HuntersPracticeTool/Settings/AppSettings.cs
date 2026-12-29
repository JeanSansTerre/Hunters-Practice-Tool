using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace HuntersPracticeTool.Settings;

public sealed class HotkeyBinding
{
    public int Key { get; set; }          // Windows virtual-key code
    public bool Ctrl { get; set; }
    public bool Alt { get; set; }
    public bool Shift { get; set; }
}

public sealed class AppSettings
{
    /// <summary>Starts the game directly (LanternEngine: Bloodborne.exe).</summary>
    public string? GameExePath { get; set; }
    /// <summary>The port's launcher (LanternEngine: "Lantern Engine.exe").</summary>
    public string? LauncherExePath { get; set; }
    /// <summary>GitHub token for updates, encrypted for this Windows user (DPAPI).</summary>
    public string? GitHubTokenProtected { get; set; }
    public bool CheckUpdatesAtStartup { get; set; } = true;
    /// <summary>Update from the rolling "latest-test" pre-release instead of the latest release.</summary>
    public bool TestBuilds { get; set; }
    /// <summary>HP value used by "Set HP" (button and hotkey).</summary>
    public int SetHpValue { get; set; } = 1;
    /// <summary>Back + Start on an Xbox-type controller asks to close the game (A yes, B no).</summary>
    public bool GamepadCloseCombo { get; set; } = true;
    /// <summary>ColorScheme.Id; null is the default scheme.</summary>
    public string? ColorScheme { get; set; }
    public bool AlwaysOnTop { get; set; }
    /// <summary>"Only in the game", unticked by default (Romain). New name: older files hold a true nobody chose.</summary>
    public bool HotkeysOnlyInGame { get; set; }
    public bool HotkeysEnabled { get; set; } = true;
    public double? WindowLeft { get; set; }
    public double? WindowTop { get; set; }
    public double? WindowWidth { get; set; }
    public double? WindowHeight { get; set; }
    /// <summary>Layout generation the saved window size belongs to (5 = side tabs, milestone 5).</summary>
    public int LayoutVersion { get; set; }
    /// <summary>Always-on-top boss HP window.</summary>
    public bool ShowBossWindow { get; set; } = true;
    public bool ShowTargetWindow { get; set; } = true;
    public bool GatesAlwaysOpen { get; set; }
    /// <summary>New characters start in NG+7 (the game's character reset is patched while the tool runs).</summary>
    public bool StartInNgPlus7 { get; set; }
    public double? TargetWindowLeft { get; set; }
    public double? TargetWindowTop { get; set; }
    public double? TargetWindowWidth { get; set; }
    public bool BossWindowDetails { get; set; } = true;
    public bool BossWindowLimbs { get; set; } = true;
    /// <summary>No clip flying speed in m/s (Utility tab), remembered between sessions.</summary>
    public float NoClipSpeed { get; set; } = 5f;
    public double? BossWindowLeft { get; set; }
    public double? BossWindowTop { get; set; }
    /// <summary>The player's action script (dvdroot_ps4\action\script\c0000.hks), for the move tweaks.</summary>
    public string? ActionScriptPath { get; set; }
    /// <summary>The game folder (CUSA03173, holding dvdroot_ps4).</summary>
    public string? GameFolder { get; set; }
    public bool NoEvade { get; set; }
    /// <summary>The one-time c0000.hks restore has run (the tool never writes game files after it).</summary>
    public bool ScriptFileRestored { get; set; }
    /// <summary>Null until the user sets it: then the tool keeps what the game's script already does.</summary>
    public bool? L3Jump { get; set; }
    /// <summary>Boss HP window background opacity, 0.2 to 1.</summary>
    public double BossWindowOpacity { get; set; } = 0.6;
    public List<HuntersPracticeTool.Game.CustomWarp> CustomWarps { get; set; } = new();
    /// <summary>The Player tab's Save / load position, kept between sessions.</summary>
    public HuntersPracticeTool.Game.SavedPosition? Position { get; set; }
    public double? BossWindowWidth { get; set; }
    public double? BossWindowHeight { get; set; }

    /// <summary>Action id -> key. No defaults: the user picks every key.</summary>
    public Dictionary<string, HotkeyBinding> Hotkeys { get; set; } = new();

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public static string FilePath => Path.Combine(AppContext.BaseDirectory, "HuntersPracticeTool.settings.json");

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath), JsonOptions) ?? new();
        }
        catch { /* corrupt file: start fresh */ }
        return new AppSettings();
    }

    public void Save()
    {
        try { File.WriteAllText(FilePath, JsonSerializer.Serialize(this, JsonOptions)); }
        catch { /* read-only folder etc.; settings just won't persist */ }
    }
}
