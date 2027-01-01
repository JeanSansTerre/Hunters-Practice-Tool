using System.Diagnostics;
using HuntersPracticeTool.Memory;

namespace HuntersPracticeTool.Game;

public enum ConnectionState { NotRunning, Attaching, Attached, Failed }

public readonly record struct PlayerSnapshot(
    bool Valid, int Hp, int MaxHp, int Stamina, int MaxStamina, float X, float Y, float Z, bool HasPosition);

/// <summary>Finds the game process, locates the game image by signature, and reads/writes game values.</summary>
public sealed partial class GameConnection : IDisposable
{
    private readonly AobPattern _signature = new(Offsets.ImageSignature);

    public ProcessMemory? Memory { get; private set; }
    public ulong ImageBase { get; private set; }
    public ConnectionState State { get; private set; } = ConnectionState.NotRunning;
    public string StatusText { get; private set; } = "Game not running";
    public string? ProcessName => Memory?.Process.ProcessName;
    public int ProcessId => Memory?.Process.Id ?? 0;

    public bool IsAttached => State == ConnectionState.Attached && Memory is { HasExited: false };

    public static Process? FindGameProcess()
    {
        foreach (var name in Offsets.GameProcessNames)
        {
            var found = Process.GetProcessesByName(name);
            if (found.Length > 0) return found[0];
        }
        return null;
    }

    /// <summary>Tries to attach. Safe to call repeatedly from a background thread.</summary>
    public void TryAttach(CancellationToken token = default)
    {
        if (IsAttached) return;
        Detach();

        var process = FindGameProcess();
        if (process is null)
        {
            SetState(ConnectionState.NotRunning, "Game not running");
            return;
        }

        SetState(ConnectionState.Attaching, $"Found {process.ProcessName}.exe, looking for the game image...");
        var memory = ProcessMemory.Open(process);
        if (memory is null)
        {
            SetState(ConnectionState.Failed, $"Could not open {process.ProcessName}.exe (try running the tool as administrator)");
            return;
        }

        var baseAddr = FindImageBase(memory, token);
        if (baseAddr == 0)
        {
            memory.Dispose();
            SetState(ConnectionState.Failed,
                $"{process.ProcessName}.exe found but the game image was not (still loading, or unsupported game version). Retrying...");
            return;
        }

        Memory = memory;
        ImageBase = baseAddr;
        SetState(ConnectionState.Attached, $"Attached to {process.ProcessName}.exe (pid {process.Id})");
    }

    private ulong FindImageBase(ProcessMemory memory, CancellationToken token)
    {
        // 1) Fast path: the usual fixed base.
        var buf = new byte[_signature.Length];
        foreach (var candidate in Offsets.LikelyImageBases)
        {
            if (memory.Read(candidate + Offsets.ImageSignatureOffset, buf) && _signature.MatchesAt(buf, 0))
                return candidate;
        }

        // 2) Signature scan. Skip the port's own executable: LanternEngine keeps a copy of this pattern in it.
        ulong modStart = 0, modEnd = 0;
        try
        {
            var main = memory.Process.MainModule;
            if (main is not null)
            {
                modStart = (ulong)main.BaseAddress;
                modEnd = modStart + (ulong)main.ModuleMemorySize;
            }
        }
        catch { /* access to module list can fail; not fatal */ }

        bool OutsideModule(MemoryRegion r) => modEnd == 0 || r.End <= modStart || r.Start >= modEnd;

        var regions = memory.EnumerateRegions().Where(OutsideModule).ToList();

        // Code is executable, so look there first, then everywhere else readable.
        var hits = AobScanner.Scan(memory, _signature, regions.Where(r => r.IsExecutable), token: token);
        if (hits.Count == 0)
            hits = AobScanner.Scan(memory, _signature, regions.Where(r => !r.IsExecutable && r.Size < 0x4000_0000), token: token);

        // Prefer a base that is 64 KB aligned, like a real image mapping.
        var bases = hits.Where(h => h >= Offsets.ImageSignatureOffset)
                        .Select(h => h - Offsets.ImageSignatureOffset).ToList();
        return bases.FirstOrDefault(b => (b & 0xFFFF) == 0, bases.FirstOrDefault());
    }

    public void Detach()
    {
        Memory?.Dispose();
        Memory = null;
        ImageBase = 0;
        LastLockOnChr = 0;
        if (State == ConnectionState.Attached) SetState(ConnectionState.NotRunning, "Game closed");
    }

    private void SetState(ConnectionState state, string text)
    {
        State = state;
        StatusText = text;
    }

    public ulong Abs(ulong imageOffset) => ImageBase + imageOffset;

    // ---------- Debug flags ----------

    public bool TryReadFlag(DebugFlagInfo flag, out bool value)
    {
        value = false;
        if (!IsAttached || !Memory!.TryRead(Abs(flag.Offset), out byte b)) return false;
        value = b != 0;
        return true;
    }

    public bool WriteFlag(DebugFlagInfo flag, bool value) =>
        IsAttached && Memory!.TryWrite(Abs(flag.Offset), (byte)(value ? 1 : 0));

    // ---------- Player ----------

    private ulong PlayerModules()
    {
        if (!IsAttached) return 0;
        return Memory!.ResolvePointerChain(Abs(Offsets.WorldChrMan), Offsets.WorldChrMan_PlayerChr, Offsets.ChrIns_Modules);
    }

    public PlayerSnapshot ReadPlayer()
    {
        var modules = PlayerModules();
        if (modules == 0) return default;
        var m = Memory!;

        if (!m.TryRead(modules + Offsets.Modules_Data, out ulong data) || data == 0) return default;
        m.TryRead(data + Offsets.Data_Hp, out int hp);
        m.TryRead(data + Offsets.Data_MaxHp, out int maxHp);
        m.TryRead(data + Offsets.Data_Stamina, out int st);
        m.TryRead(data + Offsets.Data_MaxStamina, out int maxSt);

        float x = 0, y = 0, z = 0;
        var hasPos = m.TryRead(modules + Offsets.Modules_Physics, out ulong phys) && phys != 0
                     && m.TryRead(phys + Offsets.Physics_Position, out x)
                     && m.TryRead(phys + Offsets.Physics_Position + 4, out y)
                     && m.TryRead(phys + Offsets.Physics_Position + 8, out z);

        return new PlayerSnapshot(true, hp, maxHp, st, maxSt, x, y, z, hasPos);
    }

    /// <summary>Sets player HP to a value, clamped to 1..max HP. Returns the value written, or -1.</summary>
    public int SetHp(int value)
    {
        var modules = PlayerModules();
        if (modules == 0 || !Memory!.TryRead(modules + Offsets.Modules_Data, out ulong data) || data == 0) return -1;
        if (!Memory.TryRead(data + Offsets.Data_MaxHp, out int maxHp) || maxHp <= 0 || maxHp > 10000) return -1;
        var v = Math.Clamp(value, 1, maxHp);
        return Memory.TryWrite(data + Offsets.Data_Hp, v) ? v : -1;
    }

    /// <summary>Sets player HP to its max value. Refuses if the max value doesn't look sane.</summary>
    public bool RefillHp()
    {
        var modules = PlayerModules();
        if (modules == 0 || !Memory!.TryRead(modules + Offsets.Modules_Data, out ulong data) || data == 0) return false;
        if (!Memory.TryRead(data + Offsets.Data_MaxHp, out int maxHp) || maxHp <= 0 || maxHp > 10000) return false;
        return Memory.TryWrite(data + Offsets.Data_Hp, maxHp);
    }

    /// <summary>
    /// Quits to the title screen, doing the same writes as the game's own Quit Game "Yes".
    /// </summary>
    public bool Quitout()
    {
        if (!IsAttached) return false;
        var m = Memory!;
        if (!m.TryRead(Abs(Offsets.QuitMan), out ulong man) || man == 0) return false;
        m.TryRead(Abs(Offsets.QuitNetMan), out ulong net);
        m.TryRead(Abs(Offsets.GameDataMan), out ulong gdm);

        var hasPlayer = gdm != 0 && m.TryRead(gdm + 8, out ulong player) && player != 0;
        m.TryRead(man + Offsets.QuitMan_Busy, out int busy);
        byte block = 1;
        if (net != 0) m.TryRead(net + Offsets.QuitNet_Block, out block);

        if (hasPlayer && busy == 0 && net != 0 && block == 0)
        {
            m.TryWrite(man + Offsets.QuitMan_SaveRequest, 1);
            if (m.TryRead(net + Offsets.QuitNet_Active, out byte active) && active != 0)
            {
                m.TryWrite(net + Offsets.QuitNet_Flag1548, (byte)1);
                m.TryRead(Abs(Offsets.QuitNetCount), out int count);
                m.TryRead(net + Offsets.QuitNet_Slot, out int slot);
                m.TryWrite(net + Offsets.QuitNet_Flag1547, (byte)(count > 0 && slot == -1 ? 0 : 1));
                m.TryWrite(net + Offsets.QuitNet_Flag1549, (byte)0);
            }
        }
        return m.TryWrite(man + Offsets.QuitMan_QuitRequest, 1);
    }

    /// <summary>
    /// Closes the game like clicking its window's X. If it is still running after the wait, it is ended.
    /// Returns false if the game wasn't found.
    /// </summary>
    public static async Task<bool> CloseGameAsync(TimeSpan wait)
    {
        var p = FindGameProcess();
        if (p is null) return false;
        try
        {
            p.CloseMainWindow();
            var deadline = DateTime.UtcNow + wait;
            while (!p.HasExited && DateTime.UtcNow < deadline) await Task.Delay(200);
            if (!p.HasExited) p.Kill(entireProcessTree: true);
        }
        catch (InvalidOperationException) { /* already gone */ }
        return true;
    }

    public void Dispose() => Detach();
}
