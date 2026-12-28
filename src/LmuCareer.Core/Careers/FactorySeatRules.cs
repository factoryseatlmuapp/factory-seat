using LmuCareer.Core.Content;
using LmuCareer.Core.Drivers;

namespace LmuCareer.Core.Careers;

/// <summary>
/// What a Factory Seat career adds to the shared season engine. Results decide the step up a tier,
/// not a reputation total: meet the team's target and the next tier calls. The slower paces hold a
/// driver in a tier until they've raced its different series, but never make them repeat one, and
/// the top tier still asks for a proven reputation. Reputation picks which teams call.
/// </summary>
public static class FactorySeatRules
{
    /// <summary>
    /// Whether the player can race a series: an LMU one of today, and for IMSA, enough of its
    /// events owned for a season. A stand-in only while the series it stands in for can't be raced.
    /// An rFactor 2 one with rF2 installed, a car for it and enough of its tracks for a season; a
    /// RaceRoom one with RaceRoom installed, a car and enough tracks owned (its free content always is).
    /// </summary>
    public static bool Playable(SeriesInfo s, Career career, TierLadder ladder, ContentCatalog catalog)
    {
        if (s.Era != Era.Modern) return false;
        if (s.Sim == Sim.Rf2)
            return career.Rf2Content is { } installed
                && CalendarBuilder.Rf2Events(catalog, s.Championship ?? "", installed).Count >= CalendarBuilder.Rf2MinRounds
                && catalog.Cars.Any(c => c.Class == s.CarClass && Progression.CanOffer(c, career, null));
        if (s.Sim == Sim.RaceRoom)
            return career.RaceRoom
                && CalendarBuilder.RaceRoomEvents(catalog, s.Championship ?? "", career.OwnedContent).Count >= CalendarBuilder.Rf2MinRounds
                && catalog.Cars.Any(c => c.Class == s.CarClass && Progression.CanOffer(c, career, null));
        if (s.Sim != Sim.Lmu) return false;
        if (s.StandIn is { } standIn) return ladder.Get(standIn) is not { } target || !Playable(target, career, ladder, catalog);
        return s.Championship != Imsa.Championship
            || Imsa.Calendar(catalog, s.CarClass, career.Rating, career.OwnedContent).Count >= Imsa.MinRounds;
    }

    private static string? BrandOf(CareerCar car, ContentCatalog catalog) =>
        (catalog.Car(car.Folder) ?? catalog.CarByType(car.CarType))?.Brand;

    /// <summary>
    /// The series a seat is in, from its class, the championship its rounds are from and, for GT3
    /// in IMSA, whether the team is the make's GTD Pro one. Stand-ins are only ever picked by name.
    /// </summary>
    public static SeriesInfo? Infer(string carClass, string championship, string teamName, string? brand, TierLadder ladder)
    {
        var matches = ladder.Series.Where(s => s.StandIn is null && s.CarClass.Equals(carClass, StringComparison.OrdinalIgnoreCase)).ToList();
        if (matches.Count <= 1) return matches.FirstOrDefault();
        var here = matches.Where(s => s.Championship == championship).ToList();
        if (here.Count == 0) here = matches.Where(s => s.Championship == Championships.Wec).DefaultIfEmpty(matches[0]).ToList();
        return here.Count == 1 ? here[0] : here.FirstOrDefault(s => s.Factory == ImsaGt.IsProSeat(teamName, brand)) ?? here[0];
    }

    /// <summary>The championship a season's own rounds are from: the ELMS if any are, IMSA if all are, else the WEC.</summary>
    private static string ChampionshipOf(Season season, ContentCatalog catalog)
    {
        var rounds = season.ChampionshipRounds.ToList();
        if (rounds.Any(r => Championships.Of(r, catalog) == Championships.Elms)) return Championships.Elms;
        return rounds.Count > 0 && rounds.All(r => Imsa.IsImsa(r, catalog)) ? Imsa.Championship : Championships.Wec;
    }

    /// <summary>The series of the season's own championship: the one its deal names, or else worked out from its rounds.</summary>
    public static SeriesInfo? SeriesOf(Season season, TierLadder ladder, ContentCatalog catalog)
    {
        if (season.Contract?.SeriesId is { Length: > 0 } id && ladder.Get(id) is { } named) return named;
        var team = season.Contract?.TeamName is { Length: > 0 } contracted ? contracted : season.Car.TeamName;
        return Infer(season.Car.CarClass, ChampionshipOf(season, catalog), team, BrandOf(season.Car, catalog), ladder);
    }

    /// <summary>The series of IMSA raced beside the season's own, or null.</summary>
    public static SeriesInfo? SideSeries(Season season, TierLadder ladder, ContentCatalog catalog) =>
        season.Series.FirstOrDefault(s => s.Id == Imsa.Id) is { } side
            ? Infer(side.Car.CarClass, Imsa.Championship, side.Contract?.TeamName ?? side.Car.TeamName, BrandOf(side.Car, catalog), ladder)
            : null;

    /// <summary>The series a round counts for: IMSA's beside the season, or the season's own.</summary>
    public static SeriesInfo? SeriesOf(Season season, Round round, TierLadder ladder, ContentCatalog catalog) =>
        round.SeriesId == Imsa.Id ? SideSeries(season, ladder, catalog) : SeriesOf(season, ladder, catalog);

    /// <summary>Every series the season is raced in.</summary>
    public static IEnumerable<SeriesInfo> SeriesIn(Season season, TierLadder ladder, ContentCatalog catalog) =>
        new[] { SeriesOf(season, ladder, catalog), SideSeries(season, ladder, catalog) }.OfType<SeriesInfo>().DistinctBy(s => s.Id);

    /// <summary>
    /// Where the season puts the driver on the ladder: its highest series. A factory GT deal of WEC
    /// and GTD Pro is a GTD Pro season.
    /// </summary>
    public static SeriesInfo? Current(Season season, TierLadder ladder, ContentCatalog catalog) =>
        SeriesIn(season, ladder, catalog).OrderByDescending(s => s.Tier).FirstOrDefault();

    /// <summary>The different series of a tier the career has raced, this season included.</summary>
    public static IReadOnlySet<string> RacedIn(Career career, Tier tier, TierLadder ladder, ContentCatalog catalog) =>
        career.PastSeasons.Append(career.CurrentSeason)
            .SelectMany(s => SeriesIn(s, ladder, catalog))
            .Where(s => s.Tier == tier)
            .Select(s => s.Id)
            .ToHashSet();

    /// <summary>
    /// For LMP2's season: race the WEC when the ELMS is done and the WEC isn't, so a held driver
    /// sees the tier's other series and doesn't repeat one.
    /// </summary>
    public static bool SuggestFullWec(Career career, string carClass, TierLadder ladder, ContentCatalog catalog)
    {
        if (career.Kind != CareerKind.FactorySeat || !carClass.Equals(LmuLadder.Lmp2, StringComparison.OrdinalIgnoreCase)) return false;
        var raced = RacedIn(career, Tier.Advanced, ladder, catalog);
        return raced.Contains("lmu-elms-lmp2") && !raced.Contains("lmu-wec-lmp2");
    }

    /// <summary>
    /// Whether the pace still holds the driver in their tier: fewer of its series raced than the pace
    /// asks for, counting only the ones in their discipline there are to race.
    /// </summary>
    public static bool Held(Career career, Pace pace, SeriesInfo current, TierLadder ladder, ContentCatalog catalog)
    {
        var need = HeldNeed(career, pace, current, ladder, catalog);
        // As many seasons in one series also do: turning down the tier's other seats never leaves a driver stuck.
        return RacedIn(career, current.Tier, ladder, catalog).Count < need && SeasonsAt(career, current.Tier, ladder, catalog) < need;
    }

    /// <summary>How many of the tier's series the pace asks for, never more than the driver can race.</summary>
    public static int HeldNeed(Career career, Pace pace, SeriesInfo current, TierLadder ladder, ContentCatalog catalog) =>
        Math.Min(FactorySeatTuning.HeldSeries(pace),
            ladder.Series.Count(s => s.Tier == current.Tier && s.Discipline == current.Discipline && Playable(s, career, ladder, catalog)));

    /// <summary>Seasons raced at a tier, this one included.</summary>
    public static int SeasonsAt(Career career, Tier tier, TierLadder ladder, ContentCatalog catalog) =>
        career.PastSeasons.Append(career.CurrentSeason).Count(s => Current(s, ladder, catalog)?.Tier == tier);

    /// <summary>Whether the season is at the top of the ladder, where the only way on is another of its series.</summary>
    public static bool AtTop(Career career, TierLadder ladder, ContentCatalog catalog) =>
        career.Kind == CareerKind.FactorySeat && Current(career.CurrentSeason, ladder, catalog)?.Tier == Tier.Expert;

    /// <summary>
    /// The tier's other series a team could call from, the ones not raced yet first. At the top they
    /// come from every discipline; a factory seat is the make's to offer (<see cref="BrandCalls"/>).
    /// </summary>
    public static List<SeriesInfo> OtherSeries(Career career, SeriesInfo current, TierLadder ladder, ContentCatalog catalog, Random random)
    {
        var raced = RacedIn(career, current.Tier, ladder, catalog);
        return ladder.Series
            .Where(s => s.Tier == current.Tier && s.Id != current.Id && s.StandIn is null
                && (s.Discipline == current.Discipline || (current.Tier == Tier.Expert && !s.Factory))
                && Playable(s, career, ladder, catalog))
            .OrderBy(s => raced.Contains(s.Id) ? 1 : 0).ThenBy(_ => random.Next())
            .ToList();
    }

    /// <summary>
    /// A driver the pace holds, or one at the top, hears from the tier's other series: that's the
    /// way on. Up to two teams, from different series.
    /// </summary>
    public static void SidewaysCalls(Career career, List<TeamOffer> offers, TierLadder ladder, ContentCatalog catalog, LmuInstall? install, Random random)
    {
        var season = career.CurrentSeason;
        if (season.Review is not { } review || Current(season, ladder, catalog) is not { } current) return;
        var added = 0;
        foreach (var series in OtherSeries(career, current, ladder, catalog, random))
        {
            if (added == 2) break;
            // A class raced in several series (GT3: ELMS, WEC, GTD) can't tell which an offer is for yet, so it doesn't count.
            var shared = ladder.Series.Count(s => s.CarClass.Equals(series.CarClass, StringComparison.OrdinalIgnoreCase)) > 1;
            if (!shared && offers.Any(o => o.CarClass.Equals(series.CarClass, StringComparison.OrdinalIgnoreCase))) continue;
            // GTD isn't the factory teams' class: they race GT3 in IMSA as GTD Pro.
            var gtd = series.Championship == Imsa.Championship && !series.Factory && series.CarClass.Equals(LmuLadder.Gt3, StringComparison.OrdinalIgnoreCase);
            var seats = RealLineups.Teams(catalog, career)
                .Where(t => t.Class.Equals(series.CarClass, StringComparison.OrdinalIgnoreCase)
                    && !MidSeason.MovedOn(career, t)
                    && !offers.Any(o => o.TeamName.Equals(t.Name, StringComparison.OrdinalIgnoreCase) && o.CarClass == t.Class)
                    && !(gtd && ImsaGt.IsProSeat(t.Name, t.Cars.Select(catalog.Car).OfType<CarInfo>().FirstOrDefault()?.Brand)))
                .Select(t => (Team: t, Car: t.Cars.Select(catalog.Car).OfType<CarInfo>().FirstOrDefault(c => Progression.CanOffer(c, career, install))
                    ?? catalog.Cars.FirstOrDefault(c => c.Class == t.Class && Progression.CanOffer(c, career, install))))
                .Where(x => x.Car is not null)
                .OrderBy(x => x.Team.Tier).ThenBy(_ => random.Next())
                .ToList();
            if (seats.Count == 0) continue;
            // A strong season gets the better teams' attention; a missed target only the smallest teams'.
            var smallest = seats.Where(x => x.Team.Tier == seats.Max(s => s.Team.Tier)).ToList();
            var (team, car) = review.TargetMet ? seats[0] : smallest[random.Next(smallest.Count)];
            var reason = review.TargetMet
                // The card reads "They noticed {reason}."
                ? Phrase.Of("your results, and want you in {series}", ("series", series.Name))
                : Phrase.Of("you're free, and have a {series} seat open", ("series", series.Name));
            var offer = new TeamOffer
            {
                Id = $"s{season.Number}-side{added + 1}",
                Kind = OfferKind.Move,
                TeamName = team.Name,
                CarClass = team.Class,
                CarFolder = car!.Folder,
                Tier = team.Tier,
                TargetPosition = Progression.TargetFor(team.Tier),
                Numbers = team.Numbers,
                Reason = reason.ToString(),
                ReasonText = reason,
            };
            Negotiation.Open(offer, Negotiation.Leverage(offer.TargetPosition, review.ChampionshipPosition), random, !career.NoLmu);
            offers.Add(offer);
            added++;
        }
    }

    /// <summary>
    /// The series a team from the tier above calls from after this season, or null when the season
    /// doesn't earn a step up: the team's target missed, the pace still holding the driver, no car
    /// they own up there, or the top tier's reputation not yet reached.
    /// </summary>
    public static SeriesInfo? StepUp(Career career, Pace pace, TierLadder ladder, ContentCatalog catalog, Func<string, bool> drivable)
    {
        if (career.CurrentSeason.Review is not { TargetMet: true }) return null;
        return NextUp(career, pace, ladder, catalog, drivable);
    }

    /// <summary>
    /// The series a step up leads to as the season stands, results aside: the tier above in the
    /// discipline, once the pace lets the driver go and, for the top tier, the reputation is there.
    /// </summary>
    public static SeriesInfo? NextUp(Career career, Pace pace, TierLadder ladder, ContentCatalog catalog, Func<string, bool> drivable)
    {
        var season = career.CurrentSeason;
        if (Current(season, ladder, catalog) is not { } current) return null;
        var above = ladder.Series.Where(s => s.Discipline == current.Discipline && s.Tier == current.Tier + 1
            && Playable(s, career, ladder, catalog) && drivable(s.CarClass)).ToList();
        // Any class of that tier can be the one that calls, the same one all season: IndyCar one year,
        // Formula E another. They stay in the first one's sim, so LMU's own ladder leads on to LMU.
        var classes = above.Where(s => s.Sim == above[0].Sim && s.Era == above[0].Era).DistinctBy(s => s.CarClass).ToList();
        var up = classes.Count == 0 ? null : classes[new Random(Progression.Seed(career) ^ 0x57E9).Next(classes.Count)];
        if (up is null || Held(career, pace, current, ladder, catalog)) return null;
        if (up.Tier == Tier.Expert && career.Reputation < FactorySeatTuning.TopTierReputation) return null;
        return up;
    }

    /// <summary>
    /// Makes a freshly built career a Factory Seat one for this driver. A new driver starts in the
    /// ladder's start tier, in GT or prototypes; one carried over from LMU brings the reputation they
    /// earned, which teams in another discipline see at a discount.
    /// </summary>
    /// <summary>
    /// The series a new driver can start in: the lowest tier with something to race. LMU counts
    /// whatever's owned (the alpha's start); another sim only when it can be raced.
    /// </summary>
    public static List<SeriesInfo> StartSeries(Career career, TierLadder ladder, ContentCatalog catalog)
    {
        bool Startable(SeriesInfo s) => s.StandIn is null && (s.Sim == Sim.Lmu || Playable(s, career, ladder, catalog));
        var start = ladder.StartTier(Startable);
        return ladder.InTier(start, Startable).Where(s => s.Era == Era.Modern).ToList();
    }

    public static void Begin(Career career, Driver driver, TierLadder ladder, ContentCatalog catalog)
    {
        var series = SeriesOf(career.CurrentSeason, ladder, catalog)
            ?? throw new PlayerError("Factory Seat doesn't race that class yet.");
        if (driver.CarriedFrom is null && driver.Record.Count == 0)
        {
            var starts = StartSeries(career, ladder, catalog);
            if (!starts.Any(s => s.Tier == series.Tier)) throw new PlayerError("A new driver starts in {series}.", ("series", string.Join(" or ", starts.Select(s => s.Name))));
        }
        career.Kind = CareerKind.FactorySeat;
        career.DriverId = driver.Id;
        career.DriverName = driver.Name;
        career.Nationality = driver.Nationality;
        career.Reputation = driver.ReputationSeenBy(series.Discipline);
        career.Rating = Progression.RatingFor(career.Reputation);
        if (career.CurrentSeason.Contract is { } contract) contract.SeriesId = series.Id;
        MarkGtClasses(career.CurrentSeason, ladder, catalog);
    }

    /// <summary>
    /// A season signed from an offer: its deal names the seat's series, and its IMSA GT3 rounds their
    /// class. Crossing between GT and prototypes, the new teams see the driver's reputation as a
    /// team in that discipline would: their own there, or half their best elsewhere. A make's
    /// factory driver moving between its top GT seat and its Hypercar keeps all of it.
    /// </summary>
    public static void Signed(Career career, Season finished, Season season, TeamOffer offer, Driver? driver, TierLadder ladder, ContentCatalog catalog)
    {
        if (season.Contract is { } contract && offer.SeriesId is { Length: > 0 } id) contract.SeriesId = id;
        MarkGtClasses(season, ladder, catalog);

        if (Current(finished, ladder, catalog) is not { } from || Current(season, ladder, catalog) is not { } to || from.Discipline == to.Discipline) return;
        if (FactoryMove(from, to, BrandOf(finished.Car, catalog), BrandOf(season.Car, catalog))) return;
        career.Reputation = SeenAcross(career, driver, from.Discipline, to.Discipline);
        career.Rating = Progression.RatingFor(career.Reputation);
    }

    private static decimal SeenAcross(Career career, Driver? driver, Discipline from, Discipline to) =>
        Driver.SeenBy(new Dictionary<Discipline, decimal>(driver?.Reputation ?? []) { [from] = career.Reputation }, to);

    /// <summary>
    /// What signing an offer in another discipline does to the driver's reputation, as it stands now,
    /// so its card can say so first. Null when the seat is in the same discipline, or a make's own move.
    /// </summary>
    public static DisciplineMove? Crossing(Career career, TeamOffer offer, Driver? driver, TierLadder ladder, ContentCatalog catalog)
    {
        if (career.Kind != CareerKind.FactorySeat || Current(career.CurrentSeason, ladder, catalog) is not { } from) return null;
        var brand = catalog.Car(offer.CarFolder)?.Brand;
        // A mid-season offer's series is only settled at the review; its class already says the discipline.
        var to = SeatsOf(offer, ladder, catalog).FirstOrDefault()
            ?? ladder.Series.Where(s => s.CarClass.Equals(offer.CarClass, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(s => s.Factory == ImsaGt.IsProSeat(offer.TeamName, brand))
                .FirstOrDefault();
        if (to is null || to.Discipline == from.Discipline || FactoryMove(from, to, BrandOf(career.CurrentSeason.Car, catalog), brand)) return null;
        return new DisciplineMove(to.Discipline, career.Reputation, SeenAcross(career, driver, from.Discipline, to.Discipline));
    }

    /// <summary>A make's top GT seat and its Hypercar are the same level: its drivers move between them either way.</summary>
    private static bool FactoryMove(SeriesInfo from, SeriesInfo to, string? fromBrand, string? toBrand) =>
        from.Tier == Tier.Expert && to.Tier == Tier.Expert && fromBrand is not null && fromBrand == toBrand;

    /// <summary>
    /// The make calls its own factory drivers first. After a season in its top GT seat that met the
    /// target, its Hypercar team offers a seat; a Hypercar driver whose season fell short, and now
    /// and then one whose season didn't, is offered its GTD Pro seat. Offered ahead of everyone but
    /// the current team.
    /// </summary>
    public static void BrandCalls(Career career, List<TeamOffer> offers, TierLadder ladder, ContentCatalog catalog, LmuInstall? install, Random random)
    {
        var season = career.CurrentSeason;
        if (season.Review is not { } review || Current(season, ladder, catalog) is not { Tier: Tier.Expert } current) return;
        if (BrandOf(season.Car, catalog) is not { } brand) return;

        TeamInfo? team;
        CarInfo? car;
        Phrase reason;
        var brandName = catalog.Brand(brand)?.Name ?? brand;
        if (current.Discipline == Discipline.SportsGt)
        {
            if (!review.TargetMet) return;
            (team, car) = catalog.Teams.Where(t => t.Class == LmuLadder.Hyper)
                .Select(t => (Team: t, Car: t.Cars.Select(catalog.Car).OfType<CarInfo>().FirstOrDefault(c => c.Brand == brand && Progression.CanOffer(c, career, install))))
                .Where(x => x.Car is not null)
                .OrderBy(x => x.Team.Tier)
                .FirstOrDefault();
            reason = Phrase.Of("you're a {name} GT factory driver, ready for its Hypercar", ("name", brandName));
        }
        else
        {
            if (review.TargetMet && random.Next(3) != 0) return;
            team = ImsaGt.ProTeam(brand) is { } pro ? catalog.Team(pro, LmuLadder.Gt3) : null;
            car = team?.Cars.Select(catalog.Car).OfType<CarInfo>().FirstOrDefault(c => c.Brand == brand && Progression.CanOffer(c, career, install));
            reason = Phrase.Of("you're a {name} factory driver, and want you in its factory GT team", ("name", brandName));
        }
        if (team is null || car is null || MidSeason.MovedOn(career, team)) return;
        if (offers.Any(o => o.TeamName.Equals(team.Name, StringComparison.OrdinalIgnoreCase) && o.CarClass == team.Class)) return;

        var offer = new TeamOffer
        {
            Id = $"s{season.Number}-brand",
            Kind = OfferKind.Move,
            TeamName = team.Name,
            CarClass = team.Class,
            CarFolder = car.Folder,
            Tier = team.Tier,
            TargetPosition = Progression.TargetFor(team.Tier),
            Numbers = team.Numbers,
            Seasons = 2,
            Reason = reason.ToString(),
            ReasonText = reason,
        };
        Negotiation.Open(offer, Negotiation.Leverage(offer.TargetPosition, review.ChampionshipPosition), random, !career.NoLmu);
        var at = offers.FindIndex(o => o.Kind != OfferKind.ReSign);
        offers.Insert(at < 0 ? offers.Count : at, offer);
    }

    /// <summary>Each IMSA round raced in GT3 counts in GTD Pro or GTD, by the seat it's raced in.</summary>
    public static void MarkGtClasses(Season season, TierLadder ladder, ContentCatalog catalog)
    {
        foreach (var round in season.Rounds.Where(r => !r.Guest && r.Test is null && Imsa.IsImsa(r, catalog)))
        {
            round.GtClass = season.CarFor(round).CarClass.Equals(LmuLadder.Gt3, StringComparison.OrdinalIgnoreCase)
                && SeriesOf(season, round, ladder, catalog) is { Championship: Imsa.Championship } series
                ? series.Factory ? ImsaGt.GtdPro : ImsaGt.Gtd
                : null;
        }
    }

    /// <summary>The series an offer's seat puts the driver in, its highest first: a factory GT deal names two.</summary>
    public static IEnumerable<SeriesInfo> SeatsOf(TeamOffer offer, TierLadder ladder, ContentCatalog catalog)
    {
        if (offer.SeriesId is not { Length: > 0 } id || ladder.Get(id) is not { } main) yield break;
        var side = offer.ImsaTeam.Length > 0
            ? Infer(offer.CarClass, Imsa.Championship, offer.ImsaTeam, catalog.Car(offer.CarFolder)?.Brand, ladder)
            : null;
        if (side is not null && side.Tier > main.Tier) yield return side;
        yield return main;
        if (side is not null && side.Tier <= main.Tier && side.Id != main.Id) yield return side;
    }

    /// <summary>
    /// Names the series of each offer's seat and takes away the ones the ladder doesn't allow: a
    /// different discipline only at the same tier or below, the tier above only from the series
    /// this season earned. GT3 is one class from the ELMS to GTD Pro, so the seat, not the car,
    /// says where an offer stands. IMSA beside a seat stays only at the same tier, except the
    /// factory deal of WEC and GTD Pro. A re-sign, or a deal signed mid-season, always stays, a
    /// re-sign in its own series: the tier's others call for themselves.
    /// </summary>
    public static List<TeamOffer> Seat(Career career, IEnumerable<TeamOffer> offers, SeriesInfo? stepUp, TierLadder ladder, ContentCatalog catalog, Random random)
    {
        var season = career.CurrentSeason;
        if (Current(season, ladder, catalog) is not { } from) return offers.ToList();
        var main = SeriesOf(season, ladder, catalog);
        var all = offers.ToList();
        var kept = new List<TeamOffer>();

        bool Allowed(SeriesInfo to) => TierLadder.CanMove(from, to)
            && (to.Tier <= from.Tier || (stepUp is not null && to.Tier == stepUp.Tier && to.Discipline == stepUp.Discipline));

        foreach (var offer in all)
        {
            var brand = catalog.Car(offer.CarFolder)?.Brand;
            // A deal already signed mid-season stands, like a re-sign.
            var reSign = offer.Kind == OfferKind.ReSign || offer.Early is not null;
            var promotion = offer.Kind == OfferKind.Promotion;
            // A team that signed the player mid-season wanted them now: the pace's hold and the season's
            // step up don't undo a class up already agreed.
            bool Open(SeriesInfo to) => offer.Early is not null ? TierLadder.CanMove(from, to) : Allowed(to);

            // A step up to the top GT seat comes from the make's factory team, whichever of its teams noticed the player.
            if (promotion && stepUp is { Factory: true } && offer.CarClass.Equals(stepUp.CarClass, StringComparison.OrdinalIgnoreCase)
                && !ImsaGt.IsProSeat(offer.TeamName, brand) && ImsaGt.ProTeam(brand) is { } proTeam)
            {
                if (all.Any(o => o != offer && o.TeamName.Equals(proTeam, StringComparison.OrdinalIgnoreCase) && o.CarClass == offer.CarClass)) continue;
                if (catalog.Team(proTeam, offer.CarClass) is { } factory)
                {
                    offer.TeamName = factory.Name;
                    offer.Tier = factory.Tier;
                    offer.Numbers = factory.Numbers;
                    offer.TargetPosition = Progression.TargetFor(factory.Tier);
                }
            }

            var proSeat = ImsaGt.IsProSeat(offer.TeamName, brand);
            var options = ladder.Series
                .Where(s => s.CarClass.Equals(offer.CarClass, StringComparison.OrdinalIgnoreCase) && Playable(s, career, ladder, catalog))
                // The factory team races GT3 in IMSA as GTD Pro, never GTD; only it has the factory seats.
                .Where(s => s.Factory ? proSeat : !(proSeat && s.Championship == Imsa.Championship && s.CarClass == LmuLadder.Gt3))
                .Where(s => promotion ? Open(s) : s.Tier <= from.Tier && (reSign || Allowed(s)))
                .ToList();
            if (options.Count == 0)
            {
                // Nothing playable fits: a deal that stands still needs a series of its own class, never the old seat's.
                var fallback = main is not null && main.CarClass.Equals(offer.CarClass, StringComparison.OrdinalIgnoreCase) ? main
                    : ladder.Series.FirstOrDefault(s => s.StandIn is null && s.CarClass.Equals(offer.CarClass, StringComparison.OrdinalIgnoreCase));
                if (reSign && fallback is not null) { offer.SeriesId = fallback.Id; kept.Add(offer); }
                continue;
            }

            // The highest tier on offer, and in it a series the driver hasn't raced before one they have.
            var tier = options.Max(s => s.Tier);
            var raced = RacedIn(career, tier, ladder, catalog);
            var seat = options.Where(s => s.Tier == tier)
                .OrderBy(s => reSign && s.Id == main?.Id ? 0 : 1)
                .ThenBy(s => raced.Contains(s.Id) ? 1 : 0)
                .ThenBy(s => s.Id == stepUp?.Id ? 0 : 1)
                .FirstOrDefault();
            if (seat is null) continue;

            offer.SeriesId = seat.Id;
            // Only a higher tier is a step up: the LMU doors (reputation, factory driver) call at any tier.
            if (promotion && seat.Tier <= from.Tier) offer.Kind = OfferKind.Move;
            offer.Lateral = !reSign && seat.Tier == from.Tier && seat.Id != main?.Id;
            if (seat.Factory && seat.Championship == Imsa.Championship)
            {
                // The factory deal: GTD Pro alone, or with the team's WEC seat beside it.
                var wec = ladder.Series.FirstOrDefault(s => s.Championship == Championships.Wec && s.StandIn is null && !s.Factory
                        && s.CarClass.Equals(offer.CarClass, StringComparison.OrdinalIgnoreCase) && Playable(s, career, ladder, catalog));
                var withWec = reSign ? SideSeries(season, ladder, catalog)?.Id == seat.Id : random.Next(2) == 0;
                if (wec is not null && withWec)
                {
                    offer.SeriesId = wec.Id;
                    offer.ImsaTeam = offer.TeamName;
                }
                else offer.ImsaTeam = "";
            }
            else if (seat.Championship == Imsa.Championship)
            {
                offer.ImsaTeam = "";
            }
            else if (offer.ImsaTeam.Length > 0
                && (Infer(offer.CarClass, Imsa.Championship, offer.ImsaTeam, brand, ladder) is not { } side
                    || side.Tier != seat.Tier || !Playable(side, career, ladder, catalog)))
            {
                offer.ImsaTeam = "";
            }

            if (reSign || SeatsOf(offer, ladder, catalog).All(Allowed)) kept.Add(offer);
        }
        return kept;
    }
}

/// <summary>An offer in another discipline: the reputation the driver has, and what teams there make of it.</summary>
public sealed record DisciplineMove(Discipline To, decimal Before, decimal After);
