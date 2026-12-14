using LmuCareer.Core.Careers;
using System.Text.Json.Serialization;

namespace LmuCareer.Core.Drivers;

/// <summary>How fast the player wants the climb to feel. It sets a hidden minimum number of seasons, never shown as one.</summary>
public enum Pace { QuickClimb, ProperCareer, LongRoad }

public enum ResultSource { File, Live }

/// <summary>Numbers left to testing; each lives here, once.</summary>
public static class FactorySeatTuning
{
    /// <summary>The share of reputation from one discipline that another discipline gives credit for.</summary>
    public const decimal CrossDisciplineShare = 0.5m;

    /// <summary>
    /// Different series a tier holds the driver for before the next tier calls. A quick climb isn't
    /// held at all; the slower paces see more of what each tier has.
    /// </summary>
    public static int HeldSeries(Pace pace) => pace switch
    {
        Pace.QuickClimb => 0,
        Pace.LongRoad => 3,
        _ => 2,
    };

    /// <summary>Reputation the top tier asks for on every pace: its seats go to proven drivers, not just quick ones.</summary>
    public const decimal TopTierReputation = 60;
}

/// <summary>One counted session, as the trophy room and achievements read it across careers and sims.</summary>
public sealed record RecordLine
{
    public int Year { get; init; }
    public Sim Sim { get; init; }
    public string SeriesId { get; init; } = "";
    public Tier Tier { get; init; }
    public Discipline Discipline { get; init; }
    public string EventId { get; init; } = "";
    public string EventName { get; init; } = "";
    public Guid CareerId { get; init; }
    public int Season { get; init; }
    public int Round { get; init; }

    /// <summary>Null when the driver wasn't classified.</summary>
    public int? Position { get; init; }
    public int? ClassPosition { get; init; }
    public ResultSource Source { get; init; }

    [JsonIgnore]
    public (Guid, int, int) Key => (CareerId, Season, Round);
}

/// <summary>
/// The driver of a Factory Seat career, kept in its own file so one driver carries reputation and
/// history across sims. The careers stay the source of truth: the record is a copy for reading,
/// written when a round is scored, and can be rebuilt from them.
/// </summary>
public sealed class Driver
{
    public const int CurrentSchemaVersion = 1;

    public int SchemaVersion { get; set; } = CurrentSchemaVersion;
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public string? Nationality { get; set; }

    /// <summary>Optional: the age question at setup can be skipped.</summary>
    public int? BirthYear { get; set; }

    /// <summary>The shared calendar: one year for every sim, one main championship in it.</summary>
    public int Year { get; set; }

    public DriverRating Rating { get; set; } = DriverRating.Bronze;
    public Dictionary<Discipline, decimal> Reputation { get; set; } = [];
    public Pace Pace { get; set; } = Pace.ProperCareer;
    public string GoalSeriesId { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>The LMU career this driver was carried over from, once, as a copy.</summary>
    public Guid? CarriedFrom { get; set; }

    public List<RecordLine> Record { get; set; } = [];

    [JsonIgnore]
    public int? Age => BirthYear is { } born && Year > 0 ? Year - born : null;

    public decimal ReputationIn(Discipline discipline) => Reputation.GetValueOrDefault(discipline);

    /// <summary>
    /// What a team in this discipline makes of the driver: their own reputation here, or their
    /// best elsewhere at a discount, whichever is higher. A name from another world gets noticed,
    /// never a free seat.
    /// </summary>
    public decimal ReputationSeenBy(Discipline discipline) => SeenBy(Reputation, discipline);

    public static decimal SeenBy(IReadOnlyDictionary<Discipline, decimal> reputation, Discipline discipline)
    {
        var elsewhere = reputation.Where(r => r.Key != discipline).Select(r => r.Value).DefaultIfEmpty(0).Max();
        return Math.Max(reputation.GetValueOrDefault(discipline), Math.Round(elsewhere * FactorySeatTuning.CrossDisciplineShare, 1));
    }

    public void AddReputation(Discipline discipline, decimal points) =>
        Reputation[discipline] = Math.Max(0, ReputationIn(discipline) + points);

    /// <summary>A round scored again (a result swapped or re-read) replaces its old line.</summary>
    public void Write(RecordLine line)
    {
        Record.RemoveAll(l => l.Key == line.Key);
        Record.Add(line);
    }
}
