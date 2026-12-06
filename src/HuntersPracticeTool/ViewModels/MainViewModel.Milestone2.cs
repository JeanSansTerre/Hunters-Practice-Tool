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
        public required ulong ChrBefore;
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
        HotkeyActions.Add(new HotkeyActionViewModel("WarpLastBoss", "Warp to the selected boss's fog gate", () => WarpToBoss(SelectedBoss)));
    }

    private void InitMilestone2()
    {
        SetBossHpCommand = new RelayCommand(p => SetBossHp(double.Parse((string)p!, System.Globalization.CultureInfo.InvariantCulture)), _ => IsAttached);
        SetEchoesCommand = new RelayCommand(SetEchoes, () => IsAttached);
        WarpLampCommand = new RelayCommand(p => WarpToLamp(p as LampWarpInfo ?? SelectedLamp), _ => IsAttached);
        WarpBossCommand = new RelayCommand(p => WarpToBoss(p as BossWarp ?? SelectedBoss), _ => IsAttached);
        SavePositionCommand = new RelayCommand(SavePosition, () => IsAttached);
        LoadPositionCommand = new RelayCommand(LoadPosition, () => IsAttached && _savedPosition is not null);
        RecordInputCommand = new RelayCommand(p => _ = RecordInputAsync(p as string ?? "rolls"), _ => IsAttached && !_recordingInput);
        CopyInputReportCommand = new RelayCommand(() => { if (InputReport.Length > 0) Clipboard.SetText(InputReport); });
        SelectedArea = WarpAreas[0];
        SelectedBoss = BossWarps[0];
        if (Settings.ShowBossWindow) OpenBossWindow();
    }

    // ---------- Bindable ----------

    public RelayCommand SetBossHpCommand { get; private set; } = null!;
    public RelayCommand SetEchoesCommand { get; private set; } = null!;
    public RelayCommand WarpLampCommand { get; private set; } = null!;
    public RelayCommand WarpBossCommand { get; private set; } = null!;
    public RelayCommand SavePositionCommand { get; private set; } = null!;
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
            if (value) OpenBossWindow(); else CloseBossWindow();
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
        _bossWindow?.Update(bosses);
        BossSummary = bosses.Count == 0 ? "No boss bar"
            : string.Join("\n", bosses.Select(b => $"{b.Name}: {b.Hp} / {b.MaxHp}"));

        var echoes = _game.ReadBloodEchoes();
        EchoesText = echoes?.ToString("N0") ?? "-";

        TickPendingTeleport();
    }

    private void DetachMilestone2()
    {
        _pending = null;
        _bossWindow?.Update([]);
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
        _bossWindow = new BossWindow { ShowDetails = Settings.BossWindowDetails };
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

    private void SetBossHp(double fraction)
    {
        if (!IsAttached) return;
        var n = _game.SetBossHp(fraction);
        var what = fraction <= 0 ? "killed" : fraction >= 1 ? "set to full HP" : $"set to {fraction:P0} HP";
        LastAction = n > 0 ? $"Boss {what}" : "No boss bar on screen";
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
        var chrBefore = _game.PlayerChrAddress;
        var target = _game.LampWarp(boss.ReturnPoint, out var error);
        if (target is null) { LastAction = $"Warp to {boss.Name} failed: {error}"; return; }
        var (x, y, z, yaw) = boss.StandSpot();
        _pending = new PendingTeleport { TargetMap = target.Value, X = x, Y = y, Z = z, Yaw = yaw, Name = boss.Name, ChrBefore = chrBefore };
        LastAction = $"Warping to {boss.Name}: loading the lamp first...";
    }

    private void TickPendingTeleport()
    {
        if (_pending is not { } p) return;
        var now = DateTime.UtcNow;
        if (now - p.Started > TimeSpan.FromSeconds(90))
        {
            _pending = null;
            LastAction = $"Warp to {p.Name}: the load took too long, stopped.";
            return;
        }

        var chr = _game.PlayerChrAddress;
        if (!p.SawLoad)
        {
            // The load replaces the player character; wait for that before moving it.
            if (chr == 0 || chr != p.ChrBefore) p.SawLoad = true;
            return;
        }
        var block = _game.PlayerBlock();
        if (chr == 0 || block is null || GameConnection.MapOf(block.Value) != p.TargetMap) { p.ArrivedAt = null; return; }
        p.ArrivedAt ??= now;
        if (now - p.ArrivedAt < TimeSpan.FromSeconds(1.5 + p.Tries * 0.5)) return;

        _game.Teleport(p.X, p.Y, p.Z, p.Yaw);
        p.Tries++;
        var pos = _game.ReadPosition();
        var close = pos is { } q && MathF.Abs(q.X - p.X) < 2 && MathF.Abs(q.Z - p.Z) < 2;
        if (close || p.Tries >= 4)
        {
            _pending = null;
            LastAction = close ? $"At {p.Name}'s fog gate." : $"Warp to {p.Name}: arrived at the lamp, but moving to the fog gate didn't stick.";
        }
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
