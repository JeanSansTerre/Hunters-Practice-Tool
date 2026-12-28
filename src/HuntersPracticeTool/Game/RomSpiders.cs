namespace HuntersPracticeTool.Game;

/// <summary>
/// Rom's spiders at Moonside Lake (m32). The map holds 30 of them, 10 per phase, waiting from the start. Event
/// 13204000 (one slot per spider) wakes each group when its phase's flag comes on: 2 to 3 s later the spider drops in
/// with a forced animation, and the slot's flag comes on once it has landed. Event 13204807 moves Rom and raises the
/// phase flags at 75% and 50% HP. (Entities and flags from the map's event script, as decompiled in
/// Grimrukh/soulstruct-vanilla.)
/// </summary>
public sealed partial class GameConnection
{
    public const int RomBarNameId = 510000; // the chalice dungeon Rom (510010) has other spiders
    public const int RomPhases = 3;
    private const int RomSpidersPerPhase = 10;
    private const int RomFirstSpider = 3200200;
    private const uint RomFirstLandedFlag = 13204000;

    // Phase 1 needs no flag: it starts with Rom's health bar.
    private static readonly uint[] RomPhaseFlags = [0, 13204811, 13204812];

    /// <summary>True once this phase (0 to 2) of the fight has begun. Only meaningful while Rom's bar is up.</summary>
    public bool RomPhaseStarted(int phase) => phase == 0 || ReadEventFlag(RomPhaseFlags[phase]) == true;

    /// <summary>
    /// Kills the living spiders of one phase (0 to 2) that have landed, or all of them with <paramref name="landedOrNot"/>.
    /// The wait matters: HP taken away before the drop leaves the forced drop animation to play over the death.
    /// Returns how many of the phase's spiders are in the game, and how many were killed now.
    /// </summary>
    public (int Found, int Killed) KillRomSpiders(int phase, bool landedOrNot)
    {
        if (!IsAttached) return (0, 0);
        int found = 0, killed = 0;
        for (var i = phase * RomSpidersPerPhase; i < (phase + 1) * RomSpidersPerPhase; i++)
        {
            var chr = FindChrByEntity(RomFirstSpider + i);
            if (chr == 0) continue;
            var data = Memory!.ResolvePointerChain(chr + Offsets.ChrIns_Modules, Offsets.Modules_Data);
            if (data == 0) continue;
            found++;
            if (!landedOrNot && ReadEventFlag(RomFirstLandedFlag + (uint)i) != true) continue;
            var (hp, max) = ReadHp(data);
            if (hp > 0 && max > 0 && WriteHp(data, 0)) killed++;
        }
        return (found, killed);
    }
}
