using System.Text.Json;
using LmuCareer.Core.Sims;

namespace LmuCareer.Core.Results;

/// <summary>
/// Reads the session reports RaceRoom writes to UserData\Player1\SessionReports, one JSON file per
/// finished session. Quitting a session writes nothing, so every report is a session that ran to its end.
/// </summary>
public static class RaceRoomReports
{
    public static SessionResult Load(string path, R3eData names)
    {
        var race = Parse(File.ReadAllText(path), names, path);
        return race.Kind == SessionKind.Race && FindQualifying(path, race, names) is { } qualifying ? WithGrid(race, qualifying) : race;
    }

    public static SessionResult Parse(string json, R3eData names, string sourceFile = "")
    {
        JsonDocument doc;
        try { doc = JsonDocument.Parse(json); }
        catch (JsonException e) { throw new InvalidDataException($"'{sourceFile}' isn't a RaceRoom session report.", e); }

        using (doc)
        {
            var r = doc.RootElement;
            if (r.ValueKind != JsonValueKind.Object || !r.TryGetProperty("drivers", out var drivers) || drivers.ValueKind != JsonValueKind.Array
                || !r.TryGetProperty("track", out var track))
                throw new InvalidDataException($"'{sourceFile}' isn't a RaceRoom session report.");
            var conditions = r.TryGetProperty("conditions", out var c) ? c : default;

            var parsed = drivers.EnumerateArray().Select(d => ParseEntry(d, names)).ToList();
            var entries = ResultsParser.WithClassPositions(WithLapPositions(parsed.Select(p => p.Entry).ToList()));
            // Anyone else with a RaceRoom account in the session makes it an online one.
            var online = parsed.Any(p => !p.Entry.IsPlayer && p.UserId != 0);
            var lapBased = Str(conditions, "sessionLengthFormat") == "lap_based";
            var trackName = Str(track, "trackName");
            var layoutName = Str(track, "layoutName");

            return new SessionResult(
                SourceFile: sourceFile,
                Setting: online ? "Multiplayer" : "Race Weekend",
                Kind: KindOf(Str(r, "sessionType")),
                StartTime: DateTimeOffset.FromUnixTimeSeconds(Long(r, "createdAt") ?? 0),
                TrackVenue: trackName,
                TrackCourse: layoutName.Length > 0 ? $"{trackName} - {layoutName}" : trackName,
                TrackLengthMeters: (Long(track, "lapLengthCm") ?? 0) / 100.0,
                GameVersion: Str(r, "gameVersion"),
                RaceMinutes: lapBased ? 0 : (int)(Long(conditions, "sessionMinutes") ?? 0),
                FuelMultiplier: Rate(Str(conditions, "fuelUse")),
                TireMultiplier: Rate(Str(conditions, "tireWear")),
                MostLapsCompleted: entries.Select(e => e.Laps).DefaultIfEmpty(0).Max(),
                Entries: entries,
                Events: [])
            {
                TrackFolder = (Long(track, "trackId") ?? 0).ToString(),
                LayoutFile = (Long(track, "layoutId") ?? 0).ToString(),
                RaceLaps = lapBased ? (int?)Long(conditions, "sessionLaps") : null,
                DamageMultiplier = conditions.ValueKind == JsonValueKind.Object && conditions.TryGetProperty("mechanicalDamage", out var dmg)
                    ? (dmg.ValueKind == JsonValueKind.True ? 100 : 0) : null,
            };
        }
    }

    private sealed record Parsed(EntryResult Entry, long UserId);

    private static Parsed ParseEntry(JsonElement d, R3eData names)
    {
        var isPlayer = d.TryGetProperty("isPlayer", out var p) && p.ValueKind == JsonValueKind.True;
        var laps = d.TryGetProperty("laps", out var l) && l.ValueKind == JsonValueKind.Array ? l.EnumerateArray().ToList() : [];

        // Lap start times are -1 in some reports; then each lap starts where the last one ended.
        var records = new List<LapRecord>();
        var clock = 0.0;
        foreach (var lap in laps)
        {
            var time = Ms(lap, "lapTimeMs");
            var start = Ms(lap, "lapStartEtMs") ?? clock;
            records.Add(new LapRecord((int)(Long(lap, "lapNumber") ?? records.Count + 1), 0, time, start)
            {
                Sector1 = Ms(lap, "sector1Ms"),
                Sector2 = Ms(lap, "sector2Ms"),
                Sector3 = Ms(lap, "sector3Ms"),
            });
            clock = start + (time ?? 0);
        }
        var completed = records.Count(x => x.LapTimeSeconds is not null);

        var liveryId = (int)(Long(d, "liveryId") ?? 0);
        var livery = names.Liveries.GetValueOrDefault(liveryId);
        var carId = (int)(Long(d, "carId") ?? 0);
        var carName = names.CarName(carId);
        var team = names.TeamName((int)(Long(d, "teamId") ?? 0));
        var start0 = (int)(Long(d, "startPosition") ?? 0);

        var entry = new EntryResult(
            Name: Str(d, "name"),
            TeamName: team.Length > 0 ? team : livery?.TeamName ?? "",
            CarNumber: (livery?.Name ?? "").TrimStart('#'),
            VehicleName: carName,
            CarType: carName,
            CarClass: names.ClassName((int)(Long(d, "classId") ?? 0)),
            IsPlayer: isPlayer,
            // 0 when the race had no qualifying, or always in some reports: the grid then comes from qualifying.
            GridPosition: Math.Max(0, start0),
            ClassGridPosition: 0,
            Position: (int)(Long(d, "positionOverall") ?? 0),
            ClassPosition: (int)(Long(d, "positionClass") ?? 0),
            Laps: completed,
            // -1 when every lap was invalid, which happens in RaceRoom with no cut warning at all.
            BestLapSeconds: Ms(d, "bestLapTimeMs"),
            FinishTimeSeconds: Ms(d, "totalTimeMs"),
            Pitstops: (int)Math.Max(0, Long(d, "numPitStops") ?? 0),
            Status: StatusOf(Str(d, "finishStatus")),
            Control: completed > 0 ? [new ControlSegment(1, records.Max(x => x.Number), isPlayer ? Controller.Player : Controller.AI)] : [],
            LapRecords: records);
        return new Parsed(entry, Long(d, "userId") ?? 0);
    }

    /// <summary>Each lap's overall position, from when every car crossed the line to end it.</summary>
    private static List<EntryResult> WithLapPositions(List<EntryResult> entries)
    {
        var ends = entries.Select(e => e.LapRecords.Where(x => x.EndSeconds is not null).ToDictionary(x => x.Number, x => x.EndSeconds!.Value)).ToList();
        return entries.Select((entry, i) => entry with
        {
            LapRecords = entry.LapRecords.Select(lap => ends[i].TryGetValue(lap.Number, out var mine)
                ? lap with { Position = 1 + ends.Where((_, j) => j != i).Count(o => o.TryGetValue(lap.Number, out var theirs) && theirs < mine) }
                : lap).ToList(),
        }).ToList();
    }

    /// <summary>
    /// The race's grid from its qualifying: RaceRoom writes no start positions into the race, and
    /// nothing links the two reports, so it's the latest qualifying at the same layout, before the
    /// race, with the same drivers.
    /// </summary>
    private static SessionResult? FindQualifying(string racePath, SessionResult race, R3eData names)
    {
        var folder = Path.GetDirectoryName(racePath);
        if (folder is null || !Directory.Exists(folder)) return null;
        var raceWritten = File.GetLastWriteTimeUtc(racePath);
        var drivers = race.Entries.Select(Seat).Order().ToList();

        return Directory.EnumerateFiles(folder, "*.json")
            .Where(f => !f.Equals(racePath, StringComparison.OrdinalIgnoreCase))
            .Select(f => (Path: f, Written: File.GetLastWriteTimeUtc(f)))
            .Where(f => f.Written <= raceWritten && raceWritten - f.Written < TimeSpan.FromHours(6))
            .OrderByDescending(f => f.Written)
            .Select(f => TryParse(f.Path, names))
            .FirstOrDefault(q => q is { Kind: SessionKind.Qualifying }
                && q.TrackFolder == race.TrackFolder && q.LayoutFile == race.LayoutFile
                && q.Entries.Select(Seat).Order().SequenceEqual(drivers));
    }

    private static SessionResult? TryParse(string path, R3eData names)
    {
        try { return Parse(File.ReadAllText(path), names, path); }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException) { return null; }
    }

    public static SessionResult WithGrid(SessionResult race, SessionResult qualifying)
    {
        var grid = qualifying.Entries.GroupBy(Seat).Where(g => g.Count() == 1).ToDictionary(g => g.Key, g => (g.First().Position, g.First().ClassPosition));
        return race with
        {
            Entries = [.. race.Entries.Select(e => grid.TryGetValue(Seat(e), out var g) ? e with { GridPosition = g.Position, ClassGridPosition = g.ClassPosition } : e)],
        };
    }

    // RaceRoom's AI names repeat across liveries (two "J. Andlauer"s in one grid), so a seat is the name in its car.
    private static string Seat(EntryResult e) => $"{e.Name}|{e.CarType}|{e.CarNumber}|{e.TeamName}";

    private static SessionKind KindOf(string type) => type.ToLowerInvariant() switch
    {
        var t when t.StartsWith("practice") => SessionKind.Practice,
        var t when t.StartsWith("qualify") => SessionKind.Qualifying,
        var t when t.StartsWith("warmup") => SessionKind.Warmup,
        var t when t.StartsWith("race") => SessionKind.Race,
        _ => SessionKind.Unknown,
    };

    private static FinishStatus StatusOf(string status) => status.ToUpperInvariant() switch
    {
        "FINISHED" => FinishStatus.Finished,
        "DNF" => FinishStatus.Dnf,
        "DQ" or "DSQ" or "DISQUALIFIED" => FinishStatus.Dq,
        "" or "NONE" => FinishStatus.None,
        _ => FinishStatus.Unknown,
    };

    // RaceRoom's tyre wear and fuel use settings are words, not multipliers.
    private static double Rate(string setting) => setting.ToLowerInvariant() switch
    {
        "off" => 0,
        "normal" or "" => 1,
        "double" or "2x" => 2,
        "triple" or "3x" => 3,
        var s when double.TryParse(s.TrimEnd('x'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) => v,
        _ => 1,
    };

    private static string Str(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

    private static long? Long(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out var n) ? n : null;

    /// <summary>A time in milliseconds as seconds; RaceRoom writes -1 for a time it doesn't have.</summary>
    private static double? Ms(JsonElement e, string name) => Long(e, name) is { } ms && ms >= 0 ? ms / 1000.0 : null;
}
