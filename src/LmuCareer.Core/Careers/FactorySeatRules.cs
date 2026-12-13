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
    private static bool Playable(SeriesInfo s) => s.Sim == Sim.Lmu && s.Era == Era.Modern;

    /// <summary>The series a season is raced in, from its class and, for LMP2, which championship its rounds come from.</summary>
    public static SeriesInfo? SeriesOf(Season season, TierLadder ladder, ContentCatalog catalog)
    {
        var carClass = season.Car.CarClass;
        var matches = ladder.Series.Where(s => s.Sim == Sim.Lmu && s.CarClass.Equals(carClass, StringComparison.OrdinalIgnoreCase)).ToList();
        if (matches.Count <= 1) return matches.FirstOrDefault();
        var european = season.ChampionshipRounds.Any(r => Championships.Of(r, catalog) == Championships.Elms);
        return matches.FirstOrDefault(s => s.Championship == (european ? Championships.Elms : Championships.Wec)) ?? matches[0];
    }

    /// <summary>The series a class leads to by default: the one a team offering that class races in.</summary>
    public static SeriesInfo? SeriesFor(string carClass, TierLadder ladder) =>
        ladder.Series.Where(s => s.Sim == Sim.Lmu && s.CarClass.Equals(carClass, StringComparison.OrdinalIgnoreCase)).OrderBy(s => s.Championship == Championships.Elms ? 0 : 1).FirstOrDefault();

    /// <summary>The different series of a tier the career has raced, this season included.</summary>
    public static IReadOnlySet<string> RacedIn(Career career, Tier tier, TierLadder ladder, ContentCatalog catalog) =>
        career.PastSeasons.Append(career.CurrentSeason)
            .Select(s => SeriesOf(s, ladder, catalog))
            .Where(s => s?.Tier == tier)
            .Select(s => s!.Id)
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
        var there = ladder.Series.Count(s => Playable(s) && s.Tier == current.Tier && s.Discipline == current.Discipline);
        return RacedIn(career, current.Tier, ladder, catalog).Count < Math.Min(FactorySeatTuning.HeldSeries(pace), there);
    }

    /// <summary>
    /// The series a team from the tier above calls from after this season, or null when the season
    /// doesn't earn a step up: the team's target missed, the pace still holding the driver, no car
    /// they own up there, or the top tier's reputation not yet reached.
    /// </summary>
    public static SeriesInfo? StepUp(Career career, Pace pace, TierLadder ladder, ContentCatalog catalog, Func<string, bool> drivable)
    {
        var season = career.CurrentSeason;
        if (season.Review is not { TargetMet: true }) return null;
        if (SeriesOf(season, ladder, catalog) is not { } current) return null;
        var up = ladder.Series.FirstOrDefault(s => Playable(s) && s.Discipline == current.Discipline && s.Tier == current.Tier + 1 && drivable(s.CarClass));
        if (up is null || Held(career, pace, current, ladder, catalog)) return null;
        if (up.Tier == Tier.Expert && career.Reputation < FactorySeatTuning.TopTierReputation) return null;
        return up;
    }

    /// <summary>
    /// Makes a freshly built career a Factory Seat one for this driver. A new driver starts in the
    /// ladder's start tier; one carried over from LMU brings the reputation they earned, which teams
    /// in another discipline see at a discount.
    /// </summary>
    public static void Begin(Career career, Driver driver, TierLadder ladder, ContentCatalog catalog)
    {
        var series = SeriesOf(career.CurrentSeason, ladder, catalog)
            ?? throw new PlayerError("Factory Seat doesn't race that class yet.");
        if (driver.CarriedFrom is null && driver.Record.Count == 0)
        {
            var start = ladder.StartTier(s => s.Sim == Sim.Lmu);
            if (series.Tier != start) throw new PlayerError("A new driver starts in {series}.", ("series", string.Join(" or ", ladder.InTier(start, s => s.Sim == Sim.Lmu).Select(s => s.Name))));
        }
        career.Kind = CareerKind.FactorySeat;
        career.DriverId = driver.Id;
        career.DriverName = driver.Name;
        career.Nationality = driver.Nationality;
        career.Reputation = driver.ReputationSeenBy(series.Discipline);
        career.Rating = Progression.RatingFor(career.Reputation);
    }

    /// <summary>
    /// Takes away the offers the ladder doesn't allow: a different discipline only at the same tier
    /// or below, and the tier above only from the series this season earned. A re-sign always stays.
    /// </summary>
    public static List<TeamOffer> Filter(Career career, IEnumerable<TeamOffer> offers, SeriesInfo? stepUp, TierLadder ladder, ContentCatalog catalog)
    {
        if (SeriesOf(career.CurrentSeason, ladder, catalog) is not { } from) return offers.ToList();
        return offers.Where(o =>
        {
            if (o.Kind == OfferKind.ReSign) return true;
            if (SeriesFor(o.CarClass, ladder) is not { } to || !TierLadder.CanMove(from, to)) return false;
            return to.Tier <= from.Tier || (stepUp is not null && o.CarClass.Equals(stepUp.CarClass, StringComparison.OrdinalIgnoreCase));
        }).ToList();
    }
}
