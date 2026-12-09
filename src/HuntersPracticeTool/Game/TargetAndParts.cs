namespace HuntersPracticeTool.Game;

/// <summary>One breakable part of a character (a limb, the head...), with its own HP.</summary>
/// <summary>Group = the body-part indexes the part covers (its "Parts[n] index" entries in the game's debug view):
/// what tells one limb from another, since the event id can move between limbs.</summary>
public readonly record struct PartInfo(int EventId, int Hp, int MaxHp, string Group = "", int BaseMax = 0, bool Done = false)
{
    /// <summary>Broken: the game then sets HP and max to ~21,470,000 until she heals it (Romain on Amelia:
    /// 322/322 -> 21469998/21469998 -> healed 322/322; a finished limb reads 21469443/-2).</summary>
    public bool Broken => Hp <= 0 || MaxHp <= 0 || MaxHp >= 1_000_000 || Hp >= 1_000_000 || Done;
}

/// <summary>
/// Breakable parts and the locked-on enemy.
///
/// Parts: the game keeps up to 40 "event parts" (Lua/event command AddEventParts) in a manager at
/// [[image+0x553B108]+0x20], slots at +0x8. Each one (0x150 bytes, constructor image 0x130E2F0) has its own HP:
/// +0x0 base max HP, +0x4 max HP, +0x8 HP, +0xC event id, +0x10 owner's character handle (= ChrIns+8; the add functions
/// image 0x13DA0C0 / 0x13DA200 resolve it with the handle lookup 0x13C97A0) (from the game's debug view:
/// "baseMaxHp:[%d] MaxHp:[%d] Hp:[%d]", "OwnerID", "PassDam / PartsDam / RetDam").
///
/// Lock-on: the lock-on manager [image+0x553E860] rebuilds a list of candidates every frame at +0x8 (next +0x80,
/// flags +0x90 with 0x20 = the one picked, +0x88 -> target whose +0x64 is a character handle). The player is
/// locked on when byte [[player+0x58]+0x245] is 0 (what the action script's env "ロック中か" reads, image 0x1A13B55).
/// </summary>
public sealed partial class GameConnection
{
    private const ulong EventPartsHolder = 0x553B108;
    private const ulong LockOnMan = 0x553E860;

    /// <summary>Every part the game is tracking now: (part, owner value at +0x10).</summary>
    public List<(PartInfo Part, int Owner)> ReadAllParts()
    {
        var list = new List<(PartInfo, int)>();
        if (!IsAttached) return list;
        var m = Memory!;
        if (!m.TryRead(Abs(EventPartsHolder), out ulong holder) || holder == 0) return list;
        if (!m.TryRead(holder + 0x20, out ulong man) || man == 0) return list;
        var slots = new byte[40 * 8];
        if (!m.Read(man + 8, slots)) return list;
        var head = new byte[0x150];
        for (var i = 0; i < 40; i++)
        {
            var p = BitConverter.ToUInt64(slots, i * 8);
            if (p == 0 || !m.Read(p, head)) continue;
            var max = BitConverter.ToInt32(head, 4);
            var hp = BitConverter.ToInt32(head, 8);
            var groups = new List<int>();
            for (var k = 0; k < 30; k++)
            {
                var e = BitConverter.ToUInt64(head, 0x18 + k * 8);
                if (e != 0 && m.TryRead(e, out int idx)) groups.Add(idx);
            }
            var id = BitConverter.ToInt32(head, 0xC);
            var baseMax = BitConverter.ToInt32(head, 0);
            list.Add((new PartInfo(id, hp, max, string.Join("+", groups), baseMax, head[0x116] != 0),
                BitConverter.ToInt32(head, 0x10)));
        }
        return list;
    }

    /// <summary>The breakable parts of this character that the game is tracking right now. The owner field is
    /// matched against the character's handle and, failing that, against its map entity id.</summary>
    public PartInfo[] ReadParts(ulong chr)
    {
        if (!IsAttached || chr == 0) return [];
        var all = ReadAllParts();
        if (all.Count == 0) return [];
        Memory!.TryRead(chr + Offsets.ChrIns_Handle, out int chrHandle);
        // The owner is the character's map entity id (Ludwig: 0x33E460 = 3400800). The handle -> entity lists don't
        // always have the boss, so look for the owner values inside the character itself (its entity id is a field).
        var entity = EntityOfHandle(chrHandle);
        var body = new byte[0x1000];
        var owners = all.Select(x => x.Owner).Where(o => o > 0).ToHashSet();
        if (entity <= 0 && Memory.Read(chr, body))
            for (var o = 0; o + 4 <= body.Length; o += 4)
            {
                var v = BitConverter.ToInt32(body, o);
                if (owners.Contains(v)) { entity = v; break; }
            }
        var exact = all.Where(x => x.Owner == chrHandle || (entity > 0 && x.Owner == entity)).ToList();
        // A boss's later phase can carry its parts on a second map entity of the same group (Ludwig: phase 1 parts
        // on 3400800, phase 2 parts on 3400850, while the bar stays on 3400800). When the bar shows a phase name
        // (NpcName id not ending in 0, e.g. 451005), use the newest entity of the group that has parts.
        var nameId = NpcNameId(chr);
        if (entity > 0 && nameId > 0 && nameId % 10 != 0)
        {
            var group = all.Where(x => x.Owner / 100 == entity / 100 && x.Owner != entity).ToList();
            if (group.Count > 0)
            {
                var newest = group.Max(x => x.Owner);
                if (newest > entity) exact = group.Where(x => x.Owner == newest).ToList();
            }
        }
        LastPartsEntity = entity;
        return Dedupe(exact.Select(x => x.Part));
    }

    /// <summary>When a boss heals a limb the game adds that part again (same id) and the broken one can linger:
    /// keep one per id, the unbroken one, in first-seen order.</summary>
    public static PartInfo[] Dedupe(IEnumerable<PartInfo> parts)
    {
        var list = new List<PartInfo>();
        foreach (var p in parts)
        {
            var i = list.FindIndex(x => x.EventId == p.EventId);
            if (i < 0) list.Add(p);
            else if (list[i].Broken && !p.Broken) list[i] = p;
        }
        return list.ToArray();
    }

    /// <summary>Entity the last ReadParts call matched (for the status line).</summary>
    public int LastPartsEntity { get; private set; }

    private Dictionary<int, int> _entityByHandle = new();
    private DateTime _entityMapAt;

    /// <summary>Map entity id of the character with this handle, from every block's {entity, handle} list
    /// (WorldBlockChr +0xF0 count, +0xF8 array), rebuilt at most once a second. 0 if it has none.</summary>
    public int EntityOfHandle(int handle)
    {
        if ((DateTime.UtcNow - _entityMapAt).TotalMilliseconds > 1000 || (!_entityByHandle.ContainsKey(handle) && (DateTime.UtcNow - _entityMapAt).TotalMilliseconds > 250))
        {
            _entityMapAt = DateTime.UtcNow;
            var map = new Dictionary<int, int>();
            var m = Memory!;
            if (m.TryRead(Abs(Offsets.WorldChrMan), out ulong wcm) && wcm != 0
                && m.TryRead(wcm + 0x20, out int blockCount) && m.TryRead(wcm + 0x28, out ulong blocks) && blocks != 0
                && blockCount is > 0 and < 64)
                for (var b = 0; b < blockCount; b++)
                {
                    var block = blocks + (ulong)(b * 0x160);
                    if (!m.TryRead(block + 0xF0, out int n) || n is <= 0 or > 65536) continue;
                    if (!m.TryRead(block + 0xF8, out ulong arr) || arr == 0) continue;
                    var buf = new byte[n * 8];
                    if (!m.Read(arr, buf)) continue;
                    for (var i = 0; i < n; i++) map[BitConverter.ToInt32(buf, i * 8 + 4)] = BitConverter.ToInt32(buf, i * 8);
                }
            _entityByHandle = map;
        }
        return _entityByHandle.GetValueOrDefault(handle);
    }

    private readonly Dictionary<int, (ulong Chr, DateTime At)> _ownerCache = new();

    private ulong OwnerChr(int entity)
    {
        if (entity <= 0 || entity >= 0x10000000) return 0;
        if (_ownerCache.TryGetValue(entity, out var c) && (DateTime.UtcNow - c.At).TotalMilliseconds < 2000) return c.Chr;
        var chr = FindChrByEntity(entity);
        _ownerCache[entity] = (chr, DateTime.UtcNow);
        return chr;
    }

    /// <summary>One line per part, for the Enemies tab: owner value, HP. Helps match parts to characters.</summary>
    public string PartsDiagnostics(IEnumerable<BossInfo> bosses)
    {
        var all = ReadAllParts();
        if (all.Count == 0) return "Breakable parts in the game right now: 0";
        var sb = new System.Text.StringBuilder($"Breakable parts in the game right now: {all.Count}");
        foreach (var (p, owner) in all) sb.Append($"\n  owner {owner:X8}: {p.Hp} / {p.MaxHp} (id {p.EventId}, base {p.BaseMax}, done {p.Done}, group {p.Group})");
        foreach (var b in bosses) sb.Append($"\n  {b.Name}: handle {b.Handle:X8}, entity {EntityOfHandle(b.Handle):X8}, parts owner {LastPartsEntity:X8}");
        return sb.ToString();
    }

    public string TargetDiagnostics { get; private set; } = "";
    public ulong LastLockOnChr { get; private set; }

    /// <summary>Diagnostic for hurtboxes: for you and your lock-on target, the manipulator's sub-objects and the model
    /// resources the ragdoll is built from (manipulator init BN 0x1912500: [[[chr+0x30]+0x28]+0x80] type 4 -> +0x98 -> +0xA0).</summary>
    public string PlayerModulesProbe()
    {
        if (!IsAttached || Memory is not { } m) return "not attached";
        var player = m.ResolvePointerChain(Abs(Offsets.WorldChrMan), Offsets.WorldChrMan_PlayerChr);
        if (player == 0) return "no player";
        string V(ulong v) => v >= Abs(0) && v < Abs(0x6000000) ? $"img+{v - Abs(0):X}" : $"{v:X}";
        string P(ulong p) => p == 0 ? "0" : m.TryRead(p, out ulong vt) ? $"{p:X}(vt {V(vt)})" : $"{p:X}(?)";
        ulong R(ulong p) => m.TryRead(p, out ulong v) ? v : 0;
        var sb = new System.Text.StringBuilder();
        ReadLockOnTarget();
        foreach (var (name, chr) in new[] { ("you", player), ("target", LastLockOnChr) })
        {
            if (chr == 0) { sb.AppendLine($"{name}: none"); continue; }
            sb.AppendLine($"{name}: chr {P(chr)} +358={(m.TryRead(chr + 0x358, out ushort f) ? f.ToString("X4") : "?")}");
            var ctrl = R(chr + 0x58);
            sb.AppendLine($" ctrl {P(ctrl)}");
            foreach (var off in new ulong[] { 0x80, 0x280 })
            {
                var man = R(ctrl + off);
                if (man == 0) continue;
                sb.Append($" ctrl+{off:X} {P(man)} +8={(R(man + 8) == chr ? "chr" : R(man + 8).ToString("X"))}");
                for (ulong o = 0x10; o <= 0x48; o += 8) sb.Append($" +{o:X}={P(R(man + o))}");
                sb.AppendLine();
            }
            var res = R(R(chr + 0x30) + 0x28);
            sb.Append($" res {P(res)}");
            foreach (var o in new ulong[] { 0x78, 0x80 })
            {
                var r = R(res + o);
                if (r == 0) { sb.Append($" +{o:X}=0"); continue; }
                m.TryRead(r + 0x78, out byte type);
                sb.Append($" +{o:X}={P(r)} type {type} +88={P(R(r + 0x88))} +98={P(R(r + 0x98))}");
                var d98 = R(r + 0x98);
                if (d98 != 0) sb.Append($" +98.A0={P(R(d98 + 0xA0))} +98.F0={R(d98 + 0xF0):X}");
            }
            sb.AppendLine();
            var mods = R(chr + 0x3B0);
            sb.Append(" mods");
            for (ulong o = 0; o < 0xC0; o += 8) { var md = R(mods + o); if (md != 0) sb.Append($" +{o:X}={V(R(md))}"); }
            sb.AppendLine();
        }
        return sb.ToString();
    }

    /// <summary>Walks the enemy-sight debug draw chain for the last locked-on enemy (diagnostic for Romain).
    /// ChrIns::DbgDraw (BN 0x1CD41C0) calls [[chr+0x58]+0x280 or +0x80] vtable +0x148 (BN 0x191CDB0), which draws the
    /// AI at [that+0xB0] (BN 0x1696AF0), which calls the sight component [AI+0x560] vtable +0x30 (BN 0x16A9F40).</summary>
    public string AiDrawProbe()
    {
        if (!IsAttached || Memory is not { } m) return "not attached";
        ReadLockOnTarget();
        var chr = LastLockOnChr;
        if (chr == 0) return "lock on to an enemy first";
        string V(ulong p) => m.TryRead(p, out ulong v) ? (v >= Abs(0) && v < Abs(0x6000000) ? $"img+{v - Abs(0):X}" : $"{v:X}") : "?";
        var sb = new System.Text.StringBuilder();
        sb.AppendLine($"chr {chr:X} vtbl {V(chr)} +0x358={(m.TryRead(chr + 0x358, out byte f358) ? f358.ToString("X2") : "?")}");
        m.TryRead(chr + 0x58, out ulong ctrl);
        sb.AppendLine($"ctrl {ctrl:X}");
        ulong man = 0;
        foreach (var off in new[] { 0x280, 0x80 })
        {
            m.TryRead(ctrl + (ulong)off, out ulong o);
            sb.AppendLine($" ctrl+{off:X} = {o:X} vtbl {(o != 0 ? V(o) : "-")} slot148 {(o != 0 && m.TryRead(o, out ulong vt) ? V(vt + 0x148) : "-")}");
            if (man == 0 && o != 0) man = o;
        }
        if (man == 0) return sb.ToString();
        m.TryRead(man + 0xB0, out ulong ai);
        sb.AppendLine($"ai {ai:X} vtbl {(ai != 0 ? V(ai) : "-")} a38={(m.TryRead(ai + 0xA38, out uint a38) ? a38.ToString("X") : "?")} a3c={(m.TryRead(ai + 0xA3C, out uint a3c) ? a3c.ToString("X") : "?")}");
        if (ai == 0) return sb.ToString();
        m.TryRead(ai + 0x560, out ulong comp);
        sb.AppendLine($"comp {comp:X} vtbl {(comp != 0 ? V(comp) : "-")} slot30 {(comp != 0 && m.TryRead(comp, out ulong cv) ? V(cv + 0x30) : "-")} w34={(m.TryRead(comp + 0x34, out ushort w) ? w.ToString("X4") : "?")}");
        if (m.ResolvePointerChain(Abs(0x553E880)) is var wcm && wcm != 0 && m.TryRead(wcm + 0x130, out byte off130)) sb.AppendLine($"chr dbgdraw off={off130}");
        if (m.TryRead(Abs(0x5544804), out ushort sf)) sb.AppendLine($"sight flags {sf:X4}");
        return sb.ToString();
    }

    /// <summary>The enemy the player is locked on to, or null.</summary>
    public BossInfo? ReadLockOnTarget()
    {
        if (!IsAttached) return null;
        var m = Memory!;
        var player = m.ResolvePointerChain(Abs(Offsets.WorldChrMan), Offsets.WorldChrMan_PlayerChr);
        if (player == 0 || !m.TryRead(player + 0x58, out ulong ctrl) || ctrl == 0) { TargetDiagnostics = "no player"; return null; }
        if (!m.TryRead(ctrl + 0x245, out byte lockOff)) { TargetDiagnostics = "no lock state"; return null; }
        if (lockOff != 0) { TargetDiagnostics = "not locked on"; return null; }
        if (!m.TryRead(Abs(LockOnMan), out ulong man) || man == 0) { TargetDiagnostics = "no lock-on manager"; return null; }
        if (!m.TryRead(man + 8, out ulong node)) { TargetDiagnostics = "no candidates"; return null; }

        var nodes = 0;
        int handle = -1;
        for (; node != 0 && nodes < 128; nodes++)
        {
            if (!m.TryRead(node + 0x90, out byte flags)) break;
            if ((flags & 0x20) != 0)
            {
                if (m.TryRead(node + 0x88, out ulong t) && t != 0 && m.TryRead(t + 0x64, out int h)) handle = h;
                break;
            }
            if (!m.TryRead(node + 0x80, out node)) break;
        }
        if (handle is -1 or 0) { TargetDiagnostics = $"locked on, no target found ({nodes} candidates)"; return null; }

        var chr = FindChrByHandle(handle);
        if (chr == 0) { TargetDiagnostics = $"locked on, handle {handle:X8} not found"; return null; }
        if (chr == player) { TargetDiagnostics = "target is the player?"; return null; }
        LastLockOnChr = chr;
        var nameId = NpcNameId(chr);
        var info = ReadBoss(chr, -1, nameId);
        TargetDiagnostics = $"locked on, handle {handle:X8}, NpcName {nameId}";
        if (info is null) return null;
        var name = BossNames.IsBoss(nameId) ? BossNames.Get(nameId) : nameId > 0 ? $"Enemy (name {nameId})" : "Enemy";
        return info with { Name = name };
    }
}
