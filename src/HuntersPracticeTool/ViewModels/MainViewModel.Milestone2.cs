using System.Collections.ObjectModel;
using System.Text;
using System.Windows;
using HuntersPracticeTool.Game;

namespace HuntersPracticeTool.ViewModels;

/// <summary>Milestone 2: boss HP window, boss HP buttons, warps, positions, Blood Echoes, input recorder.</summary>
public sealed partial class MainViewModel
{
    private BossWindow? _bossWindow;
    private bool _bossesCantDie;
    private string _bossSummary = "No boss bar";
    private string _echoesText = "-";
    private string _echoesInput = "";
    private WarpArea? _selectedArea;
    private LampWarpInfo? _selectedLamp;
    private BossWarp? _selectedBoss;
    private PendingTeleport? _pending;
    private SavedPosition? _savedPosition;
    private string _savedPositionText = "Nothing saved yet";
    private bool _recordingInput;
    private string _inputReport = "";

    private sealed class PendingTeleport
    {
        public required uint TargetMap;
        public required float X, Y, Z, Yaw;
        public required string Name;
        public DateTime Started = DateTime.UtcNow;
        public bool SawLoad;
        public DateTime? ArrivedAt;
        public int Tries;
    }

    // ---------- Setup ----------

    private void AddMilestone2Hotkeys()
    {
        HotkeyActions.Add(new HotkeyActionViewModel("BossHp.100", "Boss HP: Full", () => SetBossHp(1.0)));
        HotkeyActions.Add(new HotkeyActionViewModel("BossHp.75", "Boss HP: 75%", () => SetBossHp(0.75)));
        HotkeyActions.Add(new HotkeyActionViewModel("BossHp.50", "Boss HP: 50%", () => SetBossHp(0.5)));
        HotkeyActions.Add(new HotkeyActionViewModel("BossHp.25", "Boss HP: 25%", () => SetBossHp(0.25)));
        HotkeyActions.Add(new HotkeyActionViewModel("BossHp.0", "Boss HP: Kill", () => SetBossHp(0)));
        HotkeyActions.Add(new HotkeyActionViewModel("Toggle.BossesCantDie", "Toggle: Bosses can't die", () => { if (IsAttached) BossesCantDie = !BossesCantDie; }));
        HotkeyActions.Add(new HotkeyActionViewModel("Toggle.BossWindow", "Toggle: Boss HP window", () => ShowBossWindow = !ShowBossWindow));
        HotkeyActions.Add(new HotkeyActionViewModel("SavePosition", "Save position", SavePosition));
        HotkeyActions.Add(new HotkeyActionViewModel("LoadPosition", "Load position", LoadPosition));
        HotkeyActions.Add(new HotkeyActionViewModel("WarpCustom", "Warp to the selected custom spot", () => WarpToCustom(SelectedCustom)));
        HotkeyActions.Add(new HotkeyActionViewModel("WarpLastBoss", "Warp to the selected boss's fog gate", () => WarpToBoss(SelectedBoss)));
    }

    private void InitMilestone2()
    {
        SetBossHpCommand = new RelayCommand(p => SetBossHp(double.Parse((string)p!, System.Globalization.CultureInfo.InvariantCulture)), _ => IsAttached);
        SetEchoesCommand = new RelayCommand(SetEchoes, () => IsAttached);
        WarpLampCommand = new RelayCommand(p => WarpToLamp(p as LampWarpInfo ?? SelectedLamp), _ => IsAttached);
        WarpBossCommand = new RelayCommand(p => WarpToBoss(p as BossWarp ?? SelectedBoss), _ => IsAttached);
        WarpCustomCommand = new RelayCommand(p => WarpToCustom(p as CustomWarp ?? SelectedCustom), _ => IsAttached && SelectedCustom is not null);
        AddCustomCommand = new RelayCommand(AddCustomWarp, () => IsAttached);
        DeleteCustomCommand = new RelayCommand(DeleteCustomWarp, () => SelectedCustom is not null);
        foreach (var w in Settings.CustomWarps) CustomWarps.Add(w);
        SavePositionCommand = new RelayCommand(SavePosition, () => IsAttached);
        LoadPositionCommand = new RelayCommand(LoadPosition, () => IsAttached && _savedPosition is not null);
        RecordInputCommand = new RelayCommand(p => _ = RecordInputAsync(p as string ?? "rolls"), _ => IsAttached && !_recordingInput);
        CopyInputReportCommand = new RelayCommand(() => { if (InputReport.Length > 0) Clipboard.SetText(InputReport); });
        SelectedArea = WarpAreas[0];
        SelectedBoss = BossWarps[0];
        if (Settings.ShowBossWindow && !Settings.BossWindowOnlyInFights) OpenBossWindow();
        InitMoves();
    }

    // ---------- Bindable ----------

    public RelayCommand SetBossHpCommand { get; private set; } = null!;
    public RelayCommand SetEchoesCommand { get; private set; } = null!;
    public RelayCommand WarpLampCommand { get; private set; } = null!;
    public RelayCommand WarpBossCommand { get; private set; } = null!;
    public RelayCommand SavePositionCommand { get; private set; } = null!;
    public RelayCommand WarpCustomCommand { get; private set; } = null!;
    public RelayCommand AddCustomCommand { get; private set; } = null!;
    public RelayCommand DeleteCustomCommand { get; private set; } = null!;
    public RelayCommand LoadPositionCommand { get; private set; } = null!;
    public RelayCommand RecordInputCommand { get; private set; } = null!;
    public RelayCommand CopyInputReportCommand { get; private set; } = null!;

    public IReadOnlyList<WarpArea> WarpAreas => WarpTable.Areas;
    public IReadOnlyList<BossWarp> BossWarps => WarpTable.Bosses;

    public WarpArea? SelectedArea
    {
        get => _selectedArea;
        set
        {
            if (!Set(ref _selectedArea, value)) return;
            OnPropertyChanged(nameof(AreaLamps));
            SelectedLamp = value?.Lamps.FirstOrDefault();
        }
    }
    public IReadOnlyList<LampWarpInfo> AreaLamps => _selectedArea?.Lamps ?? [];
    public LampWarpInfo? SelectedLamp { get => _selectedLamp; set => Set(ref _selectedLamp, value); }
    public BossWarp? SelectedBoss { get => _selectedBoss; set => Set(ref _selectedBoss, value); }

    public string SavedPositionText { get => _savedPositionText; private set => Set(ref _savedPositionText, value); }
    public string BossSummary { get => _bossSummary; private set => Set(ref _bossSummary, value); }
    public string EchoesText { get => _echoesText; private set => Set(ref _echoesText, value); }
    public string EchoesInput { get => _echoesInput; set => Set(ref _echoesInput, value); }
    public string InputReport { get => _inputReport; private set => Set(ref _inputReport, value); }

    public bool BossesCantDie
    {
        get => _bossesCantDie;
        set
        {
            if (value == _bossesCantDie) return;
            _bossesCantDie = value;
            if (!value) _game.SetBossesCantDie(false);
            LastAction = "Bosses can't die: " + (value ? "ON" : "OFF");
            OnPropertyChanged();
        }
    }

    public bool ShowBossWindow
    {
        get => Settings.ShowBossWindow;
        set
        {
            Settings.ShowBossWindow = value;
            Settings.Save();
            if (value && !Settings.BossWindowOnlyInFights) OpenBossWindow();
            if (!value) CloseBossWindow();
            OnPropertyChanged();
        }
    }

    public double BossWindowOpacity
    {
        get => Settings.BossWindowOpacity;
        set
        {
            Settings.BossWindowOpacity = Math.Clamp(value, 0.1, 1);
            if (_bossWindow is not null) _bossWindow.BackgroundOpacity = Settings.BossWindowOpacity;
            OnPropertyChanged();
        }
    }

    public bool BossWindowOnlyInFights
    {
        get => Settings.BossWindowOnlyInFights;
        set
        {
            Settings.BossWindowOnlyInFights = value;
            Settings.Save();
            if (!value && Settings.ShowBossWindow) OpenBossWindow();
            OnPropertyChanged();
        }
    }

    public bool BossWindowDetails
    {
        get => Settings.BossWindowDetails;
        set
        {
            Settings.BossWindowDetails = value;
            Settings.Save();
            if (_bossWindow is not null) _bossWindow.ShowDetails = value;
            OnPropertyChanged();
        }
    }

    // ---------- Tick ----------

    private void TickMilestone2()
    {
        var bosses = _game.ReadBossBars();
        if (_bossesCantDie && bosses.Any(b => !b.CantDie)) _game.SetBossesCantDie(true);
        if (Settings.ShowBossWindow)
        {
            var want = bosses.Count > 0 || !Settings.BossWindowOnlyInFights;
            if (want && _bossWindow is null) OpenBossWindow();
            else if (!want && _bossWindow is not null) CloseBossWindow();
        }
        _bossWindow?.Update(bosses);
        BossSummary = bosses.Count == 0 ? "No boss bar"
            : string.Join("\n", bosses.Select(b => $"{b.Name}: {b.Hp} / {b.MaxHp}"));

        var echoes = _game.ReadBloodEchoes();
        EchoesText = echoes?.ToString("N0") ?? "-";

        TickPendingTeleport();
        TickLiveBoxes();
    }

    private void DetachMilestone2()
    {
        _pending = null;
        _bossWindow?.Update([]);
        if (Settings.BossWindowOnlyInFights) CloseBossWindow();
        BossSummary = "No boss bar";
        EchoesText = "-";
        if (_bossesCantDie) { _bossesCantDie = false; OnPropertyChanged(nameof(BossesCantDie)); }
    }

    private void DisposeMilestone2()
    {
        if (_bossWindow is not null)
        {
            RememberBossWindow();
            _bossWindow.Close();
            _bossWindow = null;
        }
        if (_bossesCantDie) _game.SetBossesCantDie(false);
    }

    // ---------- Boss window ----------

    private void OpenBossWindow()
    {
        if (_bossWindow is not null) return;
        _bossWindow = new BossWindow { ShowDetails = Settings.BossWindowDetails, BackgroundOpacity = Settings.BossWindowOpacity };
        var area = SystemParameters.WorkArea;
        var l = Settings.BossWindowLeft ?? area.Right - 360;
        var t = Settings.BossWindowTop ?? area.Top + 40;
        if (l < SystemParameters.VirtualScreenLeft || l > SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - 50) l = area.Right - 360;
        if (t < SystemParameters.VirtualScreenTop || t > SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - 50) t = area.Top + 40;
        if (Settings.BossWindowWidth is > 100 and < 4000) _bossWindow.Width = Settings.BossWindowWidth.Value;
        if (Settings.BossWindowHeight is > 60 and < 4000) _bossWindow.Height = Settings.BossWindowHeight.Value;
        _bossWindow.Left = l;
        _bossWindow.Top = t;
        _bossWindow.Show();
    }

    private void RememberBossWindow()
    {
        if (_bossWindow is null) return;
        Settings.BossWindowLeft = _bossWindow.Left;
        Settings.BossWindowTop = _bossWindow.Top;
        Settings.BossWindowWidth = _bossWindow.ActualWidth;
        Settings.BossWindowHeight = _bossWindow.ActualHeight;
    }

    private void CloseBossWindow()
    {
        if (_bossWindow is null) return;
        RememberBossWindow();
        Settings.Save();
        _bossWindow.Close();
        _bossWindow = null;
    }

    public string[] BossBarTargets { get; } = ["All bars", "Bar 1", "Bar 2", "Bar 3"];
    private int _bossBarTarget;
    public int BossBarTarget { get => _bossBarTarget; set => Set(ref _bossBarTarget, value); }

    private void SetBossHp(double fraction)
    {
        if (!IsAttached) return;
        var n = _game.SetBossHp(fraction, BossBarTarget - 1);
        var what = fraction <= 0 ? "killed" : fraction >= 1 ? "set to full HP" : $"set to {fraction:P0} HP";
        LastAction = n > 0 ? $"Boss {what}" : "No boss bar on screen";
    }

    // ---------- Move tweaks (action script) ----------

    private bool _noEvade, _l3Jump, _movesLoading;
    private string _movesStatus = "";
    public string MovesStatus { get => _movesStatus; private set => Set(ref _movesStatus, value); }
    public string GameFolderText => Settings.GameFolder ?? "(not chosen yet)";
    public RelayCommand BrowseGameFolderCommand { get; private set; } = null!;

    public bool NoEvade
    {
        get => _noEvade;
        set { if (Set(ref _noEvade, value) && !_movesLoading) ApplyMoves(nameof(NoEvade)); }
    }

    public bool L3Jump
    {
        get => _l3Jump;
        set { if (Set(ref _l3Jump, value) && !_movesLoading) ApplyMoves(nameof(L3Jump)); }
    }

    private string? ScriptPath => ActionScript.FindInGameFolder(Settings.GameFolder);

    private void InitMoves()
    {
        BrowseGameFolderCommand = new RelayCommand(() => BrowseGameFolder());
        RefreshMovesState();
    }

    private void RefreshMovesState()
    {
        _movesLoading = true;
        try
        {
            var path = ScriptPath;
            switch (ActionScript.Inspect(path))
            {
                case ActionScript.Kind.Missing:
                    NoEvade = L3Jump = false;
                    MovesStatus = Settings.GameFolder is null
                        ? "Choose your game folder (CUSA03173) once."
                        : "No dvdroot_ps4\\action\\script\\c0000.hks in that folder: choose the CUSA03173 folder.";
                    break;
                case ActionScript.Kind.Compiled:
                    NoEvade = false;
                    L3Jump = ActionScript.CompiledHasL3(path!) == true;
                    MovesStatus = "Game's original script. Jump on L3 works; No roll needs a mod's readable script (like the L3 jump mod).";
                    break;
                default:
                    var text = System.IO.File.ReadAllText(path!);
                    var (ne, l3) = ActionScript.ReadState(path!);
                    NoEvade = ne;
                    L3Jump = l3 || ActionScript.HasL3Jump(text);
                    MovesStatus = ActionScript.HasL3Jump(text) ? "Modded script that already jumps on L3." : "Modded (readable) script.";
                    break;
            }
        }
        finally { _movesLoading = false; }
    }

    private bool BrowseGameFolder()
    {
        var dlg = new Microsoft.Win32.OpenFolderDialog { Title = "Pick your game folder (CUSA03173, the one with dvdroot_ps4 in it)" };
        if (Settings.GameFolder is { } f && System.IO.Directory.Exists(f)) dlg.InitialDirectory = f;
        if (dlg.ShowDialog() != true) return false;
        Settings.GameFolder = dlg.FolderName;
        Settings.Save();
        OnPropertyChanged(nameof(GameFolderText));
        RefreshMovesState();
        return true;
    }

    private void ApplyMoves(string changed)
    {
        if (ScriptPath is null && !BrowseGameFolder()) { RefreshMovesState(); return; }
        var path = ScriptPath;
        string? error;
        try
        {
            switch (ActionScript.Inspect(path))
            {
                case ActionScript.Kind.Compiled:
                    error = changed == nameof(NoEvade) && NoEvade
                        ? "No roll needs a mod's readable script; the game's original one can't be changed for it."
                        : ActionScript.SetCompiledL3(path!, L3Jump);
                    break;
                case ActionScript.Kind.Text:
                    var text = System.IO.File.ReadAllText(path!);
                    if (changed == nameof(L3Jump) && !L3Jump && ActionScript.HasL3Jump(text))
                        error = "this script is the L3 jump mod: to jump on B again, put the game's original c0000.hks back.";
                    else
                        error = ActionScript.Apply(path!, NoEvade, L3Jump && !ActionScript.HasL3Jump(text));
                    break;
                default:
                    error = "c0000.hks not found.";
                    break;
            }
        }
        catch (Exception ex) { error = ex.Message; }

        RefreshMovesState();
        if (error is not null) { MovesStatus = "Not changed: " + error; LastAction = MovesStatus; return; }
        LastAction = "Saved in the game files. Restart the game to use it.";
        MovesStatus += " Restart the game for changes to apply.";
    }

    // ---------- Live boxes (show the game's value; type a new one and press Enter) ----------

    private string _hpBox = "", _echoesBox = "";
    public string HpBox { get => _hpBox; set => Set(ref _hpBox, value); }
    public string EchoesBox { get => _echoesBox; set => Set(ref _echoesBox, value); }
    public bool HpBoxEditing { get; set; }
    public bool EchoesBoxEditing { get; set; }

    private void TickLiveBoxes()
    {
        if (!HpBoxEditing) HpBox = _game.ReadPlayer() is { Valid: true } p ? p.Hp.ToString() : "";
        if (!EchoesBoxEditing) EchoesBox = _game.ReadBloodEchoes()?.ToString() ?? "";
    }

    /// <summary>Arrow buttons and mouse wheel: change the game's value by a step, right away.</summary>
    public void StepHp(int delta)
    {
        if (_game.ReadPlayer() is not { Valid: true } p) return;
        var w = _game.SetHp(p.Hp + delta);
        if (w > 0) { HpBox = w.ToString(); LastAction = $"HP set to {w}"; }
    }

    public void StepEchoes(int delta)
    {
        if (_game.ReadBloodEchoes() is not { } e) return;
        var v = Math.Clamp((long)e + delta, 0, 999_999_999);
        if (_game.WriteBloodEchoes((int)v)) { EchoesBox = v.ToString(); LastAction = $"Blood Echoes set to {v:N0}"; }
    }

    public void ApplyHpBox()
    {
        if (int.TryParse(HpBox.Trim(), out var v) && v >= 1)
        {
            var w = _game.SetHp(v);
            LastAction = w > 0 ? $"HP set to {w}" : "Could not set HP (no character loaded?)";
        }
        HpBoxEditing = false;
    }

    public void ApplyEchoesBox()
    {
        var text = EchoesBox.Replace(",", "").Replace(" ", "").Replace(".", "").Trim();
        if (int.TryParse(text, out var v) && v >= 0)
            LastAction = _game.WriteBloodEchoes(v) ? $"Blood Echoes set to {Math.Min(v, 999_999_999):N0}" : "Could not set Blood Echoes (no character loaded?)";
        EchoesBoxEditing = false;
    }

    // ---------- Blood Echoes ----------

    private void SetEchoes()
    {
        var text = EchoesInput.Replace(",", "").Replace(" ", "").Replace(".", "");
        if (!int.TryParse(text, out var v) || v < 0) { LastAction = "Type a number of Blood Echoes first"; return; }
        LastAction = _game.WriteBloodEchoes(v) ? $"Blood Echoes set to {Math.Min(v, 999_999_999):N0}" : "Could not set Blood Echoes (no character loaded?)";
    }

    // ---------- Warps ----------

    private void WarpToLamp(LampWarpInfo? lamp)
    {
        if (lamp is null || !IsAttached) return;
        _pending = null;
        var target = _game.LampWarp(lamp.ReturnPoint, out var error);
        LastAction = target is null ? $"Warp to {lamp.Name} failed: {error}" : $"Warping to {lamp.Name}...";
    }

    private void WarpToBoss(BossWarp? boss)
    {
        if (boss is null || !IsAttached) return;
        var (x, y, z, yaw) = boss.StandSpot();
        WarpAndMove(boss.ReturnPoint, x, y, z, yaw, boss.Name + "'s fog gate");
    }

    private void WarpToCustom(CustomWarp? w)
    {
        if (w is null || !IsAttached) return;
        var block = _game.PlayerBlock();
        if (block is null) { LastAction = "No character loaded"; return; }
        if (GameConnection.MapOf(block.Value) == GameConnection.MapOf(w.Block))
        {
            _pending = null;
            LastAction = _game.Teleport(w.X, w.Y, w.Z, w.Yaw) ? $"Moved to {w.Name}" : "Could not move you";
            return;
        }
        var lamp = WarpTable.LampInMap(w.Block);
        if (lamp is null) { LastAction = $"{w.Name} is in a map ({w.MapText}) the tool has no lamp for"; return; }
        WarpAndMove(lamp.ReturnPoint, w.X, w.Y, w.Z, w.Yaw, w.Name);
    }

    /// <summary>Lamp travel, then, once the load is over, a move inside the new map.</summary>
    private void WarpAndMove(int returnPoint, float x, float y, float z, float yaw, string name)
    {
        var target = _game.LampWarp(returnPoint, out var error);
        if (target is null) { LastAction = $"Warp to {name} failed: {error}"; return; }
        _pending = new PendingTeleport { TargetMap = target.Value, X = x, Y = y, Z = z, Yaw = yaw, Name = name };
        LastAction = $"Warping to {name}: loading...";
    }

    private void TickPendingTeleport()
    {
        if (_pending is not { } p) return;
        var now = DateTime.UtcNow;
        if (now - p.Started > TimeSpan.FromSeconds(120))
        {
            _pending = null;
            LastAction = $"Warp to {p.Name}: the load took too long, stopped.";
            return;
        }

        var loading = _game.IsLoading() || _game.StageRequestPending();
        if (!p.SawLoad)
        {
            if (loading || _game.PlayerChrAddress == 0) p.SawLoad = true;
            else if (now - p.Started > TimeSpan.FromSeconds(10)) p.SawLoad = true; // never saw the loading screen: go on anyway
            return;
        }
        var block = _game.PlayerBlock();
        if (block is null || GameConnection.MapOf(block.Value) != p.TargetMap) { p.ArrivedAt = null; return; }

        // Move the character as soon as it exists in the new map, while the loading screen is still up,
        // so the fade-in already shows the destination. Keep doing it until the load is over.
        if (loading)
        {
            _game.Teleport(p.X, p.Y, p.Z, p.Yaw);
            return;
        }
        p.ArrivedAt ??= now;
        if (now - p.ArrivedAt < TimeSpan.FromMilliseconds(300 + 700 * p.Tries)) return;

        var pos = _game.ReadPosition();
        var close = pos is { } q && MathF.Abs(q.X - p.X) < 2 && MathF.Abs(q.Z - p.Z) < 2 && MathF.Abs(q.Y - p.Y) < 4;
        if (!close) _game.Teleport(p.X, p.Y, p.Z, p.Yaw);
        p.Tries++;
        if (close || p.Tries >= 5)
        {
            _pending = null;
            LastAction = close ? $"At {p.Name}." : $"Warp to {p.Name}: arrived at the lamp, but the move didn't stick.";
        }
    }

    // ---------- Custom warps ----------

    public ObservableCollection<CustomWarp> CustomWarps { get; } = new();
    private CustomWarp? _selectedCustom;
    private string _customName = "";
    public CustomWarp? SelectedCustom { get => _selectedCustom; set => Set(ref _selectedCustom, value); }
    public string CustomName { get => _customName; set => Set(ref _customName, value); }

    private void AddCustomWarp()
    {
        var pos = _game.ReadPosition();
        if (pos is null) { LastAction = "Could not read your position (no character loaded?)"; return; }
        var name = CustomName.Trim();
        if (name.Length == 0) name = $"Spot {CustomWarps.Count + 1}";
        var w = new CustomWarp { Name = name, Block = pos.Value.Block, X = pos.Value.X, Y = pos.Value.Y, Z = pos.Value.Z, Yaw = pos.Value.Yaw };
        CustomWarps.Add(w);
        Settings.CustomWarps = CustomWarps.ToList();
        Settings.Save();
        SelectedCustom = w;
        CustomName = "";
        LastAction = $"Saved {name} ({w.MapText}: {w.X:F1}, {w.Y:F1}, {w.Z:F1})";
    }

    private void DeleteCustomWarp()
    {
        if (SelectedCustom is not { } w) return;
        CustomWarps.Remove(w);
        Settings.CustomWarps = CustomWarps.ToList();
        Settings.Save();
        LastAction = $"Deleted {w.Name}";
    }

    private void SavePosition()
    {
        if (!IsAttached) return;
        var pos = _game.ReadPosition();
        if (pos is null) { LastAction = "Could not read your position (no character loaded?)"; return; }
        _savedPosition = pos;
        SavedPositionText = $"{pos.Value.X:F2}, {pos.Value.Y:F2}, {pos.Value.Z:F2}  (map {pos.Value.Block >> 24}_{(pos.Value.Block >> 16) & 0xFF:00})";
        LastAction = "Position saved";
        CommandManagerInvalidate();
    }

    private void LoadPosition()
    {
        if (!IsAttached || _savedPosition is not { } s) { LastAction = "No position saved yet"; return; }
        var block = _game.PlayerBlock();
        if (block is null) { LastAction = "No character loaded"; return; }
        if (GameConnection.MapOf(block.Value) != GameConnection.MapOf(s.Block))
        {
            LastAction = "The saved position is in another map: warp there first";
            return;
        }
        LastAction = _game.Teleport(s.X, s.Y, s.Z, s.Yaw) ? "Position loaded" : "Could not move you";
    }

    // ---------- Input recorder (to find the roll input for "No roll/dash") ----------

    private async Task RecordInputAsync(string what)
    {
        if (_recordingInput) return;
        _recordingInput = true;
        CommandManagerInvalidate();
        var counts = new int[64];
        var ok = true;
        try
        {
            for (var s = 3; s > 0; s--) { LastAction = $"Recording {what} in {s}..."; await Task.Delay(1000); }
            LastAction = $"Recording {what} for 10 s: go!";
            ok = await Task.Run(() =>
            {
                var prev = 0UL;
                var end = DateTime.UtcNow.AddSeconds(10);
                var any = false;
                while (DateTime.UtcNow < end)
                {
                    if (_game.ReadActionRequests() is { } cur)
                    {
                        any = true;
                        var rising = cur & ~prev;
                        for (var b = 0; b < 64; b++) if ((rising >> b & 1) != 0) counts[b]++;
                        prev = cur;
                    }
                    Thread.Sleep(2);
                }
                return any;
            });
        }
        finally
        {
            _recordingInput = false;
            CommandManagerInvalidate();
        }

        var sb = new StringBuilder($"{what}: ");
        var bits = Enumerable.Range(0, 64).Where(b => counts[b] > 0).OrderByDescending(b => counts[b]).ToList();
        sb.Append(!ok ? "could not read the input" : bits.Count == 0 ? "nothing" : string.Join(", ", bits.Select(b => $"bit {b} x{counts[b]}")));
        InputReport = (InputReport.Length > 0 ? InputReport + "\n" : "") + sb;
        LastAction = "Recording done: " + sb;
    }
}
