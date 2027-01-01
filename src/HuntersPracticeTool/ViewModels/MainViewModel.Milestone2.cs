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
        public DateTime? LastAsk;
        public int Asks;
        public int GameWarps;
    }

    // ---------- Setup ----------

    private void AddMilestone2Hotkeys()
    {
        HotkeyActions.Add(new HotkeyActionViewModel("BossHp.100", "Boss HP: Full", () => SetBossHp(1.0)));
        HotkeyActions.Add(new HotkeyActionViewModel("BossHp.75", "Boss HP: 75%", () => SetBossHp(0.75)));
        HotkeyActions.Add(new HotkeyActionViewModel("BossHp.50", "Boss HP: 50%", () => SetBossHp(0.5)));
        HotkeyActions.Add(new HotkeyActionViewModel("BossHp.25", "Boss HP: 25%", () => SetBossHp(0.25)));
        HotkeyActions.Add(new HotkeyActionViewModel("BossHp.0", "Boss HP: Kill", () => SetBossHp(0)));
        HotkeyActions.Add(new HotkeyActionViewModel("BossHp.Shadows", "Shadows HP set up", ShadowsPractice));
        AddRomSpiderHotkeys();
        HotkeyActions.Add(new HotkeyActionViewModel("Toggle.BossesCantDie", "Bosses no death", () => BossesCantDie = !BossesCantDie));
        HotkeyActions.Add(new HotkeyActionViewModel("Toggle.BossesRefillHp", "Bosses no damage", () => BossesRefillHp = !BossesRefillHp));
        HotkeyActions.Add(new HotkeyActionViewModel("Toggle.BossWindow", "Boss HP window", () => ShowBossWindow = !ShowBossWindow));
        HotkeyActions.Add(new HotkeyActionViewModel("Toggle.TargetWindow", "Target window", () => ShowTargetWindow = !ShowTargetWindow));
        HotkeyActions.Add(new HotkeyActionViewModel("Toggle.Limbs", "Show breakable limbs", () => BossWindowLimbs = !BossWindowLimbs));
        HotkeyActions.Add(new HotkeyActionViewModel("Toggle.NoEvade", "No roll / dash / backstep", () => NoEvade = !NoEvade));
        HotkeyActions.Add(new HotkeyActionViewModel("Toggle.L3Jump", "Jump on L3", () => L3Jump = !L3Jump));
        HotkeyActions.Add(new HotkeyActionViewModel("SavePosition", "Save position", SavePosition));
        HotkeyActions.Add(new HotkeyActionViewModel("LoadPosition", "Load position", LoadPosition));
        HotkeyActions.Add(new HotkeyActionViewModel("WarpCustom", "Warp to the chosen spot", () => WarpToCustom(SelectedCustom)));
        HotkeyActions.Add(new HotkeyActionViewModel("WarpLastBoss", "Warp to the chosen boss", () => WarpToBoss(SelectedBoss)));
    }

    private void InitMilestone2()
    {
        ShadowsPracticeCommand = new RelayCommand(ShadowsPractice, () => IsAttached);
        SetBossHpCommand = new RelayCommand(p => SetBossHp(double.Parse((string)p!, System.Globalization.CultureInfo.InvariantCulture)), _ => IsAttached);
        SetEchoesCommand = new RelayCommand(SetEchoes, () => IsAttached);
        UnlockLampsCommand = new RelayCommand(UnlockLamps, () => IsAttached);
        WarpLampCommand = new RelayCommand(p => WarpToLamp(p as LampWarpInfo ?? SelectedLamp), _ => IsAttached);
        WarpBossCommand = new RelayCommand(p => WarpToBoss(p as BossWarp ?? SelectedBoss), _ => IsAttached);
        WarpCustomCommand = new RelayCommand(p => WarpToCustom(p as CustomWarp ?? SelectedCustom), _ => IsAttached && SelectedCustom is not null);
        AddCustomCommand = new RelayCommand(AddCustomWarp, () => IsAttached);
        DeleteCustomCommand = new RelayCommand(DeleteCustomWarp, () => SelectedCustom is not null);
        foreach (var w in Settings.CustomWarps) CustomWarps.Add(w);
        _savedPosition = Settings.Position;
        ShowSavedPosition();
        SavePositionCommand = new RelayCommand(SavePosition, () => IsAttached);
        LoadPositionCommand = new RelayCommand(LoadPosition, () => IsAttached && _savedPosition is not null);
        RecordInputCommand = new RelayCommand(p => _ = RecordInputAsync(p as string ?? "rolls"), _ => IsAttached && !_recordingInput);
        CopyInputReportCommand = new RelayCommand(() => { if (InputReport.Length > 0) Clipboard.SetText(InputReport); });
        SelectedArea = WarpAreas[0];
        SelectedBoss = BossWarps[0];
        // The boss window only shows during boss fights (Romain, M5: no separate option); Tick opens it.
        InitMoves();
    }

    // ---------- Bindable ----------

    public RelayCommand SetBossHpCommand { get; private set; } = null!;
    public RelayCommand SetEchoesCommand { get; private set; } = null!;
    public RelayCommand WarpLampCommand { get; private set; } = null!;
    public RelayCommand UnlockLampsCommand { get; private set; } = null!;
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
    public string EchoesInput { get => _echoesInput; set => Set(ref _echoesInput, value); }
    public string InputReport { get => _inputReport; private set => Set(ref _inputReport, value); }

    public bool BossesCantDie
    {
        get => _bossesCantDie;
        set
        {
            if (value == _bossesCantDie) return;
            _bossesCantDie = value;
            if (!value && !_bossesRefillHp) { _game.SetBossesCantDie(false); ClearLinkedNoDead(); }
            LastAction = "Bosses no death: " + (value ? "ON" : "OFF") + WhenGameRuns;
            OnPropertyChanged();
        }
    }

    private readonly Dictionary<ulong, int> _linkedHold = new();
    private bool _bossesRefillHp;
    private readonly Dictionary<(int Slot, int NameId), int> _hpHold = new();

    /// <summary>Puts the bosses' HP back after every hit (also keeps them from dying): the HP is held where it was
    /// when this was turned on, or where the HP buttons put it. A hit can no longer bring a boss to its last HP,
    /// so scripts that react to that (Gascoigne's death) don't run.</summary>
    public bool BossesRefillHp
    {
        get => _bossesRefillHp;
        set
        {
            if (value == _bossesRefillHp) return;
            _bossesRefillHp = value;
            _hpHold.Clear(); _linkedHold.Clear();
            if (!value && !_bossesCantDie) { _game.SetBossesCantDie(false); ClearLinkedNoDead(); }
            LastAction = "Bosses no damage: " + (value ? "ON" : "OFF") + WhenGameRuns;
            OnPropertyChanged();
        }
    }

    private void UnlockLamps()
    {
        if (!IsAttached) return;
        var (lit, already, missing) = _game.UnlockAllLamps();
        LastAction = $"Lamps: {lit} lit now, {already} were lit already"
                     + (missing > 0 ? $", {missing} not in this save yet (their area's flags appear once you've been there; try again after visiting)" : "")
                     + ". Rest at a lamp or go to the Hunter's Dream to see them.";
    }

    private List<ulong> _linkedCache = new();
    private DateTime _linkedAt;

    /// <summary>The boss characters (bars and hidden forms), looked up at most once a second.</summary>
    private List<ulong> LinkedCached()
    {
        if ((DateTime.UtcNow - _linkedAt).TotalMilliseconds > 1000)
        {
            _linkedCache = _game.LinkedBossData();
            _linkedAt = DateTime.UtcNow;
        }
        return _linkedCache;
    }

    private void ClearLinkedNoDead()
    {
        if (!IsAttached) return;
        foreach (var data in _game.LinkedBossData()) _game.SetNoDead(data, false);
    }

    private void TickRefillHp(IReadOnlyList<BossInfo> bosses)
    {
        if (!_bossesRefillHp) return;
        if (bosses.Any(b => !b.CantDie)) _game.SetBossesCantDie(true);
        foreach (var b in bosses)
        {
            if (b.Hp <= 0) continue;
            var key = (b.Slot, b.NameId);
            if (!_hpHold.TryGetValue(key, out var hold)) { _hpHold[key] = b.Hp; continue; }
            if (b.Hp < hold) _game.WriteBossHp(b.Slot, hold);
        }
    }

    public bool ShowBossWindow
    {
        get => Settings.ShowBossWindow;
        set
        {
            Settings.ShowBossWindow = value;
            Settings.Save();
            // Opens by itself once a boss bar is up.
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
            if (_targetWindow is not null) _targetWindow.BackgroundOpacity = Settings.BossWindowOpacity;
            OnPropertyChanged();
        }
    }

    public bool BossWindowLimbs
    {
        get => Settings.BossWindowLimbs;
        set
        {
            Settings.BossWindowLimbs = value;
            Settings.Save();
            if (_bossWindow is not null) _bossWindow.ShowLimbs = value;
            if (_targetWindow is not null) _targetWindow.ShowLimbs = value;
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
            if (_targetWindow is not null) _targetWindow.ShowDetails = value;
            OnPropertyChanged();
        }
    }

    // ---------- Tick ----------

    private void TickMilestone2()
    {
        // Breakable parts are only for showing: in the two windows or on the Enemies tab.
        var onTab = ActiveTab == "Enemies";
        var bossParts = onTab || (Settings.ShowBossWindow && Settings.BossWindowLimbs);
        var bosses = onTab || Settings.ShowBossWindow || Settings.ShowTargetWindow || _bossesCantDie || _bossesRefillHp || _killRomSpiders.Contains(true)
            ? _game.ReadBossBars(bossParts) : [];
        if (_bossesCantDie && bosses.Any(b => !b.CantDie)) _game.SetBossesCantDie(true);
        // Bosses with a hidden second form that takes the same damage (Gascoigne's beast...): its death ends the
        // fight, so it gets the same cheats.
        if ((_bossesCantDie || _bossesRefillHp) && bosses.Count > 0)
            foreach (var data in LinkedCached())
            {
                _game.SetNoDead(data, true);
                var (hp, max) = _game.ReadHp(data);
                if (max <= 0) continue;
                if (hp < 1) { _game.WriteHp(data, 1); hp = 1; }
                if (!_bossesRefillHp) continue;
                if (!_linkedHold.TryGetValue(data, out var hold)) _linkedHold[data] = hp;
                else if (hp < hold) _game.WriteHp(data, hold);
            }
        TickRefillHp(bosses);
        TickRomSpiders(bosses);
        if (bossParts)
        {
            bosses = AttachUnmatchedParts(bosses);
            bosses = HideLaurenceLegs(bosses);
        }
        bosses = bosses.Select(b => b.Parts.Any(p => BossWindow.PartOfOtherPhase(b.NameId, p.EventId))
            ? b with { Parts = b.Parts.Where(p => !BossWindow.PartOfOtherPhase(b.NameId, p.EventId)).ToArray() } : b).ToList();
        if (Settings.ShowBossWindow)
        {
            var want = bosses.Count > 0;
            if (want && _bossWindow is null) OpenBossWindow();
            else if (!want && _bossWindow is not null) CloseBossWindow();
        }
        if (_bossWindow is not null) { _bossWindow.NoDamage = _bossesRefillHp; _bossWindow.Update(bosses); }
        if (onTab || Settings.ShowTargetWindow) TickTargetWindow(bosses, onTab || Settings.BossWindowLimbs);
        BossSummary = bosses.Count == 0 ? "No boss bar"
            : string.Join("\n", bosses.Select(b => $"{b.Name}: {b.Hp} / {b.MaxHp}" + (b.Parts.Length > 0 ? $", {b.Parts.Length} breakable parts" : "")))
              + ((_bossesCantDie || _bossesRefillHp) ? $"\nBoss characters protected: {_linkedCache.Count} (with hidden forms and other bosses loaded nearby)" : "");

        TickPendingTeleport();
        TickStats();
        TickMoves();
    }

    private void DetachMilestone2()
    {
        _moves.Reset();
        _characterLoaded = _movesUndo = false;
        _actionMask?.Reset();
        _spBlock?.Reset();
        MovesStatus = "Waiting for the game.";
        _pending = null;
        _bossWindow?.Update([]);
        DetachRomSpiders();
        CloseBossWindow();
        CloseTargetWindow();
        TargetSummary = "Not locked on";
        BossSummary = "No boss bar";
        // The boss cheats stay ticked; what they remember is about characters of the closed game.
        _hpHold.Clear(); _linkedHold.Clear();
        _linkedCache = new(); _linkedAt = DateTime.MinValue;
    }

    private void DisposeMilestone2()
    {
        CloseTargetWindow();
        if (_bossWindow is not null)
        {
            RememberBossWindow();
            _bossWindow.Close();
            _bossWindow = null;
        }
        if (_bossesCantDie || _bossesRefillHp) _game.SetBossesCantDie(false);
    }

    /// <summary>During a boss fight, parts the tool couldn't match to a character are shown under the top boss
    /// (they're nearly always that boss's).</summary>
    private readonly HashSet<int> _damagedParts = new();
    private readonly Dictionary<int, (int Hp, int Max)> _partsBaseline = new();
    private int _partsPhaseNameId;

    /// <summary>
    /// Laurence keeps the same bar in his crawling phase 2, and the game re-adds all five limbs (the phase 1 ones are
    /// left broken or finished). He has no legs then, so their bars go (Romain). Phase 2 = a limb id is there twice.
    /// </summary>
    private List<BossInfo> HideLaurenceLegs(List<BossInfo> bosses)
    {
        const int Laurence = 450000;
        if (!bosses.Any(b => b.NameId == Laurence && b.Parts.Any(p => p.EventId is 3453 or 3454))) return bosses;
        // Phase 2 adds a second part for each limb id (the phase 1 one stays, broken or finished).
        var phase2 = _game.ReadAllParts().Where(x => x.Part.EventId is >= 3450 and <= 3454)
            .GroupBy(x => x.Part.EventId).Any(g => g.Count() > 1);
        if (!phase2) return bosses;
        return bosses.Select(b => b.NameId == Laurence
            ? b with { Parts = b.Parts.Where(p => p.EventId is not (3453 or 3454)).ToArray() } : b).ToList();
    }

    private List<BossInfo> AttachUnmatchedParts(List<BossInfo> bosses)
    {
        if (bosses.Count == 0) { _damagedParts.Clear(); _partsBaseline.Clear(); _partsPhaseNameId = 0; return bosses; }
        if (bosses.Any(b => b.Parts.Length > 0)) return bosses;
        var all = _game.ReadAllParts();
        if (all.Count == 0) return bosses;
        var copy = new List<BossInfo>(bosses);
        var top = copy[0];
        // A new top bar (new boss or new phase, like Ludwig 451000 -> 451005): forget the parts seen so far and
        // take every part's current state as this phase's baseline, so leftovers from phase 1 stay hidden.
        if (top.NameId != _partsPhaseNameId)
        {
            _partsPhaseNameId = top.NameId;
            _damagedParts.Clear();
            _partsBaseline.Clear();
        }
        // Not every part is a limb (Gascoigne and the Blood-starved Beast have parts that never change): show a part
        // when it's a known limb of this boss, or once its HP changed during this phase.
        foreach (var (p, _) in all)
        {
            if (!_partsBaseline.TryGetValue(p.EventId, out var b)) { _partsBaseline[p.EventId] = (p.Hp, p.MaxHp); continue; }
            // Broken limbs hold huge values that drift on their own (Amelia's finished arm): not a hit.
            bool bothBroken = (b.Hp >= 1_000_000 || b.Max >= 1_000_000 || b.Max <= 0) && p.Broken;
            if (!bothBroken && (b.Hp != p.Hp || b.Max != p.MaxHp)) _damagedParts.Add(p.EventId);
        }
        var parts = GameConnection.Dedupe(all.Select(x => x.Part)
            // With several bars (Watchers) a damaged part can't be told apart between them (Romain 0.2.291: bar 1 got
            // false limbs): then only known limbs are shown.
            .Where(p => BossWindow.KnownPart(top.NameId, p.EventId) || (copy.Count == 1 && BossWindow.GuessLimbs(top.NameId) && _damagedParts.Contains(p.EventId))));
        copy[0] = top with { Parts = parts };
        return copy;
    }

    // ---------- Target window (the enemy you're locked on to) ----------

    private BossWindow? _targetWindow;
    private DateTime _targetSeen;
    private string _targetSummary = "Not locked on";
    public string TargetSummary { get => _targetSummary; private set => Set(ref _targetSummary, value); }

    public bool ShowTargetWindow
    {
        get => Settings.ShowTargetWindow;
        set
        {
            Settings.ShowTargetWindow = value;
            Settings.Save();
            if (!value) CloseTargetWindow();
            OnPropertyChanged();
        }
    }

    private void TickTargetWindow(IReadOnlyList<BossInfo> bosses, bool withParts)
    {
        var target = _game.ReadLockOnTarget(withParts);
        if (withParts && target is not null && target.Parts.Length == 0 && BossNames.IsBoss(target.NameId))
            target = target with { Parts = GameConnection.Dedupe(_game.ReadAllParts().Select(x => x.Part)
                .Where(p => BossWindow.KnownPart(target.NameId, p.EventId))) };
        // Regular enemies: only limbs Romain named (a Church Servant showed fake ones, 0.2.318).
        if (target is not null && target.Parts.Length > 0 && !BossNames.IsBoss(target.NameId))
            target = target with { Parts = target.Parts.Where(p => BossWindow.KnownPart(target.NameId, p.EventId)).ToArray() };
        TargetSummary = target is null ? "Not locked on"
            : $"{target.Name}: {target.Hp} / {target.MaxHp}" + (target.Parts.Length > 0 ? $", {target.Parts.Length} breakable parts" : "");
        if (!Settings.ShowTargetWindow) return;
        // A boss with its bar up is already in the boss window: no second window for it.
        if (target is not null && target.Handle != 0 && bosses.Any(b => b.Handle == target.Handle)) target = null;
        // Bosses never get the target window, even before their fight starts (Rom is targetable before her bar shows).
        if (target is not null && BossNames.IsBoss(target.NameId)) target = null;
        // A body of a boss whose bar is up but with another name id (Mergo's Wet Nurse's copies show as "Enemy" with
        // her max HP): same max HP as a bar = that boss, so no target window either.
        if (target is not null && target.MaxHp > 0 && bosses.Any(b => b.MaxHp == target.MaxHp)) target = null;
        if (target is not null)
        {
            _targetSeen = DateTime.UtcNow;
            if (_targetWindow is null) OpenTargetWindow();
            _targetWindow!.NoDamage = _bossesRefillHp;
            _targetWindow.Update([target]);
        }
        // Lock-on can drop for a frame (target switch): close only after a short while.
        else if (_targetWindow is not null && (DateTime.UtcNow - _targetSeen).TotalMilliseconds > 1500) CloseTargetWindow();
    }

    private void OpenTargetWindow()
    {
        if (_targetWindow is not null) return;
        _targetWindow = new BossWindow("Target", "Not locked on") { ShowDetails = Settings.BossWindowDetails, ShowLimbs = Settings.BossWindowLimbs, BackgroundOpacity = Settings.BossWindowOpacity };
        var area = SystemParameters.WorkArea;
        var l = Settings.TargetWindowLeft ?? area.Right - 360;
        var t = Settings.TargetWindowTop ?? area.Top + 300;
        if (l < SystemParameters.VirtualScreenLeft || l > SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - 50) l = area.Right - 360;
        if (t < SystemParameters.VirtualScreenTop || t > SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - 50) t = area.Top + 300;
        if (Settings.TargetWindowWidth is > 100 and < 4000) _targetWindow.SetWidth(Settings.TargetWindowWidth.Value);
        _targetWindow.Left = l;
        _targetWindow.Top = t;
        _targetWindow.Show();
    }

    private void CloseTargetWindow()
    {
        if (_targetWindow is null) return;
        Settings.TargetWindowLeft = _targetWindow.Left;
        Settings.TargetWindowTop = _targetWindow.Top;
        Settings.TargetWindowWidth = _targetWindow.ActualWidth;
        Settings.Save();
        _targetWindow.Close();
        _targetWindow = null;
    }

    // ---------- Boss window ----------

    private void OpenBossWindow()
    {
        if (_bossWindow is not null) return;
        _bossWindow = new BossWindow { ShowDetails = Settings.BossWindowDetails, ShowLimbs = Settings.BossWindowLimbs, BackgroundOpacity = Settings.BossWindowOpacity };
        var area = SystemParameters.WorkArea;
        var l = Settings.BossWindowLeft ?? area.Right - 360;
        var t = Settings.BossWindowTop ?? area.Top + 40;
        if (l < SystemParameters.VirtualScreenLeft || l > SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - 50) l = area.Right - 360;
        if (t < SystemParameters.VirtualScreenTop || t > SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - 50) t = area.Top + 40;
        if (Settings.BossWindowWidth is > 100 and < 4000) _bossWindow.SetWidth(Settings.BossWindowWidth.Value);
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

    // Shadows of Yharnam (bar name ids 212010/212020/212030): Romain's practice button, bars 1 and 3 (from the top) to just above 30% (1 HP over).
    private static readonly int[] ShadowNameIds = [212010, 212020, 212030];
    public RelayCommand ShadowsPracticeCommand { get; private set; } = null!;

    private void ShadowsPractice()
    {
        if (!IsAttached) return;
        var bars = _game.ReadBossBars();
        if (bars.Count < 3 || !bars.All(b => ShadowNameIds.Contains(b.NameId))) { LastAction = "The Shadows of Yharnam's three bars aren't on screen"; return; }
        var n = _game.SetBossHp(0.3, 0, justAbove: true) + _game.SetBossHp(0.3, 2, justAbove: true);
        _hpHold.Clear(); _linkedHold.Clear();
        LastAction = n == 2 ? "Shadows: bars 1 and 3 set just above 30% HP" : "Shadows: couldn't set both bars";
    }

    private void SetBossHp(double fraction)
    {
        if (!IsAttached) return;
        var n = _game.SetBossHp(fraction, BossBarTarget - 1);
        _hpHold.Clear(); _linkedHold.Clear(); // the refill holds the new HP from now on
        var what = fraction <= 0 ? "killed" : fraction >= 1 ? "set to full HP" : $"set to {fraction:P0} HP";
        LastAction = n > 0 ? $"Boss {what}" : "No boss bar on screen";
    }

    // ---------- Move tweaks (live, in the game's memory) ----------

    private LiveMoves _moves = null!;
    private bool _noEvade, _l3Jump;
    private string _movesStatus = "";
    public string MovesStatus { get => _movesStatus; private set => Set(ref _movesStatus, value); }

    /// <summary>No roll / dash / backstep. Takes effect at once; stays on across loads.</summary>
    public bool NoEvade
    {
        get => _noEvade;
        set
        {
            if (!Set(ref _noEvade, value)) return;
            Settings.NoEvade = value; Settings.Save();
            _movesUndo |= !value && _moves.Found;
            ApplyMoves();
        }
    }

    /// <summary>Jump on L3 (B no longer jumps). Takes effect at once; stays on across loads.</summary>
    public bool L3Jump
    {
        get => _l3Jump;
        set
        {
            if (!Set(ref _l3Jump, value)) return;
            Settings.L3Jump = value; Settings.Save();
            _movesUndo |= !value && _moves.Found;
            ApplyMoves();
        }
    }

    private void InitMoves()
    {
        _moves = new LiveMoves(_game);
        _noEvade = Settings.NoEvade;
        _l3Jump = Settings.L3Jump ?? false;
        MovesStatus = "Waiting for the game.";
        // One time only: put back the game's c0000.hks if an earlier build changed it. After that the tool never
        // writes game files (LanternEngine's own "jump on its own key" option makes the same file, and stays).
        if (!Settings.ScriptFileRestored && Settings.GameFolder is not null)
        {
            try
            {
                ScriptFileStatus = ScriptFile.Check(Settings.GameFolder);
                if (!ScriptFileStatus.Contains("couldn't")) { Settings.ScriptFileRestored = true; Settings.Save(); }
            }
            catch (Exception ex) { ScriptFileStatus = "c0000.hks: " + ex.Message; }
            if (ScriptFileStatus.Contains("is back")) LastAction = ScriptFileStatus;
        }
        else ScriptFileStatus = "The tool doesn't change game files.";
    }

    /// <summary>What the startup check of the game's c0000.hks found (Settings tab).</summary>
    public string ScriptFileStatus { get; private set; } = "";

    private void ApplyMoves()
    {
        if (!IsAttached) { MovesStatus = "Applies when the game is running."; return; }
        // Through the tick's check, never straight to the last known spot: with both boxes off nothing has watched it,
        // and the game may have moved the script since.
        TickMoves();
        LastAction = MovesStatus;
    }

    private string MovesOnText() => (_noEvade, _l3Jump) switch
    {
        (true, true) => "B runs only; L3 jumps.",
        (true, false) => "B runs and jumps (while sprinting); no roll, dash or backstep.",
        (false, true) => "L3 jumps; B rolls, dashes and backsteps.",
        _ => "Moves as in the game.",
    };

    private string MovesLine(bool ok) =>
        (ok ? MovesOnText() : "Couldn't write to the action script.");

    private string _shownScan = "";
    private bool _characterLoaded;
    // A box was just unticked: the script may still hold the change, so look at it once more.
    private bool _movesUndo;

    private void TickMoves()
    {
        // At once: the game's answers to the script are changed, so the script doesn't have to be found.
        var error = (_actionMask ??= new ActionMask(_game)).SetMoves(_noEvade, _l3Jump);
        if (error is null && !_movesUndo) { MovesStatus = MovesOnText(); return; }

        // Where that isn't possible (a port with other code): change the script itself. Finding it means going through nearly
        // all the game's memory: only for a ticked box (or to undo one), and not before a character is loaded.
        if (!_noEvade && !_l3Jump && !_movesUndo)
        {
            MovesStatus = MovesOnText();
            return;
        }
        if (!_characterLoaded) { MovesStatus = "Applies once a character is loaded."; return; }
        var found = _moves.EnsureFound();
        // Romain (0.2.374): keep the action script search result, in the status line hover text rather than under the checkbox.
        if (_moves.Diagnostics is { Length: > 0 } diag && diag != _shownScan)
        {
            _shownScan = diag;
            StatusDetail = _game.StatusText + "\nMoves: " + error + "\nAction script: " + diag;
        }
        if (!found)
        {
            if (!_noEvade && !_l3Jump && _moves.Misses >= 2) _movesUndo = false; // not there: nothing to undo
            if (_moves.Searching) MovesStatus = "Looking for the action script in the game's memory...";
            else if (_moves.LastScanResult is { } r && !_moves.Found) MovesStatus = "Not available yet (the game's action script wasn't found). Trying again in a moment.";
            return;
        }
        // The script already jumps on L3 (LanternEngine's option) and the box was never used: tick it rather than undo that.
        if (Settings.L3Jump is null && !_l3Jump && _moves.L3Jump == true) { _l3Jump = true; OnPropertyChanged(nameof(L3Jump)); }
        var ok = (_moves.NoEvade == _noEvade && _moves.L3Jump == _l3Jump) || (_moves.SetNoEvade(_noEvade) & _moves.SetL3Jump(_l3Jump));
        MovesStatus = MovesLine(ok);
        if (!ok) return;
        _movesUndo = false;
    }

    // ---------- Live boxes (show the game's value; type a new one and press Enter) ----------

    private string _hpBox = "", _echoesBox = "";
    public string HpBox { get => _hpBox; set => Set(ref _hpBox, value); }
    public string EchoesBox { get => _echoesBox; set => Set(ref _echoesBox, value); }
    public bool HpBoxEditing { get; set; }
    public bool EchoesBoxEditing { get; set; }

    private void TickLiveBoxes(PlayerSnapshot p)
    {
        if (!HpBoxEditing) HpBox = p.Valid ? p.Hp.ToString() : "";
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
        if (lamp is null) { LastAction = $"{w.Name} is in an area the tool has no lamp for"; return; }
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

        // Wait for the load to end. Moving the character while the loading screen is still up put it where the
        // ground wasn't loaded yet: it fell and arrived dead at some fog gates (Romain). bbhost warns the same.
        if (loading) return;
        // Load over. Move the way the game's own warps do (bbhost's boss rush: PreparePlayerWarp on the game thread,
        // checked a second later, asked again if needed). Writing the position alone didn't stick at the Witch of
        // Hemwick's fog gate: the game put the player back at the Hemwick Charnel Lane lamp.
        p.ArrivedAt ??= now;
        var pos = _game.ReadPosition();
        var close = pos is { } q && MathF.Abs(q.X - p.X) < 2 && MathF.Abs(q.Z - p.Z) < 2 && MathF.Abs(q.Y - p.Y) < 4;
        if (close)
        {
            if (++p.Tries >= 5) { _pending = null; LastAction = $"At {p.Name}."; }
            return;
        }
        p.Tries = 0;
        if (p.LastAsk is null || now - p.LastAsk > TimeSpan.FromSeconds(1))
        {
            p.LastAsk = now;
            p.Asks++;
            if (_items.RequestWarp(block.Value, p.X, p.Y, p.Z, p.Yaw)) p.GameWarps++;
            else _game.Teleport(p.X, p.Y, p.Z, p.Yaw);
        }
        if (now - p.ArrivedAt > TimeSpan.FromSeconds(15))
        {
            _pending = null;
            LastAction = $"Warp to {p.Name}: arrived at the lamp, but the move didn't stick ({p.Asks} tries, {p.GameWarps} game warps, "
                + $"block {block.Value:X8}, at {pos?.X:F1} {pos?.Y:F1} {pos?.Z:F1}, wanted {p.X:F1} {p.Y:F1} {p.Z:F1}; helper: {_items.Status})";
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
        _savedPosition = Settings.Position = pos;
        Settings.Save();
        ShowSavedPosition();
        LastAction = "Position saved";
        CommandManagerInvalidate();
    }

    private void ShowSavedPosition()
    {
        if (_savedPosition is { } p) SavedPositionText = $"{p.X:F2}, {p.Y:F2}, {p.Z:F2}  ({WarpTable.AreaName(p.Block)})";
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
