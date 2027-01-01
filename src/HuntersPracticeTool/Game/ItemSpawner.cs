namespace HuntersPracticeTool.Game;

/// <summary>Item categories as the game's inventory code takes them (high bits of the item id).</summary>
public enum ItemCategory : uint
{
    Weapon = 0x00000000,
    Armor = 0x10000000,
    Rune = 0x20000000,
    Consumable = 0x40000000,
    // Blood gems and Caryll runes: made by the game's gem code (GiveGemAsync), never passed to the add-item function.
    Gem = 0x80000000,
}

/// <summary>
/// Gives items with the game's own "add to inventory" function (image 0x14CDFD0: EquipGameData, category, id, count,
/// 1, 1, 0; the same call LanternEngine's cheats and bbhost's boss rush make). The function must run on the game's
/// main thread, so the tool redirects one call the game makes once per frame (image 0x2018E22, the frame pacer
/// update) to a small stub in its own memory: the stub calls the pacer as before, then, when the tool has left a
/// request, calls the add function once. Game files are never touched; the redirect is undone when the tool closes.
/// </summary>
public sealed class ItemSpawner
{
    private const ulong CallSite = 0x2018E22;      // E8 rel32 -> pacer update
    private const ulong PacerUpdate = 0x2034770;
    private const ulong AddItemFn = 0x14CDFD0;
    private const int Flag = 0x100, Equip = 0x108, Category = 0x110, Id = 0x114, Count = 0x118,
        Orig = 0x120, AddFn = 0x128, Result = 0x130, Frames = 0x138,
        WarpFlag = 0x140, WarpRes = 0x148, WarpFn = 0x168, WarpBlock = 0x180, WarpPos = 0x190, WarpRot = 0x1A0, CaveSize = 0x1000,
        GemFlag = 0x1B0, GemMan = 0x1B8, GemHandle = 0x1C0, GemCreateFn = 0x1C8, GemAddFn = 0x1D0, GemReleaseFn = 0x1D8,
        GemResult = 0x1E0, GemRecipe = 0x200, GemCode = 0x400,
        CallFlag = 0x2A0, CallFn = 0x2A8, CallArgs = 0x2B0, CallResult = 0x2C8, CallBuffer = 0x2E0, CallCode = 0x500,
        SpeedFactor = 0x2D0, FlipperPtrAt = 0x2D8, SpeedCode = 0x600,
        FlyCode = 0x700, FlyOn = 0x9C0, FlyUp = 0x9C4, FlyBoost = 0x9C8, FlyOne = 0x9CC, FlyLastValid = 0x9E0, FlySafeFall = 0x9E4, FlyWorldChrMan = 0x9E8, FlyMask = 0x9F0,
        FloorCount = 0xB80, FloorCastFn = 0xB88, FloorRay = 0xBB0, FloorRadius = 0xBD8, FloorCode = 0xC00;
    private const ulong FlipperPtr = 0x55404F8;
    // The game's "first body along a ray" cast and its "set the character's current floor part" (see stub.asm floorcode).
    private const ulong FloorCastFnOff = 0x1809600, SetFloorFnOff = 0x18BBA70;
    // Blood gems (the debug menu's "Get gem", image 0x14D6120): create the gem from a recipe (GemGenParam id and row, shape,
    // up to six GemeffectParam ids and rows) with 0x1A87E20(&handle, G, &recipe), G = [0x553E990]; add it with 0x14CDA70
    // (EquipGameData, 0, &handle, 1, 0, 1, 0); release the handle with 0x1A8BC00.
    private const ulong GemCreateFnOff = 0x1A87E20, GemAddFnOff = 0x14CDA70, GemReleaseFnOff = 0x1A8BC00, GemManPtr = 0x553E990;
    private const int GemGenSlot = 42, GemEffectSlot = 43;
    // bbhost's player warp (src/engine/world_chr.cpp): PreparePlayerWarp(WorldRes*, const int* block, const vec4* pos,
    // const vec4* rot), WorldRes = [image+0x553B148]. Moves the player inside a map the way the game's own warps do.
    private const ulong PreparePlayerWarpFn = 0x154B110;
    private const ulong WorldResPtr = 0x553B148;
    // LanternEngine reserves the address space around the game, so memory within 2 GB of its code may not be free
    // (Romain: "couldn't get memory near the game's code"). Then the call goes through a 14-byte jump placed in the
    // zero padding after the end of the game's code segment (code ends at image 0x50D96DC, its page at 0x50DA000).
    private const ulong Trampoline = 0x50D9F00;

    // push rdi; call [orig]; pop rdi; inc [frames];
    // if [flag]: add item (SysV args, 7th on the stack); flag = 0;
    // if [warpFlag]: PreparePlayerWarp(WorldRes, &block, &pos, &rot); warpFlag = 0; jmp gem part   (source: stub.asm, nasm)
    private static readonly byte[] Stub =
    [
        0x57, 0xFF, 0x15, 0x19, 0x01, 0x00, 0x00, 0x5F, 0x48, 0xFF, 0x05, 0x29, 0x01, 0x00, 0x00, 0x48, 0x83, 0x3D,
        0xE9, 0x00, 0x00, 0x00, 0x00, 0x74, 0x4F, 0x53, 0x48, 0x83, 0xEC, 0x10, 0x48, 0xC7, 0x04, 0x24, 0x00, 0x00,
        0x00, 0x00, 0x48, 0x8B, 0x3D, 0xDB, 0x00, 0x00, 0x00, 0x8B, 0x35, 0xDD, 0x00, 0x00, 0x00, 0x8B, 0x15, 0xDB,
        0x00, 0x00, 0x00, 0x8B, 0x0D, 0xD9, 0x00, 0x00, 0x00, 0x41, 0xB8, 0x01, 0x00, 0x00, 0x00, 0x41, 0xB9, 0x01,
        0x00, 0x00, 0x00, 0xFF, 0x15, 0xD7, 0x00, 0x00, 0x00, 0x48, 0x89, 0x05, 0xD8, 0x00, 0x00, 0x00, 0x48, 0x83,
        0xC4, 0x10, 0x5B, 0x48, 0xC7, 0x05, 0x98, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x48, 0x83, 0x3D, 0xD0,
        0x00, 0x00, 0x00, 0x00, 0x74, 0x35, 0x48, 0x83, 0xEC, 0x08, 0x48, 0x8B, 0x3D, 0xCB, 0x00, 0x00, 0x00, 0x48,
        0x8D, 0x35, 0xFC, 0x00, 0x00, 0x00, 0x48, 0x8D, 0x15, 0x05, 0x01, 0x00, 0x00, 0x48, 0x8D, 0x0D, 0x0E, 0x01,
        0x00, 0x00, 0xFF, 0x15, 0xD0, 0x00, 0x00, 0x00, 0x48, 0x83, 0xC4, 0x08, 0x48, 0xC7, 0x05, 0x99, 0x00, 0x00,
        0x00, 0x00, 0x00, 0x00, 0x00, 0xE9, 0x54, 0x03, 0x00, 0x00, 0xC3,
    ];

    // At cave + 0x400 (past the data): if [gemFlag]: create(&handle, G, &recipe); add(EquipGameData, 0, &handle, 1, 0, 1, 0);
    // release(&handle); gemFlag = 0; ret   (the same three calls as the debug menu's "Get gem")
    private static readonly byte[] GemStub =
    [
        0x48, 0x83, 0x3D, 0xA8, 0xFD, 0xFF, 0xFF, 0x00, 0x74, 0x7B, 0x53, 0x48, 0x83, 0xEC, 0x10, 0x48, 0xC7, 0x05,
        0xA6, 0xFD, 0xFF, 0xFF, 0x00, 0x00, 0x00, 0x00, 0x48, 0x8D, 0x3D, 0x9F, 0xFD, 0xFF, 0xFF, 0x48, 0x8B, 0x35,
        0x90, 0xFD, 0xFF, 0xFF, 0x48, 0x8D, 0x15, 0xD1, 0xFD, 0xFF, 0xFF, 0xFF, 0x15, 0x93, 0xFD, 0xFF, 0xFF, 0x48,
        0xC7, 0x04, 0x24, 0x00, 0x00, 0x00, 0x00, 0x48, 0x8B, 0x3D, 0xC4, 0xFC, 0xFF, 0xFF, 0x31, 0xF6, 0x48, 0x8D,
        0x15, 0x73, 0xFD, 0xFF, 0xFF, 0xB9, 0x01, 0x00, 0x00, 0x00, 0x45, 0x31, 0xC0, 0x41, 0xB9, 0x01, 0x00, 0x00,
        0x00, 0xFF, 0x15, 0x6F, 0xFD, 0xFF, 0xFF, 0x48, 0x89, 0x05, 0x78, 0xFD, 0xFF, 0xFF, 0x48, 0x8D, 0x3D, 0x51,
        0xFD, 0xFF, 0xFF, 0xFF, 0x15, 0x63, 0xFD, 0xFF, 0xFF, 0x48, 0x83, 0xC4, 0x10, 0x5B, 0x48, 0xC7, 0x05, 0x2B,
        0xFD, 0xFF, 0xFF, 0x00, 0x00, 0x00, 0x00, 0xEB, 0x79,
    ];

    // At cave + 0x500: if [callFlag]: result = fn(arg0, arg1, arg2); callFlag = 0; jmp speed part   (one game function on the game thread)
    private static readonly byte[] CallStub =
    [
        0x48, 0x83, 0x3D, 0x98, 0xFD, 0xFF, 0xFF, 0x00, 0x74, 0x35, 0x48, 0x83, 0xEC, 0x08, 0x48, 0x8B, 0x3D, 0x9B,
        0xFD, 0xFF, 0xFF, 0x48, 0x8B, 0x35, 0x9C, 0xFD, 0xFF, 0xFF, 0x48, 0x8B, 0x15, 0x9D, 0xFD, 0xFF, 0xFF, 0xFF,
        0x15, 0x7F, 0xFD, 0xFF, 0xFF, 0x48, 0x89, 0x05, 0x98, 0xFD, 0xFF, 0xFF, 0x48, 0x83, 0xC4, 0x08, 0x48, 0xC7,
        0x05, 0x61, 0xFD, 0xFF, 0xFF, 0x00, 0x00, 0x00, 0x00, 0xE9, 0xBC, 0x00, 0x00, 0x00,
    ];

    // The call part of 0.2.218 to 0.2.238 (ended with ret, no speed part): recognised so a running game moves to this one.
    private static readonly byte[] PreviousCallStub =
    [
        0x48, 0x83, 0x3D, 0x98, 0xFD, 0xFF, 0xFF, 0x00, 0x74, 0x35, 0x48, 0x83, 0xEC, 0x08, 0x48, 0x8B, 0x3D, 0x9B,
        0xFD, 0xFF, 0xFF, 0x48, 0x8B, 0x35, 0x9C, 0xFD, 0xFF, 0xFF, 0x48, 0x8B, 0x15, 0x9D, 0xFD, 0xFF, 0xFF, 0xFF,
        0x15, 0x7F, 0xFD, 0xFF, 0xFF, 0x48, 0x89, 0x05, 0x98, 0xFD, 0xFF, 0xFF, 0x48, 0x83, 0xC4, 0x08, 0x48, 0xC7,
        0x05, 0x61, 0xFD, 0xFF, 0xFF, 0x00, 0x00, 0x00, 0x00, 0xC3,
    ];

    // At cave + 0x600: if [speed] != 0: [[flipper]+0x264] *= speed (the frame time the pacer just computed); ret
    private static readonly byte[] SpeedStub =
    [
        0x8B, 0x05, 0xCA, 0xFC, 0xFF, 0xFF, 0x85, 0xC0, 0x74, 0x2C, 0x48, 0x8B, 0x05, 0xC7, 0xFC, 0xFF, 0xFF, 0x48,
        0x85, 0xC0, 0x74, 0x20, 0x48, 0x8B, 0x00, 0x48, 0x85, 0xC0, 0x74, 0x18, 0xC5, 0xFA, 0x10, 0x80, 0x64, 0x02,
        0x00, 0x00, 0xC5, 0xFA, 0x59, 0x05, 0xA2, 0xFC, 0xFF, 0xFF, 0xC5, 0xFA, 0x11, 0x80, 0x64, 0x02, 0x00, 0x00,
        0xE9, 0xC5, 0x00, 0x00, 0x00,
    ];

    // The speed part of 0.2.240 to 0.2.259 (ended with ret, no fly part): recognised so a running game moves to this one.
    private static readonly byte[] PreviousSpeedStub =
    [
        0x8B, 0x05, 0xCA, 0xFC, 0xFF, 0xFF, 0x85, 0xC0, 0x74, 0x2C, 0x48, 0x8B, 0x05, 0xC7, 0xFC, 0xFF, 0xFF, 0x48,
        0x85, 0xC0, 0x74, 0x20, 0x48, 0x8B, 0x00, 0x48, 0x85, 0xC0, 0x74, 0x18, 0xC5, 0xFA, 0x10, 0x80, 0x64, 0x02,
        0x00, 0x00, 0xC5, 0xFA, 0x59, 0x05, 0xA2, 0xFC, 0xFF, 0xFF, 0xC5, 0xFA, 0x11, 0x80, 0x64, 0x02, 0x00, 0x00,
        0xC3,
    ];

    // No clip flying, once per frame (stub.asm flycode at cave +0x700, data +0x9C0..+0xA00), then the area update.
    private static readonly byte[] FlyStub =
    [
        0x8B, 0x15, 0xBA, 0x02, 0x00, 0x00, 0x0B, 0x15, 0xD8, 0x02, 0x00, 0x00, 0x0F, 0x84, 0x4C, 0x01, 0x00, 0x00,
        0x48, 0x8B, 0x05, 0xCF, 0x02, 0x00, 0x00, 0x48, 0x85, 0xC0, 0x0F, 0x84, 0x3C, 0x01, 0x00, 0x00, 0x48, 0x8B,
        0x00, 0x48, 0x85, 0xC0, 0x0F, 0x84, 0x30, 0x01, 0x00, 0x00, 0x48, 0x8B, 0x40, 0x60, 0x48, 0x85, 0xC0, 0x0F,
        0x84, 0x23, 0x01, 0x00, 0x00, 0x48, 0x8B, 0x80, 0xB0, 0x03, 0x00, 0x00, 0x48, 0x85, 0xC0, 0x0F, 0x84, 0x13,
        0x01, 0x00, 0x00, 0x48, 0x8B, 0x40, 0x68, 0x48, 0x85, 0xC0, 0x0F, 0x84, 0x06, 0x01, 0x00, 0x00, 0x8B, 0x90,
        0xE4, 0x01, 0x00, 0x00, 0x89, 0x90, 0xB4, 0x02, 0x00, 0x00, 0x83, 0x3D, 0x55, 0x02, 0x00, 0x00, 0x00, 0x0F,
        0x84, 0xED, 0x00, 0x00, 0x00, 0x48, 0x8B, 0x0D, 0x60, 0xFB, 0xFF, 0xFF, 0x48, 0x85, 0xC9, 0x0F, 0x84, 0xDD,
        0x00, 0x00, 0x00, 0x48, 0x8B, 0x09, 0x48, 0x85, 0xC9, 0x0F, 0x84, 0xD1, 0x00, 0x00, 0x00, 0xC5, 0xFA, 0x10,
        0x91, 0x64, 0x02, 0x00, 0x00, 0xC5, 0xF8, 0x10, 0x80, 0xE0, 0x01, 0x00, 0x00, 0x45, 0x31, 0xC0, 0x83, 0x3D,
        0x39, 0x02, 0x00, 0x00, 0x00, 0x74, 0x53, 0xC5, 0xFA, 0x10, 0x1D, 0x17, 0x02, 0x00, 0x00, 0xC5, 0xD8, 0x57,
        0xE4, 0xC5, 0xF8, 0x2F, 0xDC, 0x76, 0x41, 0xC5, 0xF8, 0x5C, 0x0D, 0x0D, 0x02, 0x00, 0x00, 0xC5, 0xF0, 0x54,
        0x0D, 0x25, 0x02, 0x00, 0x00, 0xC4, 0xE3, 0x71, 0x40, 0xE1, 0xF1, 0xC5, 0xF8, 0x2F, 0x25, 0xF3, 0x01, 0x00,
        0x00, 0x73, 0x21, 0xC5, 0xD0, 0x57, 0xED, 0xC5, 0xF8, 0x2F, 0xE5, 0x76, 0x17, 0xC4, 0xE2, 0x79, 0x18, 0x1D,
        0xDA, 0x01, 0x00, 0x00, 0xC5, 0xF0, 0x59, 0xCB, 0xC5, 0xF8, 0x58, 0xC1, 0x41, 0xB8, 0x01, 0x00, 0x00, 0x00,
        0xC5, 0xFA, 0x10, 0x1D, 0xC0, 0x01, 0x00, 0x00, 0xC5, 0xD8, 0x57, 0xE4, 0xC5, 0xF8, 0x2E, 0xDC, 0x74, 0x14,
        0xC5, 0xE2, 0x59, 0xDA, 0xC4, 0xE3, 0x59, 0x21, 0xE3, 0x10, 0xC5, 0xF8, 0x58, 0xC4, 0x41, 0xB8, 0x01, 0x00,
        0x00, 0x00, 0x45, 0x85, 0xC0, 0x74, 0x20, 0xC5, 0xF8, 0x11, 0x80, 0xE0, 0x01, 0x00, 0x00, 0xC5, 0xF8, 0x11,
        0x80, 0xF0, 0x01, 0x00, 0x00, 0x66, 0xC7, 0x80, 0x10, 0x02, 0x00, 0x00, 0x01, 0x01, 0xC6, 0x80, 0x2A, 0x03,
        0x00, 0x00, 0x01, 0xC5, 0xF8, 0x11, 0x05, 0x81, 0x01, 0x00, 0x00, 0xC7, 0x05, 0x87, 0x01, 0x00, 0x00, 0x01,
        0x00, 0x00, 0x00, 0xE9, 0xA2, 0x03, 0x00, 0x00, 0xC7, 0x05, 0x78, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
        0xC3,
    ];

    // No clip area update (stub.asm floorcode at cave +0xC00, data +0xB80..+0xBE4): the game loads and shows the area
    // of the floor part you last touched, so while flying the helper looks up the floor below you and sets it.
    private static readonly byte[] FloorStub =
    [
        0x83, 0x2D, 0x79, 0xFF, 0xFF, 0xFF, 0x01, 0x0F, 0x8F, 0x29, 0x02, 0x00, 0x00, 0xC7, 0x05, 0x69, 0xFF, 0xFF,
        0xFF, 0x08, 0x00, 0x00, 0x00, 0x55, 0x53, 0x41, 0x54, 0x41, 0x55, 0x41, 0x56, 0x41, 0x57, 0x48, 0x83, 0xEC,
        0x28, 0x48, 0x8B, 0x05, 0xBC, 0xFD, 0xFF, 0xFF, 0x48, 0x8B, 0x00, 0x48, 0x85, 0xC0, 0x0F, 0x84, 0xF0, 0x01,
        0x00, 0x00, 0x48, 0x8B, 0x58, 0x60, 0x48, 0x85, 0xDB, 0x0F, 0x84, 0xE3, 0x01, 0x00, 0x00, 0x4C, 0x8B, 0xA3,
        0x88, 0x02, 0x00, 0x00, 0x4D, 0x85, 0xE4, 0x0F, 0x84, 0xD3, 0x01, 0x00, 0x00, 0x66, 0x83, 0xBB, 0x9C, 0x02,
        0x00, 0x00, 0x00, 0x0F, 0x85, 0xC5, 0x01, 0x00, 0x00, 0x48, 0x8B, 0x83, 0xB0, 0x03, 0x00, 0x00, 0x48, 0x85,
        0xC0, 0x0F, 0x84, 0xB5, 0x01, 0x00, 0x00, 0x4C, 0x8B, 0x68, 0x68, 0x4D, 0x85, 0xED, 0x0F, 0x84, 0xA8, 0x01,
        0x00, 0x00, 0x49, 0x83, 0xBD, 0xA8, 0x00, 0x00, 0x00, 0x00, 0x0F, 0x85, 0x9A, 0x01, 0x00, 0x00, 0x48, 0x83,
        0x7B, 0x58, 0x00, 0x0F, 0x84, 0x8F, 0x01, 0x00, 0x00, 0x48, 0x8B, 0x05, 0xF8, 0xFE, 0xFF, 0xFF, 0x4C, 0x8B,
        0x30, 0x4D, 0x85, 0xF6, 0x0F, 0x84, 0x7C, 0x01, 0x00, 0x00, 0x4D, 0x8B, 0x76, 0x28, 0x4D, 0x85, 0xF6, 0x0F,
        0x84, 0x6F, 0x01, 0x00, 0x00, 0x49, 0x83, 0x7E, 0x08, 0x00, 0x0F, 0x84, 0x64, 0x01, 0x00, 0x00, 0xC4, 0xC1,
        0x78, 0x10, 0x85, 0xE0, 0x01, 0x00, 0x00, 0xC5, 0xF8, 0x29, 0x05, 0xCB, 0xFE, 0xFF, 0xFF, 0xC4, 0xC1, 0x7A,
        0x10, 0x8D, 0xE4, 0x01, 0x00, 0x00, 0xC5, 0xF2, 0x58, 0x0D, 0xF6, 0xFE, 0xFF, 0xFF, 0xC5, 0xFA, 0x11, 0x0D,
        0xB6, 0xFE, 0xFF, 0xFF, 0x41, 0xBF, 0x0A, 0x00, 0x00, 0x00, 0xBD, 0x29, 0x00, 0x00, 0x00, 0x4C, 0x89, 0xF7,
        0x89, 0xEE, 0x48, 0x8D, 0x15, 0x9B, 0xFE, 0xFF, 0xFF, 0x48, 0x8D, 0x0D, 0xA4, 0xFE, 0xFF, 0xFF, 0x48, 0x8B,
        0x43, 0x58, 0x4C, 0x8B, 0x40, 0x20, 0x4C, 0x8D, 0x0D, 0xB5, 0xFE, 0xFF, 0xFF, 0x48, 0x8D, 0x05, 0x9E, 0xFE,
        0xFF, 0xFF, 0x48, 0x89, 0x04, 0x24, 0x48, 0xC7, 0x44, 0x24, 0x08, 0x00, 0x00, 0x00, 0x00, 0x48, 0x8D, 0x05,
        0x9E, 0xFE, 0xFF, 0xFF, 0x48, 0x89, 0x44, 0x24, 0x10, 0xC5, 0xFA, 0x10, 0x05, 0x95, 0xFE, 0xFF, 0xFF, 0xFF,
        0x15, 0x3F, 0xFE, 0xFF, 0xFF, 0x85, 0xC0, 0x0F, 0x88, 0xA0, 0x00, 0x00, 0x00, 0x3D, 0xFF, 0xFF, 0xFF, 0x7F,
        0x0F, 0x84, 0x95, 0x00, 0x00, 0x00, 0x49, 0x8B, 0x4E, 0x08, 0x48, 0x8B, 0x49, 0x20, 0x89, 0xC0, 0x48, 0x8D,
        0x04, 0xC0, 0x48, 0xC1, 0xE0, 0x04, 0x48, 0x8B, 0x8C, 0x01, 0x88, 0x00, 0x00, 0x00, 0x48, 0x85, 0xC9, 0x0F,
        0x84, 0x87, 0x00, 0x00, 0x00, 0x48, 0x8B, 0x09, 0x48, 0x85, 0xC9, 0x74, 0x7F, 0x66, 0x83, 0x79, 0x08, 0x00,
        0x75, 0x78, 0x48, 0x8B, 0x71, 0x10, 0x48, 0x85, 0xF6, 0x74, 0x6F, 0xF6, 0x86, 0xC0, 0x00, 0x00, 0x00, 0x01,
        0x74, 0x66, 0x48, 0x8B, 0x46, 0x20, 0x48, 0x85, 0xC0, 0x74, 0x32, 0x48, 0x8B, 0x4E, 0x18, 0x48, 0x8B, 0x89,
        0x88, 0x00, 0x00, 0x00, 0x83, 0x39, 0x03, 0x72, 0x09, 0x48, 0x8B, 0x80, 0xB8, 0x00, 0x00, 0x00, 0xEB, 0x04,
        0x48, 0x8B, 0x40, 0x70, 0x0F, 0xB6, 0x00, 0x83, 0xE8, 0x09, 0x83, 0xF8, 0x0F, 0x77, 0x0A, 0xB9, 0xFD, 0xDF,
        0x00, 0x00, 0x0F, 0xA3, 0xC1, 0x72, 0x2B, 0x4C, 0x39, 0xE6, 0x74, 0x48, 0x48, 0x89, 0xDF, 0xFF, 0x15, 0xA7,
        0xFD, 0xFF, 0xFF, 0xFF, 0x05, 0x95, 0xFD, 0xFF, 0xFF, 0xEB, 0x37, 0x41, 0x83, 0xFF, 0x0A, 0x75, 0x31, 0x83,
        0xFD, 0x29, 0x75, 0x2C, 0xBD, 0x2B, 0x00, 0x00, 0x00, 0xE9, 0xF3, 0xFE, 0xFF, 0xFF, 0x41, 0xFF, 0xCF, 0x74,
        0x1D, 0xC5, 0xFA, 0x10, 0x05, 0xB1, 0xFD, 0xFF, 0xFF, 0xC5, 0xFA, 0x5C, 0x05, 0xC5, 0xFD, 0xFF, 0xFF, 0xC5,
        0xFA, 0x11, 0x05, 0x81, 0xFD, 0xFF, 0xFF, 0xE9, 0xD1, 0xFE, 0xFF, 0xFF, 0x48, 0x83, 0xC4, 0x28, 0x41, 0x5F,
        0x41, 0x5E, 0x41, 0x5D, 0x41, 0x5C, 0x5B, 0x5D, 0xC3,
    ];

    // The fly part of 0.2.262 to 1.0.422 and the test builds after it (no area update): recognised so a running game
    // moves to this one.
    private static readonly byte[] PreviousFlyStub2 =
    [
        0x8B, 0x15, 0xBA, 0x02, 0x00, 0x00, 0x0B, 0x15, 0xD8, 0x02, 0x00, 0x00, 0x0F, 0x84, 0x48, 0x01, 0x00, 0x00,
        0x48, 0x8B, 0x05, 0xCF, 0x02, 0x00, 0x00, 0x48, 0x85, 0xC0, 0x0F, 0x84, 0x38, 0x01, 0x00, 0x00, 0x48, 0x8B,
        0x00, 0x48, 0x85, 0xC0, 0x0F, 0x84, 0x2C, 0x01, 0x00, 0x00, 0x48, 0x8B, 0x40, 0x60, 0x48, 0x85, 0xC0, 0x0F,
        0x84, 0x1F, 0x01, 0x00, 0x00, 0x48, 0x8B, 0x80, 0xB0, 0x03, 0x00, 0x00, 0x48, 0x85, 0xC0, 0x0F, 0x84, 0x0F,
        0x01, 0x00, 0x00, 0x48, 0x8B, 0x40, 0x68, 0x48, 0x85, 0xC0, 0x0F, 0x84, 0x02, 0x01, 0x00, 0x00, 0x8B, 0x90,
        0xE4, 0x01, 0x00, 0x00, 0x89, 0x90, 0xB4, 0x02, 0x00, 0x00, 0x83, 0x3D, 0x55, 0x02, 0x00, 0x00, 0x00, 0x0F,
        0x84, 0xE9, 0x00, 0x00, 0x00, 0x48, 0x8B, 0x0D, 0x60, 0xFB, 0xFF, 0xFF, 0x48, 0x85, 0xC9, 0x0F, 0x84, 0xD9,
        0x00, 0x00, 0x00, 0x48, 0x8B, 0x09, 0x48, 0x85, 0xC9, 0x0F, 0x84, 0xCD, 0x00, 0x00, 0x00, 0xC5, 0xFA, 0x10,
        0x91, 0x64, 0x02, 0x00, 0x00, 0xC5, 0xF8, 0x10, 0x80, 0xE0, 0x01, 0x00, 0x00, 0x45, 0x31, 0xC0, 0x83, 0x3D,
        0x39, 0x02, 0x00, 0x00, 0x00, 0x74, 0x53, 0xC5, 0xFA, 0x10, 0x1D, 0x17, 0x02, 0x00, 0x00, 0xC5, 0xD8, 0x57,
        0xE4, 0xC5, 0xF8, 0x2F, 0xDC, 0x76, 0x41, 0xC5, 0xF8, 0x5C, 0x0D, 0x0D, 0x02, 0x00, 0x00, 0xC5, 0xF0, 0x54,
        0x0D, 0x25, 0x02, 0x00, 0x00, 0xC4, 0xE3, 0x71, 0x40, 0xE1, 0xF1, 0xC5, 0xF8, 0x2F, 0x25, 0xF3, 0x01, 0x00,
        0x00, 0x73, 0x21, 0xC5, 0xD0, 0x57, 0xED, 0xC5, 0xF8, 0x2F, 0xE5, 0x76, 0x17, 0xC4, 0xE2, 0x79, 0x18, 0x1D,
        0xDA, 0x01, 0x00, 0x00, 0xC5, 0xF0, 0x59, 0xCB, 0xC5, 0xF8, 0x58, 0xC1, 0x41, 0xB8, 0x01, 0x00, 0x00, 0x00,
        0xC5, 0xFA, 0x10, 0x1D, 0xC0, 0x01, 0x00, 0x00, 0xC5, 0xD8, 0x57, 0xE4, 0xC5, 0xF8, 0x2E, 0xDC, 0x74, 0x14,
        0xC5, 0xE2, 0x59, 0xDA, 0xC4, 0xE3, 0x59, 0x21, 0xE3, 0x10, 0xC5, 0xF8, 0x58, 0xC4, 0x41, 0xB8, 0x01, 0x00,
        0x00, 0x00, 0x45, 0x85, 0xC0, 0x74, 0x20, 0xC5, 0xF8, 0x11, 0x80, 0xE0, 0x01, 0x00, 0x00, 0xC5, 0xF8, 0x11,
        0x80, 0xF0, 0x01, 0x00, 0x00, 0x66, 0xC7, 0x80, 0x10, 0x02, 0x00, 0x00, 0x01, 0x01, 0xC6, 0x80, 0x2A, 0x03,
        0x00, 0x00, 0x01, 0xC5, 0xF8, 0x11, 0x05, 0x81, 0x01, 0x00, 0x00, 0xC7, 0x05, 0x87, 0x01, 0x00, 0x00, 0x01,
        0x00, 0x00, 0x00, 0xC3, 0xC7, 0x05, 0x7C, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0xC3,
    ];

    // The fly part of 0.2.260 to 0.2.261 (no fall-height reset): recognised so a running game moves to this one.
    private static readonly byte[] PreviousFlyStub =
    [
        0x83, 0x3D, 0xB9, 0x02, 0x00, 0x00, 0x00, 0x0F, 0x84, 0x2F, 0x01, 0x00, 0x00, 0x48, 0x8B, 0x05, 0xD4, 0x02,
        0x00, 0x00, 0x48, 0x85, 0xC0, 0x0F, 0x84, 0x1F, 0x01, 0x00, 0x00, 0x48, 0x8B, 0x00, 0x48, 0x85, 0xC0, 0x0F,
        0x84, 0x13, 0x01, 0x00, 0x00, 0x48, 0x8B, 0x40, 0x60, 0x48, 0x85, 0xC0, 0x0F, 0x84, 0x06, 0x01, 0x00, 0x00,
        0x48, 0x8B, 0x80, 0xB0, 0x03, 0x00, 0x00, 0x48, 0x85, 0xC0, 0x0F, 0x84, 0xF6, 0x00, 0x00, 0x00, 0x48, 0x8B,
        0x40, 0x68, 0x48, 0x85, 0xC0, 0x0F, 0x84, 0xE9, 0x00, 0x00, 0x00, 0x48, 0x8B, 0x0D, 0x7E, 0xFB, 0xFF, 0xFF,
        0x48, 0x85, 0xC9, 0x0F, 0x84, 0xD9, 0x00, 0x00, 0x00, 0x48, 0x8B, 0x09, 0x48, 0x85, 0xC9, 0x0F, 0x84, 0xCD,
        0x00, 0x00, 0x00, 0xC5, 0xFA, 0x10, 0x91, 0x64, 0x02, 0x00, 0x00, 0xC5, 0xF8, 0x10, 0x80, 0xE0, 0x01, 0x00,
        0x00, 0x45, 0x31, 0xC0, 0x83, 0x3D, 0x57, 0x02, 0x00, 0x00, 0x00, 0x74, 0x53, 0xC5, 0xFA, 0x10, 0x1D, 0x35,
        0x02, 0x00, 0x00, 0xC5, 0xD8, 0x57, 0xE4, 0xC5, 0xF8, 0x2F, 0xDC, 0x76, 0x41, 0xC5, 0xF8, 0x5C, 0x0D, 0x2B,
        0x02, 0x00, 0x00, 0xC5, 0xF0, 0x54, 0x0D, 0x43, 0x02, 0x00, 0x00, 0xC4, 0xE3, 0x71, 0x40, 0xE1, 0xF1, 0xC5,
        0xF8, 0x2F, 0x25, 0x11, 0x02, 0x00, 0x00, 0x73, 0x21, 0xC5, 0xD0, 0x57, 0xED, 0xC5, 0xF8, 0x2F, 0xE5, 0x76,
        0x17, 0xC4, 0xE2, 0x79, 0x18, 0x1D, 0xF8, 0x01, 0x00, 0x00, 0xC5, 0xF0, 0x59, 0xCB, 0xC5, 0xF8, 0x58, 0xC1,
        0x41, 0xB8, 0x01, 0x00, 0x00, 0x00, 0xC5, 0xFA, 0x10, 0x1D, 0xDE, 0x01, 0x00, 0x00, 0xC5, 0xD8, 0x57, 0xE4,
        0xC5, 0xF8, 0x2E, 0xDC, 0x74, 0x14, 0xC5, 0xE2, 0x59, 0xDA, 0xC4, 0xE3, 0x59, 0x21, 0xE3, 0x10, 0xC5, 0xF8,
        0x58, 0xC4, 0x41, 0xB8, 0x01, 0x00, 0x00, 0x00, 0x45, 0x85, 0xC0, 0x74, 0x20, 0xC5, 0xF8, 0x11, 0x80, 0xE0,
        0x01, 0x00, 0x00, 0xC5, 0xF8, 0x11, 0x80, 0xF0, 0x01, 0x00, 0x00, 0x66, 0xC7, 0x80, 0x10, 0x02, 0x00, 0x00,
        0x01, 0x01, 0xC6, 0x80, 0x2A, 0x03, 0x00, 0x00, 0x01, 0xC5, 0xF8, 0x11, 0x05, 0x9F, 0x01, 0x00, 0x00, 0xC7,
        0x05, 0xA5, 0x01, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0xC3, 0xC7, 0x05, 0x9A, 0x01, 0x00, 0x00, 0x00, 0x00,
        0x00, 0x00, 0xC3,
    ];

    // The gem part of 0.1.192 to 0.1.204 (ended with ret, no call part): recognised so a running game moves to this one.
    private static readonly byte[] PreviousGemStub =
    [
        0x48, 0x83, 0x3D, 0xA8, 0xFD, 0xFF, 0xFF, 0x00, 0x74, 0x7B, 0x53, 0x48, 0x83, 0xEC, 0x10, 0x48, 0xC7, 0x05,
        0xA6, 0xFD, 0xFF, 0xFF, 0x00, 0x00, 0x00, 0x00, 0x48, 0x8D, 0x3D, 0x9F, 0xFD, 0xFF, 0xFF, 0x48, 0x8B, 0x35,
        0x90, 0xFD, 0xFF, 0xFF, 0x48, 0x8D, 0x15, 0xD1, 0xFD, 0xFF, 0xFF, 0xFF, 0x15, 0x93, 0xFD, 0xFF, 0xFF, 0x48,
        0xC7, 0x04, 0x24, 0x00, 0x00, 0x00, 0x00, 0x48, 0x8B, 0x3D, 0xC4, 0xFC, 0xFF, 0xFF, 0x31, 0xF6, 0x48, 0x8D,
        0x15, 0x73, 0xFD, 0xFF, 0xFF, 0xB9, 0x01, 0x00, 0x00, 0x00, 0x45, 0x31, 0xC0, 0x41, 0xB9, 0x01, 0x00, 0x00,
        0x00, 0xFF, 0x15, 0x6F, 0xFD, 0xFF, 0xFF, 0x48, 0x89, 0x05, 0x78, 0xFD, 0xFF, 0xFF, 0x48, 0x8D, 0x3D, 0x51,
        0xFD, 0xFF, 0xFF, 0xFF, 0x15, 0x63, 0xFD, 0xFF, 0xFF, 0x48, 0x83, 0xC4, 0x10, 0x5B, 0x48, 0xC7, 0x05, 0x2B,
        0xFD, 0xFF, 0xFF, 0x00, 0x00, 0x00, 0x00, 0xC3,
    ];

    // The helper of 0.1.124 to 0.1.190 (items and warps, no gems): recognised so a running game moves to this one.
    private static readonly byte[] PreviousStub =
    [
        0x57, 0xFF, 0x15, 0x19, 0x01, 0x00, 0x00, 0x5F, 0x48, 0xFF, 0x05, 0x29, 0x01, 0x00, 0x00, 0x48, 0x83, 0x3D,
        0xE9, 0x00, 0x00, 0x00, 0x00, 0x74, 0x4F, 0x53, 0x48, 0x83, 0xEC, 0x10, 0x48, 0xC7, 0x04, 0x24, 0x00, 0x00,
        0x00, 0x00, 0x48, 0x8B, 0x3D, 0xDB, 0x00, 0x00, 0x00, 0x8B, 0x35, 0xDD, 0x00, 0x00, 0x00, 0x8B, 0x15, 0xDB,
        0x00, 0x00, 0x00, 0x8B, 0x0D, 0xD9, 0x00, 0x00, 0x00, 0x41, 0xB8, 0x01, 0x00, 0x00, 0x00, 0x41, 0xB9, 0x01,
        0x00, 0x00, 0x00, 0xFF, 0x15, 0xD7, 0x00, 0x00, 0x00, 0x48, 0x89, 0x05, 0xD8, 0x00, 0x00, 0x00, 0x48, 0x83,
        0xC4, 0x10, 0x5B, 0x48, 0xC7, 0x05, 0x98, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x48, 0x83, 0x3D, 0xD0,
        0x00, 0x00, 0x00, 0x00, 0x74, 0x35, 0x48, 0x83, 0xEC, 0x08, 0x48, 0x8B, 0x3D, 0xCB, 0x00, 0x00, 0x00, 0x48,
        0x8D, 0x35, 0xFC, 0x00, 0x00, 0x00, 0x48, 0x8D, 0x15, 0x05, 0x01, 0x00, 0x00, 0x48, 0x8D, 0x0D, 0x0E, 0x01,
        0x00, 0x00, 0xFF, 0x15, 0xD0, 0x00, 0x00, 0x00, 0x48, 0x83, 0xC4, 0x08, 0x48, 0xC7, 0x05, 0x99, 0x00, 0x00,
        0x00, 0x00, 0x00, 0x00, 0x00, 0xC3,
    ];

    // The first helper (0.1.90 to 0.1.123), items only: recognised so a running game can move to the new one.
    private static readonly byte[] LegacyStub =
    [
        0x57, 0xFF, 0x15, 0x19, 0x01, 0x00, 0x00, 0x5F, 0x48, 0xFF, 0x05, 0x29, 0x01, 0x00, 0x00, 0x48, 0x83, 0x3D,
        0xE9, 0x00, 0x00, 0x00, 0x00, 0x74, 0x4F, 0x53, 0x48, 0x83, 0xEC, 0x10, 0x48, 0xC7, 0x04, 0x24, 0x00, 0x00,
        0x00, 0x00, 0x48, 0x8B, 0x3D, 0xDB, 0x00, 0x00, 0x00, 0x8B, 0x35, 0xDD, 0x00, 0x00, 0x00, 0x8B, 0x15, 0xDB,
        0x00, 0x00, 0x00, 0x8B, 0x0D, 0xD9, 0x00, 0x00, 0x00, 0x41, 0xB8, 0x01, 0x00, 0x00, 0x00, 0x41, 0xB9, 0x01,
        0x00, 0x00, 0x00, 0xFF, 0x15, 0xD7, 0x00, 0x00, 0x00, 0x48, 0x89, 0x05, 0xD8, 0x00, 0x00, 0x00, 0x48, 0x83,
        0xC4, 0x10, 0x5B, 0x48, 0xC7, 0x05, 0x98, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x5C, 0x78, 0x43, 0x33,
    ];

    private readonly GameConnection _game;
    private ulong _cave;

    public ItemSpawner(GameConnection game) => _game = game;

    public string Status { get; private set; } = "Not set up yet (it is set up the first time you give an item).";

    public void Reset() { _cave = 0; _gemRows = null; _effectRows = null; }

    private bool Install()
    {
        var m = _game.Memory;
        if (m is null || !_game.IsAttached) { Status = "Waiting for the game."; return false; }
        var site = _game.Abs(CallSite);
        var bytes = new byte[5];
        if (!m.Read(site, bytes) || bytes[0] != 0xE8) { Status = "The game's code isn't what the tool expects here (other version or port?)."; return false; }
        var target = site + 5 + (ulong)(long)BitConverter.ToInt32(bytes, 1);
        var pacer = _game.Abs(PacerUpdate);
        var current = new byte[Stub.Length];
        var readable = m.Read(target, current);
        bool legacy = readable && (current.AsSpan(0, LegacyStub.Length).SequenceEqual(LegacyStub)
            || current.AsSpan(0, PreviousStub.Length).SequenceEqual(PreviousStub));
        if (!legacy && readable && IsOurJump(current))
        {
            // Through the trampoline: look at the helper it points to.
            var old = new byte[PreviousStub.Length];
            if (m.Read(BitConverter.ToUInt64(current, 6), old) && old.AsSpan().SequenceEqual(PreviousStub)) legacy = true;
        }
        if (!legacy && readable)
        {
            // 0.1.192 to 0.1.204: same main part, older gem part.
            var at = IsOurJump(current) ? BitConverter.ToUInt64(current, 6) : target;
            var main = new byte[Stub.Length];
            var gem = new byte[PreviousGemStub.Length];
            if (m.Read(at, main) && main.AsSpan().SequenceEqual(Stub) && m.Read(at + GemCode, gem) && gem.AsSpan().SequenceEqual(PreviousGemStub))
                legacy = true;
            // 0.2.218 to 0.2.238: same main and gem parts, call part without the speed part.
            var call = new byte[PreviousCallStub.Length];
            if (!legacy && main.AsSpan().SequenceEqual(Stub) && m.Read(at + CallCode, call) && call.AsSpan().SequenceEqual(PreviousCallStub))
                legacy = true;
            // 0.2.260 to 0.2.261: fly part without the fall-height reset.
            var flyOld = new byte[PreviousFlyStub.Length];
            if (!legacy && main.AsSpan().SequenceEqual(Stub) && m.Read(at + FlyCode, flyOld) && flyOld.AsSpan().SequenceEqual(PreviousFlyStub))
                legacy = true;
            // 0.2.262 to 1.0.422: fly part without the area update.
            var flyOld2 = new byte[PreviousFlyStub2.Length];
            if (!legacy && main.AsSpan().SequenceEqual(Stub) && m.Read(at + FlyCode, flyOld2) && flyOld2.AsSpan().SequenceEqual(PreviousFlyStub2))
                legacy = true;
            // 0.2.240 to 0.2.259: speed part without the fly part.
            var speedOld = new byte[PreviousSpeedStub.Length];
            if (!legacy && main.AsSpan().SequenceEqual(Stub) && m.Read(at + SpeedCode, speedOld) && speedOld.AsSpan().SequenceEqual(PreviousSpeedStub))
                legacy = true;
        }
        if (target == pacer || legacy)
        {
            var cave = m.AllocExecutableNear(site, CaveSize);
            var jump = 0UL;
            if (cave == 0)
            {
                cave = m.AllocExecutable(CaveSize);
                if (cave == 0) { Status = "Couldn't get memory in the game for the helper."; return false; }
                jump = _game.Abs(Trampoline);
                var pad = new byte[14];
                if (!m.Read(jump, pad)) { Status = "The game's code padding can't be read (other version or port?)."; return false; }
                if (pad.Any(b => b != 0) && !IsOurJump(pad)) { Status = "The game's code padding isn't empty (other version or port?)."; return false; }
            }
            if (!m.Write(cave, Stub) || !m.Write(cave + GemCode, GemStub) || !m.Write(cave + CallCode, CallStub) || !m.Write(cave + SpeedCode, SpeedStub) || !m.TryWrite(cave + SpeedFactor, 0UL)
                || !m.Write(cave + FlyCode, FlyStub) || !m.TryWrite(cave + FlyOn, 0UL) || !m.TryWrite(cave + FlyBoost, 0f) || !m.TryWrite(cave + FlyOne, 1f)
                || !m.TryWrite(cave + FlyLastValid, 0)  || !m.TryWrite(cave + FlySafeFall, 0) || !m.TryWrite(cave + FlyWorldChrMan, _game.Abs(Offsets.WorldChrMan))
                || !m.Write(cave + FlyMask, new byte[] { 0xFF, 0xFF, 0xFF, 0xFF, 0, 0, 0, 0, 0xFF, 0xFF, 0xFF, 0xFF, 0, 0, 0, 0 })
                || !m.Write(cave + FloorCode, FloorStub) || !m.Write(cave + FloorCount, FloorData())
                || !m.TryWrite(cave + FlipperPtrAt, _game.Abs(FlipperPtr)) || !m.TryWrite(cave + CallFlag, 0UL) || !m.TryWrite(cave + Orig, pacer) || !m.TryWrite(cave + AddFn, _game.Abs(AddItemFn))
                || !m.TryWrite(cave + Flag, 0UL) || !m.TryWrite(cave + WarpFlag, 0UL) || !m.TryWrite(cave + WarpFn, _game.Abs(PreparePlayerWarpFn))
                || !m.TryWrite(cave + GemFlag, 0UL) || !m.TryWrite(cave + GemCreateFn, _game.Abs(GemCreateFnOff))
                || !m.TryWrite(cave + GemAddFn, _game.Abs(GemAddFnOff)) || !m.TryWrite(cave + GemReleaseFn, _game.Abs(GemReleaseFnOff)))
            { Status = "Couldn't write the helper."; return false; }
            m.FlushCode(cave, Stub.Length);
            m.FlushCode(cave + GemCode, GemStub.Length);
            m.FlushCode(cave + CallCode, CallStub.Length);
            m.FlushCode(cave + SpeedCode, SpeedStub.Length);
            m.FlushCode(cave + FlyCode, FlyStub.Length);
            m.FlushCode(cave + FloorCode, FloorStub.Length);
            var dest = cave;
            if (jump != 0)
            {
                // jmp [rip+0]; dq cave
                var code = new byte[14];
                code[0] = 0xFF; code[1] = 0x25;
                BitConverter.TryWriteBytes(code.AsSpan(6), cave);
                if (!m.Write(jump, code)) { Status = "Couldn't write the jump to the helper."; return false; }
                m.FlushCode(jump, code.Length);
                dest = jump;
            }
            var rel = (long)dest - (long)(site + 5);
            if (rel is < int.MinValue or > int.MaxValue) { Status = "Helper memory too far from the game's code."; return false; }
            if (!m.TryWrite(site + 1, (int)rel)) { Status = "Couldn't redirect the frame call."; return false; }
            m.FlushCode(site, 5);
            _cave = cave;
        }
        else
        {
            // Already redirected (the tool was restarted): reuse the helper if it's ours.
            if (readable && IsOurJump(current))
            {
                target = BitConverter.ToUInt64(current, 6);
                readable = m.Read(target, current);
            }
            var gemPart = new byte[GemStub.Length];
            var callPart = new byte[CallStub.Length];
            var speedPart = new byte[SpeedStub.Length];
            var flyPart = new byte[FlyStub.Length];
            var floorPart = new byte[FloorStub.Length];
            if (!readable || !current.AsSpan().SequenceEqual(Stub) || !m.Read(target + GemCode, gemPart) || !gemPart.AsSpan().SequenceEqual(GemStub)
                || !m.Read(target + CallCode, callPart) || !callPart.AsSpan().SequenceEqual(CallStub)
                || !m.Read(target + SpeedCode, speedPart) || !speedPart.AsSpan().SequenceEqual(SpeedStub)
                || !m.Read(target + FlyCode, flyPart) || !flyPart.AsSpan().SequenceEqual(FlyStub)
                || !m.Read(target + FloorCode, floorPart) || !floorPart.AsSpan().SequenceEqual(FloorStub))
            { Status = "Another program changed this part of the game's code; items are off."; return false; }
            _cave = target;
        }
        Status = "Ready.";
        return true;
    }

    /// <summary>Starting data of the area update (cave +0xB80..+0xBE4).</summary>
    private byte[] FloorData()
    {
        var d = new byte[0x64];
        BitConverter.TryWriteBytes(d.AsSpan(FloorCastFn - FloorCount), _game.Abs(FloorCastFnOff));
        BitConverter.TryWriteBytes(d.AsSpan(FloorCastFn - FloorCount + 8), _game.Abs(SetFloorFnOff));
        BitConverter.TryWriteBytes(d.AsSpan(FloorCastFn - FloorCount + 16), _game.Abs(RayWorldPtr));
        BitConverter.TryWriteBytes(d.AsSpan(FloorRay - FloorCount + 4), -300f);
        BitConverter.TryWriteBytes(d.AsSpan(FloorRadius - FloorCount), 0.1f);
        BitConverter.TryWriteBytes(d.AsSpan(FloorRadius - FloorCount + 4), 0.5f);   // start this far above your feet
        BitConverter.TryWriteBytes(d.AsSpan(FloorRadius - FloorCount + 8), 0.6f);   // step below a skipped body
        return d;
    }

    /// <summary>Sets the game speed (1 = normal) by scaling each frame's time on the game thread.</summary>
    public bool SetGameSpeed(float speed)
    {
        if (_cave == 0 && !Install()) return false;
        var m = _game.Memory!;
        return m.TryWrite(_cave + SpeedFactor, Math.Abs(speed - 1f) < 0.001f ? 0f : speed);
    }

    /// <summary>No clip flying on the game thread: up speed in m/s (negative = down) and extra multiple of your own walking.</summary>
    public bool SetFly(bool on, float up, float boost)
    {
        if (_cave == 0 && !Install()) return false;
        var m = _game.Memory!;
        return m.TryWrite(_cave + FlyUp, up) && m.TryWrite(_cave + FlyBoost, boost) && m.TryWrite(_cave + FlyOn, on ? 1 : 0);
    }

    /// <summary>Keeps the player's fall height at 0 (no fall damage) while set, even with No clip off.</summary>
    public bool SetSafeFall(bool on)
    {
        if (_cave == 0 && !Install()) return false;
        return _game.Memory!.TryWrite(_cave + FlySafeFall, on ? 1 : 0);
    }

    // Ground below (No clip safe landing): the game's map ray cast, image 0x1807BD0(this, layer, &from, &ray, 0, 0,
    // &fraction) -> bool hit, as a character routine calls it (BN 0x1CC870C: this = [[image 0x553D700]+0x28],
    // layer 0x2B). A small thunk in the helper memory (+0xA80, args at +0xB00) passes the seven arguments.
    private const ulong RayCastFn = 0x1807BD0, RayWorldPtr = 0x553D700;
    private const int RayThunk = 0xA80, RayArgs = 0xB00;
    private static readonly byte[] RayThunkCode =
    [
        0x55, 0x48, 0x89, 0xE5, 0x53, 0x48, 0x83, 0xEC, 0x18, 0x48, 0x89, 0xFB, 0x48, 0x8D, 0x43, 0x40, 0x48, 0x89,
        0x04, 0x24, 0x48, 0x8B, 0x3B, 0x8B, 0x73, 0x08, 0x48, 0x8D, 0x53, 0x10, 0x48, 0x8D, 0x4B, 0x20, 0x45, 0x31,
        0xC0, 0x45, 0x31, 0xC9, 0xFF, 0x53, 0x38, 0x0F, 0xB6, 0xC0, 0x89, 0x43, 0x48, 0x48, 0x83, 0xC4, 0x18, 0x5B,
        0x5D, 0xC3,
    ];

    /// <summary>Height of the first map surface straight below (x, y, z) within 300 m, or null.</summary>
    public async Task<float?> GroundBelowAsync(float x, float y, float z)
    {
        if (_cave == 0 && !Install()) return null;
        var m = _game.Memory!;
        var world = m.ResolvePointerChain(_game.Abs(RayWorldPtr));
        if (world == 0 || !m.TryRead(world + 0x28, out ulong self) || self == 0) return null;
        if (!m.Write(_cave + RayThunk, RayThunkCode)) return null;
        m.FlushCode(_cave + RayThunk, RayThunkCode.Length);
        const float depth = 300f;
        var args = new byte[0x50];
        BitConverter.TryWriteBytes(args.AsSpan(0x00), self);
        BitConverter.TryWriteBytes(args.AsSpan(0x08), 0x2B);
        BitConverter.TryWriteBytes(args.AsSpan(0x10), x);
        BitConverter.TryWriteBytes(args.AsSpan(0x14), y + 0.5f);
        BitConverter.TryWriteBytes(args.AsSpan(0x18), z);
        BitConverter.TryWriteBytes(args.AsSpan(0x1C), 1f);
        BitConverter.TryWriteBytes(args.AsSpan(0x24), -depth);
        BitConverter.TryWriteBytes(args.AsSpan(0x38), _game.Abs(RayCastFn));
        BitConverter.TryWriteBytes(args.AsSpan(0x40), -1f);
        if (!m.Write(_cave + RayArgs, args)) return null;
        var error = await CallAsync(unchecked(_cave + RayThunk - _game.Abs(0)), _cave + RayArgs, 0, 0);
        if (error is not null || !m.TryRead(_cave + RayArgs + 0x48, out int hit) || hit == 0
            || !m.TryRead(_cave + RayArgs + 0x40, out float f) || f is < 0f or > 1f) return null;
        return y + 0.5f - f * depth;
    }

    private static bool IsOurJump(byte[] b) => b.Length >= 14 && b[0] == 0xFF && b[1] == 0x25 && b[2] == 0 && b[3] == 0 && b[4] == 0 && b[5] == 0;

    /// <summary>Puts the frame call back (the helper memory stays, unused).</summary>
    public void Uninstall()
    {
        var m = _game.Memory;
        if (_cave == 0 || m is null || !_game.IsAttached) return;
        var site = _game.Abs(CallSite);
        var rel = (long)_game.Abs(PacerUpdate) - (long)(site + 5);
        // Wait until no request is pending so the stub isn't left half-way.
        m.TryWrite(site + 1, (int)rel);
        m.FlushCode(site, 5);
        _cave = 0;
    }

    /// <summary>
    /// Asks the game to move the player to a spot in the current map, on its own thread, with the function bbhost's
    /// boss rush uses for its fog gate warps. Returns false when the helper can't be set up or a move is still pending.
    /// </summary>
    public bool RequestWarp(uint block, float x, float y, float z, float yaw)
    {
        if (_cave == 0 && !Install()) return false;
        var m = _game.Memory!;
        if (!m.TryRead(_cave + WarpFlag, out ulong busy)) { _cave = 0; return false; }
        if (busy != 0) return false;
        var res = m.ResolvePointerChain(_game.Abs(WorldResPtr));
        if (res == 0) return false;
        var data = new byte[0x30];
        BitConverter.TryWriteBytes(data.AsSpan(0x00), block);
        BitConverter.TryWriteBytes(data.AsSpan(0x10), x);
        BitConverter.TryWriteBytes(data.AsSpan(0x14), y);
        BitConverter.TryWriteBytes(data.AsSpan(0x18), z);
        BitConverter.TryWriteBytes(data.AsSpan(0x24), yaw);
        if (!m.Write(_cave + WarpBlock, data) || !m.TryWrite(_cave + WarpRes, res)) return false;
        return m.TryWrite(_cave + WarpFlag, 1UL);
    }

    /// <summary>Gives <paramref name="count"/> of an item. Returns an error message, or null when it worked.</summary>
    public async Task<string?> GiveAsync(ItemCategory category, int id, int count)
    {
        if (_cave == 0 && !Install()) return Status;
        var m = _game.Memory!;
        var player = m.ResolvePointerChain(_game.Abs(Offsets.GameDataMan), 0x8);
        if (player == 0) return "No character loaded.";
        if (!m.TryRead(_cave + Frames, out ulong frames0)) { _cave = 0; return "Helper lost (game restarted?). Try again."; }

        // One request at a time.
        for (var i = 0; i < 40 && m.TryRead(_cave + Flag, out ulong busy) && busy != 0; i++) await Task.Delay(25);
        m.TryWrite(_cave + Equip, player + 0x1D0);
        m.TryWrite(_cave + Category, (uint)category);
        m.TryWrite(_cave + Id, id);
        m.TryWrite(_cave + Count, count);
        m.TryWrite(_cave + Result, 0UL);
        m.TryWrite(_cave + Flag, 1UL);

        for (var i = 0; i < 80; i++)
        {
            await Task.Delay(25);
            if (m.TryRead(_cave + Flag, out ulong f) && f == 0) return null;
        }
        m.TryRead(_cave + Frames, out ulong frames1);
        m.TryWrite(_cave + Flag, 0UL);
        return frames1 == frames0
            ? "The game isn't running its frames (paused, loading or in a menu?). Nothing was given."
            : "The game didn't take the item in time.";
    }

    private Dictionary<uint, ulong>? _gemRows, _effectRows;

    private Dictionary<uint, ulong>? RowsOf(int slot)
    {
        var tables = new ParamTables(_game.Memory!, _game.ImageBase);
        var t = tables.FindSlot(slot);
        var rows = t is null ? null : tables.Rows(t.Value);
        return rows?.ToDictionary(r => r.Id, r => r.Data);
    }

    /// <summary>
    /// Gives one blood gem (or Caryll rune): <paramref name="genId"/> is its GemGenParam row, <paramref name="shapeMask"/> the
    /// game's shape bit (1 radial, 2 triangle, 4 waning, 8 circle, 63 droplet), <paramref name="effects"/> its GemeffectParam
    /// rows. Returns an error message, or null when it worked.
    /// </summary>
    public async Task<string?> GiveGemAsync(int genId, int shapeMask, IReadOnlyList<int> effects)
    {
        if (_cave == 0 && !Install()) return Status;
        var m = _game.Memory!;
        var player = m.ResolvePointerChain(_game.Abs(Offsets.GameDataMan), 0x8);
        if (player == 0) return "No character loaded.";
        var man = m.ResolvePointerChain(_game.Abs(GemManPtr));
        if (man == 0) return "The game's item manager isn't there yet.";
        _gemRows ??= RowsOf(GemGenSlot);
        _effectRows ??= RowsOf(GemEffectSlot);
        if (_gemRows is null || _effectRows is null) return "Couldn't read the game's gem tables.";
        if (!_gemRows.TryGetValue((uint)genId, out var genRow)) return $"The game has no gem {genId}.";
        if (effects.Count is 0 or > 6) return "A gem needs 1 to 6 effects.";

        var recipe = new byte[0x80];
        BitConverter.TryWriteBytes(recipe.AsSpan(0x00), genId);
        BitConverter.TryWriteBytes(recipe.AsSpan(0x08), genRow);
        BitConverter.TryWriteBytes(recipe.AsSpan(0x10), shapeMask);
        for (var i = 0; i < 6; i++)
        {
            var id = i < effects.Count ? effects[i] : -1;
            var row = 0UL;
            if (id >= 0 && !_effectRows.TryGetValue((uint)id, out row)) return $"The game has no gem effect {id}.";
            BitConverter.TryWriteBytes(recipe.AsSpan(0x18 + i * 0x10), id);
            BitConverter.TryWriteBytes(recipe.AsSpan(0x20 + i * 0x10), row);
        }
        if (!m.TryRead(_cave + Frames, out ulong frames0)) { _cave = 0; return "Helper lost (game restarted?). Try again."; }
        for (var i = 0; i < 40 && m.TryRead(_cave + GemFlag, out ulong busy) && busy != 0; i++) await Task.Delay(25);
        if (!m.Write(_cave + GemRecipe, recipe) || !m.TryWrite(_cave + Equip, player + 0x1D0) || !m.TryWrite(_cave + GemMan, man)
            || !m.TryWrite(_cave + GemResult, 0UL) || !m.TryWrite(_cave + GemFlag, 1UL))
            return "Couldn't write the request.";
        for (var i = 0; i < 80; i++)
        {
            await Task.Delay(25);
            if (m.TryRead(_cave + GemFlag, out ulong f) && f == 0)
            {
                m.TryRead(_cave + GemResult, out int slot);
                return slot < 0 ? "The game refused the gem (storage full?)." : null;
            }
        }
        m.TryRead(_cave + Frames, out ulong frames1);
        m.TryWrite(_cave + GemFlag, 0UL);
        return frames1 == frames0
            ? "The game isn't running its frames (paused, loading or in a menu?). Nothing was given."
            : "The game didn't take the gem in time.";
    }

    /// <summary>
    /// Runs one game function on the game thread (SysV, up to three arguments). Returns an error message, or null when it ran.
    /// </summary>
    private async Task<string?> CallAsync(ulong fnOffset, ulong a0, ulong a1, ulong a2)
    {
        if (_cave == 0 && !Install()) return Status;
        var m = _game.Memory!;
        // Every function called here works on the loaded character or world: in the title screen or main menu
        // (no player character, no PlayerGameData) they crash the game (Romain, stats spin box in the main menu).
        if (m.ResolvePointerChain(_game.Abs(Offsets.WorldChrMan), Offsets.WorldChrMan_PlayerChr) == 0
            || m.ResolvePointerChain(_game.Abs(Offsets.GameDataMan), 0x8) == 0)
            return "No character loaded (load a save first).";
        if (!m.TryRead(_cave + Frames, out ulong frames0)) { _cave = 0; return "Helper lost (game restarted?). Try again."; }
        for (var i = 0; i < 40 && m.TryRead(_cave + CallFlag, out ulong busy) && busy != 0; i++) await Task.Delay(25);
        var args = new byte[0x18];
        BitConverter.TryWriteBytes(args.AsSpan(0x00), a0);
        BitConverter.TryWriteBytes(args.AsSpan(0x08), a1);
        BitConverter.TryWriteBytes(args.AsSpan(0x10), a2);
        if (!m.Write(_cave + CallArgs, args) || !m.TryWrite(_cave + CallFn, _game.Abs(fnOffset)) || !m.TryWrite(_cave + CallResult, 0UL)
            || !m.TryWrite(_cave + CallFlag, 1UL))
            return "Couldn't write the request.";
        for (var i = 0; i < 80; i++)
        {
            await Task.Delay(25);
            if (m.TryRead(_cave + CallFlag, out ulong f) && f == 0) return null;
        }
        m.TryRead(_cave + Frames, out ulong frames1);
        m.TryWrite(_cave + CallFlag, 0UL);
        return frames1 == frames0
            ? "The game isn't running its frames (paused, loading or in a menu?). Nothing changed."
            : "The game didn't answer in time.";
    }

    // Shops, the way the messengers' talk script opens them (Romain's m21_00_00_00.talkesdbnd): talk command 22
    // (OpenRegularShop(begin, end), real handler BN 0x2442526 -> 0x2442E10) and the insight shop's command both call
    // image 0x1C4A520(out, std::function A, std::function B) with lambdas that carry the ShopLineupParam range
    // (begin | end << 32): A vtable image 0x5349570 builds the shop menu, B vtable 0x5349520. A std::function here is
    // 0x28 bytes: +0 vtable, +8 payload, +0x20 pointer to itself. Ranges: messenger 100000-109999, insight 200000-200099.
    // (0.2.243 used the lambdas at BN 0x2442EDB for the messenger shop: those open the cut "Magic" menu.)
    private const ulong OpenMenuJobFn = 0x1C4A520, ShopAVtbl = 0x5349570, ShopBVtbl = 0x5349520;

    /// <summary>Opens a shop with the given ShopLineupParam range, on the game thread.</summary>
    public async Task<string?> OpenShopAsync(int begin, int end)
    {
        if (_cave == 0 && !Install()) return Status;
        var m = _game.Memory!;
        ulong range = (uint)begin | ((ulong)(uint)end << 32);
        ulong outAt = _cave + CallBuffer, aAt = outAt + 0x20, bAt = outAt + 0x50;
        var buf = new byte[0x80];
        void Functor(int at, ulong vtbl, ulong self)
        {
            BitConverter.TryWriteBytes(buf.AsSpan(at), _game.Abs(vtbl));
            BitConverter.TryWriteBytes(buf.AsSpan(at + 8), range);
            BitConverter.TryWriteBytes(buf.AsSpan(at + 0x20), self);
        }
        Functor(0x20, ShopAVtbl, aAt);
        Functor(0x50, ShopBVtbl, bAt);
        if (!m.Write(outAt, buf)) return "Couldn't write the request.";
        return await CallAsync(OpenMenuJobFn, outAt, aAt, bAt);
    }

    // Other talk menus (handlers in the talk command switch BN 0x2440004) open the same way as shops, but their
    // std::functions hold plain function pointers: vtable image 0x53495C0 (A, builds the menu) and 0x533AED0 (B).
    // A function's Scaleform movie names it: 30 "depository" (storage), 31 "LevelUp", 48 "WeaponUpgrade";
    // Romain identified the rest in game: 23 repair, 87 haze extractor, 84/85 the first-visit starting weapon / firearm
    // choice. Image offsets.
    private const ulong FnFunctorVtbl = 0x53495C0, FnFunctorVtblB = 0x533AED0;
    public static readonly (ulong A, ulong B) StorageMenu = (0x1BBA4F0, 0x171F510), LevelUpMenu = (0x1BB7F60, 0x1698550),
        UpgradeMenu = (0x1BB9D00, 0x1732B10), RepairMenu = (0x1BB9780, 0x173C340), HazeExtractorMenu = (0x1BBA090, 0),
        StartingWeaponMenu = (0x1BB89A0, 0), StartingFirearmMenu = (0x1BB8DA0, 0);

    /// <summary>Opens one of the talk menus above, on the game thread.</summary>
    public async Task<string?> OpenTalkMenuAsync((ulong A, ulong B) fns)
    {
        if (_cave == 0 && !Install()) return Status;
        var m = _game.Memory!;
        ulong outAt = _cave + CallBuffer, aAt = outAt + 0x20, bAt = outAt + 0x50;
        var buf = new byte[0x80];
        BitConverter.TryWriteBytes(buf.AsSpan(0x20), _game.Abs(FnFunctorVtbl));
        BitConverter.TryWriteBytes(buf.AsSpan(0x28), _game.Abs(fns.A));
        BitConverter.TryWriteBytes(buf.AsSpan(0x40), aAt);
        if (fns.B != 0)
        {
            BitConverter.TryWriteBytes(buf.AsSpan(0x50), _game.Abs(FnFunctorVtblB));
            BitConverter.TryWriteBytes(buf.AsSpan(0x58), _game.Abs(fns.B));
            BitConverter.TryWriteBytes(buf.AsSpan(0x70), bAt);
        }
        if (!m.Write(outAt, buf)) return "Couldn't write the request.";
        return await CallAsync(OpenMenuJobFn, outAt, aAt, bAt);
    }

    // Blood gems and memory altar: talk commands 74 / 75 use lambdas with an int payload (A vtable image 0x53494D0,
    // B 0x5349480): 0 builds "GemEquip/Weapon" (blood gems, image 0x1BBAA90), 1 "GemEquip/Body" (runes, 0x1BBB050).
    private const ulong GemMenuAVtbl = 0x53494D0, GemMenuBVtbl = 0x5349480;

    /// <summary>Opens the blood gem menu (runes = false) or the memory altar (runes = true), on the game thread.</summary>
    public async Task<string?> OpenGemMenuAsync(bool runes)
    {
        if (_cave == 0 && !Install()) return Status;
        var m = _game.Memory!;
        ulong outAt = _cave + CallBuffer, aAt = outAt + 0x20, bAt = outAt + 0x50;
        var buf = new byte[0x80];
        ulong mode = runes ? 1UL : 0UL;
        BitConverter.TryWriteBytes(buf.AsSpan(0x20), _game.Abs(GemMenuAVtbl));
        BitConverter.TryWriteBytes(buf.AsSpan(0x28), mode);
        BitConverter.TryWriteBytes(buf.AsSpan(0x40), aAt);
        BitConverter.TryWriteBytes(buf.AsSpan(0x50), _game.Abs(GemMenuBVtbl));
        BitConverter.TryWriteBytes(buf.AsSpan(0x58), mode);
        BitConverter.TryWriteBytes(buf.AsSpan(0x70), bAt);
        if (!m.Write(outAt, buf)) return "Couldn't write the request.";
        return await CallAsync(OpenMenuJobFn, outAt, aAt, bAt);
    }

    // Sell shop: talk command 46 (OpenSellShop(-1, -1), handler BN 0x24426E9 -> 0x2442FBE) writes the two arguments to
    // MenuMan ([image 0x5562878]) +0x10E8 / +0x10EC, then calls image 0x1C4B0B0(out 0x18, int), which builds the sell
    // menu and pushes it on the menu stack. The int (from the talking NPC) is only used by its fallback path.
    private const ulong MenuManPtr = 0x5562878, OpenSellShopFn = 0x1C4B0B0;

    /// <summary>Opens the messengers' sell menu, on the game thread.</summary>
    public async Task<string?> OpenSellShopAsync()
    {
        if (_cave == 0 && !Install()) return Status;
        var m = _game.Memory!;
        var menu = m.ResolvePointerChain(_game.Abs(MenuManPtr));
        if (menu == 0) return "The game's menu manager isn't there yet.";
        if (!m.TryWrite(menu + 0x10E8, -1) || !m.TryWrite(menu + 0x10EC, -1)) return "Couldn't write the request.";
        if (!m.Write(_cave + CallBuffer, new byte[0x20])) return "Couldn't write the request.";
        return await CallAsync(OpenSellShopFn, _cave + CallBuffer, 0, 0);
    }

    // The player's durability change (image 0x18FBAB0: PlayerIns, equip slot 0-7, delta), which calls the game's
    // ChangeDurability (0x14D24E0, LanternEngine's "repair weapons" cheat) and updates the weapon's durability state.
    // The game clamps the result to 0..max. Slots: left hand 2*i, right hand 2*i+1, i = active index at [[chr+0x4B8]+0x10]
    // for the right hand (+0xC left), as the game's own code (image 0x18FB890) computes them.
    private const ulong PlayerDurabilityFn = 0x18FBAB0;

    /// <summary>Repairs (<paramref name="repair"/> true) or breaks the weapon in the active right-hand (or left-hand) slot.</summary>
    public async Task<string?> SetRightWeaponDurabilityAsync(bool repair) => await SetWeaponDurabilityAsync(repair, false);

    public async Task<string?> SetWeaponDurabilityAsync(bool repair, bool left)
    {
        var m = _game.Memory;
        if (m is null || !_game.IsAttached) return "Waiting for the game.";
        var chr = m.ResolvePointerChain(_game.Abs(Offsets.WorldChrMan), Offsets.WorldChrMan_PlayerChr);
        if (chr == 0) return "No character loaded.";
        var asm = m.ResolvePointerChain(chr + 0x4B8);
        if (asm == 0 || !m.TryRead(asm + (left ? 0xCUL : 0x10UL), out int index) || index is < 0 or > 2)
            return $"Couldn't read the {(left ? "left" : "right")}-hand weapon slot.";
        var slot = left ? 2 * index : 2 * index + 1;
        var delta = repair ? 99999 : -99999;
        return await CallAsync(PlayerDurabilityFn, chr, (ulong)slot, unchecked((ulong)(long)delta));
    }

    // The level-up menu's "apply" (image 0x1C13D00, the one LanternEngine's rebirth calls): takes {?, ?, level, vitality,
    // endurance, strength, skill, bloodtinge, arcane}, writes them to PlayerGameData (+0x90, +0x40, +0x48, +0x58, +0x60,
    // +0x68, +0x70) and recomputes max HP, stamina and the rest the way a real level up does.
    private const ulong LevelUpApplyFn = 0x1C13D00;

    /// <summary>Sets level and the six stats the way the level-up menu does. Returns an error message, or null.</summary>
    public async Task<string?> ApplyStatsAsync(int level, IReadOnlyList<int> stats)
    {
        if (stats.Count != 6) return "Six stats needed.";
        if (_cave == 0 && !Install()) return Status;
        var data = new byte[0x24];
        BitConverter.TryWriteBytes(data.AsSpan(0x08), level);
        for (var i = 0; i < 6; i++) BitConverter.TryWriteBytes(data.AsSpan(0x0C + i * 4), stats[i]);
        if (!_game.Memory!.Write(_cave + CallBuffer, data)) return "Couldn't write the request.";
        return await CallAsync(LevelUpApplyFn, _cave + CallBuffer, 0, 0);
    }

    // Gaitem lookup (image 0x1A89070, as ChangeDurability uses it): {u32 handle, pad, u64 item*, u32 id = -1} in, item and id out.
    private const ulong GaitemLookupFn = 0x1A89070;

    /// <summary>
    /// Diagnostic: the right-hand weapon's handle, item id and the first bytes of the game's item record, as hex text.
    /// Used to compare a weapon the game upgraded with one the tool gave (gem slots).
    /// </summary>
    public async Task<string> DumpRightWeaponAsync()
    {
        var m = _game.Memory;
        if (m is null || !_game.IsAttached) return "Waiting for the game.";
        var chr = m.ResolvePointerChain(_game.Abs(Offsets.WorldChrMan), Offsets.WorldChrMan_PlayerChr);
        var pgd = m.ResolvePointerChain(_game.Abs(Offsets.GameDataMan), 0x8);
        if (chr == 0 || pgd == 0) return "No character loaded.";
        var asm = m.ResolvePointerChain(chr + 0x4B8);
        if (asm == 0 || !m.TryRead(asm + 0x10, out int index) || index is < 0 or > 2) return "Couldn't read the right-hand weapon slot.";
        var slot = 2 * index + 1;
        var egd = pgd + 0x1D0;
        if (!m.TryRead(egd + 0x94 + (ulong)slot * 4, out uint handle) || !m.TryRead(egd + 0x24 + (ulong)slot * 4, out int equipId)) return "Couldn't read the weapon handle.";
        if (_cave == 0 && !Install()) return Status;
        var req = new byte[0x18];
        BitConverter.TryWriteBytes(req.AsSpan(0), handle);
        BitConverter.TryWriteBytes(req.AsSpan(0x10), -1);
        if (!m.Write(_cave + CallBuffer, req)) return "Couldn't write the request.";
        var error = await CallAsync(GaitemLookupFn, _cave + CallBuffer, 0, 0);
        if (error is not null) return error;
        var res = new byte[0x18];
        m.Read(_cave + CallBuffer, res);
        var item = BitConverter.ToUInt64(res, 8);
        var sb = new System.Text.StringBuilder();
        sb.Append($"slot {slot} handle {handle:X8} equipId {equipId} lookupId {BitConverter.ToInt32(res, 0x10):X8} item {item:X}");
        var egdBytes = new byte[0x40];
        if (m.Read(egd + 0x94, egdBytes)) sb.Append("\nhandles ").Append(Convert.ToHexString(egdBytes));
        if (item != 0)
        {
            var rec = new byte[0x100];
            if (m.Read(item, rec))
                for (var o = 0; o < rec.Length; o += 0x20) sb.Append($"\n+{o:X2} ").Append(Convert.ToHexString(rec, o, 0x20));
        }
        return sb.ToString();
    }

    // Gem slots (Romain's dumps, 0.2.218-0.2.220): weapon item record +0xC item id (base id + level*100), +0x30 + i*0x10 = 5 slot
    // entries {vtable, u32 shape mask, u32 gem handle}: closed = {0x80000000, 0}, open empty = {shape, 0}, filled = {shape, gem}.
    // The weapon's slot shapes are WeaponGenParam (row = base weapon id) bytes +0x2D..+0x2F: 1 radial, 2 triangle, 3 waning
    // (masks 1, 2, 4). Slots open with upgrades: +1, +3, +6 (Romain, Bloodborne wiki).
    private static readonly int[] SlotOpenLevels = [1, 3, 6];
    public string LastSlotLog { get; private set; } = "";

    /// <summary>Opens the gem slots the right-hand weapon should have at its level. Returns a message.</summary>
    public async Task<string> OpenRightWeaponSlotsAsync()
    {
        var m = _game.Memory;
        if (m is null || !_game.IsAttached) return "Waiting for the game.";
        var chr = m.ResolvePointerChain(_game.Abs(Offsets.WorldChrMan), Offsets.WorldChrMan_PlayerChr);
        var pgd = m.ResolvePointerChain(_game.Abs(Offsets.GameDataMan), 0x8);
        if (chr == 0 || pgd == 0) return "No character loaded.";
        var asm = m.ResolvePointerChain(chr + 0x4B8);
        if (asm == 0 || !m.TryRead(asm + 0x10, out int index) || index is < 0 or > 2) return "Couldn't read the right-hand weapon slot.";
        var slot = 2 * index + 1;
        if (!m.TryRead(pgd + 0x1D0 + 0x94 + (ulong)slot * 4, out uint handle)) return "Couldn't read the weapon handle.";
        if (_cave == 0 && !Install()) return Status;
        var req = new byte[0x18];
        BitConverter.TryWriteBytes(req.AsSpan(0), handle);
        BitConverter.TryWriteBytes(req.AsSpan(0x10), -1);
        if (!m.Write(_cave + CallBuffer, req)) return "Couldn't write the request.";
        var error = await CallAsync(GaitemLookupFn, _cave + CallBuffer, 0, 0);
        if (error is not null) return error;
        if (!m.TryRead(_cave + CallBuffer + 8, out ulong item) || item == 0 || !m.TryRead(item + 0xC, out int id)) return "Couldn't find the weapon's record.";
        var level = id % 10000 / 100;
        var baseId = id - level * 100;
        var tables = new ParamTables(m, _game.ImageBase);
        var t = tables.Find("WeaponGenParam");
        var row = t is null ? null : tables.Rows(t.Value)?.FirstOrDefault(r => r.Id == (uint)baseId);
        if (row is null || row.Value.Data == 0) return $"The game has no gem slot data for weapon {baseId}.";
        var shapes = new byte[3];
        if (!m.Read(row.Value.Data + 0x2D, shapes)) return "Couldn't read the weapon's slot shapes.";
        var opened = 0; var open = 0;
        var log = new System.Text.StringBuilder();
        for (var i = 0; i < 3; i++)
        {
            var entry = item + 0x30 + (ulong)i * 0x10;
            var okRead = m.TryRead(entry + 8, out int shape) & m.TryRead(entry + 0xC, out uint gem);
            log.Append($" [{i}: shape {shapes[i]} read {(okRead ? $"{shape:X}/{gem:X8}" : "failed")}");
            if (shapes[i] is 0 or > 4 || level < SlotOpenLevels[i]) { log.Append(" stays closed]"); continue; }
            open++;
            if (!okRead || unchecked((uint)shape) != 0x80000000) { log.Append(" not closed, left]"); continue; }
            var w = m.TryWrite(entry + 8, 1 << (shapes[i] - 1)) & m.TryWrite(entry + 0xC, 0u);
            if (w) opened++;
            log.Append(w ? " opened]" : " write failed]");
        }
        await Task.Delay(1000);
        var after = new System.Text.StringBuilder(" after 1 s:");
        for (var i = 0; i < 3; i++)
            after.Append(m.TryRead(item + 0x38 + (ulong)i * 0x10, out int sh) && m.TryRead(item + 0x3C + (ulong)i * 0x10, out uint g) ? $" {sh:X}/{g:X8}" : " ?");
        LastSlotLog = $"item {item:X} id {id}" + log + after;
        return (open == 0 ? $"This weapon has no gem slots at +{level}." : $"+{level}: {open} gem slot(s) should be open, {opened} opened now.") + "\n" + LastSlotLog;
    }

    // Gaitem table (from the lookup above): GaitemMan = [image+0x553E990], item = [GaitemMan + (handle & 0xFFFF) * 8 + 8],
    // valid when [item+8] == handle. Weapon records use vtable image 0x5336330.
    private const ulong WeaponItemVtable = 0x5336330;

    /// <summary>
    /// Opens the gem slots every weapon the player owns should have at its upgrade level (weapons the tool gave come with
    /// all slots closed). Data only. Returns how many slots it opened, or -1 when the tables can't be read.
    /// </summary>
    public int OpenAllWeaponSlots()
    {
        var m = _game.Memory;
        if (m is null || !_game.IsAttached) return -1;
        var man = m.ResolvePointerChain(_game.Abs(GemManPtr));
        if (man == 0) return -1;
        var tables = new ParamTables(m, _game.ImageBase);
        var t = tables.Find("WeaponGenParam");
        var rows = t is null ? null : tables.Rows(t.Value)?.ToDictionary(r => r.Id, r => r.Data);
        if (rows is null) return -1;
        // Read the pointer table in chunks and stop at the first unreadable one (its real size isn't known).
        var ptrs = new byte[0x10000 * 8];
        var chunk = 0x1000 * 8;
        for (var c = 0; c < ptrs.Length; c += chunk)
            if (!m.Read(man + 8 + (ulong)c, ptrs.AsSpan(c, chunk))) { if (c == 0) return -1; break; }
        var vtable = _game.Abs(WeaponItemVtable);
        var opened = 0;
        var rec = new byte[0x70];
        for (var k = 0; k < 0x10000; k++)
        {
            var item = BitConverter.ToUInt64(ptrs, k * 8);
            if (item == 0 || !m.Read(item, rec) || BitConverter.ToUInt64(rec, 0) != vtable) continue;
            var handle = BitConverter.ToUInt32(rec, 8);
            if ((handle & 0xFFFF) != k) continue;
            var id = BitConverter.ToInt32(rec, 0xC);
            if (id <= 0) continue;
            var level = id % 10000 / 100;
            if (level < 1 || !rows.TryGetValue((uint)(id - level * 100), out var row) || row == 0) continue;
            var shapes = new byte[3];
            if (!m.Read(row + 0x2D, shapes)) continue;
            for (var i = 0; i < 3; i++)
            {
                if (shapes[i] is 0 or > 4 || level < SlotOpenLevels[i]) continue;
                var o = 0x38 + i * 0x10;
                if (BitConverter.ToUInt32(rec, o) != 0x80000000 || BitConverter.ToUInt32(rec, o + 4) != 0) continue;
                if (m.TryWrite(item + (ulong)o, 1 << (shapes[i] - 1))) opened++;
            }
        }
        return opened;
    }
}
