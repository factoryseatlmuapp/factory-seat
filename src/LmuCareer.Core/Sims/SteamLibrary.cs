using System.Text.RegularExpressions;

namespace LmuCareer.Core.Sims;

/// <summary>Finds a game Steam installed, in whichever of the player's Steam libraries holds it.</summary>
public static partial class SteamLibrary
{
    /// <summary>
    /// Each library listed in libraryfolders.vdf that has the app's manifest holds the game under
    /// steamapps\common, in the folder the manifest names (or <paramref name="defaultDir"/> if it
    /// names none). The folder must also pass <paramref name="looksLikeInstall"/>.
    /// </summary>
    public static string? Find(string steamRoot, string appId, string defaultDir, Func<string, bool> looksLikeInstall)
    {
        var libraryFile = Path.Combine(steamRoot, "steamapps", "libraryfolders.vdf");
        var libraries = File.Exists(libraryFile)
            ? File.ReadLines(libraryFile).Select(line => VdfPath().Match(line)).Where(m => m.Success)
                .Select(m => m.Groups["path"].Value.Replace(@"\\", @"\"))
                .Prepend(steamRoot)
                .Distinct(StringComparer.OrdinalIgnoreCase)
            : [steamRoot];

        foreach (var library in libraries)
        {
            var manifest = Path.Combine(library, "steamapps", $"appmanifest_{appId}.acf");
            if (!File.Exists(manifest)) continue;

            var installDir = File.ReadLines(manifest).Select(l => VdfInstallDir().Match(l)).FirstOrDefault(m => m.Success)?.Groups["dir"].Value
                ?? defaultDir;
            var root = Path.Combine(library, "steamapps", "common", installDir);
            if (looksLikeInstall(root)) return root;
        }
        return null;
    }

    [GeneratedRegex(@"^\s*""path""\s+""(?<path>[^""]+)""")]
    private static partial Regex VdfPath();

    [GeneratedRegex(@"^\s*""installdir""\s+""(?<dir>[^""]+)""")]
    private static partial Regex VdfInstallDir();
}
