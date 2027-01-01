using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows.Threading;
using HuntersPracticeTool.Game;
using HuntersPracticeTool.Hotkeys;
using HuntersPracticeTool.Settings;
using HuntersPracticeTool.Updates;
using Microsoft.Win32;
using HuntersPracticeTool.Native;
using static HuntersPracticeTool.Native.NativeMethods;

namespace HuntersPracticeTool.ViewModels;

public sealed partial class MainViewModel : ViewModelBase, IDisposable
{
    private const int EscapeKey = 0x1B;
    private const int BackspaceKey = 0x08;
    private const int DeleteKey = 0x2E;

    private readonly GameConnection _game = new();
    private readonly InfiniteItems _infiniteItems = new();
    private readonly DispatcherTimer _tick;
    private readonly KeyboardHook _keyboard;
    private readonly CancellationTokenSource _cts = new();
    private bool _attachRunning;
    private DateTime _nextAttach = DateTime.MinValue;

    private string _statusText = "Starting...";
    private string _lastAction = "";
    private bool _isAttached;
    private string _imageBaseText = "-";
    private string _hpText = "-";
    private double _hpFraction;
    private HotkeyActionViewModel? _recording;
    private bool _infiniteItemsOn;
    private string _updateStatus = "";
    private UpdateInfo? _update;
    private bool _updating;
    private ConfirmPopup? _popup;
    private DateTime? _closeConfirmUntil;
    private bool _closing;
    private ushort _padPrev;

    public MainViewModel()
    {
        Settings = AppSettings.Load();
        SelectedColorScheme.Apply();

        foreach (var info in DebugFlagTable.All)
        {
            var vm = new FlagViewModel(info, WriteFlag);
            (info.Category switch { "Enemies" => EnemyFlags, "Everyone" => EveryoneFlags, _ => PlayerFlags }).Add(vm);
            AllFlags.Add(vm);
        }

        // Hotkey actions. No default keys: the user binds what they want.
        HotkeyActions.Add(new HotkeyActionViewModel("RefillHp", "Full HP", () => RefillHp()));
        HotkeyActions.Add(new HotkeyActionViewModel("SetHp", "Set HP (Player tab value)", () => SetHp()));
        HotkeyActions.Add(new HotkeyActionViewModel("Toggle.InfiniteItems", "Infinite items", () => InfiniteItemsOn = !InfiniteItemsOn));
        HotkeyActions.Add(new HotkeyActionViewModel("AllFlagsOff", "Disable all", DisableAllFlags));
        HotkeyActions.Add(new HotkeyActionViewModel("Quitout", "Quitout (to title screen)", () => DoQuitout()));
        HotkeyActions.Add(new HotkeyActionViewModel("CloseGame", "Close game (press twice)", OnCloseGameHotkey));
        AddMilestone2Hotkeys();
        foreach (var f in AllFlags)
            HotkeyActions.Add(new HotkeyActionViewModel("Toggle." + f.Info.Id, f.Info.Name, () => ToggleFlag(f)));

        // Hotkeys tab: one sub-tab per main tab (Romain, M5). Views stay live as later Init* methods add actions.
        foreach (var cat in HotkeyActionViewModel.Categories)
        {
            var view = new System.Windows.Data.ListCollectionView(HotkeyActions);
            view.Filter = o => o is HotkeyActionViewModel a && a.Category == cat && (!_onlyBoundHotkeys || a.Binding is { Key: > 0 });
            view.SortDescriptions.Add(new System.ComponentModel.SortDescription(nameof(HotkeyActionViewModel.Index), System.ComponentModel.ListSortDirection.Ascending));
            HotkeyTabs.Add(new HotkeyTab(cat, view));
        }

        MigrateStartPaths();
        StartGameCommand = new RelayCommand(() => Start(launcher: false), () => !IsAttached);
        StartLauncherCommand = new RelayCommand(() => Start(launcher: true)); // usable while the game runs
        BrowseGameCommand = new RelayCommand(() => Browse(launcher: false));
        BrowseLauncherCommand = new RelayCommand(() => Browse(launcher: true));
        CheckUpdatesCommand = new RelayCommand(() => _ = CheckUpdatesAsync(userAsked: true), () => !_updating);
        InstallUpdateCommand = new RelayCommand(() => _ = InstallUpdateAsync(), () => _update is not null && !_updating);
        RefillHpCommand = new RelayCommand(() => RefillHp(), () => IsAttached);
        SetHpCommand = new RelayCommand(() => SetHp(), () => IsAttached);
        AllFlagsOffCommand = new RelayCommand(DisableAllFlags);
        CloseGameCommand = new RelayCommand(CloseGameFromTool, () => IsAttached && !_closing);
        QuitoutCommand = new RelayCommand(() => DoQuitout(), () => IsAttached);
        RecordHotkeyCommand = new RelayCommand(p => StartRecording(p as HotkeyActionViewModel));
        ClearHotkeyCommand = new RelayCommand(p => ClearHotkey(p as HotkeyActionViewModel));
        OpenSettingsFolderCommand = new RelayCommand(() =>
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{AppSettings.FilePath}\"") { UseShellExecute = true }));

        InitMilestone2();
        InitItems();
        ApplySavedHotkeys();

        _keyboard = new KeyboardHook();
        _keyboard.KeyPressed += OnKeyPressed;
        if (!_keyboard.IsInstalled) LastAction = "Warning: global hotkeys could not be installed.";

        _tick = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(100) };
        _tick.Tick += (_, _) => Tick();
        _tick.Start();

        if (Settings.CheckUpdatesAtStartup) _ = CheckUpdatesAsync(userAsked: false);
    }

    // ---------- Bindable state ----------

    public AppSettings Settings { get; }
    public string Version
    {
        get
        {
            var asm = typeof(MainViewModel).Assembly;
            var v = "v" + (asm.GetName().Version?.ToString(3) ?? "?");
            // InformationalVersion is "x.y.z+<commit sha>" when built from git.
            var info = (System.Reflection.AssemblyInformationalVersionAttribute?)Attribute.GetCustomAttribute(
                asm, typeof(System.Reflection.AssemblyInformationalVersionAttribute));
            var plus = info?.InformationalVersion.IndexOf('+') ?? -1;
            if (plus >= 0 && info!.InformationalVersion.Length >= plus + 8)
                v += " (" + info.InformationalVersion.Substring(plus + 1, 7) + ")";
            return v;
        }
    }

    public ObservableCollection<FlagViewModel> PlayerFlags { get; } = new();
    /// <summary>Cheats tab, You: these four, then poise/items/no damage, then stealth (Romain, M5).</summary>
    public IEnumerable<FlagViewModel> PlayerFlagsNoDeath => PlayerFlags.Where(f => f.Info.Id == "PlayerNoDead");
    public IEnumerable<FlagViewModel> PlayerFlagsTop => PlayerFlags.Where(f => f.Info.Id is not ("PlayerNoDead" or "PlayerHide" or "PlayerSilence"));
    public IEnumerable<FlagViewModel> PlayerFlagsStealth => PlayerFlags.Where(f => f.Info.Id is "PlayerHide" or "PlayerSilence");
    public ObservableCollection<FlagViewModel> EnemyFlags { get; } = new();
    public ObservableCollection<FlagViewModel> EveryoneFlags { get; } = new();
    public List<FlagViewModel> AllFlags { get; } = new();
    public ObservableCollection<HotkeyActionViewModel> HotkeyActions { get; } = new();
    public List<HotkeyTab> HotkeyTabs { get; } = new();
    public sealed record HotkeyTab(string Name, System.Windows.Data.ListCollectionView View);

    public RelayCommand StartGameCommand { get; }
    public RelayCommand BrowseGameCommand { get; }
    public RelayCommand StartLauncherCommand { get; }
    public RelayCommand BrowseLauncherCommand { get; }
    public RelayCommand CheckUpdatesCommand { get; }
    public RelayCommand InstallUpdateCommand { get; }
    public RelayCommand RefillHpCommand { get; }
    public RelayCommand SetHpCommand { get; }

    public string SetHpValue
    {
        get => Settings.SetHpValue.ToString();
        set
        {
            if (int.TryParse(value, out var v) && v >= 1 && v <= 9999) { Settings.SetHpValue = v; Settings.Save(); }
            OnPropertyChanged();
        }
    }
    public RelayCommand AllFlagsOffCommand { get; }
    public RelayCommand CloseGameCommand { get; }
    public RelayCommand QuitoutCommand { get; }
    public RelayCommand RecordHotkeyCommand { get; }
    public RelayCommand ClearHotkeyCommand { get; }
    public RelayCommand OpenSettingsFolderCommand { get; }

    public string StatusText { get => _statusText; private set => Set(ref _statusText, value); }
    private string _statusDetail = "";
    /// <summary>Hover text of the status line: the full connection and action script details.</summary>
    public string StatusDetail { get => _statusDetail; private set => Set(ref _statusDetail, value); }
    public string LastAction { get => _lastAction; private set => Set(ref _lastAction, value); }
    public bool IsAttached { get => _isAttached; private set => Set(ref _isAttached, value); }
    public string ImageBaseText { get => _imageBaseText; private set => Set(ref _imageBaseText, value); }
    public string HpText { get => _hpText; private set => Set(ref _hpText, value); }
    public double HpFraction { get => _hpFraction; private set => Set(ref _hpFraction, value); }

    public string GameExePath => Settings.GameExePath ?? "(not set)";
    public string LauncherExePath => Settings.LauncherExePath ?? "(not set)";

    public bool InfiniteItemsOn
    {
        get => _infiniteItemsOn;
        set
        {
            if (value == _infiniteItemsOn) return;
            // Before a save is loaded there is no item table yet: TickKeepCheats turns it on then.
            if (value && FirstLoadDone && _game.IsAttached)
            {
                var error = _infiniteItems.Enable(_game);
                if (error is not null) { LastAction = "Infinite items: " + error; OnPropertyChanged(); return; }
            }
            else if (!value) _infiniteItems.Disable(_game);
            _infiniteItemsOn = value;
            LastAction = "Infinite items: " + (value ? "ON" : "OFF") + (value && !FirstLoadDone ? " (applies once a save is loaded)" : "");
            OnPropertyChanged();
        }
    }

    public string UpdateStatus
    {
        get => _updateStatus;
        private set { if (Set(ref _updateStatus, value) && _updating) LastAction = value; }
    }
    public bool UpdateAvailable => _update is not null;
    public bool NoUpdateAvailable => _update is null;
    public string UpdateButtonText => _update is null ? "" : $"Update to {_update.Version.ToString(3)}";

    public bool GamepadCloseCombo
    {
        get => Settings.GamepadCloseCombo;
        set { Settings.GamepadCloseCombo = value; Settings.Save(); OnPropertyChanged(); }
    }

    public bool TestBuilds
    {
        get => Settings.TestBuilds;
        set { Settings.TestBuilds = value; Settings.Save(); OnPropertyChanged(); _update = null; OnPropertyChanged(nameof(UpdateAvailable)); OnPropertyChanged(nameof(NoUpdateAvailable)); OnPropertyChanged(nameof(UpdateButtonText)); _ = CheckUpdatesAsync(userAsked: true); }
    }

    public bool CheckUpdatesAtStartup
    {
        get => Settings.CheckUpdatesAtStartup;
        set { Settings.CheckUpdatesAtStartup = value; Settings.Save(); OnPropertyChanged(); }
    }

    public bool AlwaysOnTop
    {
        get => Settings.AlwaysOnTop;
        set { Settings.AlwaysOnTop = value; Settings.Save(); OnPropertyChanged(); }
    }

    public bool HotkeysEnabled
    {
        get => Settings.HotkeysEnabled;
        set { Settings.HotkeysEnabled = value; Settings.Save(); OnPropertyChanged(); }
    }

    public bool HotkeysOnlyInGame
    {
        get => Settings.HotkeysOnlyInGame;
        set { Settings.HotkeysOnlyInGame = value; Settings.Save(); OnPropertyChanged(); }
    }

    // ---------- Main loop ----------

    /// <summary>Header of the tab on screen, "" while the window is minimized. Values only a tab shows are read from the
    /// game only while it is open, to keep the tool light (Romain). Cheats and overlay windows don't depend on it.</summary>
    public string ActiveTab { get; set; } = "";

    private void Tick()
    {
        PollGamepad();
        if (_closeConfirmUntil is { } until && DateTime.UtcNow > until) CancelClose();
        if (_attachRunning) return;

        if (!_game.IsAttached)
        {
            if (IsAttached) OnDetached();
            if (DateTime.UtcNow >= _nextAttach) BeginAttach();
            return;
        }

        _game.BeginTick();
        var p = _game.ReadPlayer();
        if (p.Valid)
        {
            var hpPlausible = p.MaxHp > 0 && p.MaxHp < 100000;
            HpText = hpPlausible ? $"{p.Hp} / {p.MaxHp}" : p.Hp.ToString();
            HpFraction = hpPlausible ? Math.Clamp((double)p.Hp / p.MaxHp, 0, 1) : 0;
        }
        else
        {
            HpText = "(no character loaded)";
            HpFraction = 0;
        }

        _characterLoaded = p.Valid;
        if (ActiveTab == "Player") TickLiveBoxes(p);
        TickKeepCheats(p.Valid);
        TickMilestone2();
        TickChalices();
        TickNewGameCycle();
    }

    private void BeginAttach()
    {
        _attachRunning = true;
        Task.Run(() =>
        {
            try { _game.TryAttach(_cts.Token); }
            catch (OperationCanceledException) { }
            catch (Exception ex) { Debug.WriteLine(ex); }
        }).ContinueWith(_ =>
        {
            _attachRunning = false;
            _nextAttach = DateTime.UtcNow.AddSeconds(2);
            StatusText = _game.IsAttached ? "Attached to the game" : _game.StatusText;
            StatusDetail = _game.StatusText;
            if (_game.IsAttached) OnAttached();
        }, TaskScheduler.FromCurrentSynchronizationContext());
    }

    private void OnAttached()
    {
        IsAttached = true;
        ImageBaseText = $"0x{_game.ImageBase:X}";
        if (StartInNgPlus7 && ApplyNewGameCycle(true) is { } cycleStatus) UtilityStatus = cycleStatus;
        CommandManagerInvalidate();
    }

    private void OnDetached()
    {
        _game.Detach();
        _infiniteItems.Forget();
        ResetKeepCheats();
        IsAttached = false;
        StatusText = "Game closed. Waiting for it to start...";
        StatusDetail = StatusText;
        ImageBaseText = "-";
        HpText = "-";
        HpFraction = 0;
        DetachMilestone2();
        DetachPlayerTools();
        DetachChalices();
        DetachItems();
        CommandManagerInvalidate();
    }

    private static void CommandManagerInvalidate() => System.Windows.Input.CommandManager.InvalidateRequerySuggested();

    // ---------- Actions ----------

    private bool WriteFlag(DebugFlagInfo info, bool value)
    {
        // With the game off the tick is kept, and written once a character is loaded.
        var ok = _game.WriteFlag(info, value) || !_game.IsAttached;
        LastAction = ok ? $"{info.Name}: {(value ? "ON" : "OFF")}{WhenGameRuns}" : $"Could not change {info.Name}";
        return ok;
    }

    private void ToggleFlag(FlagViewModel f) => f.IsChecked = !f.IsChecked;

    /// <summary>Every switch that makes a fight or a run different from the normal game. Add new cheats here. Left alone:
    /// button changes (jump on L3, no roll), windows, debug views, chalice helpers and the NG+7 start.</summary>
    private void DisableAllFlags()
    {
        foreach (var f in AllFlags) if (f.IsChecked) f.IsChecked = false;
        NoDamage = false;
        InfinitePoise = false;
        InfiniteItemsOn = false;
        ImmuneSlowPoison = ImmuneRapidPoison = ImmuneFrenzy = false;
        BossesCantDie = false;
        BossesRefillHp = false;
        ShadowsHpSetup = false;
        for (var phase = 0; phase < GameConnection.RomPhases; phase++) SetKillRomSpiders(phase, false);
        RepeatAction = false;
        NoClip = false;
        GameSpeedOn = CharSpeedOn = EnemySpeedOn = false;
        LastAction = "All cheats off";
    }

    private void SetHp()
    {
        var v = _game.SetHp(Settings.SetHpValue);
        LastAction = v > 0 ? $"HP set to {v}" : "Could not set HP (no character loaded?)";
    }

    private bool RefillHp()
    {
        var ok = _game.RefillHp();
        LastAction = ok ? "Full HP" : "Could not set full HP (no character loaded?)";
        return ok;
    }

    private void MigrateStartPaths()
    {
        // Builds up to 0.1.4 had one path; on LanternEngine it was usually the launcher.
        if (Settings.LauncherExePath is null && Settings.GameExePath is { } p
            && Path.GetFileName(p).Equals("Lantern Engine.exe", StringComparison.OrdinalIgnoreCase))
        {
            Settings.LauncherExePath = p;
            var game = Path.Combine(Path.GetDirectoryName(p)!, "Bloodborne.exe");
            Settings.GameExePath = File.Exists(game) ? game : null;
            Settings.Save();
        }
    }

    private void Start(bool launcher)
    {
        var path = launcher ? Settings.LauncherExePath : Settings.GameExePath;
        if (path is null || !File.Exists(path))
        {
            if (!Browse(launcher)) return;
            path = launcher ? Settings.LauncherExePath : Settings.GameExePath;
        }
        try
        {
            Process.Start(new ProcessStartInfo(path!) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(path!)! });
            LastAction = launcher ? "Launcher started." : "Game started. The tool attaches by itself once it is running.";
            _nextAttach = DateTime.UtcNow.AddSeconds(3);
        }
        catch (Exception ex)
        {
            LastAction = "Could not start it: " + ex.Message;
        }
    }

    private bool Browse(bool launcher)
    {
        var current = launcher ? Settings.LauncherExePath : Settings.GameExePath;
        var other = launcher ? Settings.GameExePath : Settings.LauncherExePath;
        var dlg = new OpenFileDialog
        {
            Title = launcher ? "Pick the launcher (LanternEngine: Lantern Engine.exe, Mrsuss60: BloodborneLauncher.exe)"
                             : "Pick what starts the game directly (LanternEngine: Bloodborne.exe, Mrsuss60: run.bat)",
            Filter = "Programs and scripts (*.exe;*.bat;*.cmd)|*.exe;*.bat;*.cmd",
            FileName = launcher ? "Lantern Engine.exe" : "Bloodborne.exe",
        };
        var dir = Path.GetDirectoryName(current ?? other ?? "");
        if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir)) dlg.InitialDirectory = dir;
        if (dlg.ShowDialog() != true) return false;

        if (launcher) Settings.LauncherExePath = dlg.FileName; else Settings.GameExePath = dlg.FileName;
        // Fill in the other one when it sits in the same folder (LanternEngine ships both).
        var folder = Path.GetDirectoryName(dlg.FileName)!;
        var sibling = Path.Combine(folder, launcher ? "Bloodborne.exe" : "Lantern Engine.exe");
        if (File.Exists(sibling))
        {
            if (launcher && Settings.GameExePath is null) Settings.GameExePath = sibling;
            if (!launcher && Settings.LauncherExePath is null) Settings.LauncherExePath = sibling;
        }
        Settings.Save();
        OnPropertyChanged(nameof(GameExePath));
        OnPropertyChanged(nameof(LauncherExePath));
        return true;
    }

    // ---------- Updates ----------

    private async Task CheckUpdatesAsync(bool userAsked)
    {
        var token = Updater.UnprotectToken(Settings.GitHubTokenProtected);
        _updating = true;
        CommandManagerInvalidate();
        if (userAsked) UpdateStatus = "Checking...";
        try
        {
            var info = await Updater.CheckAsync(token, Settings.TestBuilds, _cts.Token);
            var current = Updater.CurrentVersion;
            _update = info.Version > new Version(current.Major, current.Minor, Math.Max(current.Build, 0)) ? info : null;
            UpdateStatus = _update is null
                ? $"You have the latest build ({current.ToString(3)})."
                : $"Build {info.Version.ToString(3)} is available.";
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _update = null;
            if (userAsked) UpdateStatus = "Update check failed: " + ex.Message;
        }
        finally
        {
            _updating = false;
            OnPropertyChanged(nameof(UpdateAvailable));
            OnPropertyChanged(nameof(NoUpdateAvailable));
            OnPropertyChanged(nameof(UpdateButtonText));
            if (userAsked) LastAction = UpdateStatus;
            CommandManagerInvalidate();
        }
    }

    private async Task InstallUpdateAsync()
    {
        var token = Updater.UnprotectToken(Settings.GitHubTokenProtected);
        if (_update is null) return;
        _updating = true;
        CommandManagerInvalidate();
        try
        {
            Settings.Save();
            var progress = new Progress<double>(f => UpdateStatus = $"Downloading build {_update.Version.ToString(3)}... {f:P0}");
            await Updater.DownloadAndRestartAsync(token, _update, Settings.TestBuilds, progress, _cts.Token);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            UpdateStatus = "Update failed: " + ex.Message;
            _updating = false;
            CommandManagerInvalidate();
        }
    }

    // ---------- Close game ----------

    private string CloseHotkeyText =>
        HotkeyActions.FirstOrDefault(a => a.Id == "CloseGame")?.Binding is { Key: > 0 } b ? KeyNames.Describe(b) : "";

    private void AskCloseGame()
    {
        if (!IsAttached || _closing) return;
        var keys = new List<string>();
        if (CloseHotkeyText.Length > 0) keys.Add(CloseHotkeyText + " again");
        if (GamepadCloseCombo) keys.Add("A");
        var how = keys.Count > 0 ? "Press " + string.Join(" or ", keys) + " to close it." : "";
        var cancel = GamepadCloseCombo ? "B or wait 5 s to cancel." : "Wait 5 s to cancel.";
        _popup ??= new ConfirmPopup();
        _popup.Ask("Close the game?", (how + " " + cancel).Trim());
        _closeConfirmUntil = DateTime.UtcNow.AddSeconds(5);
    }

    private void CancelClose()
    {
        _closeConfirmUntil = null;
        _popup?.Hide();
    }

    private async void ConfirmClose()
    {
        CancelClose();
        if (_closing) return;
        _closing = true;
        CommandManagerInvalidate();
        LastAction = "Closing the game...";
        try
        {
            var found = await GameConnection.CloseGameAsync(TimeSpan.FromSeconds(8));
            LastAction = found ? "Game closed." : "Game was not running.";
        }
        catch (Exception ex) { LastAction = "Could not close the game: " + ex.Message; }
        finally { _closing = false; CommandManagerInvalidate(); }
    }

    private void DoQuitout()
    {
        CancelClose();
        LastAction = _game.Quitout() ? "Quitout: back to the title screen." : "Quitout failed (no game loaded?)";
    }

    private void OnCloseGameHotkey()
    {
        if (_closeConfirmUntil is not null) ConfirmClose();
        else AskCloseGame();
    }

    private void CloseGameFromTool()
    {
        var answer = System.Windows.MessageBox.Show(System.Windows.Application.Current.MainWindow!,
            "Close the game?", "Hunter's Practice Tool", System.Windows.MessageBoxButton.YesNo, System.Windows.MessageBoxImage.Question);
        if (answer == System.Windows.MessageBoxResult.Yes) ConfirmClose();
    }

    private void PollGamepad()
    {
        if (!GamepadCloseCombo || !IsAttached) { _padPrev = 0; return; }
        var now = XInput.HeldButtons();
        bool Pressed(ushort b) => (now & b) == b && (_padPrev & b) != b;
        const ushort combo = XInput.Back | XInput.Start;
        if (_closeConfirmUntil is not null)
        {
            if (Pressed(XInput.A)) ConfirmClose();
            else if (Pressed(XInput.B)) CancelClose();
        }
        else if (Pressed(combo))
        {
            AskCloseGame();
        }
        _padPrev = now;
    }

    // ---------- Hotkeys ----------

    private void StartRecording(HotkeyActionViewModel? action)
    {
        if (action is null) return;
        if (_recording is not null) _recording.IsRecording = false;
        _recording = action;
        action.IsRecording = true;
    }

    private void ClearHotkey(HotkeyActionViewModel? action)
    {
        if (action is null) return;
        action.Binding = null;
        Settings.Hotkeys.Remove(action.Id);
        Settings.Save();
        UpdateHotkeyConflicts();
    }

    /// <summary>Old action id -> new id, for actions renamed between versions, so saved keys follow them.</summary>
    private static readonly Dictionary<string, string> RenamedHotkeys = new()
    {
        ["BossHp.Shadows"] = "Toggle.BossShadowsHp", // was a button
    };

    /// <summary>
    /// Gives every action its saved key. Must run after ALL actions are registered: it used to run before the
    /// Items/Player/Chalices actions existed, so keys bound to those (everything added since milestone 2)
    /// were saved but never loaded back (Romain: "my hotkeys kept getting removed").
    /// Saved keys whose action no longer exists stay in the file untouched.
    /// </summary>
    private void ApplySavedHotkeys()
    {
        foreach (var (oldId, newId) in RenamedHotkeys)
            if (Settings.Hotkeys.Remove(oldId, out var moved)) Settings.Hotkeys.TryAdd(newId, moved);
        foreach (var a in HotkeyActions)
            if (Settings.Hotkeys.TryGetValue(a.Id, out var b)) a.Binding = b;
        // A key saved for both No clip and its 1.5 m steps would switch it on and drop you: No clip keeps the key.
        if (HotkeyActions.FirstOrDefault(a => a.Id == "Toggle.NoClip")?.Binding is { Key: > 0 } noClip)
            foreach (var step in HotkeyActions.Where(a => a.Id is "NoClip.Up" or "NoClip.Down"
                && a.Matches(new KeyChord(noClip.Key, noClip.Ctrl, noClip.Alt, noClip.Shift))).ToList())
                ClearHotkey(step);
        UpdateHotkeyConflicts();
    }

    /// <summary>
    /// Marks actions that share a key. Recording a key already clears the old owner, but keys saved while some
    /// actions weren't loaded (the bug above) can still sit on two actions: both run, so show it.
    /// </summary>
    private bool _onlyBoundHotkeys;
    /// <summary>Hotkeys tab filter: hide actions that have no key.</summary>
    public bool OnlyBoundHotkeys
    {
        get => _onlyBoundHotkeys;
        set
        {
            if (!Set(ref _onlyBoundHotkeys, value)) return;
            foreach (var t in HotkeyTabs) t.View.Refresh();
        }
    }

    private void UpdateHotkeyConflicts()
    {
        foreach (var a in HotkeyActions)
        {
            var others = a.Binding is { Key: > 0 } b
                ? HotkeyActions.Where(o => o != a && o.Binding is { Key: > 0 } ob && ob.Key == b.Key && ob.Ctrl == b.Ctrl && ob.Alt == b.Alt && ob.Shift == b.Shift).Select(o => o.Name).ToList()
                : new List<string>();
            a.Conflict = others.Count > 0 ? "Same key as: " + string.Join(", ", others) : "";
        }
    }

    private void OnKeyPressed(KeyChord chord)
    {
        if (_recording is { } rec)
        {
            rec.IsRecording = false;
            _recording = null;
            if (chord.Key == EscapeKey) return;
            if (chord.Key is BackspaceKey or DeleteKey && !chord.Ctrl && !chord.Alt && !chord.Shift)
            {
                ClearHotkey(rec);
                return;
            }
            var binding = new HotkeyBinding { Key = chord.Key, Ctrl = chord.Ctrl, Alt = chord.Alt, Shift = chord.Shift };
            // One key per action: unbind anything else using this chord.
            foreach (var other in HotkeyActions.Where(a => a != rec && a.Matches(chord)).ToList())
                ClearHotkey(other);
            rec.Binding = binding;
            Settings.Hotkeys[rec.Id] = binding;
            Settings.Save();
            UpdateHotkeyConflicts();
            return;
        }

        if (!HotkeysEnabled) return;
        GetWindowThreadProcessId(GetForegroundWindow(), out var pid);
        var gameInFront = pid != 0 && pid == (uint)_game.ProcessId;
        var toolInFront = pid == (uint)Environment.ProcessId;
        if (HotkeysOnlyInGame && !gameInFront && !toolInFront) return;
        if (toolInFront && TypesText(chord)) return;

        // With the game off, only what can be set beforehand (Romain): the cheats and other switches.
        foreach (var a in HotkeyActions.Where(a => a.Matches(chord) && (IsAttached || a.WorksWithGameOff)))
            a.Run();
    }

    /// <summary>The key goes into one of the tool's own text boxes (a number, a search), so it isn't a hotkey.</summary>
    private static bool TypesText(KeyChord chord) =>
        System.Windows.Input.Keyboard.FocusedElement is System.Windows.Controls.Primitives.TextBoxBase { IsReadOnly: false }
        && !chord.Ctrl && !chord.Alt && chord.Key is not (>= 0x70 and <= 0x87); // F1 to F24

    public void Dispose()
    {
        _cts.Cancel();
        _tick.Stop();
        _popup?.Close();
        DisposeItems();
        DisposeMilestone2();
        DisposeNewGameCycle();
        _keyboard.Dispose();
        if (_infiniteItemsOn) _infiniteItems.Disable(_game);
        if (_freeRituals) _chalices.DisableFreeRituals(_game);
        _game.Dispose();
        Settings.Save();
    }
}
