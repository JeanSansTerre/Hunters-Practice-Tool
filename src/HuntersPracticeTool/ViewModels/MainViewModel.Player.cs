using System.Collections.Generic;
using System.Collections.ObjectModel;
using HuntersPracticeTool.Game;

namespace HuntersPracticeTool.ViewModels;

/// <summary>One stat spin box in the Player tab: shows the game's value, arrows/wheel change it right away, Enter applies a typed value.</summary>
public sealed class StatRow : ViewModelBase
{
    public StatRow(string name, int offset, int min, int index) { Name = name; Offset = offset; Min = min; Index = index; }
    public string Name { get; }
    public int Offset { get; }     // in PlayerGameData
    public int Min { get; }
    public int Index { get; }      // position in the level-up call (0-5), -1 = insight (written directly)
    private string _box = "";
    public string Box { get => _box; set => Set(ref _box, value); }
    public bool Editing { get; set; }
}

/// <summary>A speed spin box (Utility tab): arrows/wheel move between preset steps, or type any value in range and press Enter.</summary>
public sealed class SpeedSpin : ViewModelBase
{
    private readonly float[] _steps;
    private readonly float _min, _max;
    private float _value;
    public SpeedSpin(float[] steps, float min, float max, float value) { _steps = steps; _min = min; _max = max; _value = Math.Clamp(value, min, max); _box = Format(_value); }
    public event Action? Changed;
    public float Value
    {
        get => _value;
        set
        {
            var v = Math.Clamp(value, _min, _max);
            if (v == _value) { if (!Editing) Box = Format(v); return; }
            _value = v;
            Box = Format(v);
            Changed?.Invoke();
        }
    }
    public string Text => Format(_value);
    private static string Format(float v) => v.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
    private string _box;
    public string Box { get => _box; set => Set(ref _box, value); }
    public bool Editing { get; set; }
    public void Step(int d)
    {
        // Next preset above / below the current value (typed values may sit between presets).
        float? next = d > 0 ? _steps.Where(x => x > _value + 1e-4f).Cast<float?>().FirstOrDefault()
                            : _steps.Where(x => x < _value - 1e-4f).Cast<float?>().LastOrDefault();
        if (next is { } n) Value = n;
    }
    /// <summary>Applies the typed text (comma or dot); returns false if it isn't a number.</summary>
    public bool Commit()
    {
        Editing = false;
        var t = Box.Trim().TrimEnd('x', 'X').Replace(',', '.');
        if (!float.TryParse(t, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) || float.IsNaN(v))
        { Box = Format(_value); return false; }
        Value = v;
        Box = Format(_value);
        return true;
    }
    private RelayCommand? _up, _down;
    public RelayCommand UpCommand => _up ??= new RelayCommand(() => Step(+1));
    public RelayCommand DownCommand => _down ??= new RelayCommand(() => Step(-1));
}

/// <summary>One of the game's leftover debug draw switches (a byte the debug menu toggles).</summary>
public sealed class DebugViewToggle(string name, string hint, Func<ulong> address, Func<ulong, bool, bool> write, bool inverted = false, bool synced = true) : ViewModelBase
{
    public string Name { get; } = name;
    public string Hint { get; } = hint;
    public Func<ulong> Address { get; } = address;
    public bool Inverted { get; } = inverted;
    public bool Synced { get; } = synced;
    private bool _on;
    public bool IsChecked
    {
        get => _on;
        set
        {
            if (_on == value) return;
            var a = Address();
            if (a == 0 || !write(a, value != Inverted)) { OnPropertyChanged(); return; }
            _on = value; OnPropertyChanged();
        }
    }
    public void Sync(bool value) { if (_on != value) { _on = value; OnPropertyChanged(nameof(IsChecked)); } }
}

public sealed partial class MainViewModel
{
    // Debug menu switches found in the game's code (image offsets). "All Draw Hit": byte [[0x553E880]]+0x32 (chr debug
    // menu, BN 0x1D2163B); "damage hit position": byte 0x553E89C (BN 0x1D22C22, read in the hit code BN 0x1E2D66A);
    // map low / high hit debug display: 0x556E8F0 / 0x556E8F1 (BN 0x1C89956).
    public ObservableCollection<DebugViewToggle> DebugViews { get; } = new();

    private void InitDebugViews()
    {
        bool W(ulong a, bool on) => _game.Memory is { } m && m.TryWrite(a, (byte)(on ? 1 : 0));
        ulong G(ulong off) => _game.Memory is not null && _game.IsAttached ? _game.Abs(off) : 0;
        // DamageMan = [0x553D740] (0x38 bytes, ctor BN 0x1C62E10; debug menu BN 0x1C6325A): +0x30 "debug sphere display",
        // +0x31 "debug info display". Same object and offset as DS3/Sekiro's DamageMan HitboxView (+0x30) that borgCode's
        // SilkySouls3 and SekiroTool switch on for their hitbox view.
        ulong Dmg(int off) => _game.Memory is { } m && _game.IsAttached && m.ResolvePointerChain(_game.Abs(0x553D740)) is var p && p != 0 ? p + (ulong)off : 0;
        DebugViews.Add(new("Hitbox view", "Shows attack hitboxes (the game's own debug spheres, DamageMan +0x30, as in DS3/Sekiro tools).", () => Dmg(0x30), W));
        HotkeyActions.Add(new HotkeyActionViewModel("Toggle.HitboxView", "Toggle: Hitbox view", () => DebugViews[0].IsChecked = !DebugViews[0].IsChecked));
        // Debug menu "デバッグ描画制御": map / object / character / SFX draw switches, bytes image 0x5127B88..0x5127B8B
        // (1 = drawn; menu BN 0x222FE75). "Hide" writes 0.
        DebugViews.Add(new("Hide map", "Stops drawing the map (ground and walls), so hitboxes and collision stand out.", () => G(0x5127B88), W, true));
        DebugViews.Add(new("Hide objects", "Stops drawing objects (doors, lamps, breakables...).", () => G(0x5127B89), W, true));
        DebugViews.Add(new("Hide characters", "Stops drawing characters (you and enemies); hitboxes still show.", () => G(0x5127B8A), W, true));
        DebugViews.Add(new("Hide effects", "Stops drawing effects (SFX: fire, sparks, fog...).", () => G(0x5127B8B), W, true));
        // Navmesh draw (debug menu "デバッグ描画制御", object [image 0x5540208], ctor BN 0x1E2F810): +0x2C90 all navmeshes,
        // +0x2C91 the one you stand on, +0x2C92 nearby ones. Event regions ("領域デバッグ描画", object [0x5540050], ctor BN 0x1CDB4D0)
        // +0x10. Enemy sight ranges ("全AIの索敵範囲描画" height / width angle): bytes 0x5544804 / 0x5544805.
        DebugViews.Add(new("Navmesh: all", "Draws every navmesh (the floor areas enemies walk on).", () => Obj(0x5540208, 0x2C90), W));
        DebugViews.Add(new("Navmesh: under you", "Draws the navmesh you're standing on.", () => Obj(0x5540208, 0x2C91), W));
        DebugViews.Add(new("Navmesh: nearby", "Draws the navmeshes near you.", () => Obj(0x5540208, 0x2C92), W));
        DebugViews.Add(new("Event regions", "Draws event areas (trigger zones) in white, blue when something reacts.", () => Obj(0x5540050, 0x10), W));
        // Enemy sight is drawn from each character's debug draw: WorldChrMan loop BN 0x1D18F80 calls ChrIns::DbgDraw
        // (vtable slot 0x678) unless byte [[0x553E880]]+0x130 ("ChrIns::DbgDraw無効にするか", BN 0x1D22F6C) is set; that
        // reaches the AI draw (BN 0x1696AF0) -> sight component (BN 0x16A9F40) -> sight draw (BN 0x16AEDD0).
        // One switch (Romain): writes both sight bytes (height 0x5544804, width 0x5544805) and, when on, clears the
        // character debug draw gate (Romain confirmed 0.2.234: both are needed).
        bool Sight(ulong a, bool on)
        {
            if (!W(a, on) || !W(a + 1, on)) return false;
            if (on && Obj(0x553E880, 0x130) is var gate && gate != 0) W(gate, false);
            return true;
        }
        // "All Draw Hit" ([[0x553E880]]+0x32, BN 0x1D2163B) is read inside ChrIns::DbgDraw (BN 0x1CD4346), so it showed
        // nothing in 0.2.210 while the gate above was set. Same gate handling as enemy sight.
        bool ChrDraw(ulong a, bool on)
        {
            if (!W(a, on)) return false;
            if (on && Obj(0x553E880, 0x130) is var gate && gate != 0) W(gate, false);
            return true;
        }
        DebugViews.Add(new("Character collision", "Draws each character's collision capsule (the pill that bumps into walls and other characters). The game's All Draw Hit switch.", () => Obj(0x553E880, 0x32), ChrDraw));
        DebugViews.Add(new("Enemy sight", "Draws every enemy's sight range as two cones (height and width) that line up with you when it focuses on you.", () => G(0x5544804), Sight));
        DebugViews.Add(new("Map collision, low hit", "Debug menu: ロウヒットデバッグ表示 (map collision for characters).", () => G(0x556E8F0), W));
        DebugViews.Add(new("Map collision, high hit", "Debug menu: ハイヒットデバッグ表示 (detailed map collision).", () => G(0x556E8F1), W));
    }

    private void TickDebugViews()
    {
        if (_game.Memory is not { } m) return;
        foreach (var v in DebugViews)
            if (v.Synced && v.Address() is var a && a != 0 && m.TryRead(a, out byte b)) v.Sync((b != 0) != v.Inverted);
    }

    private ulong Obj(ulong global, int off) => _game.Memory is { } m && _game.IsAttached && m.ResolvePointerChain(_game.Abs(global)) is var p && p != 0 ? p + (ulong)off : 0;

    // PlayerGameData = [[GameDataMan]+8]. Offsets from the debug menu's status page and LanternEngine (engine_state.cpp).
    private const int LevelOffset = 0x90;
    public ObservableCollection<StatRow> Stats { get; } =
    [
        new("Vitality", 0x40, 1, 0),
        new("Endurance", 0x48, 1, 1),
        new("Strength", 0x58, 1, 2),
        new("Skill", 0x60, 1, 3),
        new("Bloodtinge", 0x68, 1, 4),
        new("Arcane", 0x70, 1, 5),
    ];

    public StatRow Insight { get; } = new("Insight", 0x84, 0, -1);

    private string _levelText = "-", _playerToolStatus = "";
    public string LevelText { get => _levelText; private set => Set(ref _levelText, value); }
    public string PlayerToolStatus { get => _playerToolStatus; private set => Set(ref _playerToolStatus, value); }
    private string _utilityStatus = "";
    /// <summary>Status line of the Utility tab (shops, game speed, character data).</summary>
    public string UtilityStatus { get => _utilityStatus; private set => Set(ref _utilityStatus, value); }
    public RelayCommand RepairWeaponCommand { get; private set; } = null!;
    public RelayCommand BreakWeaponCommand { get; private set; } = null!;
    private bool _statBusy;

    private void InitPlayerTools()
    {
        InitDebugViews();
        RepairWeaponCommand = new RelayCommand(() => _ = WeaponDurabilityAsync(true), () => IsAttached);
        OpenGemSlotsCommand = new RelayCommand(() =>
        {
            var n = _items.OpenAllWeaponSlots();
            PlayerToolStatus = n < 0 ? "Couldn't read your weapons." : n == 0 ? "All your weapons already have their gem slots open." : $"Opened {n} gem slot(s).";
            LastAction = PlayerToolStatus;
        }, () => IsAttached);
        CopyWeaponDataCommand = new RelayCommand(() => _ = CopyWeaponDataAsync(), () => IsAttached);
        BreakWeaponCommand = new RelayCommand(() => _ = WeaponDurabilityAsync(false), () => IsAttached);
        HotkeyActions.Add(new HotkeyActionViewModel("RepairWeapon", "Repair right-hand weapon", () => _ = WeaponDurabilityAsync(true)));
        HotkeyActions.Add(new HotkeyActionViewModel("Toggle.ImmuneSlowPoison", "Toggle: Immune to slow poison", () => ImmuneSlowPoison = !ImmuneSlowPoison));
        HotkeyActions.Add(new HotkeyActionViewModel("Toggle.ImmuneRapidPoison", "Toggle: Immune to rapid poison", () => ImmuneRapidPoison = !ImmuneRapidPoison));
        HotkeyActions.Add(new HotkeyActionViewModel("Toggle.ImmuneFrenzy", "Toggle: Immune to frenzy", () => ImmuneFrenzy = !ImmuneFrenzy));
        HotkeyActions.Add(new HotkeyActionViewModel("RepairLeftWeapon", "Repair left-hand weapon", () => _ = WeaponDurabilityAsync(true, true)));
        HotkeyActions.Add(new HotkeyActionViewModel("BreakLeftWeapon", "Break left-hand weapon", () => _ = WeaponDurabilityAsync(false, true)));
        HotkeyActions.Add(new HotkeyActionViewModel("Toggle.NoDamage", "Toggle: No damage", () => NoDamage = !NoDamage));
        HotkeyActions.Add(new HotkeyActionViewModel("Toggle.InfinitePoise", "Toggle: Infinite poise", () => InfinitePoise = !InfinitePoise));
        HotkeyActions.Add(new HotkeyActionViewModel("Menu.MessengerShop", "Open messenger shop", () => _ = OpenShopAsync("Messenger shop", 100000, 109999)));
        HotkeyActions.Add(new HotkeyActionViewModel("Menu.Storage", "Open storage", () => _ = OpenTalkMenuAsync("Storage", ItemSpawner.StorageMenu)));
        HotkeyActions.Add(new HotkeyActionViewModel("Menu.UpgradeWeapon", "Open weapon upgrade", () => _ = OpenTalkMenuAsync("Upgrade weapon", ItemSpawner.UpgradeMenu)));
        HotkeyActions.Add(new HotkeyActionViewModel("Menu.BloodGems", "Open blood gems", () => _ = OpenGemMenuAsync(false)));
        HotkeyActions.Add(new HotkeyActionViewModel("Menu.MemoryAltar", "Open memory altar", () => _ = OpenGemMenuAsync(true)));
        HotkeyActions.Add(new HotkeyActionViewModel("Menu.Repair", "Open repair workshop", () => _ = OpenTalkMenuAsync("Repair workshop", ItemSpawner.RepairMenu)));
        HotkeyActions.Add(new HotkeyActionViewModel("Menu.HazeExtractor", "Open haze extractor", () => _ = OpenTalkMenuAsync("Haze extractor", ItemSpawner.HazeExtractorMenu)));
        HotkeyActions.Add(new HotkeyActionViewModel("Menu.SellShop", "Open messenger sell shop", () => _ = OpenSellShopAsync()));
        HotkeyActions.Add(new HotkeyActionViewModel("Menu.InsightShop", "Open insight shop", () => _ = OpenShopAsync("Insight shop", 200000, 200099)));
        HotkeyActions.Add(new HotkeyActionViewModel("GameSpeed.Up", "Game speed: faster", () => ChangeGameSpeed(+1)));
        HotkeyActions.Add(new HotkeyActionViewModel("GameSpeed.Down", "Game speed: slower", () => ChangeGameSpeed(-1)));
        HotkeyActions.Add(new HotkeyActionViewModel("Toggle.NoClip", "Toggle: No clip", () => NoClip = !NoClip));
        HotkeyActions.Add(new HotkeyActionViewModel("NoClip.Up", "No clip: move up", () => NoClipMove(1.5f)));
        HotkeyActions.Add(new HotkeyActionViewModel("NoClip.Down", "No clip: move down", () => NoClipMove(-1.5f)));
        HotkeyActions.Add(new HotkeyActionViewModel("GameSpeed.Reset", "Game speed: normal", () => ChangeGameSpeed(0)));
        HotkeyActions.Add(new HotkeyActionViewModel("Toggle.GameSpeed", "Toggle: Game speed", () => GameSpeedOn = !GameSpeedOn));
        HotkeyActions.Add(new HotkeyActionViewModel("Toggle.CharSpeed", "Toggle: Character speed", () => CharSpeedOn = !CharSpeedOn));
        HotkeyActions.Add(new HotkeyActionViewModel("CharSpeed.Up", "Character speed: faster", () => ChangeCharSpeed(+1)));
        HotkeyActions.Add(new HotkeyActionViewModel("CharSpeed.Down", "Character speed: slower", () => ChangeCharSpeed(-1)));
        HotkeyActions.Add(new HotkeyActionViewModel("Toggle.EnemySpeed", "Toggle: Enemy speed", () => EnemySpeedOn = !EnemySpeedOn));
        HotkeyActions.Add(new HotkeyActionViewModel("EnemySpeed.Up", "Enemy speed: faster", () => EnemySpeedSpin.Step(+1)));
        HotkeyActions.Add(new HotkeyActionViewModel("EnemySpeed.Down", "Enemy speed: slower", () => EnemySpeedSpin.Step(-1)));
        HotkeyActions.Add(new HotkeyActionViewModel("BreakWeapon", "Break right-hand weapon", () => _ = WeaponDurabilityAsync(false)));
        InitChalices();
    }

    public RelayCommand CopyWeaponDataCommand { get; private set; } = null!;
    public RelayCommand MessengerShopCommand => _msgShop ??= new RelayCommand(() => _ = OpenShopAsync("Messenger shop", 100000, 109999), () => IsAttached);
    public RelayCommand InsightShopCommand => _insShop ??= new RelayCommand(() => _ = OpenShopAsync("Insight shop", 200000, 200099), () => IsAttached);
    private RelayCommand? _msgShop, _insShop;

    private RelayCommand? _startWep, _startGun, _storage, _upgrade, _levelUp, _t23, _t84, _t85, _t87;
    public RelayCommand StorageCommand => _storage ??= new RelayCommand(() => _ = OpenTalkMenuAsync("Storage", ItemSpawner.StorageMenu), () => IsAttached);
    public RelayCommand UpgradeWeaponCommand => _upgrade ??= new RelayCommand(() => _ = OpenTalkMenuAsync("Upgrade weapon", ItemSpawner.UpgradeMenu), () => IsAttached);
    public RelayCommand LevelUpCommand => _levelUp ??= new RelayCommand(() => _ = OpenTalkMenuAsync("Level up", ItemSpawner.LevelUpMenu), () => IsAttached);
    public RelayCommand RepairCommand => _t23 ??= new RelayCommand(() => _ = OpenTalkMenuAsync("Repair workshop", ItemSpawner.RepairMenu), () => IsAttached);
    public RelayCommand HazeExtractorCommand => _t87 ??= new RelayCommand(() => _ = OpenTalkMenuAsync("Haze extractor", ItemSpawner.HazeExtractorMenu), () => IsAttached);
    public RelayCommand StartingWeaponCommand => _startWep ??= new RelayCommand(() => _ = OpenTalkMenuAsync("Starting weapon", ItemSpawner.StartingWeaponMenu), () => IsAttached);
    public RelayCommand StartingFirearmCommand => _startGun ??= new RelayCommand(() => _ = OpenTalkMenuAsync("Starting firearm", ItemSpawner.StartingFirearmMenu), () => IsAttached);
    public RelayCommand BloodGemsCommand => _t84 ??= new RelayCommand(() => _ = OpenGemMenuAsync(false), () => IsAttached);
    public RelayCommand MemoryAltarCommand => _t85 ??= new RelayCommand(() => _ = OpenGemMenuAsync(true), () => IsAttached);

    private async Task OpenGemMenuAsync(bool runes)
    {
        var error = await _items.OpenGemMenuAsync(runes);
        var name = runes ? "Memory altar" : "Blood gems";
        UtilityStatus = error is null ? $"{name}: asked the game to open it." : $"{name}: {error}";
    }

    private async Task OpenTalkMenuAsync(string name, (ulong A, ulong B) fns)
    {
        var error = await _items.OpenTalkMenuAsync(fns);
        UtilityStatus = error is null ? $"{name}: asked the game to open it." : $"{name}: {error}";
    }

    private RelayCommand? _sellShop;
    public RelayCommand SellShopCommand => _sellShop ??= new RelayCommand(() => _ = OpenSellShopAsync(), () => IsAttached);

    private async Task OpenSellShopAsync()
    {
        var error = await _items.OpenSellShopAsync();
        UtilityStatus = error is null ? "Sell shop: asked the game to open it." : $"Sell shop: {error}";
    }

    private async Task OpenShopAsync(string name, int begin, int end)
    {
        var error = await _items.OpenShopAsync(begin, end);
        UtilityStatus = error is null ? $"{name}: asked the game to open it." : $"{name}: {error}";
    }

    // Game speed: the helper scales each frame's time on the game thread (Game/stub.asm speed part).
    private SpeedSpin? _gameSpeedSpin;
    public SpeedSpin GameSpeedSpin
    {
        get
        {
            if (_gameSpeedSpin is null)
            {
                _gameSpeedSpin = new SpeedSpin([0.1f, 0.25f, 0.5f, 0.75f, 1f, 1.5f, 2f, 2.5f, 3f, 3.5f, 4f, 4.5f, 5f], 0.05f, 5f, 1f);
                _gameSpeedSpin.Changed += () =>
                {
                    if (_gameSpeedOn) ApplyGameSpeed();
                    else UtilityStatus = $"Game speed set to {GameSpeedText}: tick Game speed to use it.";
                };
            }
            return _gameSpeedSpin;
        }
    }
    private float _gameSpeed => GameSpeedSpin.Value;
    public string GameSpeedText => $"{GameSpeedSpin.Text}x";

    private bool _gameSpeedOn;
    /// <summary>Game speed on/off (Romain): the spin box chooses the speed, this applies it or goes back to normal.</summary>
    public bool GameSpeedOn
    {
        get => _gameSpeedOn;
        set { if (Set(ref _gameSpeedOn, value)) ApplyGameSpeed(); }
    }

    private void ChangeGameSpeed(int step)
    {
        if (step == 0) { GameSpeedOn = false; return; }
        GameSpeedSpin.Step(step);
    }

    private void ApplyGameSpeed()
    {
        var next = _gameSpeedOn ? _gameSpeed : 1f;
        if (!_items.SetGameSpeed(next)) { UtilityStatus = "Game speed: " + _items.Status; return; }
        UtilityStatus = _gameSpeedOn ? $"Game speed {GameSpeedText}" + (next > 1f ? " (above 1x can be uneven at 30 FPS)." : ".") : "Game speed normal.";
    }
    // Character speed: the player's animation module ([chr+0x3B0]+0x30, vtable image 0x5335030) plays animations at
    // dt * [+0x308] (per-frame factor, reset to 1 each frame) * [+0x374] ("PlaySpeed|再生速度" in the chr debug menu,
    // default 1.0, update at BN 0x1E196B2). Scaling the animation, not the frame time, so it works at 30 FPS too.
    private const int AnimModule = 0x30, AnimPlaySpeed = 0x374;
    private const ulong AnimModuleVtable = 0x5335030;
    private SpeedSpin? _charSpeedSpin;
    public SpeedSpin CharSpeedSpin
    {
        get
        {
            if (_charSpeedSpin is null)
            {
                // Steps chosen by Romain (0.2.265 test).
                _charSpeedSpin = new SpeedSpin([0.25f, 0.5f, 0.75f, 1f, 1.5f, 2f, 2.5f, 3f, 3.5f, 4f, 4.5f, 5f], 0.05f, 5f, 1.5f);
                _charSpeedSpin.Changed += () =>
                    UtilityStatus = _charSpeedOn ? ApplyCharSpeed(true) : $"Character speed set to {CharSpeedText}: tick Character speed to use it.";
            }
            return _charSpeedSpin;
        }
    }
    private float _charSpeed => CharSpeedSpin.Value;
    public string CharSpeedText => $"{CharSpeedSpin.Text}x";
    private bool _charSpeedOn;
    public bool CharSpeedOn
    {
        get => _charSpeedOn;
        set { if (Set(ref _charSpeedOn, value)) UtilityStatus = ApplyCharSpeed(true); }
    }

    private void ChangeCharSpeed(int step) => CharSpeedSpin.Step(step);

    private string ApplyCharSpeed(bool report)
    {
        if (_game.Memory is not { } m || !_game.IsAttached) return "Character speed: not attached.";
        if (_game.IsLoading()) return "Character speed: waiting for the game to finish loading.";
        var chr = m.ResolvePointerChain(_game.Abs(Offsets.WorldChrMan), Offsets.WorldChrMan_PlayerChr);
        if (chr == 0 || !m.TryRead(chr + 0x3B0, out ulong mods) || mods == 0) return "Character speed: no character loaded.";
        if (!m.TryRead(mods + AnimModule, out ulong anim) || anim == 0 || !m.TryRead(anim, out ulong vt))
            return "Character speed: animation module not found.";
        if (vt != _game.Abs(AnimModuleVtable)) return $"Character speed: unexpected animation module (vtable {vt:X}).";
        var want = _charSpeedOn ? _charSpeed : 1f;
        if (!m.TryRead(anim + AnimPlaySpeed, out float cur)) return "Character speed: couldn't read it.";
        if (cur != want && !m.TryWrite(anim + AnimPlaySpeed, want)) return "Character speed: couldn't write it.";
        return _charSpeedOn ? $"Character speed {CharSpeedText}." : "Character speed normal.";
    }

    public RelayCommand CopyAiDrawProbeCommand => _copyAiProbe ??= new RelayCommand(() =>
    {
        var text = _game.AiDrawProbe();
        try { System.Windows.Clipboard.SetText(text); DebugViewStatus = "Enemy data copied: paste it in the thread."; }
        catch { DebugViewStatus = text; }
    }, () => IsAttached);
    private RelayCommand? _copyAiProbe;
    private string _debugViewStatus = "";
    public string DebugViewStatus { get => _debugViewStatus; private set => Set(ref _debugViewStatus, value); }
    public RelayCommand OpenGemSlotsCommand { get; private set; } = null!;

    public RelayCommand CopyCharacterDataCommand => _copyChr ??= new RelayCommand(() =>
    {
        var text = _game.PlayerModulesProbe();
        try { System.Windows.Clipboard.SetText(text); UtilityStatus = "Character data copied: paste it in the thread."; }
        catch { UtilityStatus = text; }
    }, () => IsAttached);
    private RelayCommand? _copyChr;

    private async Task CopyWeaponDataAsync()
    {
        var text = await _items.DumpRightWeaponAsync();
        try { System.Windows.Clipboard.SetText(text); PlayerToolStatus = "Weapon data copied: paste it in the thread."; }
        catch { PlayerToolStatus = text; }
    }

    private async Task WeaponDurabilityAsync(bool repair, bool left = false)
    {
        if (!IsAttached) return;
        var error = await _items.SetWeaponDurabilityAsync(repair, left);
        var hand = left ? "Left" : "Right";
        PlayerToolStatus = error ?? (repair ? $"{hand}-hand weapon repaired." : $"{hand}-hand weapon broken (durability 0).");
        LastAction = PlayerToolStatus;
    }
    private RelayCommand? _repairLeft, _breakLeft;
    public RelayCommand RepairLeftWeaponCommand => _repairLeft ??= new RelayCommand(() => _ = WeaponDurabilityAsync(true, true), () => IsAttached);
    public RelayCommand BreakLeftWeaponCommand => _breakLeft ??= new RelayCommand(() => _ = WeaponDurabilityAsync(false, true), () => IsAttached);

    // Status immunity (player): the resist module [chr+0x3B0]+0x28 (vtable image 0x5335900, 0x58 bytes) keeps the
    // REMAINING resistance at +0x10 (5 ints: slow poison, rapid poison, bleed, frenzy, beasthood) and the full value at
    // +0x24, recomputed by the game (BN 0x1E5C560). Buildup lowers the remaining value and the status triggers at 0
    // (0.2.272 zeroed it, which triggered it: Romain got poisoned). While on, the remaining value is refilled every tick.
    private bool _immunePoison, _immuneFrenzy;
    private bool _immuneRapid;
    /// <summary>Rapid poison is the game's bleed slot (gauge 2, 出血), see BossBars.GaugeNames.</summary>
    public bool ImmuneRapidPoison
    {
        get => _immuneRapid;
        set { if (Set(ref _immuneRapid, value)) { ApplyImmunity(2, value); UpdateImmunityTimer(); LastAction = value ? "Immune to rapid poison" : "Rapid poison back to normal"; } }
    }
    public bool ImmuneSlowPoison
    {
        get => _immunePoison;
        set { if (Set(ref _immunePoison, value)) { ApplyImmunity(0, value); UpdateImmunityTimer(); LastAction = value ? "Immune to slow poison" : "Slow poison back to normal"; } }
    }
    public bool ImmuneFrenzy
    {
        get => _immuneFrenzy;
        set
        {
            if (!Set(ref _immuneFrenzy, value)) return;
            ApplyImmunity(3, value);
            UpdateImmunityTimer();
            _spBlock ??= new SpEffectBlock(_game);
            var error = _spBlock.SetIds(value ? FrenzySourceEffects : []);
            LastAction = (value ? "Immune to frenzy" : "Frenzy back to normal") + (error is null ? "" : $" (frenzy sources: {error})");
            MovesStatus = LastAction;
        }
    }

    // Frenzy sources (SpEffectParam, Romain's effect list near a Winter Lantern in Mensis, 0.2.275): 4690-4694 the
    // Mensis zone (4691/4693/4694 drain 0.3/0.4/0.5% max HP: the HP loss he saw), 5280-5299 a Winter Lantern's gaze
    // (every 0.1 s, chains 5290+ frenzy buildup), 5220-5239 frenzy going off (5230+: 70% max HP). Blocked for the
    // player while Immune to frenzy is on (Game/SpEffectBlock.cs).
    private SpEffectBlock? _spBlock;
    private static readonly int[] FrenzySourceEffects =
        [.. Enumerable.Range(4690, 5), .. Enumerable.Range(5220, 20), .. Enumerable.Range(5280, 20)];

    // Refilled at ~60 Hz (not only on the 100 ms tick) so the bar barely moves (Romain saw it flicker in 0.2.273).
    private System.Windows.Threading.DispatcherTimer? _immunityTimer;
    private void UpdateImmunityTimer()
    {
        if (_immunePoison || _immuneFrenzy || _immuneRapid || _noDamage)
        {
            _immunityTimer ??= new System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.Normal) { Interval = TimeSpan.FromMilliseconds(15) };
            _immunityTimer.Tick -= ImmunityTick;
            _immunityTimer.Tick += ImmunityTick;
            _immunityTimer.Start();
        }
        else _immunityTimer?.Stop();
    }
    private void ImmunityTick(object? sender, EventArgs e)
    {
        if (_immuneFrenzy && _spBlock is not null && _game.Memory is { } mem && _game.IsAttached)
            _spBlock.SetPlayer(mem.ResolvePointerChain(_game.Abs(Offsets.WorldChrMan), Offsets.WorldChrMan_PlayerChr));
        if (_immunePoison) ApplyImmunity(0, true);
        if (_immuneRapid) ApplyImmunity(2, true);
        if (_immuneFrenzy) ApplyImmunity(3, true);
        if (_noDamage) ApplyHpLock();
    }

    private void ApplyImmunity(int gauge, bool on)
    {
        if (!on || _game.Memory is not { } m || !_game.IsAttached || _game.IsLoading()) return;
        var chr = m.ResolvePointerChain(_game.Abs(Offsets.WorldChrMan), Offsets.WorldChrMan_PlayerChr);
        if (chr == 0) return;
        var resist = m.ResolvePointerChain(chr + 0x3B0, Offsets.Modules_Resist);
        if (resist == 0) return;
        var cur = resist + (ulong)Offsets.Resist_Current + (ulong)(gauge * 4);
        if (m.TryRead(cur + 20, out int full) && full > 0 && m.TryRead(cur, out int c) && c != full) m.TryWrite(cur, full);
    }

    private ulong PlayerData() => _game.Memory is { } m && _game.IsAttached ? m.ResolvePointerChain(_game.Abs(Offsets.GameDataMan), 0x8) : 0;

    private int? ReadPlayerInt(int offset) =>
        PlayerData() is var p && p != 0 && _game.Memory!.TryRead(p + (ulong)offset, out int v) ? v : null;

    // Infinite poise: the game's "event super armor" bit, byte [[chr+0x3B0]+0x48]+0x22 bit 0 (debug display "EventSuperArmor",
    // image 0x18D05EE). The hit reaction code (image 0x1A2C1B7) treats a character with it set as having super armor, so
    // hits don't stagger. Events can set and clear it, so the tool sets it again every tick while the toggle is on.
    private bool _infinitePoise;
    public bool InfinitePoise
    {
        get => _infinitePoise;
        set { if (Set(ref _infinitePoise, value)) { ApplyPoise(value, true); LastAction = value ? "Infinite poise on" : "Infinite poise off"; } }
    }

    // No damage (player only): the data module's flags ([[chr+0x3B0]+0x20]+0x200) bit 0x8 is the per-character
    // "no damage" switch. Every damage path checks it next to the global All No Damage byte 0x553E891
    // (BN 0x1E2BD7E, 0x1E2EA45, 0x1E35B75, 0x1E583F6). Bit 0x4 next to it is the per-character No Dead.
    private bool _noDamage;
    public bool NoDamage
    {
        get => _noDamage;
        set
        {
            if (!Set(ref _noDamage, value)) return;
            ApplyNoDamage(value, true);
            _hpLock = -1;
            _hpLockChr = 0;
            UpdateImmunityTimer();
            LastAction = value ? "No damage on" : "No damage off";
        }
    }

    private void ApplyNoDamage(bool on, bool force)
    {
        if (_game.Memory is not { } m || !_game.IsAttached) return;
        var chr = m.ResolvePointerChain(_game.Abs(Offsets.WorldChrMan), Offsets.WorldChrMan_PlayerChr);
        if (chr == 0) return;
        var data = m.ResolvePointerChain(chr + 0x3B0, 0x20);
        if (data == 0 || !m.TryRead(data + Offsets.Data_Flags, out ushort f)) return;
        // 0x8 = no damage from hits; 0x4 = can't die (per-character No Dead), so nothing that bypasses the first can
        // kill you before the HP lock below puts your HP back.
        var want = on ? (ushort)(f | 0xC) : (ushort)(f & ~0xC);
        if (want != f && (on || force)) m.TryWrite(data + Offsets.Data_Flags, want);
    }

    // Broader No damage (Romain, like SilkySouls): poison, rapid poison, frenzy, damaging floors and effects all go
    // around the "no damage" bit, so the HP lock puts back any HP you lose (every ~15 ms). Healing raises the lock.
    private int _hpLock = -1;
    private ulong _hpLockChr;
    private void ApplyHpLock()
    {
        if (_game.Memory is not { } m || !_game.IsAttached) return;
        if (_game.IsLoading()) { _hpLock = -1; return; }
        var chr = m.ResolvePointerChain(_game.Abs(Offsets.WorldChrMan), Offsets.WorldChrMan_PlayerChr);
        if (chr == 0) return;
        var data = m.ResolvePointerChain(chr + 0x3B0, 0x20);
        if (data == 0 || !m.TryRead(data + Offsets.Data_Hp, out int hp) || !m.TryRead(data + Offsets.Data_MaxHp, out int max)) return;
        if (chr != _hpLockChr) { _hpLockChr = chr; _hpLock = -1; }
        if (_hpLock < 0 || hp > _hpLock || _hpLock > max) { _hpLock = Math.Min(hp, max); return; }
        if (hp < _hpLock) m.TryWrite(data + Offsets.Data_Hp, _hpLock);
    }

    private void ApplyPoise(bool on, bool force)
    {
        if (_game.Memory is not { } m || !_game.IsAttached) return;
        var chr = m.ResolvePointerChain(_game.Abs(Offsets.WorldChrMan), Offsets.WorldChrMan_PlayerChr);
        if (chr == 0) return;
        var module = m.ResolvePointerChain(chr + 0x3B0, 0x48);
        if (module == 0 || !m.TryRead(module + 0x22, out byte b)) return;
        var want = on ? (byte)(b | 1) : (byte)(b & ~1);
        if (want != b && (on || force)) m.TryWrite(module + 0x22, want);
    }

    // No clip (test): the player's manipulator ([[chr+0x58]+0x80 or +0x280], the one whose +8 is the chr) has the
    // debug switch "マップヒット無効デバッグ" (map hit off) at byte +0x288 (debug menu entry BN 0x1917EC6). The chr's
    // debug display (BN 0x1CD054F) shows "No Gravity 重力無視" as bit 6 of byte chr+0x1E1. Both are set every tick
    // while on; the up / down buttons move the player 1.5 m with the same-map teleport.
    private ActionMask? _actionMask;
    private bool _noClipWalls = true;
    /// <summary>Part of No clip: the game's DisableMapHit bit, separate so it can be tested on its own.</summary>
    public bool NoClipWalls
    {
        get => _noClipWalls;
        set { if (Set(ref _noClipWalls, value) && _noClip) UtilityStatus = ApplyNoClip(true, true); }
    }

    private bool _noClip;
    public bool NoClip
    {
        get => _noClip;
        set
        {
            if (!Set(ref _noClip, value)) return;
            UtilityStatus = ApplyNoClip(value, true);
            // While flying, L2 / R2 (Arm_L2 3, Arm_R2 1) only move you: hide them from the move script.
            _actionMask ??= new ActionMask(_game);
            var maskError = _actionMask.SetMask(value ? ~((1UL << 1) | (1UL << 3)) : ulong.MaxValue);
            if (maskError is not null) UtilityStatus += $" L2/R2 still attack ({maskError}).";
            _noClipTimer ??= CreateNoClipTimer();
            if (value) { _noClipLast = DateTime.UtcNow; _flyOnSent = false; _noClipTimer.Start(); }
            else
            {
                // Safe landing: keep the fall height at 0 until you've stood still on something for half a second.
                _items.SetFly(false, 0, 0); _flyOnSent = false;
                _landing = _items.SetSafeFall(true);
                _ = SnapToGroundAsync();
                _landingStarted = DateTime.UtcNow; _landingStill = DateTime.UtcNow; _landingY = float.NaN;
                if (!_landing) _noClipTimer.Stop();
            }
        }
    }

    // Flying: while No clip is on, L2 moves up and R2 down (analog) at the chosen speed, and your own walking is
    // multiplied (speed / 2 m/s). Runs at ~60 Hz with the same-map teleport.
    private SpeedSpin? _noClipSpin;
    public SpeedSpin NoClipSpeedSpin
    {
        get
        {
            if (_noClipSpin is null)
            {
                _noClipSpin = new SpeedSpin([2f, 5f, 7.5f, 10f, 15f, 20f], 0.5f, 20f, Settings.NoClipSpeed > 0 ? Settings.NoClipSpeed : 5f);
                _noClipSpin.Changed += () => { Settings.NoClipSpeed = _noClipSpin.Value; Settings.Save(); };
            }
            return _noClipSpin;
        }
    }
    private float NoClipSpeedValue => NoClipSpeedSpin.Value;
    private System.Windows.Threading.DispatcherTimer? _noClipTimer;
    private DateTime _noClipLast;
    private float _flyUpSent = float.NaN, _flyBoostSent = float.NaN;
    private bool _flyOnSent, _landing;
    private DateTime _landingStarted, _landingStill;
    private float _landingY = float.NaN;

    private System.Windows.Threading.DispatcherTimer CreateNoClipTimer()
    {
        var t = new System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.Normal) { Interval = TimeSpan.FromMilliseconds(16) };
        t.Tick += (_, _) => NoClipFly();
        return t;
    }

    private void NoClipFly()
    {
        var now = DateTime.UtcNow;
        _noClipLast = now;
        if (!_noClip)
        {
            if (!_landing || !IsAttached) { _noClipTimer?.Stop(); return; }
            var y = _game.ReadPosition()?.Y ?? float.NaN;
            if (float.IsNaN(_landingY) || Math.Abs(y - _landingY) > 0.02f) { _landingY = y; _landingStill = now; }
            if ((now - _landingStill).TotalSeconds > 0.5 || (now - _landingStarted).TotalSeconds > 30)
            {
                _items.SetSafeFall(false);
                _landing = false;
                _noClipTimer?.Stop();
            }
            return;
        }
        if (!IsAttached) return;
        if (_game.IsLoading())
        {
            if (_flyOnSent && _items.SetFly(false, 0, 0)) _flyOnSent = false;
            return;
        }
        var (l, r, _, _) = HuntersPracticeTool.Native.XInput.Analog();
        float vert = (l > 0.1f ? l : 0) - (r > 0.1f ? r : 0);
        // The helper moves you once per game frame (stub.asm flycode); the tool only passes the trigger and speed.
        // 2 m/s = the game's own walking pace: above it, your own walking gets an extra multiple.
        var speed = NoClipSpeedValue;
        var up = vert * speed;
        var boost = Math.Max(0f, speed / 2f - 1f);
        if (up != _flyUpSent || boost != _flyBoostSent || !_flyOnSent)
        {
            if (_items.SetFly(true, up, boost)) { _flyUpSent = up; _flyBoostSent = boost; _flyOnSent = true; }
        }
    }

    private string ApplyNoClip(bool on, bool force)
    {
        if (_game.Memory is not { } m || !_game.IsAttached) return "No clip: not attached.";
        if (_game.IsLoading()) return "No clip: waiting for the game to finish loading.";
        var chr = m.ResolvePointerChain(_game.Abs(Offsets.WorldChrMan), Offsets.WorldChrMan_PlayerChr);
        if (chr == 0 || !m.TryRead(chr + 0x58, out ulong ctrl) || ctrl == 0) return "No clip: no character loaded.";
        // 0.2.253-0.2.255 touched manipulator +0x288 ("map hit off" debug entry, BN 0x1917E90) and the game crashed
        // every time, even when only writing it back to 0: it isn't a plain byte switch. Left alone now.
        var parts = new List<string>();
        // The game's own script function DisableMapHit(chr, on) (BN 0x172F7A0, registered by name at BN 0x173DCCD)
        // sets bit 0x10 of the u16 at [chr+0x58]+0x114. Same write here, every tick while on.
        if (m.TryRead(ctrl + 0x114, out ushort mh))
        {
            var walls = on && _noClipWalls;
            var want = walls ? (ushort)(mh | 0x10) : (ushort)(mh & ~0x10);
            if (want != mh && (walls || force)) m.TryWrite(ctrl + 0x114, want);
            parts.Add($"map hit off={(walls ? 1 : 0)}");
        }
        if (m.TryRead(chr + 0x1E1, out byte g))
        {
            var want = on ? (byte)(g | 0x40) : (byte)(g & ~0x40);
            if (want != g && (on || force)) m.TryWrite(chr + 0x1E1, want);
            parts.Add($"no gravity={(on ? 1 : 0)}");
        }
        return $"No clip {(on ? "on" : "off")} ({string.Join(", ", parts)}).";
    }

    // Turning No clip off: put you on the first ground straight below (the game's map ray cast), if one is found.
    private async Task SnapToGroundAsync()
    {
        var pos = _game.ReadPosition();
        if (pos is not { } p) return;
        var ground = await _items.GroundBelowAsync(p.X, p.Y, p.Z);
        if (ground is not { } g) { UtilityStatus = "No clip off: no ground found below, falling safely."; return; }
        if (p.Y - g < 0.3f) { UtilityStatus = "No clip off."; return; }
        UtilityStatus = _game.Teleport(p.X, g + 0.05f, p.Z, p.Yaw) ? $"No clip off: landed {p.Y - g:0.0} m below." : "No clip off: couldn't move you down, falling safely.";
    }

    private void NoClipMove(float dy)
    {
        var pos = _game.ReadPosition();
        if (pos is not { } p) { UtilityStatus = "No clip: couldn't read your position."; return; }
        UtilityStatus = _game.Teleport(p.X, p.Y + dy, p.Z, p.Yaw) ? $"Moved {(dy > 0 ? "up" : "down")}." : "Couldn't move you.";
    }

    private RelayCommand? _clipUp, _clipDown;
    public RelayCommand NoClipUpCommand => _clipUp ??= new RelayCommand(() => NoClipMove(1.5f), () => IsAttached);
    public RelayCommand NoClipDownCommand => _clipDown ??= new RelayCommand(() => NoClipMove(-1.5f), () => IsAttached);

    private void TickStats()
    {
        TickDebugViews();
        if (_noClip) ApplyNoClip(true, false);
        if (_charSpeedOn) ApplyCharSpeed(false);
        TickEnemySpeed();
        if (_infinitePoise) ApplyPoise(true, false);
        if (_noDamage) ApplyNoDamage(true, false);
        if (_immunePoison) ApplyImmunity(0, true);
        if (_immuneRapid) ApplyImmunity(2, true);
        if (_immuneFrenzy) ApplyImmunity(3, true);
        LevelText = ReadPlayerInt(LevelOffset)?.ToString() ?? "-";
        foreach (var s in Stats)
            if (!s.Editing) s.Box = ReadPlayerInt(s.Offset)?.ToString() ?? "";
        if (!Insight.Editing) Insight.Box = ReadPlayerInt(Insight.Offset)?.ToString() ?? "";
    }

    /// <summary>Arrows and mouse wheel.</summary>
    public void StepStat(StatRow row, int delta)
    {
        if (ReadPlayerInt(row.Offset) is not { } v) { PlayerToolStatus = LastAction = "No character loaded (load a save first)."; return; }
        _ = SetStatAsync(row, v + delta);
    }

    /// <summary>Enter in a stat box.</summary>
    public void ApplyStatBox(StatRow row)
    {
        row.Editing = false;
        if (int.TryParse(row.Box.Trim(), out var v)) _ = SetStatAsync(row, v);
    }

    private async Task SetStatAsync(StatRow row, int value)
    {
        value = Math.Clamp(value, row.Min, 99);
        var p = PlayerData();
        if (p == 0) { PlayerToolStatus = "No character loaded."; return; }
        if (row.Index < 0)
        {
            // Insight: a plain number the game reads when needed (the debug menu edits it the same way).
            PlayerToolStatus = _game.Memory!.TryWrite(p + (ulong)row.Offset, value) ? $"Insight set to {value}." : "Couldn't set Insight.";
            row.Box = value.ToString();
            LastAction = PlayerToolStatus;
            return;
        }
        if (_statBusy) return;
        _statBusy = true;
        try
        {
            var stats = new int[6];
            foreach (var s in Stats)
                if (s.Index >= 0)
                {
                    if (ReadPlayerInt(s.Offset) is not { } v) { PlayerToolStatus = "Couldn't read your stats."; return; }
                    stats[s.Index] = v;
                }
            if (ReadPlayerInt(LevelOffset) is not { } level) { PlayerToolStatus = "Couldn't read your level."; return; }
            var old = stats[row.Index];
            if (old == value) { row.Box = value.ToString(); return; }
            stats[row.Index] = value;
            level = Math.Max(1, level + value - old);
            var error = await _items.ApplyStatsAsync(level, stats);
            PlayerToolStatus = error ?? $"{row.Name} set to {value} (level {level}).";
            LastAction = PlayerToolStatus;
            row.Box = value.ToString();
        }
        finally { _statBusy = false; }
    }
}
