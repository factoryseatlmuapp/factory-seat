using System.Text.Json;
using System.Text.Json.Serialization;

namespace LmuCareer.Core;

/// <summary>How every save file is written: JSON, swapped in whole, with its last few versions kept.</summary>
internal static class SaveFile
{
    public const int BackupsKept = 3;

    public static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() },
    };

    public static IEnumerable<string> BackupPaths(string path) =>
        Enumerable.Range(1, BackupsKept).Select(i => $"{path}.bak{i}");

    /// <summary>
    /// Writes to a temporary file first and swaps it in, so a crash mid-write leaves the previous
    /// save intact. The previous save becomes .bak1, .bak1 becomes .bak2, and so on.
    /// </summary>
    public static void WriteWithBackups(string path, string contents)
    {
        var temp = path + ".tmp";
        File.WriteAllText(temp, contents);

        if (!File.Exists(path))
        {
            File.Move(temp, path);
            return;
        }

        var backups = BackupPaths(path).ToList();
        for (var i = backups.Count - 1; i > 0; i--)
        {
            if (File.Exists(backups[i - 1])) File.Move(backups[i - 1], backups[i], overwrite: true);
        }
        File.Replace(temp, path, backups[0]);
    }

    /// <summary>The file, or its newest readable backup; Recovered says which.</summary>
    public static (T? Value, bool Recovered) ReadWithBackups<T>(string path, Func<string, T?> read) where T : class
    {
        if (read(path) is { } value) return (value, false);
        foreach (var backup in BackupPaths(path))
        {
            if (read(backup) is { } recovered) return (recovered, true);
        }
        return (null, false);
    }
}
