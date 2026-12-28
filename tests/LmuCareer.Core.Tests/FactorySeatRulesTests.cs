using LmuCareer.Core.Careers;
using LmuCareer.Core.Content;
using LmuCareer.Core.Drivers;
using LmuCareer.Core.Sims;

namespace LmuCareer.Core.Tests;

public class FactorySeatRulesTests
{
    private static readonly ContentCatalog Catalog = ContentCatalog.Default;
    private static readonly TierLadder Ladder = TierLadder.Default;
    private const string Elms = "barcelona-4";
    private const string Wec = "spa-6";

    /// <summary>A 2.0 career whose season just ended with the player finishing every race in <paramref name="rank"/>.</summary>
    private static Career Finished(string carClass, decimal reputation, int rank, string eventId, params (string Class, string EventId)[] past)
    {
        var rounds = Enumerable.Range(1, 6).Select(n => ProgressionTests.Counted(n, rank, carClass)).ToArray();
        foreach (var r in rounds) r.EventId = eventId;
        var career = ProgressionTests.CareerWith(reputation, carClass, rounds);
        career.Kind = CareerKind.FactorySeat;
        foreach (var (pastClass, pastEvent) in past)
        {
            career.PastSeasons.Add(new Season
            {
                Number = career.PastSeasons.Count + 1,
                Car = new CareerCar("Oreca 07", pastClass, "69", "Sample Racing"),
                Rounds = [new Round { Number = 1, EventId = pastEvent }],
            });
        }
        career.CurrentSeason.Number = past.Length + 1;
        return career;
    }

    private static IEnumerable<string> Classes(Career career, Pace pace)
    {
        Progression.EndSeason(career, Catalog, install: null, seed: 1, pace: pace);
        return career.Offers.Select(o => o.CarClass).Distinct();
    }

    [Theory]
    [InlineData(Pace.QuickClimb)]
    [InlineData(Pace.ProperCareer)]
    [InlineData(Pace.LongRoad)]
    public void An_LMP3_season_that_meets_the_target_brings_an_LMP2_call_on_any_pace(Pace pace)
    {
        // LMP3 is one series in LMU, so no pace can hold the driver there for another run of it.
        var classes = Classes(Finished("LMP3", 0, 1, Elms), pace);
        Assert.Contains("LMP2", classes);
    }

    [Fact]
    public void The_step_up_comes_from_results_not_a_reputation_total()
    {
        var career = Finished("LMP3", 0, 1, Elms);
        Progression.EndSeason(career, Catalog, install: null, seed: 1, pace: Pace.QuickClimb);
        Assert.True(career.Reputation < LmuLadder.Threshold("LMP2"));
        Assert.Contains(career.Offers, o => o.Kind == OfferKind.Promotion && o.CarClass == "LMP2");
    }

    [Fact]
    public void An_offer_in_another_discipline_says_what_reputation_is_worth_there()
    {
        var career = Finished("LMP2", 80, 1, Elms);
        TeamOffer Seat(string carClass) => new() { CarClass = carClass, TeamName = "Another Team" };

        Assert.Equal(new DisciplineMove(Discipline.SportsGt, 80, 40), FactorySeatRules.Crossing(career, Seat("GT3"), null, Ladder, Catalog));
        Assert.Null(FactorySeatRules.Crossing(career, Seat("Hyper"), null, Ladder, Catalog));

        // Going back to where they made their name: their own reputation there stands.
        var driver = new Driver { Reputation = new() { [Discipline.SportsGt] = 65 } };
        Assert.Equal(65, FactorySeatRules.Crossing(career, Seat("GT3"), driver, Ladder, Catalog)!.After);

        // An LMU career has no disciplines to cross.
        career.Kind = default;
        Assert.Null(FactorySeatRules.Crossing(career, Seat("GT3"), null, Ladder, Catalog));
    }

    [Fact]
    public void Every_class_a_tier_up_can_call_and_the_season_keeps_its_pick()
    {
        var called = new HashSet<string>();
        for (var i = 0; i < 40; i++)
        {
            var career = Finished("Formula Renault 3.5", 100, 1, "rf2-fr-monza");
            career.Id = new Guid(i * 7919, 0, 0, new byte[8]);
            career.CurrentSeason.Contract = new Contract { SeriesId = "rf2-fr35" };
            career.Rf2Content = [.. Catalog.Tracks.Concat<object>(Catalog.Cars).Select(x => x is TrackInfo t ? t.Folder : ((CarInfo)x).Folder)];
            string? Next() => FactorySeatRules.NextUp(career, Pace.QuickClimb, Ladder, Catalog, _ => true)?.CarClass;
            Assert.Equal(Next(), Next());
            if (Next() is { } next) called.Add(next);
        }
        Assert.Equal(["Formula E", "IndyCar"], called.Order());
    }

    [Fact]
    public void The_advanced_single_seaters_each_race_their_own_calendar()
    {
        List<string> Tracks(string calendar, string[]? installed = null) =>
            CalendarBuilder.Rf2Events(Catalog, calendar, installed).Select(e => e.Folder).ToList();
        var calendars = Ladder.Series.Where(s => s.Sim == Sim.Rf2 && s.Tier == Tier.Advanced && s.Discipline == Discipline.OpenWheel).Select(s => s.Championship).ToList();
        Assert.Equal(calendars.Count, calendars.Distinct().Count());

        // On rFactor 2's free tracks alone too.
        var free = Catalog.Tracks.Where(t => t.Pack == "rf2-base").Select(t => t.Folder).ToArray();
        foreach (var installed in new[] { null, free })
        {
            var (renault, formula2) = (Tracks("rf2-renault", installed), Tracks("rf2-formula-two", installed));
            Assert.True(renault.Count >= 7 && formula2.Count >= 7);
            Assert.True(renault.Except(formula2).Count() >= 3);
        }
    }

    [Fact]
    public void Missing_the_target_keeps_the_driver_in_their_tier()
    {
        var classes = Classes(Finished("LMP3", 0, 10, Elms), Pace.QuickClimb);
        Assert.DoesNotContain("LMP2", classes);
    }

    [Fact]
    public void A_proper_career_races_both_LMP2_series_before_Hypercar_calls()
    {
        Assert.DoesNotContain("Hyper", Classes(Finished("LMP2", 80, 1, Elms), Pace.ProperCareer));
        Assert.Contains("Hyper", Classes(Finished("LMP2", 80, 1, Wec, ("LMP2", Elms)), Pace.ProperCareer));
    }

    [Fact]
    public void A_season_repeating_a_series_clears_the_pace_as_a_second_season()
    {
        // A driver who turns the tier's other seats down isn't held for good.
        Assert.Contains("Hyper", Classes(Finished("LMP2", 80, 1, Elms, ("LMP2", Elms)), Pace.ProperCareer));
        Assert.DoesNotContain("Hyper", Classes(Finished("LMP2", 80, 1, Elms), Pace.ProperCareer));
    }

    [Fact]
    public void The_long_road_never_asks_for_more_series_than_the_tier_has()
    {
        // Without the US packs there's no IMSA LMP2 season to race: the ELMS and the WEC are all of it.
        var career = Finished("LMP2", 80, 1, Wec, ("LMP2", Elms));
        career.OwnedContent = [.. career.OwnedContent.Where(p => !p.StartsWith("us-"))];
        Assert.Contains("Hyper", Classes(career, Pace.LongRoad));
    }

    [Fact]
    public void With_IMSA_owned_the_long_road_also_holds_for_IMSA_LMP2()
    {
        var career = Finished("LMP2", 80, 1, Wec, ("LMP2", Elms));
        Progression.EndSeason(career, Catalog, install: null, seed: 1, pace: Pace.LongRoad);
        Assert.DoesNotContain(career.Offers, o => o.CarClass == "Hyper");
        Assert.Contains(career.Offers, o => o.SeriesId == "lmu-imsa-lmp2");
    }

    [Fact]
    public void A_quick_climb_still_needs_the_top_tiers_reputation()
    {
        Assert.DoesNotContain("Hyper", Classes(Finished("LMP2", 20, 1, Elms), Pace.QuickClimb));
        Assert.Contains("Hyper", Classes(Finished("LMP2", 80, 1, Elms), Pace.QuickClimb));
    }

    [Fact]
    public void Nothing_calls_from_two_tiers_up_or_from_a_higher_tier_in_another_discipline()
    {
        // A big reputation opens LMU's Hypercar doors from any class; the 2.0 ladder doesn't.
        var career = Finished("LMP3", 90, 1, Elms);
        Progression.EndSeason(career, Catalog, install: null, seed: 1, pace: Pace.QuickClimb);
        Assert.DoesNotContain(career.Offers, o => o.CarClass == "Hyper");
        Assert.All(career.Offers.Where(o => o.CarClass == "GT3"), o => Assert.Equal("lmu-elms-lmgt3", o.SeriesId));
    }

    [Fact]
    public void An_LMP2_driver_can_cross_to_GT3_at_the_same_tier()
    {
        var career = Finished("LMP2", 45, 1, Elms);
        var kept = FactorySeatRules.Seat(career,
            [
                new TeamOffer { Id = "a", Kind = OfferKind.Move, CarClass = "GT3", TeamName = "Garage 59", CarFolder = "McLaren_720sGT3Evo_2023" },
                new TeamOffer { Id = "b", Kind = OfferKind.Promotion, CarClass = "Hyper", TeamName = "Ferrari AF Corse", CarFolder = "Ferrari_499P_2023" },
            ],
            stepUp: null, Ladder, Catalog, new Random(1));
        Assert.Equal(["lmu-wec-lmgt3"], kept.Select(o => o.SeriesId));
    }

    [Fact]
    public void A_class_up_signed_mid_season_takes_its_own_series_even_while_the_pace_holds()
    {
        // An FRJ champion on a Proper career is still held in Junior, but the USF Pro 2000 deal is signed.
        var career = Finished("FRJ Cup", 25, 1, "r3e-sprint-hockenheimring-4");
        career.RaceRoom = true;
        career.Rf2Content = [.. Catalog.Tracks.Where(t => t.Sim == Sim.Rf2).Select(t => t.Folder), .. Catalog.Cars.Where(c => c.Sim == Sim.Rf2).Select(c => c.Folder)];
        var kept = FactorySeatRules.Seat(career,
            [new TeamOffer { Id = "m2-2", Kind = OfferKind.Promotion, CarClass = "USF Pro 2000", TeamName = "Jay Howard Driver Development", CarFolder = "Tatuus_PM-18_2018", Early = EarlyOfferStatus.Signed }],
            stepUp: null, Ladder, Catalog, new Random(1));
        Assert.Equal(["rf2-usf-pro"], kept.Select(o => o.SeriesId));
    }

    [Fact]
    public void The_LMP2_series_follows_its_rounds_championship()
    {
        Assert.Equal("lmu-elms-lmp2", FactorySeatRules.SeriesOf(Finished("LMP2", 40, 1, Elms).CurrentSeason, Ladder, Catalog)!.Id);
        Assert.Equal("lmu-wec-lmp2", FactorySeatRules.SeriesOf(Finished("LMP2", 40, 1, Wec).CurrentSeason, Ladder, Catalog)!.Id);
    }

    [Fact]
    public void After_the_ELMS_the_next_LMP2_season_starts_on_the_WEC()
    {
        Assert.True(FactorySeatRules.SuggestFullWec(Finished("LMP2", 40, 1, Elms), "LMP2", Ladder, Catalog));
        Assert.False(FactorySeatRules.SuggestFullWec(Finished("LMP2", 40, 1, Wec, ("LMP2", Elms)), "LMP2", Ladder, Catalog));
        Assert.False(FactorySeatRules.SuggestFullWec(Finished("LMP3", 40, 1, Elms), "LMP2", Ladder, Catalog));
    }

    [Fact]
    public void An_LMU_career_season_end_is_untouched()
    {
        var lmu = ProgressionTests.CareerWith(0, "GT3", ProgressionTests.Season(8, _ => 1));
        var withPace = ProgressionTests.CareerWith(0, "GT3", ProgressionTests.Season(8, _ => 1));
        Progression.EndSeason(lmu, Catalog, install: null, seed: 1);
        Progression.EndSeason(withPace, Catalog, install: null, seed: 1, pace: Pace.LongRoad);
        Assert.Equal(lmu.Offers.Select(o => (o.TeamName, o.CarClass)), withPace.Offers.Select(o => (o.TeamName, o.CarClass)));
    }

    private static Career UsfPro(params (string Class, string EventId)[] past)
    {
        var career = Finished("USF Pro 2000", 50, 1, "rf2-rti-long-beach", past);
        career.Rf2Content = [.. Catalog.Tracks.Where(t => t.Sim == Sim.Rf2).Select(t => t.Folder), .. Catalog.Cars.Where(c => c.Sim == Sim.Rf2).Select(c => c.Folder)];
        career.CurrentSeason.Car = new CareerCar("Tatuus PM-18", "USF Pro 2000", "7", "Exclusive Autosport") { Folder = "Tatuus_PM-18_2018" };
        return career;
    }

    [Fact]
    public void An_rf2_team_wants_its_driver_back_after_a_season_on_target()
    {
        var career = UsfPro();
        Progression.EndSeason(career, Catalog, install: null, seed: 1, pace: Pace.ProperCareer);
        Assert.Contains(career.Offers, o => o.Kind == OfferKind.ReSign && o.TeamName == "Exclusive Autosport");
    }

    [Fact]
    public void A_driver_the_pace_holds_hears_from_the_tiers_other_series()
    {
        var career = UsfPro();
        Progression.EndSeason(career, Catalog, install: null, seed: 1, pace: Pace.ProperCareer);
        var mid = Ladder.Series.Where(s => s.Tier == Tier.Mid && s.Discipline == Discipline.OpenWheel && s.CarClass != "USF Pro 2000").Select(s => s.Id).ToList();
        Assert.Contains(career.Offers, o => mid.Contains(o.SeriesId ?? ""));
        Assert.DoesNotContain(career.Offers, o => Ladder.Get(o.SeriesId ?? "")?.Tier > Tier.Mid);
    }

    [Fact]
    public void A_second_season_in_the_same_series_clears_the_pace_too()
    {
        var career = UsfPro(("USF Pro 2000", "rf2-rti-long-beach"));
        var current = FactorySeatRules.Current(career.CurrentSeason, Ladder, Catalog)!;
        Assert.Equal(1, FactorySeatRules.RacedIn(career, Tier.Mid, Ladder, Catalog).Count);
        Assert.False(FactorySeatRules.Held(career, Pace.ProperCareer, current, Ladder, Catalog));
        Assert.True(FactorySeatRules.Held(UsfPro(), Pace.ProperCareer, current, Ladder, Catalog));
    }

    [Fact]
    public void Mid_season_calls_follow_the_ladder_a_step_at_a_time()
    {
        // Mid-season, with two rounds still to come; LMU's reputation bar for GT3 is long cleared.
        Career Running(params (string Class, string EventId)[] past)
        {
            var career = UsfPro(past);
            career.Reputation = 90;
            career.CurrentSeason.ReputationRules = Progression.CurrentReputationRules;
            career.CurrentSeason.Contract = new Contract { TeamName = "Exclusive Autosport", Tier = 1, TargetPosition = 3 };
            career.CurrentSeason.Rounds[4] = new Round { Number = 5, EventName = "Round 5", EventId = "rf2-rti-long-beach" };
            career.CurrentSeason.Rounds[5] = new Round { Number = 6, EventName = "Round 6", EventId = "rf2-rti-long-beach" };
            return career;
        }
        Tier? Called(Career career, int seed)
        {
            MidSeason.AfterRace(career, career.CurrentSeason.Rounds[3], Catalog, null, DateTimeOffset.UnixEpoch, new Random(seed), Pace.ProperCareer);
            var offer = career.EarlyOffers.SingleOrDefault();
            if (offer is null) return null;
            var tier = Ladder.Series.Where(s => s.CarClass == offer.CarClass && s.StandIn is null).Min(s => s.Tier);
            Assert.Equal(tier > Tier.Mid ? OfferKind.Promotion : OfferKind.Move, offer.Kind);
            return tier;
        }

        var held = Enumerable.Range(0, 30).Select(seed => Called(Running(), seed)).OfType<Tier>().ToList();
        Assert.NotEmpty(held);
        Assert.All(held, t => Assert.Equal(Tier.Mid, t));

        var free = Enumerable.Range(0, 30).Select(seed => Called(Running(("USF Pro 2000", "rf2-rti-long-beach")), seed)).OfType<Tier>().ToList();
        Assert.Contains(Tier.Advanced, free);
        Assert.DoesNotContain(Tier.Expert, free);
    }

    [Fact]
    public void A_step_up_still_comes_when_every_team_at_its_level_moved_on_mid_season()
    {
        // The career's id picks which class calls: enough of them to try them all.
        for (var i = 1; i <= 24; i++) StepUpAfterEveryoneMovedOn(new Guid(i * 7919, 0, 0, new byte[8]));
    }

    private static void StepUpAfterEveryoneMovedOn(Guid id)
    {
        // A driver new enough that only the class's smallest teams call.
        Career Ready()
        {
            var career = UsfPro(("USF Pro 2000", "rf2-rti-long-beach"));
            career.Id = id;
            career.Reputation = 5;
            return career;
        }
        var first = Ready();
        Progression.EndSeason(first, Catalog, install: null, seed: 1, pace: Pace.ProperCareer);
        var step = first.Offers.First(o => o.Kind == OfferKind.Promotion);
        Assert.Equal(3, step.Tier);

        var career = Ready();
        var gone = RealLineups.Teams(Catalog, career).Where(t => t.Class == step.CarClass && t.Tier >= step.Tier).ToList();
        career.EarlyOffers = gone.Select((t, i) => new TeamOffer
        {
            Id = $"m2-{i}", Kind = OfferKind.Promotion, TeamName = t.Name, CarClass = t.Class, Tier = t.Tier, Early = EarlyOfferStatus.Lapsed,
        }).ToList();
        Progression.EndSeason(career, Catalog, install: null, seed: 1, pace: Pace.ProperCareer);

        var promotions = career.Offers.Where(o => o.Kind == OfferKind.Promotion && o.CarClass == step.CarClass).ToList();
        Assert.True(promotions.Count > 0, $"No {step.CarClass} call (offers: {string.Join(", ", career.Offers.Select(o => $"{o.Kind} {o.CarClass}"))}; {gone.Count} gone, step tier {step.Tier})");
        Assert.DoesNotContain(promotions, o => gone.Any(t => t.Name == o.TeamName));
    }

    [Fact]
    public void A_missed_season_hears_from_the_other_series_smallest_teams_only()
    {
        for (var seed = 0; seed < 20; seed++)
        {
            var career = Finished("USF Pro 2000", 0, 15, "rf2-rti-long-beach");
            career.Rf2Content = [.. Catalog.Tracks.Where(t => t.Sim == Sim.Rf2).Select(t => t.Folder), .. Catalog.Cars.Where(c => c.Sim == Sim.Rf2).Select(c => c.Folder)];
            career.CurrentSeason.Car = new CareerCar("Tatuus PM-18", "USF Pro 2000", "7", "Exclusive Autosport") { Folder = "Tatuus_PM-18_2018" };
            Progression.EndSeason(career, Catalog, install: null, seed: seed, pace: Pace.ProperCareer);
            Assert.False(career.CurrentSeason.Review!.TargetMet);
            foreach (var side in career.Offers.Where(o => o.Id.Contains("-side")))
            {
                var smallest = RealLineups.Teams(Catalog, career).Where(t => t.Class == side.CarClass).Max(t => t.Tier);
                Assert.Equal(smallest, side.Tier);
                Assert.DoesNotContain("your results", side.Reason);
            }
        }
    }

    [Fact]
    public void A_re_sign_stays_in_its_own_series_while_the_pace_still_holds()
    {
        // One WEC Hypercar season on a Proper career: held at the top tier, yet the make keeps its WEC seat.
        for (var seed = 0; seed < 10; seed++)
        {
            var career = Finished("Hyper", 100, 1, Wec);
            career.CurrentSeason.Car = new CareerCar("Peugeot 9x8", "Hyper", "93", "Peugeot TotalEnergies") { Folder = "Peugeot_9x8_2023" };
            career.CurrentSeason.Contract = new Contract { TeamName = "Peugeot TotalEnergies", Tier = 1, TargetPosition = 3, SeriesId = "lmu-wec-hyper", SeasonsLeft = 1 };
            Assert.True(FactorySeatRules.Held(career, Pace.ProperCareer, Ladder.Get("lmu-wec-hyper")!, Ladder, Catalog));
            Progression.EndSeason(career, Catalog, install: null, seed: seed, pace: Pace.ProperCareer);
            var reSign = Assert.Single(career.Offers, o => o.Kind == OfferKind.ReSign);
            Assert.Equal("lmu-wec-hyper", reSign.SeriesId);
            Assert.False(reSign.Lateral);
        }
    }

    [Fact]
    public void A_seat_at_the_drivers_own_tier_in_another_series_is_lateral_never_a_step_up()
    {
        // From WEC LMGT3 (Advanced), the reputation door's LMP2 seat is the same tier.
        var career = Finished("GT3", 60, 1, Wec);
        career.CurrentSeason.Car = new CareerCar("BMW M4 LMGT3", "GT3", "32", "Team WRT") { Folder = "BMW_M4_LMGT3_2023" };
        var kept = FactorySeatRules.Seat(career,
            [new TeamOffer { Id = "d", Kind = OfferKind.Promotion, CarClass = "LMP2", TeamName = "United Autosports", CarFolder = "Oreca_07_LM_2023" }],
            stepUp: null, Ladder, Catalog, new Random(1));
        var offer = Assert.Single(kept);
        Assert.Equal(OfferKind.Move, offer.Kind);
        Assert.True(offer.Lateral);
    }

    [Fact]
    public void A_missed_target_draws_no_new_front_runner_seats()
    {
        for (var seed = 0; seed < 20; seed++)
        {
            // WEC LMGT3 P4 against a top 3, with the reputation for a front-runner.
            var career = Finished("GT3", 60, 4, Wec);
            career.CurrentSeason.Contract = new Contract { TeamName = "Team WRT", Tier = 1, TargetPosition = 3, SeriesId = "lmu-wec-lmgt3", SeasonsLeft = 1 };
            career.CurrentSeason.Car = new CareerCar("BMW M4 LMGT3", "GT3", "32", "Team WRT") { Folder = "BMW_M4_LMGT3_2023" };
            Progression.EndSeason(career, Catalog, install: null, seed: seed, pace: Pace.ProperCareer);
            Assert.False(career.CurrentSeason.Review!.TargetMet);
            Assert.DoesNotContain(career.Offers, o => o.Kind != OfferKind.ReSign && o.Tier == 1);
        }
    }
}
