using LmuCareer.Core.Careers;

namespace LmuCareer.Core.Content;

/// <summary>Builds season calendars from the catalog's events.</summary>
public static class CalendarBuilder
{
    /// <summary>Rounds in a full world season; base-game substitutes fill the gaps up to this many.</summary>
    public const int WorldSeasonRounds = 8;

    /// <summary>Rounds in a full European season.</summary>
    public const int EuropeanSeasonRounds = 6;

    /// <summary>
    /// The default calendar for a class: the world season for GT3 and Hypercar, the European season
    /// for LMP3 and LMP2 (plus Le Mans for LMP2). Rounds at tracks the player doesn't own are left
    /// out, and rounds the real championship has run on base-game tracks fill the gaps.
    /// </summary>
    /// <param name="fullWec">LMP2 only: a full WEC season, as LMP2 raced until 2023, instead of the ELMS and Le Mans.</param>
    /// <param name="championship">
    /// 2.0: the championship the seat is in ("ELMS", "WEC" or "IMSA"), for a class that races more
    /// than one: GT3 starts in the ELMS. Null for the class's usual one.
    /// </param>
    public static List<Round> DefaultSeason(
        ContentCatalog catalog, string carClass, DriverRating rating,
        IReadOnlyCollection<string> ownedPacks, LmuInstall? install = null, bool fullWec = false, string? championship = null)
    {
        if (championship == Imsa.Championship)
        {
            var imsa = Imsa.Calendar(catalog, carClass, rating, ownedPacks, install);
            foreach (var round in imsa) round.SeriesId = "";
            return Number(imsa);
        }

        var lmp2 = carClass.Equals(LmuLadder.Lmp2, StringComparison.OrdinalIgnoreCase);
        if (lmp2 && championship is not null) fullWec = championship == Championships.Wec;
        var european = championship is null
            ? lmp2 && !fullWec || carClass.Equals(LmuLadder.Lmp3, StringComparison.OrdinalIgnoreCase)
            : championship == Championships.Elms;
        var (series, fallback, size) = european
            ? ("european", "european-base", EuropeanSeasonRounds)
            : ("world", "world-base", WorldSeasonRounds);

        bool Available(EventInfo e) =>
            catalog.Track(e.Folder) is { } track
            && ContentCatalog.IsOwned(track.Pack, ownedPacks)
            && (install is null || install.HasLayout(e.Folder, e.Layout));

        // GTE raced its last season in 2023: its calendar is that year's WEC.
        if (carClass.Equals(LmuLadder.Gte, StringComparison.OrdinalIgnoreCase))
            return Number(catalog.Events.Where(e => e.Classic && Available(e)).OrderBy(e => e.Month).Select(e => RoundFor(catalog, e, carClass, rating)));

        var events = catalog.Events.Where(e => e.Series == series && Available(e)).ToList();
        events.AddRange(catalog.Events.Where(e => e.Series == fallback && Available(e)).Take(Math.Max(0, size - events.Count)));

        if (lmp2 && european && catalog.Event("le-mans-24") is { } leMans && Available(leMans))
            events.Add(leMans);

        return Number(events.OrderBy(e => e.Month).Select(e => RoundFor(catalog, e, carClass, rating)));
    }

    /// <summary>The month a round runs in: its catalog event's, or a custom event's own; null for neither (test days).</summary>
    public static int? MonthOf(Round round, ContentCatalog catalog) => catalog.Event(round.EventId)?.Month ?? round.Month;

    /// <summary>A round for a catalog event, at its default length unless <paramref name="minutes"/> says otherwise.</summary>
    public static Round RoundFor(ContentCatalog catalog, EventInfo e, string carClass, DriverRating rating, int? minutes = null)
    {
        var round = new Round
        {
            EventId = e.Id,
            EventName = e.Name,
            TrackFolder = e.Folder,
            LayoutFile = e.Layout,
            TrackCourse = catalog.Track(e.Folder)?.Name ?? e.Folder,
            StartTime = e.StartTime,
            Month = e.Id.Length == 0 && e.Month is >= 1 and <= 12 ? e.Month : null,
            RealDurationHours = e.Hours,
            PointsWeight = RaceFormats.DefaultWeight(e.Hours),
            MinimumDriveShare = Features.AiDriverSwaps ? RaceFormats.MinimumDriveShare(carClass, rating, e.Hours) : 0,
        };
        ApplyLength(round, minutes, carClass);
        return round;
    }

    /// <summary>Sets the race length and recalculates Time Scale, Fuel Usage, Tyre Wear and stints to fit.</summary>
    /// <param name="carClass">The class the round is raced in: how long its tank lasts here sets the Fuel Usage.</param>
    /// <param name="fuel">1.5: the Fuel Usage the player picked for more or fewer stops; null for the usual plan.</param>
    public static void ApplyLength(Round round, int? minutes, string carClass = "", int? fuel = null)
    {
        var format = RaceFormats.For(round.RealDurationHours, minutes, TankFor(round, carClass), fuel);
        round.RaceMinutes = format.RaceMinutes;
        round.TimeScale = format.TimeScale;
        round.FuelMultiplier = format.FuelMultiplier;
        round.TireMultiplier = format.TireMultiplier;
        round.Stints = format.Stints;
    }

    /// <summary>1.5: the pit plans the round can be raced on at a length (null = its usual one), fewest stops first.</summary>
    public static IReadOnlyList<RaceFormat> PitOptions(Round round, int? minutes, string carClass = "") =>
        RaceFormats.PitOptions(round.RealDurationHours, minutes, TankFor(round, carClass));

    /// <summary>The round's usual plan at a length (null = its usual one).</summary>
    public static RaceFormat UsualPlan(Round round, int? minutes, string carClass = "") =>
        RaceFormats.For(round.RealDurationHours, minutes, TankFor(round, carClass));

    private static double TankFor(Round round, string carClass) =>
        carClass.Length > 0 ? TankTimes.For(carClass, round.TrackFolder, round.LayoutFile) : RaceFormats.DefaultTankMinutes;

    /// <summary>
    /// For a season planned before 1.4: a round still to race whose full tank lasts it at its
    /// Fuel Usage plans no stop, as a new season would. Only the pit plan changes; length, Fuel
    /// Usage and the rest of the round stay as the season was built.
    /// </summary>
    /// <returns>True if any round's plan changed.</returns>
    public static bool RefreshPitPlans(Season season)
    {
        var changed = false;
        foreach (var round in season.Rounds)
        {
            if (round.State is not (RoundState.Upcoming or RoundState.Armed) || round.Stints != 2) continue;
            if (round.RealDurationHours >= 12 && round.RaceMinutes >= 120) continue; // a full stint plan

            var carClass = season.CarFor(round).CarClass;
            if (carClass.Length == 0 || round.FuelMultiplier < 1 || round.RaceMinutes <= 0) continue;

            var tank = TankTimes.For(carClass, round.TrackFolder, round.LayoutFile) / round.FuelMultiplier;
            if (!RaceFormats.TankReachesFlag(tank, round.RaceMinutes)) continue;

            round.Stints = 1;
            changed = true;
        }
        return changed;
    }

    /// <summary>Renumbers rounds 1..n in calendar order.</summary>
    public static List<Round> Number(IEnumerable<Round> rounds)
    {
        var list = rounds.ToList();
        for (var i = 0; i < list.Count; i++) list[i].Number = i + 1;
        return list;
    }
}
