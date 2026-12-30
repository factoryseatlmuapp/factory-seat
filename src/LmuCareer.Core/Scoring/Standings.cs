using System.Globalization;
using System.Text;
using LmuCareer.Core.Results;

namespace LmuCareer.Core.Scoring;

public sealed record DriverStanding(
    string Name,
    string TeamName,
    string CarNumber,
    bool IsPlayer,
    decimal Points,
    int Starts,
    int Wins,
    int Podiums,
    int Poles,
    // Class finishing rank in each round, in calendar order; null = not classified or didn't start.
    IReadOnlyList<int?> RoundRanks)
{
    /// <summary>How each round ended for them, to tell a retirement from a race they weren't in.</summary>
    public IReadOnlyList<FinishStatus?> RoundStatuses { get; init; } = [];
}

public sealed record TeamStanding(string TeamName, decimal Points, int Wins, IReadOnlyList<int?> BestRoundRanks);

/// <param name="Wildcards">Starts by wildcard entries this season, left out of both tables.</param>
public sealed record ClassStandings(
    string CarClass,
    IReadOnlyList<DriverStanding> Drivers,
    IReadOnlyList<TeamStanding> Teams,
    int Wildcards = 0);

public static class Standings
{
    /// <summary>Championship tables per class, with ties broken on countback (most wins, then most seconds, and so on).</summary>
    public static IReadOnlyList<ClassStandings> Build(IReadOnlyList<ScoredRace> rounds) =>
        Build(rounds.Select(r => r.Entries).ToList());

    /// <param name="rounds">Each round's scored entries, in calendar order.</param>
    public static IReadOnlyList<ClassStandings> Build(IReadOnlyList<IReadOnlyList<ScoredEntry>> rounds)
    {
        var classes = rounds.SelectMany(r => r.Select(e => e.Entry.CarClass)).Distinct();
        return classes.Select(c => BuildClass(c, rounds)).ToList();
    }

    private static ClassStandings BuildClass(string carClass, IReadOnlyList<IReadOnlyList<ScoredEntry>> rounds)
    {
        var entries = rounds
            .SelectMany((round, index) => round
                .Where(e => e.Entry.CarClass == carClass)
                .Select(e => (Round: index, Scored: e)))
            .ToList();
        var wildcards = Wildcards(entries);
        var regulars = entries.Where(x => !wildcards.Contains(x.Scored)).ToList();

        var drivers = regulars
            // The player is one driver whatever name the sim had them under that week.
            .GroupBy(x => x.Scored.Entry.IsPlayer ? "\0player" : NameKey(x.Scored.Entry.Name))
            .Select(g =>
            {
                // Name, team and number come from the driver's most recent start.
                var latest = g.MaxBy(x => x.Round).Scored.Entry;
                var ranks = new int?[rounds.Count];
                var statuses = new FinishStatus?[rounds.Count];
                foreach (var (round, scored) in g) (ranks[round], statuses[round]) = (scored.ClassRank, scored.Entry.Status);

                return new DriverStanding(
                    Name: latest.Name,
                    TeamName: latest.TeamName,
                    CarNumber: latest.CarNumber,
                    IsPlayer: g.Any(x => x.Scored.Entry.IsPlayer),
                    Points: g.Sum(x => x.Scored.DriverPoints),
                    Starts: g.Count(),
                    Wins: g.Count(x => x.Scored.ClassRank == 1),
                    Podiums: g.Count(x => x.Scored.ClassRank <= 3),
                    Poles: g.Count(x => x.Scored.ClassPole),
                    RoundRanks: ranks) { RoundStatuses = statuses };
            })
            .OrderByDescending(d => d.Points)
            .ThenBy(d => d.RoundRanks, Countback)
            .ThenBy(d => d.Name, StringComparer.Ordinal)
            .ToList();

        var teams = regulars
            .GroupBy(x => x.Scored.Entry.TeamName)
            .Select(g =>
            {
                var best = new int?[rounds.Count];
                foreach (var (round, scored) in g)
                {
                    if (scored.ClassRank is int r && (best[round] is null || r < best[round])) best[round] = r;
                }

                return new TeamStanding(
                    TeamName: g.Key,
                    Points: g.Sum(x => x.Scored.TotalPoints),
                    Wins: g.Count(x => x.Scored.ClassRank == 1),
                    BestRoundRanks: best);
            })
            .OrderByDescending(t => t.Points)
            .ThenBy(t => t.BestRoundRanks, Countback)
            .ThenBy(t => t.TeamName, StringComparer.Ordinal)
            .ToList();

        return new ClassStandings(carClass, drivers, teams, wildcards.Count);
    }

    /// <summary>
    /// rF2 fills a grid bigger than the class by running extra copies of its cars under made-up
    /// names that change every session. A car is one championship entry, so when it turns up more
    /// than once in a race, only its regular driver (the name seen in it most often this season)
    /// and the player are scored; the copies are wildcards. A car raced once per round is never
    /// touched, which keeps LMU crews that swap the listed driver between races in the table.
    /// </summary>
    private static HashSet<ScoredEntry> Wildcards(List<(int Round, ScoredEntry Scored)> entries)
    {
        // RaceRoom's vehicle name is just the model, the same for a whole one-make grid: the number
        // and team are what make it one livery.
        static string CarKey(EntryResult e) => $"{e.VehicleName}|{e.CarNumber}|{e.TeamName}".Trim().ToUpperInvariant();

        var inCar = entries
            .Where(x => x.Scored.Entry.VehicleName.Length > 0)
            .GroupBy(x => (Car: CarKey(x.Scored.Entry), Name: NameKey(x.Scored.Entry.Name)))
            .ToDictionary(g => g.Key, g => g.Select(x => x.Round).Distinct().Count());
        var anywhere = entries
            .GroupBy(x => NameKey(x.Scored.Entry.Name))
            .ToDictionary(g => g.Key, g => g.Select(x => x.Round).Distinct().Count());

        var wildcards = new HashSet<ScoredEntry>(ReferenceEqualityComparer.Instance);
        foreach (var shared in entries
                     .Where(x => x.Scored.Entry.VehicleName.Length > 0)
                     .GroupBy(x => (x.Round, Car: CarKey(x.Scored.Entry)))
                     .Where(g => g.Count() > 1))
        {
            var regular = shared
                .Where(x => !x.Scored.Entry.IsPlayer)
                .Select(x => x.Scored)
                .OrderByDescending(s => inCar[(shared.Key.Car, NameKey(s.Entry.Name))])
                .ThenByDescending(s => anywhere[NameKey(s.Entry.Name)])
                // Still level (a restarted weekend keeps its copies): settle it the same way every
                // round, or the car's points split between two names.
                .ThenBy(s => NameKey(s.Entry.Name), StringComparer.Ordinal)
                .FirstOrDefault();
            foreach (var (_, scored) in shared)
            {
                if (!scored.Entry.IsPlayer && !ReferenceEquals(scored, regular)) wildcards.Add(scored);
            }
        }
        return wildcards;
    }

    /// <summary>
    /// Identity for a driver across rounds. LMU spells some AI names differently between game
    /// versions ("François Hériau" and "Francois Heriau"), so accents and case are ignored.
    /// </summary>
    public static string NameKey(string name)
    {
        var decomposed = name.Trim().Normalize(NormalizationForm.FormD);
        var bare = decomposed.Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark);
        return string.Concat(bare).Normalize(NormalizationForm.FormC).ToUpperInvariant();
    }

    /// <summary>Orders the better record first: more wins, then more second places, and so on down.</summary>
    private static readonly Comparer<IReadOnlyList<int?>> Countback = Comparer<IReadOnlyList<int?>>.Create((a, b) =>
    {
        var deepest = a.Concat(b).Select(r => r ?? 0).DefaultIfEmpty(0).Max();
        for (var place = 1; place <= deepest; place++)
        {
            var diff = b.Count(r => r == place) - a.Count(r => r == place);
            if (diff != 0) return diff;
        }
        return 0;
    });
}
