namespace HuntersPracticeTool.Game;

/// <summary>
/// Story flags behind the Hunter's Dream's last fights (game 1.09 event scripts, as read in NightwatchCoop
/// docs/party/cutscenes_endings.md 3.2/3.3 (GPL-3.0) and checked against Romain's common.emevd):
/// <list type="bullet">
/// <item>9462 "final night": the Dream burns and Gehrman waits at the tree (set by Mergo's Wet Nurse's death 12601800;
/// common event 50 sets it again on every load while 12601800 is on, and never clears it).</item>
/// <item>72100131 Gehrman's offer refused: m21 event 12101802 plays his intro, warps you to 2102808 and starts the fight.
/// 72100130 = offer accepted: plays the "Yharnam Sunrise" ending, so it is always kept off.</item>
/// <item>12101800 Gehrman dead; 12101850 Moon Presence dead.</item>
/// <item>9900 three cords eaten (common event 9909 sets it once the 4-bit count 9901 reaches 3; nothing clears it).
/// With it on, Gehrman's death starts the Moon Presence's fight (12101852) instead of the "Honoring Wishes" ending.</item>
/// </list>
/// The Moon Presence's death plays "Childhood's Beginning": credits, next NG cycle, key items removed. That can't be undone.
/// </summary>
public static class DreamFights
{
    public const uint FinalNight = 9462, ThreeCords = 9900, GehrmanDead = 12101800, GehrmanStarted = 12101802,
        GehrmanFightFlag = 12104800, MoonDead = 12101850, MoonStarted = 12101852, MoonFightFlag = 12104850,
        OfferAccepted = 72100130, OfferRefused = 72100131;

    /// <summary>Gehrman's and the Moon Presence's bar ids (NpcName).</summary>
    public const int GehrmanBar = 804000, MoonPresenceBar = 540000;

    /// <summary>The Hunter's Dream map (m21_00).</summary>
    public const uint DreamMap = 0x15000000;

    /// <summary>Every flag the warps touch, in the order they are put back (deaths first, so no ending sees a half state).</summary>
    public static readonly uint[] Touched =
        [OfferAccepted, OfferRefused, MoonStarted, MoonDead, MoonFightFlag, GehrmanDead, GehrmanStarted, GehrmanFightFlag, ThreeCords, FinalNight];

    /// <summary>The flags to write for a fight, in order.</summary>
    public static (uint Flag, bool On)[] Setup(DreamFight fight) => fight switch
    {
        // Gehrman from his intro: the offer counts as refused, so the intro and fight start on arrival. The cords flag
        // makes his death lead into the Moon Presence (as on the third-ending route) rather than the ending.
        DreamFight.Gehrman =>
        [
            (OfferAccepted, false), (OfferRefused, false), (MoonStarted, false), (MoonDead, false), (MoonFightFlag, false),
            (GehrmanDead, false), (GehrmanStarted, false), (GehrmanFightFlag, false), (ThreeCords, true), (FinalNight, true),
            (OfferRefused, true),
        ],
        // The Moon Presence: Gehrman already beaten with the cords eaten; her entrance starts 3 s after you stand in the
        // flower field.
        DreamFight.MoonPresence =>
        [
            (OfferAccepted, false), (MoonStarted, false), (MoonDead, false), (MoonFightFlag, false),
            (ThreeCords, true), (FinalNight, true), (GehrmanStarted, true), (GehrmanDead, true),
        ],
        _ => [],
    };
}
