using System.Text.Json;

namespace LmuCareer.Core.Drivers;

/// <summary>Driver save files: one JSON file per driver under <c>drivers\</c>, next to <c>careers\</c>.</summary>
public sealed class DriverStore
{
    private const string Extension = ".driver.json";

    private readonly string _dir;

    public DriverStore(string root)
    {
        _dir = Path.Combine(root, "drivers");
    }

    public IReadOnlyList<Driver> List() => !Directory.Exists(_dir) ? [] :
        Directory.EnumerateFiles(_dir, "*" + Extension).Select(TryRead).OfType<Driver>().OrderBy(d => d.Name).ToList();

    /// <summary>Null when neither the file nor any backup can be read; the careers can rebuild it.</summary>
    public Driver? Load(Guid id) => SaveFile.ReadWithBackups(PathFor(id), TryRead).Value;

    public void Save(Driver driver)
    {
        Directory.CreateDirectory(_dir);
        driver.SchemaVersion = Driver.CurrentSchemaVersion;
        driver.Record.Sort((a, b) => (a.Year, a.Season, a.Round).CompareTo((b.Year, b.Season, b.Round)));
        SaveFile.WriteWithBackups(PathFor(driver.Id), JsonSerializer.Serialize(driver, SaveFile.Json));
    }

    public void Delete(Guid id)
    {
        var path = PathFor(id);
        foreach (var file in SaveFile.BackupPaths(path).Prepend(path).Where(File.Exists))
            File.Delete(file);
    }

    private string PathFor(Guid id) => Path.Combine(_dir, id.ToString("N") + Extension);

    private static Driver? TryRead(string path)
    {
        try
        {
            return File.Exists(path) ? JsonSerializer.Deserialize<Driver>(File.ReadAllText(path), SaveFile.Json) : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
