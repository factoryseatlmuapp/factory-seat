using LmuCareer.Core.Careers;
using LmuCareer.Core.Content;
using LmuCareer.Core.Drivers;
using LmuCareer.Core.Scoring;

namespace LmuCareer.Core.Tests;

public class GtPathwayTests
{
    private static readonly ContentCatalog Catalog = ContentCatalog.Default;
    private static readonly TierLadder Ladder = TierLadder.Default;
    private const string Elms = "barcelona-4";
    private const string Wec = "spa-6";
    private const string Daytona = "daytona-24";

    /// <summary>A 2.0 GT3 career whose season just ended with the player finishing every race in <paramref name="rank"/>.</summary>
    private static Career Gt(decimal reputation, int rank, string eventId, string team = "Sample Racing", params (string EventId, string Team)[] past) =>
        Seat("GT3", reputation, rank, eventId, team, past);

    private static Career Seat(string carClass, decimal reputation, int rank, string eventId, string team, (string EventId, string Team)[] past)
    {
        var rounds = Enumerable.Range(1, 6).Select(n => ProgressionTests.Counted(n, rank, carClass)).ToArray();
        foreach (var r in rounds) r.EventId = eventId;
        var career = ProgressionTests.CareerWith(reputation, carClass, rounds);
        career.Kind = CareerKind.FactorySeat;
        career.CurrentSeason.Car = career.CurrentSeason.Car with { TeamName = team };
        career.CurrentSeason.Contract = new Contract { TeamName = team, Tier = 2, TargetPosition = 6 };
        foreach (var (pastEvent, pastTeam) in past)
        {
            career.PastSeasons.Add(new Season
            {
                Number = career.PastSeasons.Count + 1,
                Car = new CareerCar("Lexus RCF LMGT3", "GT3", "69", pastTeam),
                Contract = new Contract { TeamName = pastTeam },
                Rounds = [new Round { Number = 1, EventId = pastEvent }],
            });
        }
        career.CurrentSeason.Number = past.Length + 1;
        return career;
    }

    private static Career WithoutImsa(Career career)
    {
        career.OwnedContent = [.. career.OwnedContent.Where(p => !p.StartsWith("us-"))];
        return career;
    }

    private static List<TeamOffer> End(Career career, Pace pace)
    {
        Progression.EndSeason(career, Catalog, install: null, seed: 1, pace: pace);
        return career.Offers;
    }

    private static Tier TopTier(TeamOffer offer) => FactorySeatRules.SeatsOf(offer, Ladder, Catalog).First().Tier;

    [Fact]
    public void A_GT_driver_starts_in_the_ELMS_and_a_good_season_brings_WEC_or_GTD()
    {
        var offers = End(Gt(0, 1, Elms), Pace.QuickClimb);
        Assert.All(offers, o => Assert.False(string.IsNullOrEmpty(o.SeriesId)));
        Assert.Contains(offers, o => o.Kind == OfferKind.Promotion && o.SeriesId is "lmu-wec-lmgt3" or "lmu-imsa-gtd");
        Assert.DoesNotContain(offers, o => TopTier(o) == Tier.Expert);
    }

    [Fact]
    public void Missing_the_target_keeps_a_GT_driver_in_the_ELMS()
    {
        var offers = End(Gt(0, 10, Elms), Pace.QuickClimb);
        Assert.All(offers.Where(o => o.CarClass == "GT3"), o => Assert.Equal("lmu-elms-lmgt3", o.SeriesId));
    }

    [Fact]
    public void A_proper_career_races_GTD_as_well_as_the_WEC_before_the_factory_calls()
    {
        var held = End(Gt(80, 1, Wec, past: (Elms, "Kessel Racing")), Pace.ProperCareer);
        Assert.DoesNotContain(held, o => TopTier(o) == Tier.Expert);
        Assert.Contains(held, o => o.SeriesId == "lmu-imsa-gtd");

        var called = End(Gt(80, 1, Wec, past: [(Elms, "Kessel Racing"), (Daytona, "Kessel Racing")]), Pace.ProperCareer);
        Assert.Contains(called, o => TopTier(o) == Tier.Expert);
    }

    [Fact]
    public void The_top_GT_seat_is_GTD_Pro_with_the_makes_factory_team()
    {
        var offers = End(Gt(80, 1, Wec), Pace.QuickClimb).Where(o => TopTier(o) == Tier.Expert).ToList();
        Assert.NotEmpty(offers);
        foreach (var offer in offers)
        {
            Assert.True(ImsaGt.IsProSeat(offer.TeamName, Catalog.Car(offer.CarFolder)!.Brand), offer.TeamName);
            Assert.Contains("lmu-imsa-gtdpro", FactorySeatRules.SeatsOf(offer, Ladder, Catalog).Select(s => s.Id));
        }
    }

    [Fact]
    public void Without_IMSA_the_factory_teams_WEC_seat_is_the_top_GT_seat()
    {
        var offers = End(WithoutImsa(Gt(80, 1, Wec)), Pace.QuickClimb).Where(o => TopTier(o) == Tier.Expert).ToList();
        Assert.NotEmpty(offers);
        Assert.All(offers, o => Assert.Equal("lmu-wec-lmgt3-factory", o.SeriesId));
        Assert.All(offers, o => Assert.True(ImsaGt.IsProSeat(o.TeamName, Catalog.Car(o.CarFolder)!.Brand)));
    }

    [Fact]
    public void The_top_GT_seat_still_needs_the_top_tiers_reputation()
    {
        Assert.DoesNotContain(End(Gt(20, 1, Wec), Pace.QuickClimb), o => TopTier(o) == Tier.Expert);
    }

    [Fact]
    public void Without_IMSA_the_GT_tier_below_the_top_is_the_WEC_alone()
    {
        var offers = End(WithoutImsa(Gt(0, 1, Elms)), Pace.ProperCareer);
        Assert.DoesNotContain(offers, o => o.SeriesId?.StartsWith("lmu-imsa") == true || o.ImsaTeam.Length > 0);
    }

    [Fact]
    public void IMSA_beside_a_seat_stays_only_at_its_tier()
    {
        foreach (var offer in End(Gt(80, 1, Wec, past: (Daytona, "Kessel Racing")), Pace.QuickClimb).Where(o => o.ImsaTeam.Length > 0))
        {
            var seats = FactorySeatRules.SeatsOf(offer, Ladder, Catalog).ToList();
            // The only mix of tiers is the factory deal: the WEC seat with GTD Pro, at the same team.
            if (seats.Select(s => s.Tier).Distinct().Count() > 1)
            {
                Assert.Equal("lmu-imsa-gtdpro", seats[0].Id);
                Assert.Equal(offer.TeamName, offer.ImsaTeam);
            }
        }
    }

    [Fact]
    public void Every_make_has_a_GTD_Pro_team_on_the_grid_in_its_car()
    {
        var brands = Catalog.Teams.Where(t => t.Class == "GT3").SelectMany(t => t.Cars).Select(f => Catalog.Car(f)?.Brand).OfType<string>().Distinct();
        foreach (var brand in brands)
        {
            var team = ImsaGt.ProTeam(brand);
            Assert.NotNull(team);
            Assert.Contains(Catalog.Teams, t => t.Class == "GT3" && t.Name == team && t.Cars.Any(f => Catalog.Car(f)?.Brand == brand));
        }
    }

    [Fact]
    public void Team_names_match_loosely_but_not_a_team_running_under_anothers_name()
    {
        Assert.True(ImsaGt.SameTeam("Heart of Racing", "Heart of Racing Team"));
        Assert.True(ImsaGt.SameTeam("Iron Lynx", "Iron Lynx"));
        Assert.False(ImsaGt.SameTeam("Iron Lynx", "Team Qatar by Iron Lynx"));
        Assert.False(ImsaGt.SameTeam("The Bend Manthey", "Manthey DK Engineering"));
        Assert.False(ImsaGt.IsProSeat("Iron Lynx", "porsche"));
    }

    private static Results.SessionResult ImsaRace()
    {
        var aston = Catalog.Car("Vantage_AMR_GT3Evo_2024")!.CarTypes[0];
        var ferrari = Catalog.Car("Ferrari_296GT3_2023")!.CarTypes[0];
        return new ResultsXml()
            .Car("Pro 1", carType: aston, classPos: 1, team: "Heart of Racing Team", number: "23")
            .Car("Am 1", carType: ferrari, classPos: 2, team: "Kessel Racing", number: "57")
            .Car("Me", classPos: 3, team: "Sample Racing", number: "69", player: true)
            .Car("Pro 2", carType: ferrari, classPos: 4, team: "Vista AF Corse", number: "21")
            .Parse();
    }

    [Fact]
    public void An_IMSA_race_counts_the_players_class_only()
    {
        var gtd = RaceScorer.Score(ImsaGt.Split(ImsaRace(), ImsaGt.Gtd, Catalog));
        var me = gtd.Entries.Single(e => e.Entry.IsPlayer);
        Assert.Equal(2, me.ClassRank);
        Assert.Equal(["Pro 1", "Pro 2"], gtd.Entries.Where(e => e.Entry.CarClass == ImsaGt.GtdPro).Select(e => e.Entry.Name));

        // In a GTD Pro seat the player's own team counts as GTD Pro, whatever the file calls it.
        var pro = RaceScorer.Score(ImsaGt.Split(ImsaRace(), ImsaGt.GtdPro, Catalog));
        Assert.Equal(2, pro.Entries.Single(e => e.Entry.IsPlayer).ClassRank);
        Assert.Equal(["Am 1"], pro.Entries.Where(e => e.Entry.CarClass == ImsaGt.Gtd).Select(e => e.Entry.Name));
    }

    [Fact]
    public void The_ELMS_and_IMSA_calendars_come_from_their_own_events()
    {
        var owned = Catalog.Packs.Select(p => p.Id).ToList();
        var elms = CalendarBuilder.DefaultSeason(Catalog, "GT3", DriverRating.Silver, owned, championship: Championships.Elms);
        Assert.All(elms, r => Assert.StartsWith("european", Catalog.Event(r.EventId)!.Series));

        var imsa = CalendarBuilder.DefaultSeason(Catalog, "GT3", DriverRating.Silver, owned, championship: Imsa.Championship);
        Assert.True(imsa.Count >= Imsa.MinRounds);
        Assert.All(imsa, r => { Assert.True(Catalog.Event(r.EventId)!.Imsa); Assert.Equal("", r.SeriesId); });
    }

    [Fact]
    public void A_GTD_Pro_season_marks_its_IMSA_rounds_and_reads_as_GTD_Pro()
    {
        var career = Gt(80, 1, Wec);
        var season = career.CurrentSeason;
        season.Rounds = CalendarBuilder.DefaultSeason(Catalog, "GT3", DriverRating.Silver, career.OwnedContent, championship: Imsa.Championship);
        season.Car = season.Car with { CarType = Catalog.Car("Vantage_AMR_GT3Evo_2024")!.CarTypes[0], TeamName = "Heart of Racing Team", Folder = "Vantage_AMR_GT3Evo_2024" };
        season.Contract = new Contract { TeamName = "Heart of Racing Team" };
        FactorySeatRules.Signed(career, season, season, new TeamOffer { SeriesId = "lmu-imsa-gtdpro" }, null, Ladder, Catalog);
        Assert.All(season.Rounds, r => Assert.Equal(ImsaGt.GtdPro, r.GtClass));
        Assert.Equal("lmu-imsa-gtdpro", FactorySeatRules.SeriesOf(season, Ladder, Catalog)!.Id);

        // Worked out from the rounds and the team alone, for a season with no named series.
        season.Contract.SeriesId = null;
        Assert.Equal("lmu-imsa-gtdpro", FactorySeatRules.SeriesOf(season, Ladder, Catalog)!.Id);
    }

    [Fact]
    public void An_LMU_careers_seasons_read_as_before()
    {
        var lmu = ProgressionTests.CareerWith(0, "GT3", ProgressionTests.Season(8, _ => 1));
        foreach (var r in lmu.CurrentSeason.Rounds) r.EventId = Wec;
        Assert.Equal("lmu-wec-lmgt3", FactorySeatRules.SeriesOf(lmu.CurrentSeason, Ladder, Catalog)!.Id);
        Assert.All(lmu.CurrentSeason.Rounds, r => Assert.Null(r.GtClass));
    }

    /// <summary>A 2.0 career at the top level in a make's car, the season just ended in <paramref name="rank"/>.</summary>
    private static Career Factory(string folder, string team, int rank, string eventId = Wec)
    {
        var car = Catalog.Car(folder)!;
        var career = Seat(car.Class, 80, rank, eventId, team, []);
        career.CurrentSeason.Car = new CareerCar(car.CarTypes[0], car.Class, "1", team) { Folder = folder };
        return career;
    }

    [Fact]
    public void A_makes_GT_factory_driver_who_meets_the_target_is_called_up_to_its_Hypercar()
    {
        var offers = End(Factory("Vantage_AMR_GT3Evo_2024", "Heart of Racing Team", 1, Daytona), Pace.ProperCareer);
        var call = Assert.Single(offers, o => o.Id.EndsWith("-brand"));
        Assert.Equal("Aston Martin THOR Team", call.TeamName);
        Assert.Equal("lmu-wec-hyper", call.SeriesId);
        Assert.Equal(1, offers.IndexOf(call));
    }

    [Fact]
    public void A_makes_Hypercar_driver_who_falls_short_is_offered_its_GTD_Pro_seat()
    {
        var offers = End(Factory("Cadillac_V-lmdh_2023", "Cadillac WTR", 14), Pace.ProperCareer);
        var call = Assert.Single(offers, o => o.Id.EndsWith("-brand"));
        Assert.Equal("TF Sport", call.TeamName);
        Assert.Equal("gm", Catalog.Car(call.CarFolder)!.Brand);
        Assert.Contains("lmu-imsa-gtdpro", FactorySeatRules.SeatsOf(call, Ladder, Catalog).Select(s => s.Id));
    }

    [Fact]
    public void A_deal_signed_mid_season_is_the_only_offer_at_the_review()
    {
        // Without the early deal, this season brings the GTD Pro call and, held by the pace, the tier's other series.
        var career = Factory("Cadillac_V-lmdh_2023", "Cadillac WTR", 14);
        career.EarlyOffers.Add(new TeamOffer
        {
            Id = "m1-4", Kind = OfferKind.Move, TeamName = "Genesis Magma Racing", CarClass = "Hyper", CarFolder = "Genesis_GMR001_2026",
            Tier = 1, TargetPosition = 3, Early = EarlyOfferStatus.Signed,
        });
        Assert.Equal("Genesis Magma Racing", Assert.Single(End(career, Pace.ProperCareer)).TeamName);
    }

    /// <summary>A champion in a top Hypercar team, three seasons into the top tier, so the pace no longer holds them.</summary>
    private static Career Settled(int seasonsLeft = 1, params Perk[] perks)
    {
        var career = Factory("Cadillac_V-lmdh_2023", "Cadillac WTR", 1);
        career.RaceRoom = true;
        career.CurrentSeason.ReputationRules = Progression.CurrentReputationRules;
        career.CurrentSeason.Contract = new Contract
        {
            TeamName = "Cadillac WTR", Tier = 1, TargetPosition = 3, SeriesId = "lmu-wec-hyper", SeasonsLeft = seasonsLeft, Perks = [.. perks],
        };
        for (var n = 1; n <= 3; n++)
        {
            career.PastSeasons.Add(new Season
            {
                Number = n,
                Car = career.CurrentSeason.Car,
                Contract = new Contract { TeamName = "Cadillac WTR", SeriesId = "lmu-wec-hyper" },
                Rounds = [new Round { Number = 1, EventId = Wec }],
            });
        }
        career.CurrentSeason.Number = 4;
        return career;
    }

    [Fact]
    public void At_the_top_other_series_call_at_every_review_unless_a_deal_holds_the_driver()
    {
        static bool Sideways(TeamOffer o) => o.Id.Contains("-side");
        var settled = Settled();
        Assert.False(FactorySeatRules.Held(settled, Pace.ProperCareer, Ladder.Get("lmu-wec-hyper")!, Ladder, Catalog));

        var calls = End(settled, Pace.ProperCareer).Where(Sideways).ToList();
        Assert.NotEmpty(calls);
        Assert.All(calls, o => Assert.NotEqual("lmu-wec-hyper", o.SeriesId));
        Assert.All(calls, o => Assert.Equal(Tier.Expert, TopTier(o)));
        Assert.All(calls, o => Assert.True(o.Lateral));

        Assert.DoesNotContain(End(Settled(seasonsLeft: 2), Pace.ProperCareer), Sideways);
        Assert.Contains(End(Settled(2, Perk.ReleaseClause), Pace.ProperCareer), Sideways);
    }

    [Fact]
    public void At_the_top_every_other_discipline_is_open_but_the_makes_factory_seats()
    {
        var career = Settled();
        var others = FactorySeatRules.OtherSeries(career, Ladder.Get("lmu-wec-hyper")!, Ladder, Catalog, new Random(1));
        Assert.Contains(others, s => s.Discipline == Discipline.Touring);
        Assert.DoesNotContain(others, s => s.Factory);
    }

    [Fact]
    public void A_double_points_win_in_a_top_seat_brings_a_mid_season_call_that_is_not_a_step_up()
    {
        var kinds = new HashSet<bool>();
        for (var seed = 0; seed < 40; seed++)
        {
            var career = Settled();
            var rounds = career.CurrentSeason.Rounds;
            rounds[3] = ProgressionTests.Counted(4, 1, "Hyper", weight: 2);
            rounds[4] = new Round { Number = 5, EventName = "Round 5", EventId = Wec };
            rounds[5] = new Round { Number = 6, EventName = "Round 6", EventId = Wec };

            Assert.NotNull(MidSeason.AfterRace(career, rounds[3], Catalog, null, DateTimeOffset.UnixEpoch, new Random(seed), Pace.ProperCareer));
            var offer = Assert.Single(career.EarlyOffers);
            Assert.Equal(OfferKind.Move, offer.Kind);
            Assert.NotEqual("Cadillac WTR", offer.TeamName);
            kinds.Add(offer.CarClass == "Hyper");
        }
        // Both a rival team and another series get their turn.
        Assert.Equal(2, kinds.Count);
    }

    [Fact]
    public void A_team_whose_mid_season_offer_ran_out_does_not_call_again_at_the_review()
    {
        var before = End(Settled(), Pace.ProperCareer).Where(o => o.Kind == OfferKind.Move).ToList();
        Assert.Contains(before, o => o.CarClass == "Hyper");
        Assert.Contains(before, o => o.CarClass != "Hyper");
        foreach (var gone in before)
        {
            var career = Settled();
            career.EarlyOffers.Add(new TeamOffer
            {
                Id = "m4-3", Kind = OfferKind.Move, TeamName = gone.TeamName, CarClass = gone.CarClass, CarFolder = gone.CarFolder,
                Tier = gone.Tier, TargetPosition = 3, Early = EarlyOfferStatus.Lapsed,
            });
            Assert.DoesNotContain(End(career, Pace.ProperCareer), o => o.TeamName == gone.TeamName && o.CarClass == gone.CarClass);
        }
    }

    [Fact]
    public void Below_the_top_level_no_make_calls()
    {
        Assert.DoesNotContain(End(Gt(80, 1, Wec, "TF Sport"), Pace.ProperCareer), o => o.Id.EndsWith("-brand"));
    }

    private static (Career Career, Season Next) Cross(string fromFolder, string fromTeam, string toFolder, string toTeam, string toEvent)
    {
        var career = Factory(fromFolder, fromTeam, 1, Daytona);
        career.Reputation = 70;
        var to = Catalog.Car(toFolder)!;
        var next = new Season
        {
            Number = 2,
            Car = new CareerCar(to.CarTypes[0], to.Class, "1", toTeam) { Folder = toFolder },
            Contract = new Contract { TeamName = toTeam },
            Rounds = [new Round { Number = 1, EventId = toEvent }],
        };
        return (career, next);
    }

    [Fact]
    public void Moving_to_the_same_makes_Hypercar_keeps_all_the_GT_reputation()
    {
        var (career, next) = Cross("Vantage_AMR_GT3Evo_2024", "Heart of Racing Team", "Aston_Martin_Valkyrie_2025", "Aston Martin THOR Team", Wec);
        FactorySeatRules.Signed(career, career.CurrentSeason, next, new TeamOffer { SeriesId = "lmu-wec-hyper" }, null, Ladder, Catalog);
        Assert.Equal(70, career.Reputation);
    }

    [Fact]
    public void Crossing_to_another_makes_prototype_counts_half_or_what_the_driver_built_there()
    {
        var (career, next) = Cross("Vantage_AMR_GT3Evo_2024", "Heart of Racing Team", "Ferrari_499P_2023", "Ferrari AF Corse", Wec);
        FactorySeatRules.Signed(career, career.CurrentSeason, next, new TeamOffer { SeriesId = "lmu-wec-hyper" }, null, Ladder, Catalog);
        Assert.Equal(35, career.Reputation);

        (career, next) = Cross("Vantage_AMR_GT3Evo_2024", "Heart of Racing Team", "Ferrari_499P_2023", "Ferrari AF Corse", Wec);
        var driver = new Driver { Reputation = { [Discipline.Prototype] = 50 } };
        FactorySeatRules.Signed(career, career.CurrentSeason, next, new TeamOffer { SeriesId = "lmu-wec-hyper" }, driver, Ladder, Catalog);
        Assert.Equal(50, career.Reputation);
    }

    [Fact]
    public void A_GT_driver_guests_in_an_LMP2_at_the_biggest_race()
    {
        var career = Gt(30, 1, Wec);
        var offers = GuestDrives.MakeOffers(career, Catalog, null, new Random(3));
        Assert.True(offers.Count >= 2);
        var lmp2 = Assert.Single(offers, o => o.CarClass == LmuLadder.Lmp2);
        Assert.False(lmp2.Audition);
        Assert.Equal(offers.Max(o => Catalog.Event(o.EventId)!.Hours), Catalog.Event(lmp2.EventId)!.Hours);
        Assert.All(offers.Where(o => o != lmp2), o => Assert.Equal("GT3", o.CarClass));
    }
}
