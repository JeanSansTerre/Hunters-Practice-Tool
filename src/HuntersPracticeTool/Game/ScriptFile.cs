using System.IO;

namespace HuntersPracticeTool.Game;

/// <summary>
/// Puts the game's own c0000.hks back where an earlier build (0.1.38 to 0.1.40) changed the file.
/// Moves are now changed live in memory, so the file should stay the game's own.
/// </summary>
public static class ScriptFile
{
    private const string OriginalSha = "335a1af801d4f2108fc77d347593a2ca65a43f5dd6e23348f47d953606d34c59";
    private const string L3Sha = "026275a6d3fef4830ee765698abb1658a747a0f5c9a0246ffe9ec8b28cef9bdf";
    private const string BackupSuffix = ".hpt-original";

    // LanternEngine's L3 jump patch (engine/start/assets.cpp PrepareJumpKey), undone.
    private static readonly (int At, byte[] Original)[] L3Patch =
    [
        (0x1e450, [0xb6, 0x00, 0x4d, 0x02, 0x98, 0x00, 0x4e, 0x14]),
        (0x1e48c, [0x39, 0x00, 0x0b, 0x00]),
    ];

    private static string Sha(byte[] b) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(b)).ToLowerInvariant();

    public static string? Find(string? folder)
    {
        if (string.IsNullOrEmpty(folder)) return null;
        foreach (var p in new[]
                 {
                     Path.Combine(folder, "dvdroot_ps4", "action", "script", "c0000.hks"),
                     Path.Combine(folder, "action", "script", "c0000.hks"),
                 })
            if (File.Exists(p)) return p;
        return null;
    }

    /// <summary>Checks the file and restores the game's own if the tool changed it. Returns what it found or did.</summary>
    public static string Check(string? folder)
    {
        var path = Find(folder);
        if (path is null) return "c0000.hks: game folder not set, nothing to check.";
        var bytes = File.ReadAllBytes(path);
        var sha = Sha(bytes);
        if (sha == OriginalSha) return "c0000.hks is the game's original.";

        byte[]? original = null;
        if (sha == L3Sha)
        {
            original = (byte[])bytes.Clone();
            foreach (var (at, orig) in L3Patch) orig.CopyTo(original, at);
            if (Sha(original) != OriginalSha) original = null;
        }
        var backup = path + BackupSuffix;
        if (original is null && File.Exists(backup))
        {
            var b = File.ReadAllBytes(backup);
            if (Sha(b) == OriginalSha) original = b;
        }
        if (original is null)
            return "c0000.hks is not the game's original and the tool can't rebuild it (a mod?). Left as it is.";
        try
        {
            var tmp = path + ".hpt-tmp";
            File.WriteAllBytes(tmp, original);
            File.Move(tmp, path, overwrite: true);
            return "c0000.hks was the tool's L3 jump version: the game's original is back (applies at the next game start).";
        }
        catch (Exception ex) { return "c0000.hks: couldn't put the original back (" + ex.Message + "). Close the game and start the tool again."; }
    }
}
