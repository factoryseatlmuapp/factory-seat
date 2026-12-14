using LmuCareer.Core.Careers;

namespace LmuCareer.Core.Content;

/// <summary>Builds season calendars from the catalog's events.</summary>
public static class CalendarBuilder
{
    /// <summary>Rounds in a full world season; base-game substitutes fill the gaps up to this many.</summary>
    public const int WorldSeasonRounds = 8;

    /// <summary>Rounds in a full European season.</summary>
    public const int EuropeanSeasonRounds = 6;

    /// <summary>Rounds in a full rFactor 2 season; base-game substitutes fill the gaps up to this many.</summary>
    public const int Rf2SeasonRounds = 8;

    /// <summary>The fewest rounds an rFactor 2 series needs at installed tracks to be raced at all.</summary>
    public const int Rf2MinRounds = 4;

    /// <summary>Whether a championship is one of rFactor 2's calendars ("rf2-indycar"), not one of LMU's.</summary>
    public static bool IsRf2(string? championship) => championship?.StartsWith("rf2-", StringComparison.Ordinal) == true;

    /// <summary>Whether a championship is one of RaceRoom's calendars ("r3e-sprint").</summary>
    public static bool IsRaceRoom(string? championship) => championship?.StartsWith("r3e-", StringComparison.Ordinal) == true;

    /// <summary>
    /// The events of a RaceRoom calendar at tracks the player owns, in month order: RaceRoom's free
    /// tracks always, the rest as ticked.
    /// </summary>
    public static List<EventInfo> RaceRoomEvents(ContentCatalog catalog, string calendar, IReadOnlyCollection<string> ownedPacks) =>
        SimEvents(catalog, calendar, e => e.Sim == Sim.RaceRoom && catalog.Track(e.Folder) is { } t && ContentCatalog.IsOwned(t.Pack, ownedPacks));

    /// <summary>
    /// The events of an rFactor 2 calendar at tracks the player has installed, in month order, with
    /// its "-base" events at other base-game tracks filling the gaps up to a full season.
    /// </summary>
    /// <param name="installed">The rF2 folders installed (<see cref="Career.Rf2Content"/>); null to count every track.</param>
    public static List<EventInfo> Rf2Events(ContentCatalog catalog, string calendar, IReadOnlyCollection<string>? installed) =>
        SimEvents(catalog, calendar, e => e.Sim == Sim.Rf2 && (installed is null || installed.Contains(e.Folder, StringComparer.OrdinalIgnoreCase)));

    private static List<EventInfo> SimEvents(ContentCatalog catalog, string calendar, Func<EventInfo, bool> have)
    {
        var events = catalog.Events.Where(e => e.Series == calendar && have(e)).ToList();
        // A fill round skips the tracks the main calendar already visits, but two fill rounds may
        // share a track on different layouts (RaceRoom's free season has only five tracks).
        var visited = events.Select(e => e.Folder).ToHashSet(StringComparer.OrdinalIgnoreCase);
        events.AddRange(catalog.Events
            .Where(e => e.Series == calendar + "-base" && have(e) && !visited.Contains(e.Folder))
            .Take(Math.Max(0, Rf2SeasonRounds - events.Count))
            .ToList());
        return [.. events.OrderBy(e => e.Month)];
    }

    /// <summary>
    /// The default calendar for a class: the world season for GT3 and Hypercar, the European season
    /// for LMP3 and LMP2 (plus Le Mans for LMP2). Rounds at tracks the player doesn't own are left
    /// out, and rounds the real championship has run on base-game tracks fill the gaps.
    /// </summary>
    /// <param name="fullWec">LMP2 only: a full WEC season, as LMP2 raced until 2023, instead of the ELMS and Le Mans.</param>
    /// <param name="championship">
    /// 2.0: the championship the seat is in ("ELMS", "WEC" or "IMSA"), for a class that races more
    /// than one: GT3 starts in the ELMS. Null for the class's usual one. An rFactor 2 calendar's key
    /// builds that calendar.
    /// </param>
    /// <param name="rf2Content">The rFactor 2 folders installed, for an rF2 calendar.</param>
    public static List<Round> DefaultSeason(
        ContentCatalog catalog, string carClass, DriverRating rating,
        IReadOnlyCollection<string> ownedPacks, LmuInstall? install = null, bool fullWec = false, string? championship = null,
        IReadOnlyCollection<string>? rf2Content = null)
    {
        if (IsRf2(championship))
            return Number(Rf2Events(catalog, championship!, rf2Content).Select(e => RoundFor(catalog, e, carClass, rating)));
        if (IsRaceRoom(championship))
            return Number(RaceRoomEvents(catalog, championship!, ownedPacks).Select(e => RoundFor(catalog, e, carClass, rating)));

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
            MinimumDriveShare = Features.AiDriverSwaps && e.Sim == Sim.Lmu ? RaceFormats.MinimumDriveShare(carClass, rating, e.Hours) : 0,
            Sim = e.Sim,
            RaceLaps = e.Laps,
        };
        ApplyLength(round, minutes ?? e.Minutes, carClass);
        return round;
    }

    /// <summary>Sets the race length and recalculates Time Scale, Fuel Usage, Tyre Wear and stints to fit.</summary>
    /// <param name="carClass">The class the round is raced in: how long its tank lasts here sets the Fuel Usage.</param>
    /// <param name="fuel">1.5: the Fuel Usage the player picked for more or fewer stops; null for the usual plan.</param>
    public static void ApplyLength(Round round, int? minutes, string carClass = "", int? fuel = null)
    {
        if (round.Sim != Sim.Lmu)
        {
            // rF2's sprints run at real time on a full tank, with no pit plan to fit.
            round.RaceMinutes = minutes ?? round.RaceMinutes;
            round.TimeScale = 1;
            round.FuelMultiplier = 1;
            round.TireMultiplier = 1;
            round.Stints = 1;
            // RaceRoom starts every race with fuel use and tire wear off; a sprint doesn't need them.
            if (round.Sim == Sim.RaceRoom) round.FuelMultiplier = round.TireMultiplier = 0;
            return;
        }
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
