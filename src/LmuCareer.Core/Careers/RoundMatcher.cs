using LmuCareer.Core.Results;

namespace LmuCareer.Core.Careers;

public enum MatchVerdict
{
    /// <summary>Belongs to the round.</summary>
    Match,

    /// <summary>Right track and car, but a setting differs from the briefing; the player decides.</summary>
    NearMiss,

    /// <summary>Not part of the round at all.</summary>
    Ignored,
}

public sealed record SessionCheck(
    SessionResult Session,
    DateTimeOffset WrittenAt,
    MatchVerdict Verdict,
    IReadOnlyList<Phrase> Reasons)
{
    public string FileName => Path.GetFileName(Session.SourceFile);

    /// <summary>Ignored only because it was raced in another car.</summary>
    public bool WrongCar => Reasons.Any(r => r.Text == RoundMatcher.WrongCar);
}

/// <summary>
/// Decides whether a session in the results folder belongs to the armed round. LMU writes every
/// session there (online races, one-off races, a quick test drive), so only one that matches the
/// round's briefing counts.
/// </summary>
public static class RoundMatcher
{
    private const double MultiplierTolerance = 0.001;

    /// <summary>
    /// 1.5.1: the fewest cars in the player's class (the player included) for a race to count without
    /// asking. A win against two AI cars isn't a win, but low-end PCs run smaller grids, so a short field
    /// is a near miss the player can still count, never ignored. Stored on the round when its weekend
    /// starts (<see cref="Round.MinClassGrid"/>).
    /// </summary>
    public const int MinClassGrid = 8;

    /// <summary>What <see cref="RoundFlow.Arm"/> stores; the tests turn it off, since their results have a car or two.</summary>
    internal static int? GridCheckAtArm = MinClassGrid;

    /// <summary>The reason a race in another car was ignored; the app tells the player about those.</summary>
    public const string WrongCar = "wrong car ({car})"; // phrase

    /// <param name="writtenAt">When the results file was written (its last-modified time).</param>
    /// <param name="claimedBy">Name of another career that already counted this file, if any.</param>
    /// <param name="startedAt">When the weekend counts from, if not when the round was started (a race run just before it).</param>
    /// <param name="anyLivery">1.5.1: the round is in the other championship than the car's number is from (<see cref="Championships.AnyLivery"/>), so any livery of the car counts.</param>
    public static SessionCheck Check(
        SessionResult session, DateTimeOffset writtenAt, Round round, CareerCar car, string? claimedBy = null,
        DateTimeOffset? startedAt = null, bool anyLivery = false)
    {
        SessionCheck Ignored(Phrase reason) => new(session, writtenAt, MatchVerdict.Ignored, [reason]);

        if (claimedBy is not null) return Ignored(Phrase.Of("already counted in the career \"{career}\"", ("career", claimedBy)));
        if ((startedAt ?? round.ArmedAt) is not DateTimeOffset armedAt) return Ignored(Phrase.Of("the round hasn't been started"));
        if (writtenAt < armedAt) return Ignored(Phrase.Of("written before the round was started"));
        if (session.Kind is not (SessionKind.Race or SessionKind.Qualifying))
            return Ignored(session.Kind switch
            {
                SessionKind.Practice => Phrase.Of("practice session"),
                SessionKind.Warmup => Phrase.Of("warmup session"),
                _ => Phrase.Of("not a race or qualifying session"),
            });
        if (!session.IsSinglePlayer) return Ignored(Phrase.Of("multiplayer session"));
        var differences = new List<Phrase>();
        if (!SameLayout(session, round))
        {
            // The right circuit on another layout: LMU's layout list doesn't use the app's names (Paul
            // Ricard's ELMS layout is "Default" there), so it's a near miss the player can count, said
            // in the list's own words.
            if (round.LayoutFile.Length > 0 && session.TrackFolder.Equals(round.TrackFolder, StringComparison.OrdinalIgnoreCase))
            {
                var track = Content.ContentCatalog.Default.Track(round.TrackFolder);
                string Name(string file) => track?.LmuName(file) ?? track?.Layouts.GetValueOrDefault(file) ?? file;
                differences.Add(Phrase.Of("raced the \"{raced}\" layout, the briefing's is \"{briefing}\"",
                    ("raced", Name(session.LayoutFile)), ("briefing", Name(round.LayoutFile))));
            }
            else
            {
                return Ignored(round.LayoutFile.Length > 0
                    ? Phrase.Of("wrong track ({track}, {layout})", ("track", session.TrackCourse), ("layout", session.LayoutFile))
                    : Phrase.Of("wrong track ({track})", ("track", session.TrackCourse)));
            }
        }
        if (session.Player is not { } player) return Ignored(Phrase.Of("no player car in the session"));

        if (car.CarType.Length == 0)
        {
            // A car no race has shown yet (the catalog doesn't know how LMU names it): any car in the
            // right class is a near miss, and confirming it teaches the career the name.
            if (!player.CarClass.Equals(car.CarClass, StringComparison.OrdinalIgnoreCase))
                return Ignored(Phrase.Of(WrongCar, ("car", player.CarType)));
            // rF2 already checked the class against the ones this car's mod writes (Rf2Adapter.InCareerClass),
            // so the race is in this car; the name is learned when it counts.
            if (round.Sim != Sim.Rf2 || Content.ContentCatalog.Default.Car(car.Folder)?.ResultClasses is not { Count: > 0 })
            {
                differences.Add(round.Sim switch
                {
                    Sim.Rf2 => Phrase.Of("first race in this car: rFactor 2 calls it \"{car}\"", ("car", player.CarType)),
                    Sim.RaceRoom => Phrase.Of("first race in this car: RaceRoom calls it \"{car}\"", ("car", player.CarType)),
                    _ => Phrase.Of("first race in this car: LMU calls it \"{car}\"", ("car", player.CarType)),
                });
            }
        }
        else if (!car.IsCarType(player.CarType))
        {
            return Ignored(Phrase.Of(WrongCar, ("car", player.CarType)));
        }

        // Players without a Race Control custom team race under whichever real livery they pick, so
        // the number (and team) is learned from the first race, and changes when they switch livery.
        // A custom team car counts whatever number is on it this week.
        var number = ("number", (object?)player.CarNumber);
        var team = ("team", (object?)player.TeamName);
        var hasTeam = player.TeamName.Length > 0;
        if (anyLivery && !car.CustomTeam)
        {
            // The car's number is on the other championship's grid: any livery of it is right here.
        }
        else if (round.Guest && car.CarNumber.Length == 0 && round.GuestNumbers.Count > 0)
        {
            // A guest drive is in a real team's car: any of its numbers on LMU's grid is the right livery.
            if (!round.GuestNumbers.Contains(player.CarNumber))
                differences.Add(Phrase.Of("raced #{number}, {team} runs #{numbers}", number,
                    ("team", car.TeamName), ("numbers", string.Join(" / #", round.GuestNumbers))));
        }
        else if (car.CarNumber.Length == 0)
            // A team the player named stays theirs, so the livery's team isn't who they raced for.
            differences.Add(hasTeam && !car.TeamNamed
                ? Phrase.Of("first race of the season: you raced as #{number} for {team}", number, team)
                : Phrase.Of("first race of the season: you raced as #{number}", number));
        else if (car.CustomTeam && !player.IsCustomTeam)
            differences.Add(hasTeam
                ? Phrase.Of("raced #{number} for {team}, not your custom team car", number, team)
                : Phrase.Of("raced #{number}, not your custom team car", number));
        else if (!car.CustomTeam && player.CarNumber != car.CarNumber)
            differences.Add(hasTeam
                ? Phrase.Of("car number #{number} for {team}, career car is #{career}", number, team, ("career", car.CarNumber))
                : Phrase.Of("car number #{number}, career car is #{career}", number, ("career", car.CarNumber)));
        if (round.MinClassGrid is int minGrid)
        {
            var classCars = session.Entries.Count(e => e.CarClass.Equals(player.CarClass, StringComparison.OrdinalIgnoreCase));
            if (classCars < minGrid)
                differences.Add(Phrase.Of("only {cars} cars in your class on the grid, a full field is at least {min}",
                    ("cars", classCars), ("min", minGrid)));
        }
        if (round.RaceLaps is int laps)
        {
            if (session.RaceLaps != laps)
                differences.Add(Phrase.Of("race length {raced} laps, briefing says {briefing}", ("raced", session.RaceLaps ?? 0), ("briefing", laps)));
        }
        // LMU and rF2 write RaceLaps 0 for a timed race, so only a lap count with the time not
        // matching makes it a lap race.
        else if (session.RaceMinutes != round.RaceMinutes && session.RaceLaps is int racedLaps and > 0)
        {
            // A race set to laps can't land on the briefing's minutes, so it passes when it ran
            // as close as a whole number of laps gets: within half a lap of it, or longer.
            var ran = RaceSeconds(session, player);
            var averageLap = ran is { } r && racedLaps > 0 ? r / racedLaps : 0;
            if (ran is not { } seconds)
                differences.Add(Phrase.Of("race set to {raced} laps, briefing says {briefing} min", ("raced", racedLaps), ("briefing", round.RaceMinutes)));
            else if (seconds < round.RaceMinutes * 60 - averageLap / 2)
                differences.Add(Phrase.Of("race ran {ran}, briefing says {briefing} min", ("ran", Clock(seconds)), ("briefing", round.RaceMinutes)));
        }
        else if (session.RaceMinutes != round.RaceMinutes)
            differences.Add(Phrase.Of("race length {raced} min, briefing says {briefing}", ("raced", session.RaceMinutes), ("briefing", round.RaceMinutes)));
        if (Math.Abs(session.FuelMultiplier - round.FuelMultiplier) > MultiplierTolerance)
            differences.Add(Phrase.Of("fuel x{raced}, briefing says x{briefing}", ("raced", session.FuelMultiplier), ("briefing", round.FuelMultiplier)));
        if (Math.Abs(session.TireMultiplier - round.TireMultiplier) > MultiplierTolerance)
            differences.Add(Phrase.Of("tires x{raced}, briefing says x{briefing}", ("raced", session.TireMultiplier), ("briefing", round.TireMultiplier)));

        return new SessionCheck(session, writtenAt,
            differences.Count == 0 ? MatchVerdict.Match : MatchVerdict.NearMiss, differences);
    }

    /// <summary>
    /// Rounds match on the layout file, since LMU writes the same TrackCourse for different layouts
    /// (Spa and Spa ELMS are both "Circuit de Spa-Francorchamps"). Rounds without one fall back to
    /// the name. An older rFactor 2 track has no layout files of its own: the folder is the track.
    /// </summary>
    internal static bool SameLayout(SessionResult session, Round round) =>
        round.LayoutFile.Length > 0
            ? session.LayoutFile.Equals(round.LayoutFile, StringComparison.OrdinalIgnoreCase)
                && session.TrackFolder.Equals(round.TrackFolder, StringComparison.OrdinalIgnoreCase)
            : round.Sim != Sim.Lmu && round.TrackFolder.Length > 0
                ? session.TrackFolder.Equals(round.TrackFolder, StringComparison.OrdinalIgnoreCase)
                : session.TrackCourse == round.TrackCourse;

    /// <summary>How long the race ran: the player's time, or the winner's when the player didn't finish.</summary>
    private static double? RaceSeconds(SessionResult session, EntryResult player) =>
        player.Status == FinishStatus.Finished && player.FinishTimeSeconds is { } own
            ? own
            : session.Entries.Where(e => e.Status == FinishStatus.Finished && e.FinishTimeSeconds > 0).MinBy(e => e.Position)?.FinishTimeSeconds;

    private static string Clock(double seconds) =>
        TimeSpan.FromSeconds(Math.Round(seconds)) is var t && t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : t.ToString(@"m\:ss");
}
