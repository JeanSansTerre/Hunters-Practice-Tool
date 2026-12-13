namespace HuntersPracticeTool.Game;

/// <summary>
/// Bloodborne CUSA03173 v1.09 offsets, relative to the start of the game image (eboot).
/// Runtime address = image base + offset. On bbport-family ports (LanternEngine, ...) the image base
/// is normally 0x800000000; bbhost uses a "slide". BinaryNinja/LanternEngine source addresses are
/// offset + 0x400000.
/// </summary>
public static class Offsets
{
    /// <summary>Process names of known ports, in priority order (without ".exe").
    /// bb-probe: LanternEngine, deadinside28, Supermedo, DarkIzuku. bbport: Mrsuss60 Windows port.</summary>
    public static readonly string[] GameProcessNames = ["bb-probe", "bb-probe-seamless", "bbport", "bbhost"];

    /// <summary>Usual image base on bbport-family ports; tried first, then a full signature scan.</summary>
    public static readonly ulong[] LikelyImageBases = [0x8_0000_0000];

    /// <summary>Code signature used to find the image base (verified on LanternEngine 0.9.43).</summary>
    public const string ImageSignature = "48 8D 05 3A AB 22 04 48 8B 00 4C 8B 68 08 49 8D BD D0 01 00 00";
    public const ulong ImageSignatureOffset = 0x13105EF;

    // Static pointers
    public const ulong WorldChrMan = 0x553E878;
    public const ulong EventFlagMan = 0x553B100;
    public const ulong GameDataMan = 0x553B130;

    // Quitout: what the in-game "Quit Game" Yes does (eboot BN 0x200d050, image 0x1c0d050).
    public const ulong QuitMan = 0x5562878;       // manager holding the quit request (also holds the boss bar)
    public const ulong QuitNetMan = 0x5556678;    // session flags touched on quit
    public const ulong QuitNetCount = 0x5578a38;  // dword
    public const int QuitMan_Busy = 0x84, QuitMan_SaveRequest = 0x25C, QuitMan_QuitRequest = 0x250;
    public const int QuitNet_Block = 0x1544, QuitNet_Active = 0x1578, QuitNet_Flag1547 = 0x1547,
        QuitNet_Flag1548 = 0x1548, QuitNet_Flag1549 = 0x1549, QuitNet_Slot = 0x1490;

    // WorldChrMan -> player ChrIns
    public const int WorldChrMan_PlayerChr = 0x60;
    // ChrIns -> module bag
    public const int ChrIns_Modules = 0x3B0;
    // module bag -> modules
    public const int Modules_Data = 0x20;
    public const int Modules_Physics = 0x68;

    // ChrDataModule fields
    public const int Data_Hp = 0xF8;
    public const int Data_MaxHp = 0xFC;        // confirmed in game
    public const int Data_Stamina = 0x134;
    public const int Data_MaxStamina = 0x138;

    // Physics module
    public const int Physics_Position = 0x1E0;  // 3 floats, confirmed in game

    // ChrIns
    public const int ChrIns_Handle = 0x8;      // the handle boss bars point at
    public const int ChrIns_Block = 0x3F8;     // map block the character is in (area<<24 | block<<16 | ...)
    public const int Modules_Resist = 0x28;
    public const int Modules_SuperArmor = 0x48;
    public const int Data_Flags = 0x200;       // u16; bit 0x4 = this character can't die (debug menu per-chr No Dead)
    public const ushort DataFlag_NoDead = 0x4;
    public const int Resist_Current = 0x10;    // 5 x int: slow poison, rapid poison, bleed, frenzy, beasthood; limits follow (+0x24)
    public const int SuperArmor_Current = 0x10, SuperArmor_Max = 0x14, SuperArmor_RecoveryTimer = 0x1C; // poise, floats

    // Boss bars, in the QuitMan object: 3 slots of {int NpcName id, int target handle, ...}
    public const ulong BossBar_First = 0x1658;
    public const int BossBar_Stride = 0x14;

    // Physics module: the game's own "set position" (eboot BN 0x1cc16a0) writes the position twice and raises two flags.
    public const int Physics_Rotation = 0x1D0;  // vec4 pitch, yaw, roll (radians)
    public const int Physics_Position2 = 0x1F0;
    public const int Physics_WarpFlags = 0x210; // u16 = 0x101
    public const int Physics_WarpFlag2 = 0x32A; // byte = 1

    // Stage change / lamp travel (eboot LampWarp BN 0x17cdf30): GameStateMan = [image + 0x5556678]
    public const ulong GameStateMan = 0x5556678;
    public const int Gsm_StageRequest = 0x8;     // byte = 1 starts the load
    public const int Gsm_TargetMap = 0xC;        // area<<24 | block<<16
    public const int Gsm_ReturnKind = 0x1538;    // 1 or 2 (lamp row byte +0xC != 0 -> 1)
    public const int Gsm_ReturnPoint = 0x153C;   // u64: lamp row dword +4 | dword +8 << 32
    public const int LampParamSlot = 50;         // ParamRepository slot of the lamp / return point param

    // Loading screen (LanternEngine loading.cpp): loading = byte [LoadAsked] != 0 and the world isn't shown
    // ([[NowLoadingHelper]+0x50] and +0x51 both 0).
    public const ulong LoadAsked = 0x556286B;
    public const ulong NowLoadingHelper = 0x553E8B8;

    // PlayerGameData = [GameDataMan + 8]
    public const int PlayerGameData_BloodEchoes = 0x94;

    // Debug flags (one byte each)
    public const ulong DebugFlagsStart = 0x553E888;
}

public sealed record DebugFlagInfo(string Id, string Name, ulong Offset, string Category, bool Verified, string Description);

public static class DebugFlagTable
{
    public static readonly DebugFlagInfo[] All =
    [
        new("PlayerNoDead",     "No death",               0x553E888, "Player",   true,  "Your HP can drop to 0 but you don't die."),
        new("PlayerExterminate","One-hit kills",          0x553E889, "Player",   true,  "Your attacks kill an enemy in one hit."),
        new("PlayerNoStamina",  "Infinite stamina",       0x553E88A, "Player",   true,  "Rolls, attacks and sprinting don't use stamina."),
        new("PlayerNoArrow",    "Infinite bullets",       0x553E88C, "Player",   true,  "Quicksilver Bullets are not used up."),
        new("PlayerHide",       "Stealth",                0x553E88E, "Player",   true,  "Enemies don't see you."),
        new("PlayerSilence",    "Silent",                 0x553E88F, "Player",   true,  "Enemies don't hear you."),
        new("AllNoDead",        "All No Death",           0x553E890, "Everyone", true,  "Nobody can die: you and every enemy, bosses included."),
        new("AllNoDamage",      "All No Damage",          0x553E891, "Everyone", true,  "Nobody takes damage: you and every enemy."),
        new("AllNoHit",         "All No Hit",             0x553E892, "Everyone", true,  "Nobody can be hit: you and every enemy."),
        new("AllNoAttack",      "Enemies don't attack",   0x553E893, "Enemies",  true,  "Enemies don't attack."),
        new("AllNoMove",        "Enemies don't move",     0x553E894, "Enemies",  true,  "Enemies don't move."),
        new("AllNoUpdateAI",    "Freeze enemy AI",        0x553E895, "Enemies",  true,  "Enemy AI is frozen."),
        // Not shown: no visible effect in Bloodborne (tested 2026-12-06).
        // 0x553E88B PlayerNoMP, 0x553E88D PlayerNoMagicQty
    ];
}
