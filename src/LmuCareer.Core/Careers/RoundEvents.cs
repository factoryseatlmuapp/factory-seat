using System.Text.Json;
using System.Text.Json.Serialization;

namespace LmuCareer.Core.Careers;

public enum RoundEventKind { Armed, Disarmed, Skipped, Session, Counted }

/// <summary>
/// One line of round-events.jsonl. <paramref name="Session"/> is Practice, Qualifying or Race and
/// <paramref name="File"/> the results file, for a session; <paramref name="Finish"/> (class place),
/// <paramref name="Status"/> and <paramref name="Points"/> for a counted race; <paramref name="Passed"/>
/// for a counted test day.
/// </summary>
public sealed record RoundEvent(
    DateTimeOffset At,
    RoundEventKind Kind,
    Guid Career,
    int Season,
    int Round,
    string? Session = null,
    string? File = null,
    int? Finish = null,
    string? Status = null,
    decimal? Points = null,
    bool? Passed = null);

/// <summary>
/// round-events.jsonl next to the saves: a line per thing that happened to a round, so a
/// companion (the engineer radio, later) knows when to brief and debrief without polling the
/// career. The full picture stays in briefing.json; a line only says what just changed.
/// </summary>
public static class RoundEvents
{
    public const string FileName = "round-events.jsonl";

    // Kept short so a reader can scan it whole on every change; old lines are history nobody waits on.
    private const int Keep = 200;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private static readonly Lock Gate = new();

    public static void Armed(string folder, Career career, Round round, DateTimeOffset now) =>
        Add(folder, new RoundEvent(now, RoundEventKind.Armed, career.Id, career.CurrentSeason.Number, round.Number));

    public static void Disarmed(string folder, Career career, Round round, DateTimeOffset now) =>
        Add(folder, new RoundEvent(now, RoundEventKind.Disarmed, career.Id, career.CurrentSeason.Number, round.Number));

    public static void Skipped(string folder, Career career, Round round, DateTimeOffset now) =>
        Add(folder, new RoundEvent(now, RoundEventKind.Skipped, career.Id, career.CurrentSeason.Number, round.Number));

    /// <summary>Notes each results file of the armed round the first time it's seen.</summary>
    public static void Sessions(string folder, Career career, Round round, IEnumerable<SessionCheck> checks)
    {
        var season = career.CurrentSeason.Number;
        var seen = Read(folder).Where(e => e.Kind == RoundEventKind.Session && e.Career == career.Id && e.Season == season && e.Round == round.Number)
            .Select(e => e.File).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var check in checks.Where(c => c.Verdict != MatchVerdict.Ignored && !seen.Contains(c.FileName)).OrderBy(c => c.WrittenAt))
            Add(folder, new RoundEvent(check.WrittenAt, RoundEventKind.Session, career.Id, season, round.Number,
                Session: check.Session.Kind.ToString(), File: check.FileName));
    }

    public static void Counted(string folder, Career career, Round round, DateTimeOffset now)
    {
        var player = round.Result?.Entries.FirstOrDefault(e => e.Entry.IsPlayer);
        Add(folder, new RoundEvent(now, RoundEventKind.Counted, career.Id, career.CurrentSeason.Number, round.Number,
            Finish: player?.ClassRank, Status: player?.Entry.Status.ToString(), Points: player?.DriverPoints));
    }

    public static void TestJudged(string folder, Career career, Round round, bool passed, DateTimeOffset now) =>
        Add(folder, new RoundEvent(now, RoundEventKind.Counted, career.Id, career.CurrentSeason.Number, round.Number, Passed: passed));

    private static int LastByte(string path)
    {
        using var stream = System.IO.File.OpenRead(path);
        stream.Seek(-1, SeekOrigin.End);
        return stream.ReadByte();
    }

    public static IReadOnlyList<RoundEvent> Read(string folder)
    {
        var path = Path.Combine(folder, FileName);
        if (!System.IO.File.Exists(path)) return [];
        var events = new List<RoundEvent>();
        foreach (var line in System.IO.File.ReadAllLines(path))
        {
            try
            {
                if (JsonSerializer.Deserialize<RoundEvent>(line, Json) is { } e) events.Add(e);
            }
            catch (JsonException)
            {
                // A line cut short by a crash: the rest still reads.
            }
        }
        return events;
    }

    /// <summary>
    /// Never throws for a file it can't write: a companion missing one line is better than a race
    /// that won't count.
    /// </summary>
    private static void Add(string folder, RoundEvent e)
    {
        lock (Gate)
        {
            try
            {
                Directory.CreateDirectory(folder);
                var path = Path.Combine(folder, FileName);
                // A line a crash cut short gets its own line ended first, so it can't swallow this one.
                var cut = System.IO.File.Exists(path) && new FileInfo(path).Length > 0 && LastByte(path) != '\n';
                System.IO.File.AppendAllText(path, (cut ? "\n" : "") + JsonSerializer.Serialize(e, Json) + "\n");
                var lines = System.IO.File.ReadAllLines(path);
                if (lines.Length > Keep * 2)
                {
                    var temp = path + ".tmp";
                    System.IO.File.WriteAllLines(temp, lines[^Keep..]);
                    System.IO.File.Move(temp, path, overwrite: true);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
            }
        }
    }
}
