using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace LmuCareer.Core.Content;

/// <summary>One part of a session as LMU stored it: sky (0–4 dry, 5–10 rain), temperature in °C, rain chance in percent.</summary>
public sealed record LmuWeatherSlot(int Sky, int Temperature, int RainChance);

/// <summary>The weather LMU had for each session (Practice, Qualifying, Race), and where it was read.</summary>
public sealed record LmuWeather(IReadOnlyDictionary<string, IReadOnlyList<LmuWeatherSlot>> Sessions, string Source);

/// <summary>
/// 1.5.1: reads the weather random weather checks from LMU's files. Read only, always. Results
/// files carry no weather: a weekend's save holds the exact weather it ran with, and each track's
/// .wet file holds the weather last set for it in LMU's editor.
/// </summary>
public static partial class WeatherProof
{
    /// <summary>Settings.JSON "Race Conditions" › "Weather": 0 sun, 1 clouds, 2 rain, 3 default, 4 scripted (the player's own, slot by slot).</summary>
    public const int Scripted = 4;

    /// <summary>Parses a .wet file, or a save's weather block: <c>{"Practice":{"Road":{...},"Weather":[5 slots]},...}</c>.</summary>
    public static LmuWeather? Parse(string json, string source)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var sessions = new Dictionary<string, IReadOnlyList<LmuWeatherSlot>>(StringComparer.OrdinalIgnoreCase);
            foreach (var session in doc.RootElement.EnumerateObject())
            {
                if (session.Value.ValueKind != JsonValueKind.Object
                    || !session.Value.TryGetProperty("Weather", out var slots) || slots.ValueKind != JsonValueKind.Array) continue;
                sessions[session.Name] = slots.EnumerateArray()
                    .Select(s => new LmuWeatherSlot(Int(s, "Sky"), Int(s, "Temperature"), Int(s, "RainChance")))
                    .ToList();
            }
            return sessions.Count == 0 ? null : new LmuWeather(sessions, source);
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>The weather a weekend save ran with; null when the save has none.</summary>
    public static LmuWeather? Save(string saveFile) =>
        AiProof.SaveText(saveFile) is { } text ? FromSaveText(text) : null;

    public static LmuWeather? FromSaveText(string text)
    {
        var match = SaveBlock().Match(text);
        if (!match.Success) return null;
        var bytes = Encoding.UTF8.GetBytes(text[(match.Index + match.Length - 1)..]);
        try
        {
            var reader = new Utf8JsonReader(bytes);
            if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject) return null;
            reader.Skip();
            return Parse(Encoding.UTF8.GetString(bytes, 0, (int)reader.BytesConsumed), "save");
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>The newest weekend save written since <paramref name="since"/> that holds weather; null when there's none.</summary>
    public static LmuWeather? NewestSave(IEnumerable<string> folders, DateTimeOffset since) =>
        folders.Where(Directory.Exists)
            .SelectMany(f => Directory.EnumerateFiles(f, "*.json"))
            .Select(f => new FileInfo(f))
            .Where(f => f.LastWriteTimeUtc >= since.UtcDateTime)
            .OrderByDescending(f => f.LastWriteTimeUtc)
            .Select(f => Save(f.FullName))
            .FirstOrDefault(s => s is not null);

    /// <summary>
    /// The weather LMU's editor last saved for a track layout. LMU names each file after the
    /// layout's scene (Daytonarc\DAYTONARCs.wet, Spa\SPAELMSs.wet), which the encrypted track files
    /// hide, so it's found by name: the track's, then the WEC or ELMS season's. Null when there's none.
    /// </summary>
    public static LmuWeather? WetFile(string weatherFolder, string trackFolder, string layoutFile)
    {
        if (FindWetFile(weatherFolder, trackFolder, layoutFile) is not { } path) return null;
        try
        {
            return Parse(File.ReadAllText(path), "file");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public static string? FindWetFile(string weatherFolder, string trackFolder, string layoutFile)
    {
        if (!Directory.Exists(weatherFolder)) return null;
        var keys = TrackKeys(trackFolder);
        var elms = layoutFile.Contains("ELMS", StringComparison.OrdinalIgnoreCase);
        // The layout's own word ("National", "WEC"), beyond the track's name: a tie-breaker between files.
        var word = Letters(layoutFile.StartsWith("layout", StringComparison.OrdinalIgnoreCase) ? layoutFile[6..] : layoutFile);
        foreach (var key in keys) word = word.Replace(key, "");

        return Directory.EnumerateFiles(weatherFolder, "*.wet", SearchOption.AllDirectories)
            .Select(f => new FileInfo(f))
            .Select(f => (File: f, Name: Letters(f.Directory?.Name + Path.GetFileNameWithoutExtension(f.Name))))
            .Where(f => keys.Any(f.Name.Contains) && !f.Name.Contains("showroom")
                && f.Name.Contains("elms") == elms)
            .OrderByDescending(f => word.Length > 2 && f.Name.Contains(word))
            .ThenByDescending(f => f.File.LastWriteTimeUtc)
            .Select(f => f.File.FullName)
            .FirstOrDefault();
    }

    /// <summary>LMU's weather setting at its last exit (Settings.JSON); null when it can't be read.</summary>
    public static int? WeatherSetting(string settingsFile) => Setting(settingsFile, "Race Conditions", "Weather") is { ValueKind: JsonValueKind.Number } v ? v.GetInt32() : null;

    /// <summary>True when LMU shows temperatures in °F (Settings.JSON "Measurement Units" 1); null when it can't be read.</summary>
    public static bool? Fahrenheit(string settingsFile) => Setting(settingsFile, null, "Measurement Units") is { ValueKind: JsonValueKind.Number } v ? v.GetInt32() == 1 : null;

    private static JsonElement? Setting(string settingsFile, string? section, string name)
    {
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(settingsFile));
            foreach (var group in doc.RootElement.EnumerateObject())
            {
                if (section is not null && group.Name != section) continue;
                if (group.Value.ValueKind == JsonValueKind.Object && group.Value.TryGetProperty(name, out var value)) return value.Clone();
            }
            return null;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Names a track's weather files can go by: its folder's ("BahrainWEC_2023" → bahrain), and LMU's longer ones.</summary>
    private static IReadOnlyList<string> TrackKeys(string trackFolder)
    {
        var name = Letters(trackFolder.Split('_')[0]);
        if (name.EndsWith("wec") && name.Length > 3) name = name[..^3];
        return name switch
        {
            "cota" => ["cota", "circuitoftheamericas", "americas"],
            "lemans" => ["lemans", "sarthe"],
            _ => [name],
        };
    }

    private static string Letters(string text) => new(text.Where(char.IsLetter).Select(char.ToLowerInvariant).ToArray());

    private static int Int(JsonElement slot, string name) =>
        slot.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? (int)Math.Round(v.GetDouble()) : 0;

    [GeneratedRegex("\"Weather\"\\s*:\\s*\\{(?=\\s*\"Practice\")")]
    private static partial Regex SaveBlock();
}
