namespace HuntersPracticeTool.Game;

/// <summary>
/// Bloodborne CUSA03173 v1.09 offsets, relative to the start of the game image (eboot).
/// Runtime address = image base + offset. On bbport-family ports (LanternEngine, ...) the image base
/// is normally 0x800000000; bbhost uses a "slide". BinaryNinja/LanternEngine source addresses are
/// offset + 0x400000.
/// </summary>
public static class Offsets
{
    /// <summary>Process names of known ports, in priority order (without ".exe").</summary>
    public static readonly string[] GameProcessNames = ["bb-probe", "bb-probe-seamless", "bbhost"];

    /// <summary>Usual image base on bbport-family ports; tried first, then a full signature scan.</summary>
    public static readonly ulong[] LikelyImageBases = [0x8_0000_0000];

    /// <summary>Code signature used to find the image base (verified on LanternEngine 0.9.43).</summary>
    public const string ImageSignature = "48 8D 05 3A AB 22 04 48 8B 00 4C 8B 68 08 49 8D BD D0 01 00 00";
    public const ulong ImageSignatureOffset = 0x13105EF;

    // Static pointers
    public const ulong WorldChrMan = 0x553E878;
    public const ulong EventFlagMan = 0x553B100;
    public const ulong GameDataMan = 0x553B130;

    // WorldChrMan -> player ChrIns
    public const int WorldChrMan_PlayerChr = 0x60;
    // ChrIns -> module bag
    public const int ChrIns_Modules = 0x3B0;
    // module bag -> modules
    public const int Modules_Data = 0x20;
    public const int Modules_Physics = 0x68;

    // ChrDataModule fields
    public const int Data_Hp = 0xF8;
    public const int Data_MaxHp = 0xFC;        // unverified: assumed to follow HP
    public const int Data_Stamina = 0x134;
    public const int Data_MaxStamina = 0x138;

    // Physics module
    public const int Physics_Position = 0x1E0;  // 3 floats, unverified

    // Debug flags (one byte each)
    public const ulong DebugFlagsStart = 0x553E888;
}

public sealed record DebugFlagInfo(string Id, string Name, ulong Offset, string Category, bool Verified, string Description);

public static class DebugFlagTable
{
    public static readonly DebugFlagInfo[] All =
    [
        new("PlayerNoDead",   "No death",              0x553E888, "Player",  true,  "Your HP can drop to 0 but you do not die."),
        new("PlayerExterminate", "One-hit kills",      0x553E889, "Player",  false, "Your attacks kill in one hit (debug name: Exterminate)."),
        new("PlayerNoStamina", "No stamina use",       0x553E88A, "Player",  false, "Actions do not consume stamina."),
        new("PlayerNoMP",     "No MP use",             0x553E88B, "Player",  false, "Debug name: No MP. Effect in Bloodborne unknown."),
        new("PlayerNoArrow",  "No bullet use",         0x553E88C, "Player",  false, "Debug name: No Arrow. Probably Quicksilver Bullets."),
        new("PlayerNoMagicQty","No item use",          0x553E88D, "Player",  false, "Debug name: No Magic Qty. Effect in Bloodborne unknown."),
        new("PlayerHide",     "Stealth (enemies ignore you)", 0x553E88E, "Player", true, "Enemies do not see you."),
        new("PlayerSilence",  "Silent (no noise)",     0x553E88F, "Player",  true,  "You make no noise."),
        new("AllNoDead",      "Enemies can't die",     0x553E890, "Enemies", true,  "Every character, bosses included, cannot die."),
        new("AllNoDamage",    "Enemies take no damage",0x553E891, "Enemies", false, "Debug name: All No Damage."),
        new("AllNoHit",       "Enemies can't be hit",  0x553E892, "Enemies", false, "Debug name: All No Hit."),
        new("AllNoAttack",    "Enemies don't attack",  0x553E893, "Enemies", false, "Debug name: All No Attack."),
        new("AllNoMove",      "Enemies don't move",    0x553E894, "Enemies", false, "Debug name: All No Move."),
        new("AllNoUpdateAI",  "Freeze enemy AI",       0x553E895, "Enemies", false, "Debug name: All No Update AI."),
    ];
}
