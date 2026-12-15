using LmuCareer.Core.Content;

namespace LmuCareer.Core.Careers;

/// <summary>
/// Rookie tryouts: instead of picking a team, a new career starts with test days for a front-runner,
/// a midfield team and a backmarker in the starting class. The best seat a passed test earns is the
/// season 1 contract; no pass means the backmarker's. It stays in the starting class, so it never
/// skips the climb reputation gates, and it's the one time a test day needs no reputation.
/// </summary>
public static class RookieTryouts
{
    /// <summary>
    /// Puts the tryouts at the front of season 1 and gives the player the backmarker's seat until they
    /// settle. False when fewer than two teams in the class have a car the player can drive.
    /// </summary>
    /// <summary>
    /// A new Factory Seat driver starting in LMU always tries out: the first seat is earned. A driver
    /// carried over from an LMU career isn't a rookie, and other sims' junior series hold no tryouts.
    /// </summary>
    public static bool Required(bool factorySeat, bool carriedOver, string carClass) =>
        factorySeat && !carriedOver && !LmuLadder.IsOtherSim(carClass);

    public static bool Plan(Career career, ContentCatalog catalog, LmuInstall? install, int? seed = null)
    {
        var season = career.CurrentSeason;
        if (season.Number != 1 || career.ChampionshipOnly || career.GteClassic || season.Tryouts is not null) return false;
        var carClass = season.Car.CarClass;
        var random = new Random(seed ?? Progression.Seed(career) ^ 0x700F);

        var seats = new[] { 1, 2, 3 }.Select(tier => Seat(career, catalog, install, carClass, tier, random)).OfType<(TeamInfo Team, CarInfo Car)>().ToList();
        // One track for all of them, so the teams judge the same laps.
        var venue = TestDays.Venue(career, catalog, install, carClass, random);
        if (seats.Count < 2 || venue is null) return false;

        var rounds = seats.Select(s =>
        {
            var round = TestDays.NewRound(catalog, venue, s.Car, s.Team.Name, carClass, s.Team.Tier, s.Team.Numbers, career.Rating, null);
            round.EventName = $"{round.EventName.Replace(" test", "")} tryout: {s.Team.Name}";
            round.Test!.Tryout = true;
            return round;
        }).ToList();
        for (var i = rounds.Count - 1; i >= 0; i--) TestDays.Insert(season, rounds[i], 0);

        season.Tryouts = TryoutState.Pending;
        Take(season, rounds[^1]);
        return true;
    }

    /// <summary>
    /// Once every tryout is run or skipped, signs the player with the best team that passed them.
    /// Returns the line that tells them, or null while tryouts are still to come.
    /// </summary>
    public static Phrase? Settle(Career career, DateTimeOffset now, bool deliver = true)
    {
        var season = career.CurrentSeason;
        if (season.Tryouts != TryoutState.Pending) return null;
        var tryouts = season.Rounds.Where(r => r.Test?.Tryout == true).ToList();
        if (tryouts.Any(r => r.State is RoundState.Upcoming or RoundState.Armed)) return null;

        var passed = tryouts
            .Where(r => r.State == RoundState.Completed && r.Test!.Result?.Passed == true && r.Test.Floor is not { Reduced: true })
            .OrderBy(r => r.Test!.Tier)
            .FirstOrDefault();
        var seat = passed ?? tryouts.OrderByDescending(r => r.Test!.Tier).First();
        Take(season, seat);
        season.Tryouts = TryoutState.Settled;

        var team = ("team", (object?)seat.Test!.TeamName);
        var line = passed is null
            ? Phrase.Of("No team was sold on it, but {team} will give you a season to prove them wrong.", team)
            : Phrase.Of("{team} want you for season 1. Welcome aboard.", team);
        if (deliver)
        {
            Inbox.Deliver(career, new InboxMessage
            {
                Id = InboxMessage.IdFor(season.Number, seat.Number, MessageKind.TeamPrincipal),
                Kind = MessageKind.TeamPrincipal,
                Season = season.Number,
                Round = seat.Number,
                At = now,
                From = Phrase.Of("Team principal, {team}", team),
                Subject = Phrase.Of("Your first season"),
                Body = [line],
            });
        }
        career.LastPlayedAt = now;
        return line;
    }

    private static void Take(Season season, Round tryout)
    {
        var test = tryout.Test!;
        var car = tryout.GuestCar!;
        season.Car = car with { CarNumber = tryout.GuestNumbers.FirstOrDefault() ?? "", TeamName = test.TeamName };
        season.Contract = new Contract
        {
            TeamName = test.TeamName,
            Tier = test.Tier,
            TargetPosition = Progression.TargetFor(test.Tier),
            Numbers = tryout.GuestNumbers,
            SeriesId = season.Contract?.SeriesId,
        };
    }

    private static (TeamInfo Team, CarInfo Car)? Seat(Career career, ContentCatalog catalog, LmuInstall? install, string carClass, int tier, Random random)
    {
        var pool = RealLineups.Teams(catalog, career)
            .Where(t => t.Class == carClass && t.Tier == tier)
            .Select(t => (Team: t, Car: (t.Cars.Count > 0 ? t.Cars.Select(catalog.Car).OfType<CarInfo>() : catalog.Cars.Where(c => c.Class == t.Class))
                .FirstOrDefault(c => Progression.CanOffer(c, career, install))))
            .Where(x => x.Car is not null)
            .ToList();
        if (pool.Count == 0) return null;
        var (team, car) = pool[random.Next(pool.Count)];
        return (team, car!);
    }
}
