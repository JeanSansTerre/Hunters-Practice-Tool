using System.IO;
using System.Text;

namespace HuntersPracticeTool.Game;

/// <summary>
/// Tweaks the player's action script (dvdroot_ps4/action/script/c0000.hks, in its readable text form, as mods ship it)
/// by adding a small block at the top that filters the evasion requests the script asks for:
/// Arm_Backstep (16), Arm_Rolling (17, also jump while sprinting), Arm_DushRolling (18).
/// The game reads the script when it starts, so changes apply after a restart.
/// </summary>
public static class ActionScript
{
    private const string Begin = "-- >>> Hunter's Practice Tool: move tweaks (made by the tool; turn them off in the tool to remove) >>>";
    private const string End = "-- <<< Hunter's Practice Tool <<<";
    private const string BackupSuffix = ".hpt-original";

    public enum Kind { Missing, Text, Compiled }

    // The game's own compiled 1.09 script, and LanternEngine's verified L3 jump patch for it
    // (engine/start/assets.cpp PrepareJumpKey, GPL-3.0): L3 jumps, sprinting or not; B always dodges.
    private const string CompiledSha = "335a1af801d4f2108fc77d347593a2ca65a43f5dd6e23348f47d953606d34c59";
    private const string CompiledL3Sha = "026275a6d3fef4830ee765698abb1658a747a0f5c9a0246ffe9ec8b28cef9bdf";
    private const int L3Site = 0x1e450, L3SprintSite = 0x1e48c;
    private static readonly byte[] L3Old = [0xb6, 0x00, 0x4d, 0x02, 0x98, 0x00, 0x4e, 0x14];
    private static readonly byte[] L3New = [0x32, 0x00, 0x1a, 0x02, 0x50, 0x05, 0x26, 0x02];
    private static readonly byte[] L3SprintOld = [0x39, 0x00, 0x0b, 0x00];
    private static readonly byte[] L3SprintNew = [0x38, 0xff, 0xff, 0x00];

    /// <summary>c0000.hks inside a game folder (the CUSA03173 folder, or its dvdroot_ps4).</summary>
    public static string? FindInGameFolder(string? folder)
    {
        if (string.IsNullOrEmpty(folder)) return null;
        foreach (var p in new[]
                 {
                     Path.Combine(folder, "dvdroot_ps4", "action", "script", "c0000.hks"),
                     Path.Combine(folder, "action", "script", "c0000.hks"),
                     Path.Combine(folder, "c0000.hks"),
                 })
            if (File.Exists(p)) return p;
        return null;
    }

    private static string Sha(byte[] b) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(b)).ToLowerInvariant();

    /// <summary>For the game's compiled script: is LanternEngine's L3 jump patch in? Null if the file is neither.</summary>
    public static bool? CompiledHasL3(string path)
    {
        var sha = Sha(File.ReadAllBytes(path));
        return sha == CompiledL3Sha ? true : sha == CompiledSha ? false : null;
    }

    /// <summary>Turns L3 jump on or off in the game's compiled script. Returns null when done, else why not.</summary>
    public static string? SetCompiledL3(string path, bool on)
    {
        var bytes = File.ReadAllBytes(path);
        var sha = Sha(bytes);
        if (sha == (on ? CompiledL3Sha : CompiledSha)) return null;
        if (sha != (on ? CompiledSha : CompiledL3Sha))
            return "this c0000.hks is neither the game's 1.09 script nor its L3 jump version, so the tool leaves it alone.";
        var backup = path + BackupSuffix;
        if (on && !File.Exists(backup)) File.WriteAllBytes(backup, bytes);
        (on ? L3New : L3Old).CopyTo(bytes, L3Site);
        (on ? L3SprintNew : L3SprintOld).CopyTo(bytes, L3SprintSite);
        if (Sha(bytes) != (on ? CompiledL3Sha : CompiledSha)) return "the patched script didn't come out as expected; nothing was written.";
        var tmp = path + ".hpt-tmp";
        File.WriteAllBytes(tmp, bytes);
        File.Move(tmp, path, overwrite: true);
        return null;
    }

    public static Kind Inspect(string? path)
    {
        if (string.IsNullOrEmpty(path) || !File.Exists(path)) return Kind.Missing;
        var text = File.ReadAllText(path, Encoding.UTF8);
        return text.Contains("hkbFireEvent") && text.Contains("function ") ? Kind.Text : Kind.Compiled;
    }

    /// <summary>True when the script already jumps on L3 (the "L3 jump" mod).</summary>
    public static bool HasL3Jump(string text) =>
        text.Contains("Arm_L3) == TRUE and (env(\"特殊効果IDを取得\", 390)");

    public static (bool NoEvade, bool L3Jump) ReadState(string path)
    {
        var text = File.ReadAllText(path, Encoding.UTF8);
        if (!text.Contains(Begin)) return (false, false);
        return (text.Contains("local HPT_NO_EVADE = true"), text.Contains("local HPT_L3_JUMP = true"));
    }

    /// <summary>Writes the script with the chosen tweaks (or none). Returns null when done, else why not.</summary>
    public static string? Apply(string path, bool noEvade, bool l3Jump)
    {
        if (Inspect(path) != Kind.Text)
            return "this c0000.hks is the game's compiled script, which the tool can't change. It works with the readable version that mods (like the L3 jump mod) use.";

        var bytes = File.ReadAllBytes(path);
        var bom = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
        var text = new UTF8Encoding(false).GetString(bytes, bom ? 3 : 0, bytes.Length - (bom ? 3 : 0));
        var nl = text.Contains("\r\n") ? "\r\n" : "\n";

        var backup = path + BackupSuffix;
        if (!File.Exists(backup) && !text.Contains(Begin)) File.Copy(path, backup);

        // Take out an older block first.
        var b = text.IndexOf(Begin, StringComparison.Ordinal);
        if (b >= 0)
        {
            var e = text.IndexOf(End, b, StringComparison.Ordinal);
            if (e < 0) return "the tool's block in c0000.hks is damaged; restore the file from " + Path.GetFileName(backup);
            e += End.Length;
            while (e < text.Length && (text[e] == '\r' || text[e] == '\n')) e++;
            text = text.Remove(b, e - b);
        }

        if (noEvade || l3Jump)
        {
            var l3InScript = HasL3Jump(text);
            var block = string.Join(nl,
                Begin,
                "local hpt_env = env",
                $"local HPT_NO_EVADE = {(noEvade ? "true" : "false")}",
                $"local HPT_L3_JUMP = {(l3Jump ? "true" : "false")}",
                $"local HPT_L3_IN_SCRIPT = {(l3InScript ? "true" : "false")}",
                "function env(name, a, ...)",
                "    if a == nil then",
                "        return hpt_env(name)",
                "    end",
                "    if name == \"アクションリクエスト\" and (a == 16 or a == 17 or a == 18) then",
                "        local sprinting = hpt_env(\"特殊効果IDを取得\", 390) == 1 or hpt_env(\"特殊効果IDを取得\", 391) == 1",
                "        if a == 17 and sprinting and not HPT_L3_IN_SCRIPT then",
                "            if HPT_L3_JUMP then",
                "                return hpt_env(name, 13)",
                "            end",
                "            return hpt_env(name, a)",
                "        end",
                "        if HPT_NO_EVADE then",
                "            return 0",
                "        end",
                "    end",
                "    return hpt_env(name, a, ...)",
                "end",
                End) + nl;
            text = block + text;
        }

        var outBytes = new UTF8Encoding(false).GetBytes(text);
        var tmp = path + ".hpt-tmp";
        using (var f = File.Create(tmp))
        {
            if (bom) f.Write([0xEF, 0xBB, 0xBF]);
            f.Write(outBytes);
        }
        File.Move(tmp, path, overwrite: true);
        return null;
    }
}
