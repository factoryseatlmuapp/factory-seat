using LmuCareer.Core.Careers;
using LmuCareer.Core.Content;
using LmuCareer.Core.Drivers;

namespace LmuCareer.Core.Tests;

public class FactorySeatRulesTests
{
    private static readonly ContentCatalog Catalog = ContentCatalog.Default;
    private static readonly TierLadder Ladder = TierLadder.Default;

    private static Career Lmp3(int seasons)
    {
        var career = ProgressionTests.CareerWith(30, "LMP3", new Round { Number = 1, EventId = "barcelona-4" });
        career.Kind = CareerKind.FactorySeat;
        for (var n = 1; n < seasons; n++)
        {
            career.PastSeasons.Add(new Season { Number = n, Car = career.CurrentSeason.Car, Rounds = [new Round { Number = 1, EventId = "barcelona-4" }] });
            career.CurrentSeason.Number = n + 1;
        }
        return career;
    }

    private static TeamOffer Offer(OfferKind kind, string carClass) => new() { Id = carClass + kind, Kind = kind, CarClass = carClass, TeamName = "T " + carClass };

    private static readonly TeamOffer[] AllKinds =
    [
        Offer(OfferKind.ReSign, "LMP3"),
        Offer(OfferKind.Move, "LMP3"),
        Offer(OfferKind.Promotion, "LMP2"),
        Offer(OfferKind.Move, "GT3"),
        Offer(OfferKind.Promotion, "Hyper"),
    ];

    [Theory]
    [InlineData(Pace.QuickClimb, 1)]
    [InlineData(Pace.ProperCareer, 2)]
    [InlineData(Pace.LongRoad, 3)]
    public void Pace_shares_the_hidden_minimum_out_over_three_steps(Pace pace, int seasons) =>
        Assert.Equal(seasons, FactorySeatRules.SeasonsPerTier(pace));

    [Fact]
    public void A_first_LMP3_season_on_a_proper_career_keeps_the_driver_in_LMP3()
    {
        var kept = FactorySeatRules.Filter(Lmp3(1), AllKinds, Pace.ProperCareer, Ladder, Catalog);
        Assert.Equal(["LMP3", "LMP3"], kept.Select(o => o.CarClass));
    }

    [Fact]
    public void After_enough_seasons_the_tier_above_calls_but_only_in_the_same_discipline()
    {
        var kept = FactorySeatRules.Filter(Lmp3(2), AllKinds, Pace.ProperCareer, Ladder, Catalog);
        // GT3 is a tier up in another discipline, Hypercar two tiers up: neither calls an LMP3 driver.
        Assert.Equal(["LMP3", "LMP3", "LMP2"], kept.Select(o => o.CarClass));
    }

    [Fact]
    public void A_quick_climb_steps_up_after_one_season()
    {
        var kept = FactorySeatRules.Filter(Lmp3(1), AllKinds, Pace.QuickClimb, Ladder, Catalog);
        Assert.Contains(kept, o => o.CarClass == "LMP2");
    }

    [Fact]
    public void Seasons_in_the_tier_count_only_the_current_run()
    {
        var career = Lmp3(3);
        career.PastSeasons[0].Car = new CareerCar("Oreca 07", "LMP2", "", "");
        Assert.Equal(2, FactorySeatRules.SeasonsInTier(career, Tier.Mid, Ladder, Catalog));
    }

    [Fact]
    public void An_LMP2_driver_can_cross_to_GT3_at_the_same_tier()
    {
        var career = ProgressionTests.CareerWith(45, "LMP2", new Round { Number = 1, EventId = "barcelona-4" });
        var kept = FactorySeatRules.Filter(career, [Offer(OfferKind.Move, "GT3"), Offer(OfferKind.Promotion, "Hyper")], Pace.ProperCareer, Ladder, Catalog);
        Assert.Equal(["GT3"], kept.Select(o => o.CarClass));
    }

    [Fact]
    public void The_LMP2_series_follows_its_rounds_championship()
    {
        var elms = ProgressionTests.CareerWith(40, "LMP2", new Round { Number = 1, EventId = "barcelona-4" }).CurrentSeason;
        var wec = ProgressionTests.CareerWith(40, "LMP2", new Round { Number = 1, EventId = "spa-6" }).CurrentSeason;
        Assert.Equal("lmu-elms-lmp2", FactorySeatRules.SeriesOf(elms, Ladder, Catalog)!.Id);
        Assert.Equal("lmu-wec-lmp2", FactorySeatRules.SeriesOf(wec, Ladder, Catalog)!.Id);
    }

    [Fact]
    public void An_LMU_career_season_end_is_untouched()
    {
        var lmu = ProgressionTests.CareerWith(0, "GT3", ProgressionTests.Season(8, _ => 1));
        var fs = ProgressionTests.CareerWith(0, "GT3", ProgressionTests.Season(8, _ => 1));
        Progression.EndSeason(lmu, Catalog, install: null, seed: 1);
        Progression.EndSeason(fs, Catalog, install: null, seed: 1, pace: Pace.LongRoad);
        Assert.Equal(lmu.Offers.Select(o => (o.TeamName, o.CarClass)), fs.Offers.Select(o => (o.TeamName, o.CarClass)));
    }
}
