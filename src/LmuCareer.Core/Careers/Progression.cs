using LmuCareer.Core.Content;
using LmuCareer.Core.Results;
using LmuCareer.Core.Scoring;

namespace LmuCareer.Core.Careers;

/// <summary>
/// The off-season: a finished season is reviewed, reputation moves, and teams make offers for the
/// next one. Moving up the ladder (LMGT3, LMP3, LMP2, Hypercar) only ever happens through an offer.
/// </summary>
public static class Progression
{
    /// <summary>The target for a season raced without a contract: top six in the class standings.</summary>
    public const int DefaultTarget = 6;

    /// <summary>A season of this many rounds counts in full; shorter ones count pro rata.</summary>
    public const int FullSeasonRounds = 6;

    /// <summary>Reputation drifts: one season moves it at most this far up or down.</summary>
    public const decimal MaxGain = 25;
    public const decimal MaxLoss = 12;

    /// <summary>A season started on 1.5's reputation rules gets this in <see cref="Season.ReputationRules"/>.</summary>
    public const int CurrentReputationRules = 1;

    /// <summary>2.0: a Factory Seat season's rules: gentler gains for the longer climb, and a floor for rookies.</summary>
    public const int ClimbReputationRules = 2;

    /// <summary>2.0: what a Factory Seat season's gains count for.</summary>
    public const decimal ClimbGainScale = 0.8m;

    /// <summary>2.0: below this reputation a season never goes backward.</summary>
    public const decimal RookieFloor = 10;

    /// <summary>2.0: what each race finished is worth to a driver below <see cref="RookieFloor"/>.</summary>
    public const decimal SeatTimePerRace = 0.1m;

    /// <summary>The reputation rules a new season of this career starts on.</summary>
    public static int ReputationRulesFor(Career career) =>
        career.Kind == CareerKind.FactorySeat ? ClimbReputationRules : CurrentReputationRules;

    /// <summary>1.5: a race this long or longer counts in full; shorter ones count pro rata (anti-farm).</summary>
    public const int FullLengthMinutes = 45;

    /// <summary>1.5: a win at a Triple Crown race run at least this long pays <see cref="TripleCrownWin"/>.</summary>
    public const int TripleCrownMinutes = 360;
    public const decimal TripleCrownWin = 10;
    public static readonly IReadOnlySet<string> TripleCrownEvents = new HashSet<string> { "le-mans-24", "daytona-24", "sebring-12", "sebring-1000" };

    /// <summary>
    /// 1.5: how strong the team is, as its opening offer on both modifiers: front-runner ×1.3,
    /// midfield ×1.1, back-marker ×1.0.
    /// </summary>
    public static decimal Prestige(int tier) => tier switch
    {
        1 => 1.3m,
        2 => 1.1m,
        _ => 1.0m,
    };

    /// <summary>1.5: the most a season can cost: 12 × the team's prestige (16 / 13 / 12). There's no gain cap.</summary>
    public static decimal LossLimit(int tier) => Math.Round(MaxLoss * Prestige(tier), MidpointRounding.AwayFromZero);

    /// <summary>The gain and loss modifiers a deal runs on: negotiated, or else the team's prestige.</summary>
    public static (decimal Gain, decimal Loss) Modifiers(Contract? contract)
    {
        var opening = Prestige(contract?.Tier ?? 2);
        return (contract?.GainModifier ?? opening, contract?.LossModifier ?? opening);
    }

    /// <summary>1.5: the share of a race's reputation it pays: min(1, minutes ÷ 45). Unknown length counts in full.</summary>
    public static decimal LengthFactor(Round round) =>
        round.RaceMinutes <= 0 ? 1 : Math.Min(1m, round.RaceMinutes / (decimal)FullLengthMinutes);

    /// <summary>1.5: a class win at Daytona, Sebring or Le Mans in a race run 6 hours or more.</summary>
    public static bool TripleCrown(Round round, ScoredEntry me) =>
        me.ClassRank == 1 && round.RaceMinutes >= TripleCrownMinutes && TripleCrownEvents.Contains(round.EventId);

    /// <summary>Strong LMP3 or LMP2 seasons a Hypercar team wants to see first.</summary>
    public const int PrototypeSeasonsForHypercar = 2;

    public static IReadOnlyList<string> Ladder => LmuLadder.Classes;

    public static IReadOnlyList<string> LadderFor(CareerPath? path) => LmuLadder.For(path);

    public const decimal LoyaltyHypercarAt = LmuLadder.LoyaltyHypercarAt;

    public const decimal ReputationHypercarAt = LmuLadder.ReputationHypercarAt;

    /// <summary>A team of a make or outfit the player is loyal to is this many times as likely to call.</summary>
    public const int LoyalWeight = 3;

    public static decimal Threshold(string carClass) => LmuLadder.Threshold(carClass);

    /// <summary>Front-running teams expect a top-three season, midfield teams top six, the rest top ten.</summary>
    public static int TargetFor(int tier) => tier switch
    {
        1 => 3,
        2 => DefaultTarget,
        _ => 10,
    };

    /// <summary>The best tier of team in a class that will talk to a driver with this reputation.</summary>
    public static int BestTier(decimal reputation, string carClass) => carClass == LmuLadder.Gte
        // GTE Classic: the factory (Pro) teams want an established name.
        ? reputation >= GteProAt ? 1 : reputation >= 10 ? 2 : 3
        : (reputation - Threshold(carClass)) switch
        {
            >= 25 => 1,
            >= 10 => 2,
            _ => 3,
        };

    /// <summary>GTE Classic: the reputation a factory (Pro) team looks for. An Am title also earns a Pro call.</summary>
    public const decimal GteProAt = 35;

    public static DriverRating RatingFor(decimal reputation) => reputation switch
    {
        >= 70 => DriverRating.Platinum,
        >= 40 => DriverRating.Gold,
        _ => DriverRating.Silver,
    };

    /// <summary>
    /// Reviews the finished current season and makes the offers for the next, once: a season
    /// already reviewed is left as it is, so reopening the off-season never moves reputation twice.
    /// </summary>
    /// <returns>True when this call did the review (the career needs saving).</returns>
    /// <param name="pace">A Factory Seat career's pace, from its driver; its offers follow the tier ladder.</param>
    public static bool EndSeason(Career career, ContentCatalog catalog, LmuInstall? install, int? seed = null, Drivers.Pace? pace = null)
    {
        var season = career.CurrentSeason;
        if (!season.IsFinished) throw new InvalidOperationException("The season isn't over yet.");
        if (season.Review is not null) return false;

        if (career.ChampionshipOnly)
        {
            // The championship and the target, nothing paid: there's no reputation to move, and the
            // next season is the player's to pick.
            var review = Review(season, career.Reputation);
            review.Items = [];
            review.ReputationAfter = review.ReputationBefore;
            season.Review = review;
            career.Offers = [];
            return true;
        }

        season.Review = Review(season, career.Reputation);
        career.Reputation = season.Review.ReputationAfter;
        career.Rating = RatingFor(career.Reputation);
        Loyalties.AfterSeason(career, catalog);
        MidSeason.CloseSeason(career);
        if (career.Kind == CareerKind.FactorySeat)
        {
            var stepUp = FactorySeatRules.StepUp(career, pace ?? Drivers.Pace.ProperCareer, TierLadder.Default, catalog,
                c => catalog.Cars.Any(car => car.Class == c && CanOffer(car, career, install)));
            career.Offers = MakeOffers(career, catalog, install, new Random(seed ?? Seed(career)), stepUp?.CarClass ?? "").ToList();
            // A deal signed mid-season is the only one on the table.
            var signed = MidSeason.SignedEarly(career) is not null;
            if (!signed) FactorySeatRules.BrandCalls(career, career.Offers, TierLadder.Default, catalog, install, new Random((seed ?? Seed(career)) ^ 0xB4A2));
            AddImsa(career, catalog, install, new Random((seed ?? Seed(career)) ^ 0x1A5A));
            var held = FactorySeatRules.Current(season, TierLadder.Default, catalog) is { } current
                && FactorySeatRules.Held(career, pace ?? Drivers.Pace.ProperCareer, current, TierLadder.Default, catalog);
            // At the top the other series call every season, but a deal still running holds the driver.
            var free = FactorySeatRules.AtTop(career, TierLadder.Default, catalog)
                && (!career.Offers.Any(o => o.UnderContract) || Negotiation.Holds(season, Perk.ReleaseClause));
            if ((held || free) && !signed) FactorySeatRules.SidewaysCalls(career, career.Offers, TierLadder.Default, catalog, install, new Random((seed ?? Seed(career)) ^ 0x51DE));
            career.Offers = FactorySeatRules.Seat(career, career.Offers, stepUp, TierLadder.Default, catalog, new Random((seed ?? Seed(career)) ^ 0x5EA7));
            return true;
        }

        career.Offers = MakeOffers(career, catalog, install, new Random(seed ?? Seed(career))).ToList();
        AddImsa(career, catalog, install, new Random((seed ?? Seed(career)) ^ 0x1A5A));
        return true;
    }

    /// <summary>What the season was worth: the championship, the team's target, each race's result and the sponsors' objectives.</summary>
    /// <summary>The review's closing item when the season's change hits its limit.</summary>
    public const string CapUp = "Reputation grows at most {n} a season"; // phrase
    public const string CapDown = "Reputation falls at most {n} a season"; // phrase
    public const string RaceCostsItem = "New Game+: penalties, disqualifications and barrier DNFs"; // phrase
    public const string RookieKept = "Still learning: below reputation {n} a season never costs any"; // phrase

    public const string PrestigeGains = "Team prestige: gains ×{x}"; // phrase
    public const string PrestigeLosses = "Team prestige: losses ×{x}"; // phrase

    private static string Times(decimal x) => x.ToString("0.0#", System.Globalization.CultureInfo.InvariantCulture);

    public static SeasonReview Review(Season season, decimal reputationBefore)
    {
        var carClass = season.Car.CarClass;
        var target = season.Contract?.TargetPosition ?? DefaultTarget;
        var completed = season.ChampionshipRounds.Where(r => r.State == RoundState.Completed && r.Result is not null).ToList();
        var weight = Math.Min(1.0, completed.Count / (double)FullSeasonRounds);

        // 1.5's rules: each race pays by its length, season-long items by the season's average length.
        var white = season.ReputationRules >= CurrentReputationRules;
        var climb = season.ReputationRules >= ClimbReputationRules;
        decimal Length(Round round) => white ? LengthFactor(round) : 1;
        decimal AverageLength(IReadOnlyCollection<Round> rounds) => rounds.Count == 0 ? 1 : rounds.Average(Length);
        var seasonLength = AverageLength(completed);
        var w = (decimal)weight * seasonLength;
        var tier = season.Contract?.Tier ?? 2;
        decimal giantKiller = 0;

        var table = season.Standings().FirstOrDefault(s => s.CarClass.Equals(carClass, StringComparison.OrdinalIgnoreCase));
        var index = table?.Drivers.ToList().FindIndex(d => d.IsPlayer) ?? -1;
        int? position = index >= 0 ? index + 1 : null;

        var items = new List<ReputationItem>();
        void Add(Phrase label, decimal points)
        {
            if (climb && points > 0) points *= ClimbGainScale;
            points = Math.Round(points, 1);
            if (points != 0) items.Add(ReputationItem.For(label, points));
        }

        static decimal ChampionshipPoints(int? position) => position switch
        {
            1 => 12,
            2 => 9,
            3 => 7,
            <= 5 => 4,
            <= 10 => 1,
            _ => -2,
        };

        if (completed.Count > 0)
        {
            Add(position is int p ? Phrase.Of("Championship P{n}", ("n", p)) : Phrase.Of("Not classified in the championship"), w * ChampionshipPoints(position));

            var met = position <= target;
            if (met)
            {
                Add(Phrase.Of("Team target met (top {n})", ("n", target)), 6 * w);
                if (white && tier >= 3)
                {
                    // 1.5: a back-marker's giant-killer bonus is graded, flat (never multiplied by prestige).
                    var bonus = position switch { <= 3 => 8m, <= 5 => 5m, _ when position <= target - 3 => 3m, _ => 0m };
                    giantKiller = Math.Round(bonus * w * (climb ? ClimbGainScale : 1), 1);
                    Add(Phrase.Of("Giant-killer: P{n} with a team expected in the top {target}", ("n", position), ("target", target)), bonus * w);
                }
                else if (position <= target - 3) Add(Phrase.Of("Beat the target by {n} places", ("n", target - position)), 3 * w);
            }
            else
            {
                var missedBy = position is int q ? q - target : int.MaxValue;
                Add(Phrase.Of("Team target missed (top {n})", ("n", target)), (missedBy > 5 ? -10 : -6) * w);
            }
        }

        // A championship raced beside the season's own (IMSA) counts at half the weight.
        foreach (var series in season.Series)
        {
            var seriesCompleted = season.SeriesRounds(series.Id).Where(r => r.State == RoundState.Completed && r.Result is not null).ToList();
            var seriesRounds = seriesCompleted.Count;
            if (seriesRounds == 0) continue;
            var seriesTable = season.Standings(series.Id).FirstOrDefault(s => s.CarClass.Equals(series.Car.CarClass, StringComparison.OrdinalIgnoreCase));
            var seriesIndex = seriesTable?.Drivers.ToList().FindIndex(d => d.IsPlayer) ?? -1;
            int? seriesPosition = seriesIndex >= 0 ? seriesIndex + 1 : null;
            var name = ("series", (object?)series.Name);
            Add(seriesPosition is int sp ? Phrase.Of("{series} championship P{n}", name, ("n", sp)) : Phrase.Of("Not classified in the {series} championship", name),
                Math.Min(1m, seriesRounds / (decimal)FullSeasonRounds) * AverageLength(seriesCompleted) * ChampionshipPoints(seriesPosition) / 2);
        }

        // Each race's result, in either championship. Big events (double points: the 24-hour races) make a name.
        var raced = season.Rounds.Where(r => !r.Guest && r.State == RoundState.Completed && r.Result is not null).ToList();
        var mine = raced.Select(r => (Round: r, Me: r.Result!.Entries.FirstOrDefault(e => e.Entry.IsPlayer)!)).Where(x => x.Me is not null).ToList();
        decimal PerRace(Func<(Round Round, ScoredEntry Me), bool> pick, decimal points) =>
            mine.Where(pick).Sum(x => points * Length(x.Round));
        foreach (var (round, me) in mine.Where(x => x.Me.ClassRank == 1 && (x.Round.PointsWeight >= 2 || (white && TripleCrown(x.Round, x.Me)))))
        {
            if (white && TripleCrown(round, me))
                Add(Phrase.Of("Won the {event} at full distance", ("event", round.EventName)), TripleCrownWin);
            else Add(Phrase.Of("Won the {event}", ("event", round.EventName)), 5 * Length(round));
        }
        bool ClassWin((Round Round, ScoredEntry Me) x) =>
            x.Me.ClassRank == 1 && x.Round.PointsWeight < 2 && !(white && TripleCrown(x.Round, x.Me));
        var wins = mine.Count(ClassWin);
        Add(Phrase.Count(wins, "{n} class win", "{n} class wins"), PerRace(ClassWin, 2));
        var podiums = mine.Count(x => x.Me.ClassRank is 2 or 3);
        Add(Phrase.Count(podiums, "{n} podium", "{n} podiums"), PerRace(x => x.Me.ClassRank is 2 or 3, 1));
        var poles = mine.Count(x => x.Me.ClassPole);
        Add(Phrase.Count(poles, "{n} pole", "{n} poles"), PerRace(x => x.Me.ClassPole, 0.5m));
        var dnfs = mine.Count(x => x.Me.Entry.Status == FinishStatus.Dnf);
        // Team backing (a contract perk): the season's first DNF costs nothing; the team stands by the driver.
        var backed = Negotiation.Holds(season, Perk.TeamBacking)
            ? mine.Where(x => x.Me.Entry.Status == FinishStatus.Dnf).Select(x => x.Round).FirstOrDefault()
            : null;
        Add(Phrase.Count(dnfs, "{n} DNF", "{n} DNFs"), PerRace(x => x.Me.Entry.Status == FinishStatus.Dnf && x.Round != backed, -2));
        if (backed is not null)
            items.Add(ReputationItem.For(Phrase.Of("Team backing: your DNF at the {event} cost nothing", ("event", backed.EventName)), 0));
        var dqs = mine.Count(x => x.Me.Entry.Status == FinishStatus.Dq);
        Add(Phrase.Count(dqs, "{n} disqualification", "{n} disqualifications"), PerRace(x => x.Me.Entry.Status == FinishStatus.Dq, -4));
        var penalties = raced.Sum(r => r.Result!.PlayerPenalties);
        Add(Phrase.Count(penalties, "{n} penalty", "{n} penalties"), raced.Sum(r => -0.5m * r.Result!.PlayerPenalties * Length(r)));
        if (raced.Count >= 3 && dnfs == 0 && dqs == 0 && penalties <= 1) Add(Phrase.Of("Clean season"), 3 * AverageLength(raced));

        // What the player said in interviews, and the bets the next round settled.
        foreach (var item in Paddock.ReviewItems(season)) Add(item.Text!, item.Points * seasonLength);

        // Guest drives sit outside the championship, but a result there gets noticed.
        foreach (var round in season.Rounds.Where(r => r.Guest && r.State == RoundState.Completed && r.Result is not null))
        {
            var me = round.Result!.Entries.FirstOrDefault(e => e.Entry.IsPlayer);
            if (me is null) continue;
            var guestEvent = ("event", (object?)round.EventName);
            var team = ("team", (object?)round.GuestCar?.TeamName);
            var hasTeam = round.GuestCar?.TeamName is { Length: > 0 };
            if (white && TripleCrown(round, me))
            {
                Add(hasTeam ? Phrase.Of("Guest win at full distance: {event} for {team}", guestEvent, team) : Phrase.Of("Guest win at full distance: {event}", guestEvent), TripleCrownWin);
                continue;
            }
            Add(me.ClassRank switch
            {
                1 => hasTeam ? Phrase.Of("Guest win: {event} for {team}", guestEvent, team) : Phrase.Of("Guest win: {event}", guestEvent),
                <= 3 => hasTeam ? Phrase.Of("Guest podium: {event} for {team}", guestEvent, team) : Phrase.Of("Guest podium: {event}", guestEvent),
                not null => Phrase.Of("Guest drive finished: {event}", guestEvent),
                _ => me.Entry.Status == FinishStatus.Dq
                    ? Phrase.Of("Guest drive disqualified: {event}", guestEvent)
                    : Phrase.Of("Guest drive retired: {event}", guestEvent),
            }, me.ClassRank switch
            {
                1 => round.PointsWeight >= 2 ? 6 : 4,
                <= 3 => 2,
                not null => 1,
                _ => me.Entry.Status == FinishStatus.Dq ? -2 : -1,
            } * Length(round));
        }

        // Personal sponsors pay out for a met objective; a missed one costs nothing but is listed.
        foreach (var deal in season.Sponsors)
        {
            var objective = Sponsorship.Describe(deal, season);
            var sponsor = ("sponsor", (object?)deal.Name);
            if (Sponsorship.Progress(season, deal).Status == ObjectiveStatus.Met)
                Add(Phrase.Of("{sponsor}: {objective}", sponsor).With("objective", objective), deal.Reward * seasonLength);
            else items.Add(ReputationItem.For(Phrase.Of("{sponsor}: missed ({objective})", sponsor).With("objective", objective), 0));
            if (deal.RunningLivery)
            {
                var (custom, counted) = Sponsorship.LiveryRounds(season, deal);
                if (Sponsorship.LiveryRun(season, deal))
                    Add(Phrase.Of("Ran the {sponsor} livery ({custom} of {counted} rounds)", sponsor, ("custom", custom), ("counted", counted)), Sponsorship.LiveryBonus * seasonLength);
                else items.Add(ReputationItem.For(Phrase.Of("{sponsor} livery not seen: your custom car ran {custom} of {counted} rounds",
                    sponsor, ("custom", custom), ("counted", counted)), 0));
            }
        }

        decimal change;
        if (white)
        {
            // Team prestige (or the deal's own terms) multiplies the season's gains and losses, rounded
            // to whole points. The giant-killer bonus is flat. No gain cap; the loss limit grows with the team.
            var (gainBy, lossBy) = Modifiers(season.Contract);
            var gains = items.Where(i => i.Points > 0).Sum(i => i.Points) - giantKiller;
            var losses = items.Where(i => i.Points < 0).Sum(i => i.Points);
            var extraGain = Math.Round(gains * (gainBy - 1), MidpointRounding.AwayFromZero);
            var extraLoss = Math.Round(losses * (lossBy - 1), MidpointRounding.AwayFromZero);
            if (extraGain != 0) items.Add(ReputationItem.For(Phrase.Of(PrestigeGains, ("x", Times(gainBy))), extraGain));
            if (extraLoss != 0) items.Add(ReputationItem.For(Phrase.Of(PrestigeLosses, ("x", Times(lossBy))), extraLoss));

            var total = items.Sum(i => i.Points);
            var limit = LossLimit(tier);
            change = Math.Max(total, -limit);
            if (change != total) items.Add(ReputationItem.For(Phrase.Of(CapDown, ("n", limit)), change - total));

            // A rookie still learning keeps what they have, and every race finished teaches a little.
            if (climb && reputationBefore < RookieFloor)
            {
                var finished = mine.Count(x => x.Me.Entry.Status == FinishStatus.Finished);
                var seatTime = Math.Min(SeatTimePerRace * finished, RookieFloor - reputationBefore);
                if (seatTime > 0)
                {
                    items.Add(ReputationItem.For(Phrase.Count(finished, "Seat time: {n} race finished", "Seat time: {n} races finished"), seatTime));
                    change += seatTime;
                }
                if (change < seatTime)
                {
                    items.Add(ReputationItem.For(Phrase.Of(RookieKept, ("n", RookieFloor)), seatTime - change));
                    change = seatTime;
                }
            }
        }
        else
        {
            var total = items.Sum(i => i.Points);
            change = Math.Clamp(total, -MaxLoss, MaxGain);
            if (change != total)
                items.Add(ReputationItem.For(change > 0
                    ? Phrase.Of(CapUp, ("n", MaxGain))
                    : Phrase.Of(CapDown, ("n", MaxLoss)), change - total));
        }

        // New Game+: what the races cost was taken as each was counted, outside the season's limit.
        var raceCosts = season.Rounds.Sum(r => r.Result?.Floor?.ReputationCost ?? 0);
        if (raceCosts > 0) items.Add(ReputationItem.For(Phrase.Of(RaceCostsItem), -raceCosts));

        return new SeasonReview
        {
            ChampionshipPosition = position,
            TargetPosition = target,
            TargetMet = position <= target,
            ReputationBefore = reputationBefore + raceCosts,
            ReputationAfter = Math.Clamp(reputationBefore + change, 0, 100),
            Items = items,
            SeasonWeight = weight,
        };
    }

    /// <summary>
    /// A big win (an event paying 1.5x points or more: Le Mans, Daytona, Qatar, Sebring, Petit) gets
    /// the player noticed: a better team, or one a class up if they're close to its bar, registers
    /// interest and makes an offer at the season's end. At most two teams a season.
    /// </summary>
    /// <returns>The new interest, or null when the result didn't catch anyone's eye.</returns>
    public static TeamInterest? NoticeResult(Career career, Round round, ContentCatalog catalog, LmuInstall? install)
    {
        const int MaxInterest = 2;
        // 1.5: mid-season offers (MidSeason) take over from interest.
        if (career.ChampionshipOnly || MidSeason.Runs(career)) return null;
        var me = round.Result?.Entries.FirstOrDefault(e => e.Entry.IsPlayer);
        if (me?.ClassRank != 1 || round.PointsWeight < 1.5m || career.Interest.Count >= MaxInterest) return null;

        var season = career.CurrentSeason;
        var reputation = career.Reputation;
        var currentClass = career.GteClassic ? LmuLadder.Gte : LmuLadder.On(season.Car.CarClass);
        // GTE Classic has no class up: a big win catches a better GTE team's eye.
        var next = career.GteClassic ? null : NextClass(currentClass, c => catalog.Cars.Any(car => car.Class == c && CanOffer(car, career, install)), career.Path);
        // Close enough to the next class's bar, a team there takes a look; otherwise a better team in the class.
        var carClass = next is not null && reputation >= Threshold(next) - 15 ? next : currentClass;
        var tier = Math.Max(1, BestTier(reputation, carClass) - 1);
        var currentTeam = season.Contract?.TeamName is { Length: > 0 } contracted ? contracted : season.Car.TeamName;

        var random = new Random(Seed(career) ^ round.Number * 104729);
        var pool = RealLineups.Teams(catalog, career)
            .Where(t => t.Class == carClass && t.Tier == tier
                && !(t.Name.Equals(currentTeam, StringComparison.OrdinalIgnoreCase) && t.Class == season.Car.CarClass)
                && !career.Interest.Any(i => i.TeamName == t.Name && i.CarClass == t.Class))
            .Select(t => (Team: t, Car: t.Cars.Count > 0
                ? t.Cars.Select(catalog.Car).OfType<CarInfo>().FirstOrDefault(c => CanOffer(c, career, install))
                : catalog.Cars.FirstOrDefault(c => c.Class == t.Class && CanOffer(c, career, install))))
            .Where(x => x.Car is not null)
            .ToList();
        if (pool.Count == 0) return null;

        var (team, chosen) = pool[random.Next(pool.Count)];
        var interest = new TeamInterest
        {
            TeamName = team.Name,
            CarClass = team.Class,
            CarFolder = chosen!.Folder,
            Tier = team.Tier,
            Numbers = team.Numbers,
        };
        var reason = Phrase.Of("your win at the {event}", ("event", round.EventName));
        interest.Reason = reason.ToString();
        interest.ReasonText = reason;
        career.Interest.Add(interest);
        // A team a class up wants a closer look straight away: a test day in their car.
        if (carClass != currentClass) TestDays.Invite(career, interest, round, catalog, install);
        return interest;
    }

    /// <summary>
    /// Two to five seats for next season, all in cars the player owns: their own team again if the
    /// season went well enough, other teams in the class (better ones as reputation grows), and
    /// seats a step up the ladder once reputation clears the next class's bar.
    /// </summary>
    /// <param name="stepUp">
    /// A Factory Seat career's step up, decided by its ladder: the class the next tier calls from, or
    /// empty for none. Null for an LMU career, whose reputation decides.
    /// </param>
    public static IReadOnlyList<TeamOffer> MakeOffers(Career career, ContentCatalog catalog, LmuInstall? install, Random random, string? stepUp = null)
    {
        var season = career.CurrentSeason;
        var review = season.Review ?? throw new InvalidOperationException("Review the season first.");
        // 1.5: a deal signed early is the only one: announced mid-season, it starts now, on its agreed terms.
        if (MidSeason.SignedEarly(career) is { } early) return [early];
        var reputation = career.Reputation;
        var currentClass = season.Car.CarClass;
        // rF2 and RaceRoom cars carry no type names in the catalog: the folder finds them.
        var currentCar = (season.Car.Folder is { Length: > 0 } folder ? catalog.Car(folder) : null) ?? catalog.CarByType(season.Car.CarType);
        var currentTeam = season.Contract?.TeamName is { Length: > 0 } contracted ? contracted : season.Car.TeamName;

        bool Drivable(CarInfo car) => CanOffer(car, career, install);

        CarInfo? CarFor(TeamInfo team)
        {
            if (team.Cars.Count > 0) return team.Cars.Select(catalog.Car).OfType<CarInfo>().FirstOrDefault(Drivable);
            var any = catalog.Cars.Where(c => c.Class == team.Class && Drivable(c)).ToList();
            return any.Count == 0 ? null : any[random.Next(any.Count)];
        }

        var offers = new List<TeamOffer>();
        TeamOffer Offer(OfferKind kind, TeamInfo team, CarInfo car, int target, string number = "") => new()
        {
            Id = $"s{season.Number}-{offers.Count + 1}",
            Kind = kind,
            TeamName = team.Name,
            CarClass = team.Class,
            CarFolder = car.Folder,
            Tier = team.Tier,
            TargetPosition = target,
            Numbers = team.Numbers,
            CarNumber = number,
        };

        bool IsCurrentTeam(TeamInfo team) =>
            team.Name.Equals(currentTeam, StringComparison.OrdinalIgnoreCase) && team.Class == currentClass;

        // Picks a team of the best tier on offer, else the next tier down, never one already offering.
        // A step up earned is never lost to teams that moved on: a better team takes their place.
        void AddFrom(OfferKind kind, string carClass, int bestTier, int count)
        {
            var tiers = Enumerable.Range(bestTier, 4 - bestTier);
            if (kind == OfferKind.Promotion) tiers = tiers.Concat(Enumerable.Range(1, bestTier - 1).Reverse());
            for (var n = 0; n < count; n++)
            {
                foreach (var tier in tiers)
                {
                    var pool = RealLineups.Teams(catalog, career)
                        .Where(t => t.Class == carClass && t.Tier == tier && !IsCurrentTeam(t) && !MidSeason.MovedOn(career, t)
                            && !offers.Any(o => o.TeamName == t.Name && o.CarClass == t.Class))
                        .Select(t => (Team: t, Car: CarFor(t)))
                        .Where(x => x.Car is not null)
                        .ToList();
                    if (pool.Count == 0) continue;

                    // Teams of a make or outfit the player is loyal to call more often.
                    var loyal = pool.Where(x => IsLoyal(career, x.Team, x.Car!, catalog)).ToList();
                    var draw = loyal.Count == 0 ? pool : pool.Concat(Enumerable.Repeat(loyal, LoyalWeight - 1).SelectMany(l => l)).ToList();
                    var (team, car) = draw[random.Next(draw.Count)];
                    var offer = Offer(kind, team, car!, TargetFor(team.Tier));
                    // Front-running teams and step-up seats often want a longer commitment.
                    if ((team.Tier == 1 || kind == OfferKind.Promotion) && random.Next(2) == 0) offer.Seasons = 2;
                    offers.Add(offer);
                    break;
                }
            }
        }

        // The current team wants the player back unless the season fell well short of its target.
        // A player still under contract stays unless the season went badly enough for the team to
        // let them go; only a step up (or a team that noticed them) can buy them out.
        var underContract = season.Contract?.SeasonsLeft > 1;
        // New Game+: let go mid-season, or a reputation far under the class's bar, and there's no new deal.
        var letGo = career.IsNewGamePlus && (season.Contract?.LetGoAt is not null || Consequences.BelowBar(reputation, currentClass));
        var keeps = !letGo && (underContract
            ? review.ChampionshipPosition <= review.TargetPosition + 4
            : review.TargetMet || review.ChampionshipPosition <= review.TargetPosition + 2);
        if (keeps && currentCar is not null)
        {
            var tier = season.Contract?.Tier ?? 2;
            var team = catalog.Teams.FirstOrDefault(IsCurrentTeam)
                ?? new TeamInfo(currentTeam is { Length: > 0 } ? currentTeam : "Your team", currentClass, [currentCar.Folder], tier, []);
            // After a season well above the target, the team raises its expectations; a contract keeps its terms.
            var target = underContract
                ? season.Contract!.TargetPosition
                : Math.Max(1, Math.Min(TargetFor(tier), (review.ChampionshipPosition ?? TargetFor(tier)) + 2));
            var offer = Offer(OfferKind.ReSign, team with { Tier = tier }, currentCar, target, season.Car.CarNumber);
            offer.UnderContract = underContract;
            // A contract still running keeps its terms, negotiated ones and perks included.
            if (underContract)
            {
                (offer.GainModifier, offer.LossModifier) = Modifiers(season.Contract);
                offer.Perks = [.. season.Contract!.Perks];
            }
            offer.Seasons = underContract ? season.Contract!.SeasonsLeft - 1 : review.TargetMet && random.Next(5) < 2 ? 2 : 1;
            offers.Add(offer);
        }

        var next = career.GteClassic ? null : NextClass(currentClass, c => catalog.Cars.Any(car => car.Class == c && CanOffer(car, career, install)), career.Path);
        var promoted = next is not null && reputation >= Threshold(next)
            && (next != LmuLadder.Hyper || StrongPrototypeSeasons(career) >= PrototypeSeasonsForHypercar);
        if (stepUp is not null)
        {
            next = stepUp.Length > 0 ? stepUp : null;
            promoted = next is not null;
        }

        // Teams that noticed a big result this season make their offer first.
        foreach (var interest in career.Interest)
        {
            if (catalog.Car(interest.CarFolder) is not { } car || !CanOffer(car, career, install)) continue;
            if (offers.Any(o => o.TeamName == interest.TeamName && o.CarClass == interest.CarClass)) continue;
            var team = new TeamInfo(interest.TeamName, interest.CarClass, [car.Folder], interest.Tier, interest.Numbers);
            var offer = Offer(LmuLadder.Above(interest.CarClass, LmuLadder.On(currentClass)) ? OfferKind.Promotion : OfferKind.Move,
                team, car, TargetFor(interest.Tier));
            offer.Reason = interest.Reason;
            offer.ReasonText = interest.ReasonText;
            // Impressing at their test day turns the call into a longer deal.
            if (interest.Tested) offer.Seasons = 2;
            offers.Add(offer);
        }

        // The other roads to Hypercar, from any class. A make or outfit that made the player a
        // factory driver calls first; a big enough reputation gets the smaller teams' attention.
        var doors = 0;
        if (!career.GteClassic && currentClass != LmuLadder.Hyper && catalog.Cars.Any(c => c.Class == LmuLadder.Hyper && Drivable(c)))
        {
            if (reputation >= LoyaltyHypercarAt)
            {
                foreach (var loyalty in career.Loyalty.Where(l => !l.Burned && Loyalties.Stage(l.Points) == LoyaltyStage.FactoryDriver)
                    .OrderByDescending(l => l.Points).Take(2))
                {
                    var seat = RealLineups.Teams(catalog, career)
                        .Where(t => t.Class == LmuLadder.Hyper && !offers.Any(o => o.TeamName == t.Name && o.CarClass == t.Class))
                        .Select(t => (Team: t, Car: CarFor(t)))
                        .Where(x => x.Car is not null && (loyalty.Kind == LoyaltyKind.Brand ? x.Car.Brand == loyalty.Id : x.Team.OutfitId == loyalty.Id))
                        .OrderBy(x => x.Team.Tier)
                        .FirstOrDefault();
                    if (seat.Team is null) continue;
                    var offer = Offer(OfferKind.Promotion, seat.Team, seat.Car!, TargetFor(seat.Team.Tier));
                    var name = loyalty.Kind == LoyaltyKind.Brand ? catalog.Brand(loyalty.Id)?.Name ?? loyalty.Id : seat.Team.Name;
                    var reason = Phrase.Of("you're a {name} factory driver", ("name", name));
                    offer.Reason = reason.ToString();
                    offer.ReasonText = reason;
                    offer.Seasons = 2;
                    offers.Add(offer);
                    doors++;
                }
            }

            if (reputation >= ReputationHypercarAt && !(promoted && next == LmuLadder.Hyper))
            {
                var before = offers.Count;
                AddFrom(OfferKind.Promotion, LmuLadder.Hyper, 2, 1);
                if (offers.Count > before)
                {
                    var reason = Phrase.Of("your reputation");
                    offers[^1].Reason = reason.ToString();
                    offers[^1].ReasonText = reason;
                    offers[^1].ReputationDoor = true;
                    doors++;
                }
            }
        }

        // GTE Classic: an Am title earns a call from a factory (Pro) team, whatever the reputation.
        if (career.GteClassic && review.ChampionshipPosition == 1 && (season.Contract?.Tier ?? 2) > 1
            && !offers.Any(o => o.CarClass == LmuLadder.Gte && o.Tier == 1))
        {
            var before = offers.Count;
            AddFrom(OfferKind.Promotion, LmuLadder.Gte, 1, 1);
            if (offers.Count > before && offers[^1].Tier == 1)
            {
                var reason = Phrase.Of("your GTE Am title");
                offers[^1].Reason = reason.ToString();
                offers[^1].ReasonText = reason;
                doors++;
            }
        }

        // A career whose class isn't on its chosen road gets seats where that road starts.
        var ladder = LadderFor(career.Path);
        if (career.Path is not null && !ladder.Contains(currentClass) && ladder[0] != next)
            AddFrom(OfferKind.Move, ladder[0], BestTier(reputation, ladder[0]), 2);

        // Under contract, the only other calls are step-up seats.
        var ladderClass = career.GteClassic ? LmuLadder.Gte : LmuLadder.On(currentClass);
        // Let go, the calls come from the class the reputation still fits.
        if (letGo) ladderClass = Consequences.ClassAfterLetGo(career, ladderClass);
        // A release clause (a contract perk) opens the door to the class's other teams too.
        var held = underContract && keeps && !Negotiation.Holds(season, Perk.ReleaseClause);
        var moves = held ? 0 : promoted ? 1 : keeps ? 2 : 3;
        // A step up is never forced: a player out of contract always has a seat in their own class.
        var sameClass = offers.Count(o => o.CarClass == ladderClass);
        // A missed target costs the front-runners' attention, whatever the reputation.
        var moveTier = review.TargetMet ? BestTier(reputation, ladderClass) : Math.Max(2, BestTier(reputation, ladderClass));
        AddFrom(OfferKind.Move, ladderClass, moveTier,
            Math.Max(moves > 0 && sameClass == 0 ? 1 : 0, moves - career.Interest.Count - doors));
        if (promoted) AddFrom(OfferKind.Promotion, next!, BestTier(reputation, next!), 2);

        var made = offers.Take(5).ToList();
        OpenTalks(career, made, review);
        return made;
    }

    /// <summary>
    /// 1.5: each fresh offer opens at the team's prestige with its perks, ready to haggle over. A
    /// contract still running keeps its terms. After a season that fell short with only back-marker
    /// seats on the table, it's take one or retire: no haggling.
    /// </summary>
    private static void OpenTalks(Career career, List<TeamOffer> offers, SeasonReview review)
    {
        foreach (var offer in offers.Where(o => !o.UnderContract))
            Negotiation.Open(offer, Negotiation.Leverage(offer.TargetPosition, review.ChampionshipPosition),
                new Random(Seed(career) ^ Negotiation.Hash(offer.Id)), !career.NoLmu);
        foreach (var offer in offers.Where(o => o.UnderContract && o.GainModifier is null))
            offer.GainModifier = offer.LossModifier = Prestige(offer.Tier);

        if (!review.TargetMet && offers.Count > 0 && offers.All(o => o.Tier >= 3))
            foreach (var offer in offers.Where(o => !o.UnderContract)) Negotiation.MakeLastResort(offer);
    }

    /// <summary>Whether the player is loyal to the make or outfit behind a seat: on their radar or better, bridge not burned.</summary>
    private static bool IsLoyal(Career career, TeamInfo team, CarInfo car, ContentCatalog catalog) =>
        Loyalties.Key(team.Class, car.Folder, team.Name, catalog) is { } key
        && Loyalties.Find(career, key.Kind, key.Id) is { Burned: false } loyalty
        && Loyalties.Stage(loyalty.Points) >= LoyaltyStage.OnTheirRadar;

    /// <summary>
    /// Whether a team can offer the player this car: it's installed and in a pack they own, and in a
    /// true-to-life career it raced that year. A car whose pack isn't known yet may not be theirs to
    /// drive, so it's never offered. An rFactor 2 car is the player's when it's installed; a RaceRoom
    /// one when it's free or its pack is ticked (RaceRoom installs every car, owned or not).
    /// </summary>
    public static bool CanOffer(CarInfo car, Career career, LmuInstall? install) =>
        car.Sim switch
        {
            Sim.Rf2 => career.OwnsRf2(car.Folder),
            Sim.RaceRoom => car.Pack is not null && ContentCatalog.IsOwned(car.Pack, career.OwnedContent),
            _ => car.Pack is not null
                && ContentCatalog.IsOwned(car.Pack, career.OwnedContent)
                && (install is null || install.CarFolders.Contains(car.Folder, StringComparer.OrdinalIgnoreCase))
                && RealLineups.CarFits(car, career),
        };

    /// <summary>
    /// The next class up the player's road they can race, skipping one they own no car for (LMP3
    /// without the European packs). From a class off their path, the next one above it on the path.
    /// </summary>
    public static string? NextClass(string carClass, Func<string, bool> available, CareerPath? path = null)
    {
        // Another sim's class goes up a tier in its discipline, to whichever sim has the seat. With
        // nothing there, it goes up in its own sim: free RaceRoom's open-wheel junior has no open-wheel
        // step in RaceRoom or LMU, so its drivers move to the Silhouette Series rather than stall.
        if (LmuLadder.IsOtherSim(carClass))
        {
            var from = TierLadder.Default.Series.First(s => s.Sim != Sim.Lmu && s.CarClass == carClass);
            var up = TierLadder.Default.Series.Where(s => s.Tier == from.Tier + 1 && s.Era == Era.Modern && s.StandIn is null).ToList();
            return up.Where(s => s.Discipline == from.Discipline).Select(s => s.CarClass).Distinct().FirstOrDefault(available)
                ?? up.Where(s => s.Sim == from.Sim).Select(s => s.CarClass).Distinct().FirstOrDefault(available);
        }
        var ladder = LadderFor(path);
        var rank = Ladder.ToList().IndexOf(carClass);
        return ladder.Where(c => Ladder.ToList().IndexOf(c) > Math.Max(0, rank)).FirstOrDefault(available);
    }

    /// <summary>LMP3 and LMP2 seasons, this one included, that met the team's target or ended in the top five.</summary>
    public static int StrongPrototypeSeasons(Career career) =>
        career.PastSeasons.Append(career.CurrentSeason)
            .Count(s => s.Car.CarClass is LmuLadder.Lmp3 or LmuLadder.Lmp2 && s.Review is { } r && (r.TargetMet || r.ChampionshipPosition <= 5));

    /// <summary>
    /// Signs the offer: the finished season moves to the career's history and the new one starts
    /// with the given calendar. A new team's number and team name come from the first race, as in
    /// the first season; a re-sign keeps the number.
    /// </summary>
    /// <param name="driver">2.0: the career's driver, whose reputation in another discipline counts when the seat crosses over.</param>
    public static Season StartNextSeason(Career career, string offerId, IReadOnlyList<Round> rounds, ContentCatalog catalog, Drivers.Driver? driver = null)
    {
        var finished = career.CurrentSeason;
        if (finished.Review is null) throw new InvalidOperationException("The season hasn't been reviewed yet.");
        var offer = career.Offers.FirstOrDefault(o => o.Id == offerId) ?? throw new PlayerError("That offer isn't on the table any more.");
        if (offer.WalkedAway) throw new PlayerError("{team} walked away: that seat is gone.", ("team", offer.TeamName));
        var car = catalog.Car(offer.CarFolder) ?? throw new KeyNotFoundException($"No car \"{offer.CarFolder}\".");
        if (rounds.Count == 0) throw new PlayerError("The season needs at least one round.");

        var reSign = offer.Kind == OfferKind.ReSign;
        if (!reSign) Loyalties.Leave(career, finished, offer, catalog, classUp: offer.Kind == OfferKind.Promotion);
        var next = new Season
        {
            Number = finished.Number + 1,
            Car = new CareerCar(car.CarTypes.FirstOrDefault() ?? "", offer.CarClass, offer.CarNumber,
                reSign ? finished.Car.TeamName : offer.TeamName)
            {
                OtherCarTypes = car.CarTypes.Skip(1).ToList(),
                Folder = car.Folder,
            },
            Teammate = reSign ? finished.Teammate : "",
            Contract = new Contract
            {
                TeamName = offer.TeamName,
                Tier = offer.Tier,
                TargetPosition = offer.TargetPosition,
                Numbers = offer.Numbers,
                ReputationDoor = offer.ReputationDoor,
                SeasonsLeft = Math.Max(1, offer.Seasons),
                GainModifier = offer.GainModifier,
                LossModifier = offer.LossModifier,
                Perks = [.. offer.Perks],
            },
            Rounds = CalendarBuilder.Number(rounds),
            ReputationRules = ReputationRulesFor(career),
        };

        // A team (or the make's partner team) running IMSA too: its season goes in beside this one.
        if (offer.ImsaTeam.Length > 0 && Imsa.RacesIn(offer.CarClass))
        {
            var imsaTeam = catalog.Team(offer.ImsaTeam, offer.CarClass);
            var own = offer.ImsaTeam.Equals(offer.TeamName, StringComparison.OrdinalIgnoreCase);
            var tier = imsaTeam?.Tier ?? offer.Tier;
            Imsa.Add(next,
                new CareerCar(next.Car.CarType, offer.CarClass, own ? next.Car.CarNumber : "", offer.ImsaTeam)
                {
                    OtherCarTypes = next.Car.OtherCarTypes,
                    Folder = next.Car.Folder,
                },
                new Contract
                {
                    TeamName = offer.ImsaTeam,
                    Tier = tier,
                    TargetPosition = TargetFor(tier),
                    Numbers = imsaTeam?.Numbers ?? (own ? offer.Numbers : []),
                },
                Imsa.Calendar(catalog, offer.CarClass, career.Rating, career.OwnedContent),
                catalog);
        }

        if (career.Kind == CareerKind.FactorySeat) FactorySeatRules.Signed(career, finished, next, offer, driver, TierLadder.Default, catalog);

        career.PastSeasons.Add(finished);
        career.CurrentSeason = next;
        career.Offers = [];
        career.Interest = [];
        career.EarlyOffers = [];
        return next;
    }

    /// <summary>
    /// Championship-only careers pick the next season freely: any class, car, number and team, on
    /// the calendar from the season builder.
    /// </summary>
    public static Season StartFreeSeason(Career career, CarInfo car, string carNumber, string teamName, IReadOnlyList<Round> rounds)
    {
        if (!career.ChampionshipOnly) throw new InvalidOperationException("Only a championship-only career picks its next season freely.");
        var finished = career.CurrentSeason;
        if (finished.Review is null) throw new InvalidOperationException("The season hasn't been reviewed yet.");
        if (rounds.Count == 0) throw new PlayerError("The season needs at least one round.");

        var next = new Season
        {
            Number = finished.Number + 1,
            Car = new CareerCar(car.CarTypes.FirstOrDefault() ?? "", car.Class, carNumber.Trim(), teamName.Trim())
            {
                OtherCarTypes = car.CarTypes.Skip(1).ToList(),
                Folder = car.Folder,
            },
            Contract = new Contract { TeamName = teamName.Trim(), Tier = 2, TargetPosition = DefaultTarget },
            Rounds = CalendarBuilder.Number(rounds),
            SponsorRules = Sponsorship.CurrentRules,
            ReputationRules = CurrentReputationRules,
        };

        career.PastSeasons.Add(finished);
        career.CurrentSeason = next;
        career.Offers = [];
        career.Interest = [];
        career.EarlyOffers = [];
        return next;
    }

    /// <summary>
    /// A career from before 1.3 picks its road once, at the end of a season: the offers on the
    /// table are made again for that road (from the same draw, so nothing else about them moves).
    /// </summary>
    public static void ChoosePath(Career career, CareerPath path, ContentCatalog catalog, LmuInstall? install)
    {
        if (career.Path is not null) throw new PlayerError("Your road is already picked.");
        if (career.ChampionshipOnly || career.GteClassic) throw new PlayerError("This career has no road to pick.");
        if (career.CurrentSeason.Review is null) throw new PlayerError("The road is picked at the end of a season.");
        career.Path = path;
        career.Offers = MakeOffers(career, catalog, install, new Random(Seed(career))).ToList();
        AddImsa(career, catalog, install, new Random(Seed(career) ^ 0x1A5A));
    }

    /// <summary>IMSA and team status for the off-season offers; a deal signed early already has its own.</summary>
    private static void AddImsa(Career career, ContentCatalog catalog, LmuInstall? install, Random random) =>
        Teams.AddImsa(career, career.Offers.Where(o => o.Early is null).ToList(), catalog, install, random);

    /// <summary>The same career and season always get the same offers.</summary>
    internal static int Seed(Career career) =>
        BitConverter.ToInt32(career.Id.ToByteArray(), 0) ^ (career.CurrentSeason.Number * 7919);
}
