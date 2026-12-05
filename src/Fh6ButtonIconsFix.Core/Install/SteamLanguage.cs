using System.Text.RegularExpressions;

namespace Fh6ButtonIconsFix.Core.Install;

/// <summary>Reads the language Steam has set for a game installed in a Steam library.</summary>
public static partial class SteamLanguage
{
    /// <summary>
    /// The Steam language name (such as <c>english</c> or <c>brazilian</c>) of the game in
    /// <paramref name="gameFolder"/>, or null when the folder is not in a Steam library or nothing can be read.
    /// </summary>
    public static string? Read(string gameFolder)
    {
        try
        {
            var folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(gameFolder));
            var common = Path.GetDirectoryName(folder);
            var steamApps = common is null ? null : Path.GetDirectoryName(common);
            if (steamApps is null || !Directory.Exists(steamApps))
                return null;

            var installDir = Path.GetFileName(folder);
            foreach (var manifest in Directory.EnumerateFiles(steamApps, "appmanifest_*.acf"))
            {
                var text = File.ReadAllText(manifest);
                var dir = InstallDir().Match(text);
                if (!dir.Success || !string.Equals(dir.Groups[1].Value, installDir, StringComparison.OrdinalIgnoreCase))
                    continue;
                var language = Language().Match(text);
                return language.Success ? language.Groups[1].Value : null;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            // Not knowing the language only changes which languages are patched first.
        }

        return null;
    }

    [GeneratedRegex("\"installdir\"\\s+\"([^\"]*)\"")]
    private static partial Regex InstallDir();

    [GeneratedRegex("\"language\"\\s+\"([^\"]*)\"")]
    private static partial Regex Language();
}
