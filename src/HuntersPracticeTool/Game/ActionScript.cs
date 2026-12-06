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
