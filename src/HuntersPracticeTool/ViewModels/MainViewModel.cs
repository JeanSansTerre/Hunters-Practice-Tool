using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Media;
using System.Windows.Threading;
using HuntersPracticeTool.Game;
using HuntersPracticeTool.Hotkeys;
using HuntersPracticeTool.Settings;
using Microsoft.Win32;
using static HuntersPracticeTool.Native.NativeMethods;

namespace HuntersPracticeTool.ViewModels;

public sealed class MainViewModel : ViewModelBase, IDisposable
{
    private const int EscapeKey = 0x1B;
    private const int BackspaceKey = 0x08;
    private const int DeleteKey = 0x2E;

    private readonly GameConnection _game = new();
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
    private string _staminaText = "-";
    private string _positionText = "-";
    private HotkeyActionViewModel? _recording;

    public MainViewModel()
    {
        Settings = AppSettings.Load();

        foreach (var info in DebugFlagTable.All)
        {
            var vm = new FlagViewModel(info, WriteFlag);
            (info.Category == "Enemies" ? EnemyFlags : PlayerFlags).Add(vm);
            AllFlags.Add(vm);
        }

        // Hotkey actions. No default keys: the user binds what they want.
        HotkeyActions.Add(new HotkeyActionViewModel("RefillHp", "Refill HP", () => RefillHp()));
        HotkeyActions.Add(new HotkeyActionViewModel("AllFlagsOff", "Turn every cheat off", DisableAllFlags));
        foreach (var f in AllFlags)
            HotkeyActions.Add(new HotkeyActionViewModel("Toggle." + f.Info.Id, "Toggle: " + f.Info.Name, () => ToggleFlag(f)));
        foreach (var a in HotkeyActions)
            if (Settings.Hotkeys.TryGetValue(a.Id, out var b)) a.Binding = b;

        StartGameCommand = new RelayCommand(StartGame, () => !IsAttached);
        BrowseGameCommand = new RelayCommand(() => BrowseGame());
        RefillHpCommand = new RelayCommand(() => RefillHp(), () => IsAttached);
        AllFlagsOffCommand = new RelayCommand(DisableAllFlags, () => IsAttached);
        RecordHotkeyCommand = new RelayCommand(p => StartRecording(p as HotkeyActionViewModel));
        ClearHotkeyCommand = new RelayCommand(p => ClearHotkey(p as HotkeyActionViewModel));
        OpenSettingsFolderCommand = new RelayCommand(() =>
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{AppSettings.FilePath}\"") { UseShellExecute = true }));

        _keyboard = new KeyboardHook();
        _keyboard.KeyPressed += OnKeyPressed;
        if (!_keyboard.IsInstalled) LastAction = "Warning: global hotkeys could not be installed.";

        _tick = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(100) };
        _tick.Tick += (_, _) => Tick();
        _tick.Start();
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
    public ObservableCollection<FlagViewModel> EnemyFlags { get; } = new();
    public List<FlagViewModel> AllFlags { get; } = new();
    public ObservableCollection<HotkeyActionViewModel> HotkeyActions { get; } = new();

    public RelayCommand StartGameCommand { get; }
    public RelayCommand BrowseGameCommand { get; }
    public RelayCommand RefillHpCommand { get; }
    public RelayCommand AllFlagsOffCommand { get; }
    public RelayCommand RecordHotkeyCommand { get; }
    public RelayCommand ClearHotkeyCommand { get; }
    public RelayCommand OpenSettingsFolderCommand { get; }

    public string StatusText { get => _statusText; private set => Set(ref _statusText, value); }
    public string LastAction { get => _lastAction; private set => Set(ref _lastAction, value); }
    public bool IsAttached { get => _isAttached; private set => Set(ref _isAttached, value); }
    public string ImageBaseText { get => _imageBaseText; private set => Set(ref _imageBaseText, value); }
    public string HpText { get => _hpText; private set => Set(ref _hpText, value); }
    public double HpFraction { get => _hpFraction; private set => Set(ref _hpFraction, value); }
    public string StaminaText { get => _staminaText; private set => Set(ref _staminaText, value); }
    public string PositionText { get => _positionText; private set => Set(ref _positionText, value); }

    public string GameExePath
    {
        get => Settings.GameExePath ?? "(not set)";
        private set { Settings.GameExePath = value; Settings.Save(); OnPropertyChanged(); }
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

    public bool HotkeysOnlyWhenGameFocused
    {
        get => Settings.HotkeysOnlyWhenGameFocused;
        set { Settings.HotkeysOnlyWhenGameFocused = value; Settings.Save(); OnPropertyChanged(); }
    }

    public bool SoundOnHotkey
    {
        get => Settings.SoundOnHotkey;
        set { Settings.SoundOnHotkey = value; Settings.Save(); OnPropertyChanged(); }
    }

    // ---------- Main loop ----------

    private void Tick()
    {
        if (_attachRunning) return;

        if (!_game.IsAttached)
        {
            if (IsAttached) OnDetached();
            if (DateTime.UtcNow >= _nextAttach) BeginAttach();
            return;
        }

        var p = _game.ReadPlayer();
        if (p.Valid)
        {
            var hpPlausible = p.MaxHp > 0 && p.MaxHp < 100000;
            HpText = hpPlausible ? $"{p.Hp} / {p.MaxHp}" : p.Hp.ToString();
            HpFraction = hpPlausible ? Math.Clamp((double)p.Hp / p.MaxHp, 0, 1) : 0;
            StaminaText = $"{p.Stamina} / {p.MaxStamina}";
            PositionText = p.HasPosition ? $"{p.X:F2}, {p.Y:F2}, {p.Z:F2}" : "-";
        }
        else
        {
            HpText = "(no character loaded)";
            HpFraction = 0;
            StaminaText = "-";
            PositionText = "-";
        }

        foreach (var f in AllFlags)
            if (_game.TryReadFlag(f.Info, out var on)) f.SyncFromGame(on);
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
            StatusText = _game.StatusText;
            if (_game.IsAttached) OnAttached();
        }, TaskScheduler.FromCurrentSynchronizationContext());
    }

    private void OnAttached()
    {
        IsAttached = true;
        ImageBaseText = $"0x{_game.ImageBase:X}";
        foreach (var f in AllFlags) f.IsAvailable = true;
        CommandManagerInvalidate();
    }

    private void OnDetached()
    {
        _game.Detach();
        IsAttached = false;
        StatusText = "Game closed. Waiting for it to start...";
        ImageBaseText = "-";
        HpText = StaminaText = PositionText = "-";
        HpFraction = 0;
        foreach (var f in AllFlags) { f.IsAvailable = false; f.SyncFromGame(false); }
        CommandManagerInvalidate();
    }

    private static void CommandManagerInvalidate() => System.Windows.Input.CommandManager.InvalidateRequerySuggested();

    // ---------- Actions ----------

    private bool WriteFlag(DebugFlagInfo info, bool value)
    {
        var ok = _game.WriteFlag(info, value);
        LastAction = ok ? $"{info.Name}: {(value ? "ON" : "OFF")}" : $"Could not change {info.Name} (game not attached?)";
        return ok;
    }

    private void ToggleFlag(FlagViewModel f)
    {
        if (!IsAttached) return;
        f.IsChecked = !f.IsChecked;
        PlayToggleSound(f.IsChecked);
    }

    private void DisableAllFlags()
    {
        foreach (var f in AllFlags) if (f.IsChecked) f.IsChecked = false;
        LastAction = "Every cheat turned off";
    }

    private bool RefillHp()
    {
        var ok = _game.RefillHp();
        LastAction = ok ? "HP refilled" : "Could not refill HP (no character loaded?)";
        return ok;
    }

    private void StartGame()
    {
        if (Settings.GameExePath is null || !File.Exists(Settings.GameExePath))
        {
            if (!BrowseGame()) return;
        }
        try
        {
            Process.Start(new ProcessStartInfo(Settings.GameExePath!)
            {
                UseShellExecute = true,
                WorkingDirectory = Path.GetDirectoryName(Settings.GameExePath!)!,
            });
            LastAction = "Game started. The tool attaches by itself once it is running.";
            _nextAttach = DateTime.UtcNow.AddSeconds(3);
        }
        catch (Exception ex)
        {
            LastAction = "Could not start the game: " + ex.Message;
        }
    }

    private bool BrowseGame()
    {
        var dlg = new OpenFileDialog
        {
            Title = "Pick the exe you normally use to start Bloodborne (e.g. LanternEngine's launcher)",
            Filter = "Programs (*.exe)|*.exe",
        };
        if (Settings.GameExePath is { } old && Directory.Exists(Path.GetDirectoryName(old)))
            dlg.InitialDirectory = Path.GetDirectoryName(old);
        if (dlg.ShowDialog() != true) return false;
        GameExePath = dlg.FileName;
        return true;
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
            return;
        }

        if (!HotkeysEnabled || !IsAttached) return;
        if (HotkeysOnlyWhenGameFocused && !GameIsFocused()) return;

        foreach (var a in HotkeyActions.Where(a => a.Matches(chord)))
            a.Run();
    }

    private bool GameIsFocused()
    {
        GetWindowThreadProcessId(GetForegroundWindow(), out var pid);
        return pid != 0 && pid == (uint)_game.ProcessId;
    }

    private void PlayToggleSound(bool on)
    {
        if (!SoundOnHotkey) return;
        (on ? SystemSounds.Asterisk : SystemSounds.Hand).Play();
    }

    public void Dispose()
    {
        _cts.Cancel();
        _tick.Stop();
        _keyboard.Dispose();
        _game.Dispose();
        Settings.Save();
    }
}
