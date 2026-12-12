using System.Collections.Generic;
using System.Linq;
using System.Text;
using HuntersPracticeTool.Game;

namespace HuntersPracticeTool.ViewModels;

// Milestone 4: Chalice dungeons without restrictions (Romain 2026-12-09).
public sealed partial class MainViewModel
{
    private readonly Chalices _chalices = new();

    private string _chaliceStatus = "";
    public string ChaliceStatus { get => _chaliceStatus; private set => Set(ref _chaliceStatus, value); }

    private string _currentAltarText = "-";
    public string CurrentAltarText { get => _currentAltarText; private set => Set(ref _currentAltarText, value); }

    private bool _freeRituals;
    private bool _ritualsChecked;
    // Boss gates always open: pull the levers again once the warp's load is over (the map may reset them while loading).
    private DateTime? _gatesAfterLoad;
    private bool _gatesSawLoad;
    private DateTime? _gatesRepeatUntil;
    private int _gatesTick;
    public bool FreeRituals
    {
        get => _freeRituals;
        set
        {
            if (value == _freeRituals || _ritualsBusy) return;
            // The box flips at once; the table is written in the background (Romain 0.2.295: the lag made him click twice).
            _freeRituals = value;
            OnPropertyChanged();
            _ = ApplyFreeRitualsAsync(value);
        }
    }

    private bool _ritualsBusy;

    private async Task ApplyFreeRitualsAsync(bool on)
    {
        _ritualsBusy = true;
        string? error = null;
        try { error = await Task.Run(() => { if (on) return _chalices.EnableFreeRituals(_game); _chalices.DisableFreeRituals(_game); return null; }); }
        finally { _ritualsBusy = false; }
        if (error is not null)
        {
            _freeRituals = false;
            OnPropertyChanged(nameof(FreeRituals));
            ChaliceStatus = "Cheap rituals: " + error;
            return;
        }
        ChaliceStatus = on ? "Cheap rituals on: every ritual (rites included) costs 1 Blood Echo and 1 of its first material. Use Give ritual materials once." : "Cheap rituals off: normal costs.";
        LastAction = ChaliceStatus;
    }

    /// <summary>Romain 0.2.295: gates open after a warp, so when this is on every dungeon warp pulls the levers first.</summary>
    public bool GatesAlwaysOpen
    {
        get => Settings.GatesAlwaysOpen;
        set { Settings.GatesAlwaysOpen = value; Settings.Save(); OnPropertyChanged(); }
    }

    /// <summary>Dungeon lamps as Romain found them (0.2.284): 1 entrance, then per layer its start and the lamp behind its boss
    /// arena (2/3 layer 1, 4/5 layer 2, ...). Lamp 10 warps into the void, so it isn't offered.</summary>
    public IReadOnlyList<DungeonLampChoice> DungeonLamps { get; } =
        [new(1, "Entrance"), new(2, "Layer 1"), new(3, "After boss 1"), new(4, "Layer 2"), new(5, "After boss 2"),
         new(6, "Layer 3"), new(7, "After boss 3"), new(8, "Layer 4 (Lower Pthumeru; cut elsewhere)"), new(9, "After boss 4 (Lower Pthumeru; cut elsewhere)")];
    public IReadOnlyList<int> AltarNumbers { get; } = Enumerable.Range(1, Chalices.DungeonIndexCount).ToList();
    public sealed record DungeonLampChoice(int Number, string Name);

    private int _selectedAltar = 1;
    public int SelectedAltar { get => _selectedAltar; set => Set(ref _selectedAltar, value); }

    private RelayCommand? _dumpObjects;
    public RelayCommand DumpObjectsCommand => _dumpObjects ??= new RelayCommand(() =>
    {
        var text = Chalices.DumpDungeonObjects(_game);
        try
        {
            System.IO.File.WriteAllText(System.IO.Path.Combine(AppContext.BaseDirectory, "dungeon-objects.txt"), text);
            var copied = false;
            for (var tries = 0; tries < 10 && !copied; tries++)
            {
                try { System.Windows.Clipboard.SetDataObject(text, true); copied = true; }
                catch (System.Runtime.InteropServices.COMException) { System.Threading.Thread.Sleep(100); }
            }
            ChaliceStatus = copied ? "Dungeon objects copied and saved to dungeon-objects.txt next to the tool: paste it in the thread."
                : "Dungeon objects saved to dungeon-objects.txt next to the tool (the clipboard was busy): attach the file in the thread.";
        }
        catch (Exception e) { ChaliceStatus = "Dungeon objects: " + e.Message; }
        LastAction = ChaliceStatus;
    }, () => IsAttached);

    private RelayCommand? _findLinks;
    public RelayCommand FindLinksCommand => _findLinks ??= new RelayCommand(() => _ = FindLinksAsync(), () => IsAttached);

    /// <summary>Data for Claude: every place in the game's memory holding a boss lever / door entity id (2901xxx), with the
    /// numbers around it, to find the table that gives each its "device" flag (12900528 etc., stored in a short form).</summary>
    private async Task FindLinksAsync()
    {
        ChaliceStatus = "Find device links: scanning the game's memory (can take a minute)...";
        var m = _game.Memory!;
        var targets = Chalices.BossEntities(_game);
        if (targets.Count == 0) { ChaliceStatus = "Find device links: no boss lever or door found here (enter a dungeon first)."; return; }
        var text = await Task.Run(() =>
        {
            var sb = new System.Text.StringBuilder();
            sb.AppendLine($"Device links, {CurrentAltarText}, entities {string.Join(",", targets.OrderBy(x => x))}");
            var hits = 0;
            ulong scanned = 0;
            var img = _game.ImageBase;
            var regions = m.EnumerateRegions().Where(r => (r.Protect & 0xCC) != 0 && r.Size <= 0x4000_0000)
                .OrderBy(r => r.Start >= img ? 0 : 1).ThenBy(r => r.Start).ToList();
            var buf = new byte[0x100000];
            foreach (var r in regions)
            {
                if (scanned > 16UL << 30 || hits >= 400) break;
                for (ulong off = 0; off < r.Size && hits < 400; off += (ulong)buf.Length)
                {
                    var len = (int)Math.Min((ulong)buf.Length, r.Size - off);
                    var chunk = len == buf.Length ? buf : new byte[len];
                    if (!m.Read(r.Start + off, chunk)) continue;
                    scanned += (ulong)len;
                    for (var i = 0x40; i + 0x40 <= len; i += 4)
                    {
                        var v = BitConverter.ToInt32(chunk, i);
                        if (v < 2901000 || v > 2901999 || !targets.Contains(v)) continue;
                        hits++;
                        sb.Append($"{r.Start + off + (ulong)i:X} {v} |");
                        for (var k = -0x40; k < 0x40; k += 4)
                        {
                            var x = BitConverter.ToInt32(chunk, i + k);
                            sb.Append(' ').Append(x is > -100000 and < 100000000 ? x.ToString() : "~");
                        }
                        sb.AppendLine();
                        if (hits >= 400) break;
                    }
                }
            }
            sb.AppendLine($"{hits} hits, {scanned >> 20} MB scanned");
            return sb.ToString();
        });
        var file = System.IO.Path.Combine(AppContext.BaseDirectory, "device-links.txt");
        try { System.IO.File.WriteAllText(file, text); } catch { file = "(could not save)"; }
        ChaliceStatus = $"Find device links done: saved to {file}. Attach that file in the thread.";
        LastAction = ChaliceStatus;
    }

    private RelayCommand? _openGates;
    public RelayCommand OpenGatesCommand => _openGates ??= new RelayCommand(() => _ = OpenGatesAsync(), () => IsAttached);

    private async Task OpenGatesAsync()
    {
        var n = Chalices.PullAllLevers(_game);
        if (n < 0) { ChaliceStatus = "Open boss gates: no current dungeon (enter one first)."; LastAction = ChaliceStatus; return; }
        var doors = Chalices.BossDoorEntities(_game).Count;
        if (Chalices.DeviceScan is { IsCompleted: false } scan)
        {
            ChaliceStatus = $"Open boss gates: finding this dungeon's door switches ({doors} boss doors; can take up to a minute)...";
            await scan;
            n = Chalices.PullAllLevers(_game);
        }
        var altar = Chalices.CurrentDungeonIndex(_game);
        var devices = altar is { } al ? Chalices.KnownDeviceFlags(_game, al) : null;
        ChaliceStatus = devices is { Count: > 0 }
            ? $"Opened every boss gate in {CurrentAltarText}'s dungeon ({devices.Count / 2} of {doors} doors unlocked: {string.Join(",", devices.Select(f => f % 1000))})."
            : $"Open boss gates: pulled the levers in {CurrentAltarText}'s dungeon, but could not find its door switches ({doors} boss doors seen), so doors may say \"Locked by a device\" once.";
        LastAction = ChaliceStatus;
    }

    private RelayCommand? _giveMaterials;
    public RelayCommand GiveMaterialsCommand => _giveMaterials ??= new RelayCommand(() => _ = GiveMaterialsAsync(), () => IsAttached);

    private async Task GiveMaterialsAsync()
    {
        int given = 0;
        string? lastError = null;
        foreach (var id in Chalices.AllMaterials)
        {
            var error = await _items.GiveAsync(ItemCategory.Consumable, id, 99);
            if (error is null) given++;
            else { lastError = error; break; }
        }
        ChaliceStatus = lastError is null
            ? $"Gave 99 of each of {given} ritual materials and rite offerings."
            : $"Gave {given} materials, then: {lastError}";
        LastAction = ChaliceStatus;
    }

    private RelayCommand? _giveChalices, _dungeonLamp, _enterAltar, _flagWatchStart, _flagWatchShow;
    public RelayCommand GiveAllChalicesCommand => _giveChalices ??= new RelayCommand(() => _ = GiveAllChalicesAsync(), () => IsAttached);
    public RelayCommand DungeonLampCommand => _dungeonLamp ??= new RelayCommand(p => WarpToDungeonLamp(p is int i ? i : 1), _ => IsAttached);
    public RelayCommand EnterAltarCommand => _enterAltar ??= new RelayCommand(EnterAltarDungeon, () => IsAttached);
    public RelayCommand FlagWatchStartCommand => _flagWatchStart ??= new RelayCommand(StartFlagWatch, () => IsAttached);
    public RelayCommand FlagWatchShowCommand => _flagWatchShow ??= new RelayCommand(ShowFlagChanges, () => IsAttached && _flagBaseline is not null);

    private bool _chalicesInit;
    private void InitChalices()
    {
        if (_chalicesInit) return;
        _chalicesInit = true;
        HotkeyActions.Add(new HotkeyActionViewModel("Toggle.FreeRituals", "Toggle: Cheap chalice rituals", () => { if (IsAttached) FreeRituals = !FreeRituals; }));
        HotkeyActions.Add(new HotkeyActionViewModel("Toggle.RepeatBossAction", "Toggle: Repeat last action (bosses, lock-on target)", () => { if (IsAttached) RepeatAction = !RepeatAction; }));
        HotkeyActions.Add(new HotkeyActionViewModel("RepeatBossAction.Next", "Repeat last action: pick the next attack", RepeatPickAgain));
        HotkeyActions.Add(new HotkeyActionViewModel("Chalice.OpenGates", "Open boss gates (current dungeon)", () => OpenGatesCommand.Execute(null)));
        HotkeyActions.Add(new HotkeyActionViewModel("FlagWatch.Start", "Flag watcher: start", StartFlagWatch));
        HotkeyActions.Add(new HotkeyActionViewModel("FlagWatch.Show", "Flag watcher: show changes", ShowFlagChanges));
    }

    private DateTime _chaliceLast;
    private void TickChalices()
    {
        TickRepeatAction();
        TickActionLearning();
        if (_gatesAfterLoad is { } since)
        {
            var loading = _game.IsLoading();
            if (loading) _gatesSawLoad = true;
            // The dungeon's levers and doors (and their device flags) show up a moment after the load screen, so keep
            // pulling once a second for 15 s after it.
            else if (_gatesSawLoad) { _gatesAfterLoad = null; _gatesRepeatUntil = DateTime.UtcNow.AddSeconds(15); }
            else if ((DateTime.UtcNow - since).TotalSeconds > 20) _gatesAfterLoad = null;
        }
        if ((DateTime.UtcNow - _chaliceLast).TotalMilliseconds < 1000) return;
        _chaliceLast = DateTime.UtcNow;
        if (_gatesRepeatUntil is { } until)
        {
            if (DateTime.UtcNow > until || !GatesAlwaysOpen) _gatesRepeatUntil = null;
            else if (!_game.IsLoading()) Chalices.PullAllLevers(_game);
        }
        // Also covers dungeons entered without the tool (altar, lamp): with the box ticked, re-pull every 3 s.
        else if (GatesAlwaysOpen && ++_gatesTick % 3 == 0 && !_game.IsLoading()) Chalices.PullAllLevers(_game);
        var index = Chalices.CurrentDungeonIndex(_game);
        CurrentAltarText = index is { } i ? $"altar {i + 1}" : "none";
        // Costs left cheap by an earlier run of the tool (closed or restarted while on): put them back once.
        if (!_ritualsBusy && !_freeRituals && !_ritualsChecked && !_game.IsLoading()) _ritualsChecked = _chalices.DisableFreeRituals(_game);
        // The game can reload its params (title screen / new load): free the rituals again.
        if (_ritualsBusy) return;
        if (_freeRituals && !_chalices.StillFree(_game))
        {
            _chalices.Forget();
            if (_chalices.EnableFreeRituals(_game) is null) ChaliceStatus = "Cheap rituals on (applied again after a load).";
        }
    }

    private void DetachChalices()
    {
        DetachRepeat();
        _seenFor = 0;
        SeenActions.Clear();
        _chalices.Forget();
        _freeRituals = false;
        _ritualsChecked = false;
        OnPropertyChanged(nameof(FreeRituals));
        _flagBaseline = null;
        CurrentAltarText = "-";
    }

    private async Task GiveAllChalicesAsync()
    {
        int given = 0;
        string? lastError = null;
        foreach (var (id, _) in Chalices.AllChalices)
        {
            var error = await _items.GiveAsync(ItemCategory.Consumable, id, 1);
            if (error is null) given++;
            else { lastError = error; break; }
        }
        ChaliceStatus = lastError is null
            ? $"Gave all {given} chalices (fixed and root, Sinister ones included)."
            : $"Gave {given} chalices, then: {lastError}";
        LastAction = ChaliceStatus;
    }

    private void WarpToDungeonLamp(int number)
    {
        if (!IsAttached) return;
        _pending = null;
        if (GatesAlwaysOpen) { Chalices.PullAllLevers(_game); _gatesAfterLoad = DateTime.UtcNow; _gatesSawLoad = false; }
        var target = _game.LampWarp(Chalices.DungeonLampFirst + number - 1, out var error);
        var label = DungeonLamps.FirstOrDefault(l => l.Number == number)?.Name ?? $"lamp {number}";
        ChaliceStatus = target is null ? $"{label}: {error}" : $"Warping to {label} of the current dungeon ({CurrentAltarText})...";
        LastAction = ChaliceStatus;
    }

    private void EnterAltarDungeon()
    {
        if (!IsAttached) return;
        if (!Chalices.SetCurrentDungeonIndex(_game, SelectedAltar - 1)) { ChaliceStatus = "Could not set the current altar (no save loaded?)."; return; }
        _pending = null;
        if (GatesAlwaysOpen) { Chalices.PullAllLevers(_game); _gatesAfterLoad = DateTime.UtcNow; _gatesSawLoad = false; }
        var target = _game.LampWarp(Chalices.DungeonLampFirst, out var error);
        ChaliceStatus = target is null ? $"Enter altar {SelectedAltar}: {error}" : $"Entering the dungeon of altar {SelectedAltar} (test)...";
        LastAction = ChaliceStatus;
    }

    // ---------- Flag watcher (finds which event flags a lever, gate or lamp changes) ----------

    private Dictionary<uint, byte[]>? _flagBaseline;
    private DateTime _flagBaselineAt;

    private void StartFlagWatch()
    {
        if (!IsAttached) return;
        _flagBaseline = _game.SnapshotEventFlags();
        _flagBaselineAt = DateTime.Now;
        ChaliceStatus = _flagBaseline is null
            ? "Flag watcher: could not read the event flags (no save loaded?)."
            : $"Flag watcher started ({_flagBaseline.Count} flag blocks). Now do the thing (pull the lever...), then press Show changes.";
        CommandManagerInvalidate();
    }

    private void ShowFlagChanges()
    {
        if (!IsAttached || _flagBaseline is null) return;
        var now = _game.SnapshotEventFlags();
        var size = _game.EventFlagBlockSize();
        if (now is null || size == 0) { ChaliceStatus = "Flag watcher: could not read the event flags."; return; }
        var changes = new List<(uint Id, bool On)>();
        foreach (var (block, bytes) in now)
        {
            _flagBaseline.TryGetValue(block, out var before);
            for (var i = 0; i < bytes.Length; i++)
            {
                var was = before is not null && i < before.Length ? before[i] : (byte)0;
                if (was == bytes[i]) continue;
                for (var bit = 0; bit < 8; bit++)
                {
                    var mask = 0x80 >> bit;
                    if ((was & mask) == (bytes[i] & mask)) continue;
                    changes.Add((block * size + (uint)(i * 8 + bit), (bytes[i] & mask) != 0));
                }
            }
        }
        var sb = new StringBuilder();
        var block0 = _game.PlayerBlock();
        sb.Append($"Flag changes since {_flagBaselineAt:HH:mm:ss}, map {(block0 is { } b ? $"m{b >> 24}_{(b >> 16) & 0xFF:00}" : "?")}, altar {CurrentAltarText}: {changes.Count}");
        foreach (var (id, on) in changes.Take(300)) sb.Append($"\n{id} {(on ? "on" : "off")}");
        if (changes.Count > 300) sb.Append($"\n... {changes.Count - 300} more");
        var text = sb.ToString();
        try { System.Windows.Clipboard.SetText(text); ChaliceStatus = text + "\n(copied: paste it in the thread)"; }
        catch { ChaliceStatus = text; }
        _flagBaseline = now;
        _flagBaselineAt = DateTime.Now;
    }
}
