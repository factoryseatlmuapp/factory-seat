using LmuCareer.Core.Content;

namespace LmuCareer.Core.Careers;

/// <summary>
/// One-off seats at the classic American endurance races (Daytona 24, Sebring 12, Petit Le Mans),
/// offered at the start of a season once the player has made a name. A guest drive is a round in
/// the season's calendar in another team's car; it doesn't count for the championship, but a good
/// result builds reputation. A driver close to the next class's bar may get a guest seat in that
/// class: a team trying them out.
/// </summary>
public static class GuestDrives
{
    /// <summary>No guest seats for a driver below this reputation.</summary>
    public const decimal MinReputation = 5;

    /// <summary>How close to the next class's bar a driver must be for a team there to try them out.</summary>
    public const decimal AuditionMargin = 5;

    /// <summary>Makes the season's guest offers, once, while the season hasn't started.</summary>
    /// <returns>True when offers were made (the career needs saving).</returns>
    public static bool EnsureOffers(Career career, ContentCatalog catalog, LmuInstall? install, int? seed = null)
    {
        var season = career.CurrentSeason;
        if (career.ChampionshipOnly || season.GuestOffers is not null || !Sponsorship.CanSign(season)) return false;
        season.GuestOffers = MakeOffers(career, catalog, install, new Random(seed ?? Progression.Seed(career) ^ 0x6E57)).ToList();
        return true;
    }

    public static IReadOnlyList<GuestOffer> MakeOffers(Career career, ContentCatalog catalog, LmuInstall? install, Random random)
    {
        var season = career.CurrentSeason;
        var reputation = career.Reputation;
        var count = reputation switch
        {
            >= 45 => 3,
            >= 25 => 2,
            >= MinReputation => 1,
            _ => 0,
        };
        // Guest drive priority (a contract perk): the team puts the player forward for one more seat,
        // whatever the reputation.
        if (Negotiation.Holds(season, Perk.GuestDrivePriority)) count++;

        // Events the player can drive that aren't already championship rounds.
        var events = catalog.Events
            .Where(e => e.Series == "guest"
                && catalog.Track(e.Folder) is { } track && ContentCatalog.IsOwned(track.Pack, career.OwnedContent)
                && (install is null || install.HasLayout(e.Folder, e.Layout))
                && !season.Rounds.Any(r => r.EventId == e.Id))
            .OrderBy(_ => random.Next())
            .Take(count)
            .OrderBy(e => e.Month)
            .ToList();

        // IMSA has no LMP3 class at its big races: an LMP3 driver guests in LMP2.
        var ownClass = season.Car.CarClass == LmuLadder.Lmp3 ? LmuLadder.Lmp2 : season.Car.CarClass;
        var next = Progression.NextClass(season.Car.CarClass, c => c != LmuLadder.Lmp3 && catalog.Cars.Any(car => car.Class == c && Progression.CanOffer(car, career, install)), career.Path);
        var auditionOpen = !career.GteClassic && next is not null && next != ownClass && reputation >= Progression.Threshold(next) - AuditionMargin;

        // 2.0 GT drivers climb GT seats, not classes; their one-off at the biggest race is in an LMP2,
        // the way real GT drivers get prototype miles.
        var lmp2Guest = career.Kind == CareerKind.FactorySeat && season.Car.CarClass == LmuLadder.Gt3
            && catalog.Cars.Any(c => c.Class == LmuLadder.Lmp2 && Progression.CanOffer(c, career, install));
        if (career.Kind == CareerKind.FactorySeat && season.Car.CarClass == LmuLadder.Gt3) auditionOpen = false;

        var offers = new List<GuestOffer>();
        foreach (var e in events)
        {
            // One audition at most, at the biggest race on offer.
            var audition = auditionOpen && !offers.Any(o => o.Audition) && e == events.MaxBy(x => x.Hours);
            var prototype = lmp2Guest && !offers.Any(o => o.CarClass == LmuLadder.Lmp2) && e == events.MaxBy(x => x.Hours);
            var carClass = audition ? next! : prototype ? LmuLadder.Lmp2 : ownClass;
            var tier = Progression.BestTier(reputation, carClass);

            var pool = RealLineups.Teams(catalog, career)
                .Where(t => t.Class == carClass && t.Tier >= tier
                    && !t.Name.Equals(season.Contract?.TeamName ?? season.Car.TeamName, StringComparison.OrdinalIgnoreCase))
                .Select(t => (Team: t, Car: CarFor(t, e)))
                .Where(x => x.Car is not null)
                .OrderBy(x => x.Team.Tier)
                .ToList();
            if (pool.Count == 0) continue;
            var best = pool.Where(x => x.Team.Tier == pool[0].Team.Tier).ToList();
            var (team, car) = best[random.Next(best.Count)];

            offers.Add(new GuestOffer
            {
                Id = $"g{season.Number}-{offers.Count + 1}",
                EventId = e.Id,
                EventName = e.Name,
                TeamName = team.Name,
                CarClass = carClass,
                CarFolder = catalog.ForEvent(car!, e).Folder,
                Tier = team.Tier,
                Numbers = team.Numbers,
                Audition = audition,
            });
        }
        return offers;

        CarInfo? CarFor(TeamInfo team, EventInfo race)
        {
            var cars = team.Cars.Count > 0
                ? team.Cars.Select(catalog.Car).OfType<CarInfo>()
                : catalog.Cars.Where(c => c.Class == team.Class);
            // The guest races are LMU's: a seat in another sim's car can't race them.
            return cars.FirstOrDefault(c => c.Sim == race.Sim && Progression.CanOffer(c, career, install) && RealLineups.GuestCarFits(c, race, career));
        }
    }

    /// <summary>
    /// Takes the guest seat: the race goes into the calendar at its month, before the first round
    /// that comes later in the year. Sponsor deals pinned to a round follow it if it moves.
    /// </summary>
    public static Round Accept(Career career, string offerId, int? minutes, ContentCatalog catalog)
    {
        var season = career.CurrentSeason;
        if (!Sponsorship.CanSign(season)) throw new PlayerError("Guest drives are agreed before the season's first round counts.");
        var offer = season.GuestOffers?.FirstOrDefault(o => o.Id == offerId) ?? throw new KeyNotFoundException("That guest drive isn't on offer.");
        if (offer.Accepted) throw new PlayerError("You've already agreed to that one.");
        var e = catalog.Event(offer.EventId) ?? throw new KeyNotFoundException($"No event \"{offer.EventId}\".");
        var car = catalog.Car(offer.CarFolder) ?? throw new KeyNotFoundException($"No car \"{offer.CarFolder}\".");
        car = catalog.ForEvent(car, e);

        var round = CalendarBuilder.RoundFor(catalog, e, offer.CarClass, career.Rating, minutes);
        round.Guest = true;
        round.GuestCar = new CareerCar(car.CarTypes.FirstOrDefault() ?? "", offer.CarClass, "", offer.TeamName)
        {
            Folder = car.Folder,
            OtherCarTypes = car.CarTypes.Skip(1).ToList(),
        };
        round.GuestNumbers = offer.Numbers;

        // Rounds with no month (test days, custom events made before 1.5.1) keep their place behind the round before them.
        // A season can open late in the year (Bahrain in November, then Silverstone in April): once a round's
        // month drops below the one before it, the calendar has rolled into the next year. A race earlier in
        // the year than the opener then belongs to that next year too. A season inside one year (Qatar first)
        // is left alone, so Daytona in January still goes ahead of it.
        var months = season.Rounds.Select(r => CalendarBuilder.MonthOf(r, catalog)).OfType<int>().ToList();
        var wraps = months.Zip(months.Skip(1)).Any(p => p.Second < p.First);
        var target = wraps && months.Count > 0 && e.Month < months[0] ? e.Month + 12 : e.Month;
        var month = 0;
        var year = 0;
        var at = season.Rounds.Count;
        for (var i = 0; i < season.Rounds.Count; i++)
        {
            if (CalendarBuilder.MonthOf(season.Rounds[i], catalog) is int m)
            {
                if (m + year < month) year += 12;
                month = m + year;
            }
            if (month > target) { at = i; break; }
        }

        season.Rounds.Insert(at, round);
        var moved = season.Rounds.Skip(at + 1).ToDictionary(r => r.Number, r => r.Number + 1);
        foreach (var deal in season.Sponsors.Concat(season.SponsorOffers ?? []).Where(d => moved.ContainsKey(d.RoundNumber)))
            deal.RoundNumber = moved[deal.RoundNumber];
        CalendarBuilder.Number(season.Rounds);

        offer.Accepted = true;
        return round;
    }

    /// <summary>Withdraws from a guest drive before the season starts; its round leaves the calendar.</summary>
    public static void Withdraw(Career career, string offerId)
    {
        var season = career.CurrentSeason;
        if (!Sponsorship.CanSign(season)) throw new PlayerError("The season has started; skip the round instead.");
        var offer = season.GuestOffers?.FirstOrDefault(o => o.Id == offerId && o.Accepted) ?? throw new KeyNotFoundException("You haven't agreed to that guest drive.");

        var index = season.Rounds.FindIndex(r => r.Guest && r.Test is null && r.EventId == offer.EventId);
        if (index >= 0)
        {
            if (season.Rounds[index].State == RoundState.Armed) throw new PlayerError("Cancel the race weekend first.");
            if (season.Rounds[index].State == RoundState.Completed) throw new PlayerError("You've already raced that one.");
            var moved = season.Rounds.Skip(index + 1).ToDictionary(r => r.Number, r => r.Number - 1);
            season.Rounds.RemoveAt(index);
            foreach (var deal in season.Sponsors.Concat(season.SponsorOffers ?? []).Where(d => moved.ContainsKey(d.RoundNumber)))
                deal.RoundNumber = moved[deal.RoundNumber];
            CalendarBuilder.Number(season.Rounds);
        }
        offer.Accepted = false;
    }
}
