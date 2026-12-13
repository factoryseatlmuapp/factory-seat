using LmuCareer.Core.Content;
using LmuCareer.Core.Drivers;

namespace LmuCareer.Core.Careers;

/// <summary>
/// What a Factory Seat career adds to the shared season engine: seats follow the four-tier ladder,
/// and a step up a tier waits for a hidden number of seasons in the tier below. The engine still
/// makes the offers; these rules only take away the ones that don't fit.
/// </summary>
public static class FactorySeatRules
{
    /// <summary>
    /// Seasons in a tier before a team from the tier above calls. Three steps from Junior to Expert,
    /// so the pace's whole-career minimum is shared out over them.
    /// </summary>
    public static int SeasonsPerTier(Pace pace) => Math.Max(1, (int)Math.Round(FactorySeatTuning.MinimumSeasons(pace) / 3.0));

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

    /// <summary>Seasons in a row, up to and including the current one, raced in this tier.</summary>
    public static int SeasonsInTier(Career career, Tier tier, TierLadder ladder, ContentCatalog catalog) =>
        career.PastSeasons.Append(career.CurrentSeason).Reverse().TakeWhile(s => SeriesOf(s, ladder, catalog)?.Tier == tier).Count();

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

    /// <summary>Takes away the offers a Factory Seat career can't get yet. A re-sign always stays: a seat is never forced to change.</summary>
    public static List<TeamOffer> Filter(Career career, IEnumerable<TeamOffer> offers, Pace pace, TierLadder ladder, ContentCatalog catalog)
    {
        var from = SeriesOf(career.CurrentSeason, ladder, catalog);
        if (from is null) return offers.ToList();
        var ready = SeasonsInTier(career, from.Tier, ladder, catalog) >= SeasonsPerTier(pace);
        return offers.Where(o =>
        {
            if (o.Kind == OfferKind.ReSign) return true;
            if (SeriesFor(o.CarClass, ladder) is not { } to) return false;
            return TierLadder.CanMove(from, to) && (to.Tier <= from.Tier || ready);
        }).ToList();
    }
}
