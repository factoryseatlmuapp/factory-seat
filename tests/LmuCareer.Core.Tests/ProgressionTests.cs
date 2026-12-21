using LmuCareer.Core.Careers;
using LmuCareer.Core.Content;
using LmuCareer.Core.Scoring;

namespace LmuCareer.Core.Tests;

public class ProgressionTests
{
    private static readonly ContentCatalog Catalog = ContentCatalog.Default;
    private static readonly string[] AllPacks = Catalog.Packs.Select(p => p.Id).ToArray();

    /// <summary>A counted round where the player finished in <paramref name="playerRank"/> against nine AI cars.</summary>
    internal static Round Counted(int number, int playerRank, string carClass = "GT3", decimal weight = 1,
        string status = "Finished Normally", int penalties = 0, bool customCar = false)
    {
        var xml = new ResultsXml();
        var carType = carClass == "GT3" ? "Lexus RCF LMGT3" : "Oreca 07";
        for (var pos = 1; pos <= 10; pos++)
        {
            if (pos == playerRank) xml.Car("Me", carClass: carClass, carType: carType, classPos: pos, player: true, number: "69", team: "Sample Racing", status: status,
                vehicle: customCar ? "Lexus Custom Team 2026 #397" : "Akkodis ASP Team 2026 #87:LM");
            else xml.Car($"AI {pos}", carClass: carClass, carType: carType, classPos: pos, number: $"{pos}");
        }

        return new Round
        {
            Number = number,
            EventName = weight >= 2 ? "Le Mans 24 Hours" : $"Round {number}",
            PointsWeight = weight,
            State = RoundState.Completed,
            Result = new RoundResult
            {
                RaceFile = $"R{number}.xml",
                PlayerPenalties = penalties,
                Entries = RaceScorer.Score(xml.Parse(), weight: weight).Entries,
            },
        };
    }

    internal static Career CareerWith(decimal reputation, string carClass, params Round[] rounds) => new()
    {
        Reputation = reputation,
        OwnedContent = [.. AllPacks],
        CurrentSeason = new Season
        {
            Number = 1,
            Car = carClass == "GT3"
                ? new CareerCar("Lexus RCF LMGT3", "GT3", "69", "Sample Racing")
                : new CareerCar("Oreca 07", carClass, "69", "Sample Racing"),
            Rounds = rounds.ToList(),
        },
    };

    internal static Round[] Season(int rounds, Func<int, int> rank) =>
        Enumerable.Range(1, rounds).Select(n => Counted(n, rank(n))).ToArray();

    [Fact]
    public void A_dominant_rookie_season_is_capped_and_earns_a_promotion()
    {
        var career = CareerWith(0, "GT3", Season(8, _ => 1));

        Progression.EndSeason(career, Catalog, install: null, seed: 1);

        var review = career.CurrentSeason.Review!;
        Assert.Equal(1, review.ChampionshipPosition);
        Assert.True(review.TargetMet);
        Assert.Equal(Progression.MaxGain, career.Reputation);
        Assert.Contains(review.Items, i => i.Label.StartsWith("Reputation grows at most"));

        Assert.Contains(career.Offers, o => o.Kind == OfferKind.ReSign && o.TeamName == "Sample Racing" && o.CarNumber == "69");
        Assert.Equal(2, career.Offers.Count(o => o.Kind == OfferKind.Promotion && o.CarClass == "LMP3"));
        Assert.All(career.Offers.Where(o => o.Kind == OfferKind.Move), o => Assert.Equal("GT3", o.CarClass));
        Assert.InRange(career.Offers.Count, 2, 4);
    }

    [Fact]
    public void A_short_season_counts_pro_rata()
    {
        var career = CareerWith(0, "GT3", Counted(1, 1));

        Progression.EndSeason(career, Catalog, install: null, seed: 1);

        var review = career.CurrentSeason.Review!;
        Assert.Equal(1.0 / 6, review.SeasonWeight, 3);
        Assert.Equal(new ReputationItem("Championship P1", 2), review.Items[0]);
        Assert.InRange(career.Reputation, 1, 10);
        Assert.DoesNotContain(career.Offers, o => o.Kind == OfferKind.Promotion);
    }

    [Fact]
    public void A_bad_season_costs_reputation_and_the_seat()
    {
        var career = CareerWith(30, "GT3",
            Counted(1, 9, status: "DNF"), Counted(2, 10), Counted(3, 9, penalties: 2), Counted(4, 10), Counted(5, 8), Counted(6, 10));

        Progression.EndSeason(career, Catalog, install: null, seed: 1);

        var review = career.CurrentSeason.Review!;
        Assert.False(review.TargetMet);
        Assert.Contains(new ReputationItem("1 DNF", -2), review.Items);
        Assert.Contains(new ReputationItem("2 penalties", -1), review.Items);
        Assert.Equal(22, career.Reputation);
        Assert.DoesNotContain(career.Offers, o => o.Kind == OfferKind.ReSign);
        Assert.Equal(3, career.Offers.Count(o => o.Kind == OfferKind.Move));
    }

    [Fact]
    public void A_review_saved_before_translations_gets_its_phrases_back()
    {
        var career = CareerWith(0, "GT3", Counted(1, 1, weight: 2), Counted(2, 1), Counted(3, 2), Counted(4, 3));
        Progression.EndSeason(career, Catalog, install: null, seed: 1);
        var review = career.CurrentSeason.Review!;
        // As 1.0 saved it: English labels only, one of them from rules that have since changed.
        review.Items = [.. review.Items.Select(i => i with { Text = null }), new ReputationItem("Something 1.0 counted", 1)];
        career.Offers.Add(new TeamOffer { Id = "noticed", Reason = "your win at the Le Mans 24 Hours" });

        Assert.True(CareerActions.AddPhrases(career));

        Assert.Equal("{n} podiums", review.Items.Single(i => i.Label == "2 podiums").Text!.Text);
        Assert.Equal("Won the {event}", review.Items.Single(i => i.Label == "Won the Le Mans 24 Hours").Text!.Text);
        Assert.Null(review.Items.Single(i => i.Label == "Something 1.0 counted").Text);
        Assert.Equal("Le Mans 24 Hours", career.Offers.Single(o => o.Id == "noticed").ReasonText!.Args["event"]);
        Assert.False(CareerActions.AddPhrases(career));
    }

    [Fact]
    public void An_elms_lmp2_season_is_reviewed_on_every_round_not_just_le_mans()
    {
        var elms = Enumerable.Range(1, 6).Select(n => Counted(n, 1, carClass: "LMP2_ELMS"));
        var career = CareerWith(0, "LMP2", [.. elms, Counted(7, 10, carClass: "LMP2", weight: 2, status: "DNF")]);

        var review = Progression.Review(career.CurrentSeason, 0);

        Assert.Equal(1, review.ChampionshipPosition);
        Assert.Single(career.CurrentSeason.Standings());
    }

    [Fact]
    public void A_title_reviewed_as_nc_before_1_5_3_is_reviewed_again_and_paid_once()
    {
        var elms = Enumerable.Range(1, 6).Select(n => Counted(n, 1, carClass: "LMP2_ELMS"));
        var career = CareerWith(30, "LMP2", [.. elms, Counted(7, 10, carClass: "LMP2", weight: 2, status: "DNF")]);
        var season = career.CurrentSeason;
        season.Review = new SeasonReview { ChampionshipPosition = null, TargetPosition = 6, TargetMet = false, ReputationBefore = 20, ReputationAfter = 18 };
        var key = Loyalties.Key(season, Catalog);
        if (key is { } k) career.Loyalty.Add(new Loyalty { Kind = k.Kind, Id = k.Id, Points = 10, LastSeason = 1 });
        var loyaltyBefore = Loyalties.SeasonGain(season);

        Assert.True(CareerActions.RepairElmsReviews(career, Catalog));

        Assert.Equal(1, season.Review!.ChampionshipPosition);
        Assert.True(season.Review.TargetMet);
        Assert.Equal(20, season.Review.ReputationBefore);
        Assert.Equal(30 + season.Review.ReputationAfter - 18, career.Reputation);
        if (key is { } k2)
            Assert.Equal(10 + Loyalties.SeasonGain(season) - loyaltyBefore, Loyalties.Find(career, k2.Kind, k2.Id)!.Points);

        var reputation = career.Reputation;
        Assert.False(CareerActions.RepairElmsReviews(career, Catalog));
        Assert.Equal(reputation, career.Reputation);
    }

    [Fact]
    public void Only_lmp2_reviews_are_redone()
    {
        var career = CareerWith(30, "GT3", Season(6, _ => 1));
        career.CurrentSeason.Review = new SeasonReview { ChampionshipPosition = null, TargetPosition = 6, ReputationBefore = 20, ReputationAfter = 18 };

        Assert.False(CareerActions.RepairElmsReviews(career, Catalog));
        Assert.Null(career.CurrentSeason.Review!.ChampionshipPosition);
        Assert.Equal(30, career.Reputation);
    }

    [Fact]
    public void A_saved_lmp2_elms_result_loads_as_lmp2()
    {
        var entry = Counted(1, 1, carClass: "LMP2").Result!.Entries[0].Entry;
        var json = System.Text.Json.JsonSerializer.Serialize(entry).Replace("\"LMP2\"", "\"LMP2_ELMS\"");

        var loaded = System.Text.Json.JsonSerializer.Deserialize<LmuCareer.Core.Results.EntryResult>(json)!;

        Assert.Equal("LMP2", loaded.CarClass);
    }

    [Fact]
    public void Big_event_wins_count_extra()
    {
        var career = CareerWith(0, "GT3", Counted(1, 1, weight: 2), Counted(2, 1), Counted(3, 2), Counted(4, 3));

        var review = Progression.Review(career.CurrentSeason, 0);

        Assert.Contains(new ReputationItem("Won the Le Mans 24 Hours", 5), review.Items);
        Assert.Contains(new ReputationItem("1 class win", 2), review.Items);
        Assert.Contains(new ReputationItem("2 podiums", 2), review.Items);
        Assert.Contains(new ReputationItem("Clean season", 3), review.Items);
    }

    [Fact]
    public void The_review_happens_once()
    {
        var career = CareerWith(0, "GT3", Season(6, _ => 1));

        Assert.True(Progression.EndSeason(career, Catalog, install: null, seed: 1));
        var reputation = career.Reputation;
        var offers = career.Offers.Select(o => o.Id).ToList();

        Assert.False(Progression.EndSeason(career, Catalog, install: null, seed: 2));
        Assert.Equal(reputation, career.Reputation);
        Assert.Equal(offers, career.Offers.Select(o => o.Id));
    }

    [Fact]
    public void Offers_only_use_cars_the_player_owns()
    {
        var career = CareerWith(0, "GT3", Season(8, _ => 1));
        career.OwnedContent = [];

        Progression.EndSeason(career, Catalog, install: null, seed: 3);

        Assert.All(career.Offers.Where(o => o.Kind != OfferKind.ReSign),
            o => Assert.True(ContentCatalog.IsOwned(Catalog.Car(o.CarFolder)!.Pack, [])));
        // Without the European packs, the free ADESS is the only LMP3 car on offer.
        Assert.All(career.Offers.Where(o => o.CarClass == "LMP3"), o => Assert.Equal("ADESS_AD25_2026", o.CarFolder));
    }

    [Fact]
    public void Hypercar_teams_want_two_strong_prototype_seasons()
    {
        // 40 plus a capped season = 65: past the prototype road's 60, short of reputation alone's 70.
        var career = CareerWith(40, "LMP2", Enumerable.Range(1, 6).Select(n => Counted(n, 1, carClass: "LMP2")).ToArray());

        Progression.EndSeason(career, Catalog, install: null, seed: 1);
        Assert.DoesNotContain(career.Offers, o => o.CarClass == "Hyper");

        var veteran = CareerWith(40, "LMP2", Enumerable.Range(1, 6).Select(n => Counted(n, 1, carClass: "LMP2")).ToArray());
        veteran.PastSeasons.Add(new Season
        {
            Car = new CareerCar("Ligier JS P325", "LMP3", "69", ""),
            Review = new SeasonReview { ChampionshipPosition = 2, TargetMet = true },
        });

        Progression.EndSeason(veteran, Catalog, install: null, seed: 1);
        Assert.Contains(veteran.Offers, o => o.Kind == OfferKind.Promotion && o.CarClass == "Hyper");
    }

    [Fact]
    public void A_big_enough_reputation_gets_a_hypercar_seat_from_any_class()
    {
        // The tougher road: no prototype seasons, no loyalty, just reputation. Smaller teams call.
        var career = CareerWith(70, "GT3", Season(6, _ => 1));
        career.Path = CareerPath.Gt;
        Progression.EndSeason(career, Catalog, install: null, seed: 1);

        var seat = Assert.Single(career.Offers, o => o.CarClass == "Hyper");
        Assert.Equal(OfferKind.Promotion, seat.Kind);
        Assert.True(seat.Tier >= 2);
        Assert.Equal("your reputation", seat.Reason);
    }

    [Fact]
    public void A_factory_driver_gets_the_makes_hypercar_seat_sooner()
    {
        // Reputation 25 + a capped season = 50: enough for the loyalty road, not the others.
        var career = CareerWith(25, "GT3", Season(6, _ => 1));
        career.Path = CareerPath.Gt;
        career.Loyalty.Add(new Loyalty { Kind = LoyaltyKind.Brand, Id = "toyota", Points = 40 });
        Progression.EndSeason(career, Catalog, install: null, seed: 1);

        // The season took Toyota from 40 to factory driver: Toyota's Hypercar team calls.
        Assert.Equal(LoyaltyStage.FactoryDriver, Loyalties.Stage(Loyalties.Find(career, LoyaltyKind.Brand, "toyota")!.Points));
        var seat = Assert.Single(career.Offers, o => o.CarClass == "Hyper");
        Assert.Equal("Toyota Racing", seat.TeamName);
        Assert.Equal("you're a Toyota / Lexus factory driver", seat.Reason);
    }

    [Fact]
    public void Without_a_door_open_a_gt_driver_stays_in_gt3()
    {
        var career = CareerWith(25, "GT3", Season(6, _ => 1));
        career.Path = CareerPath.Gt;
        Progression.EndSeason(career, Catalog, install: null, seed: 1);
        Assert.All(career.Offers, o => Assert.Equal("GT3", o.CarClass));
    }

    [Fact]
    public void The_prototype_road_starts_in_lmp3()
    {
        var career = CareerWith(30, "GT3", Season(6, _ => 1));
        career.Path = CareerPath.Prototype;
        Progression.EndSeason(career, Catalog, install: null, seed: 1);
        Assert.Contains(career.Offers, o => o.CarClass == "LMP3");
        Assert.DoesNotContain(career.Offers, o => o.CarClass == "LMP2");
    }

    [Fact]
    public void A_career_from_before_paths_picks_its_road_once_and_its_offers_follow()
    {
        var career = CareerWith(30, "GT3", Season(6, _ => 1));
        Progression.EndSeason(career, Catalog, install: null);
        Assert.Contains(career.Offers, o => o.CarClass == "LMP3");

        Progression.ChoosePath(career, CareerPath.Gt, Catalog, install: null);

        Assert.Equal(CareerPath.Gt, career.Path);
        Assert.DoesNotContain(career.Offers, o => o.CarClass is "LMP3" or "LMP2");
        Assert.Throws<PlayerError>(() => Progression.ChoosePath(career, CareerPath.Prototype, Catalog, install: null));
    }

    [Fact]
    public void The_road_is_picked_at_the_end_of_a_season()
    {
        var career = CareerWith(30, "GT3", Season(6, _ => 1));
        Assert.Throws<PlayerError>(() => Progression.ChoosePath(career, CareerPath.Gt, Catalog, install: null));
    }

    [Theory]
    [InlineData(null, "GT3", "LMP3")]
    [InlineData(CareerPath.Gt, "GT3", "Hyper")]
    [InlineData(CareerPath.Prototype, "LMP3", "LMP2")]
    [InlineData(CareerPath.Prototype, "LMP2", "Hyper")]
    [InlineData(CareerPath.Gt, "LMP3", "Hyper")]
    [InlineData(CareerPath.Prototype, "GT3", "LMP3")]
    public void Each_path_has_its_own_next_class(CareerPath? path, string from, string next) =>
        Assert.Equal(next, Progression.NextClass(from, _ => true, path));

    [Fact]
    public void Better_teams_call_as_reputation_grows()
    {
        Assert.Equal(3, Progression.BestTier(0, "GT3"));
        Assert.Equal(2, Progression.BestTier(12, "GT3"));
        Assert.Equal(1, Progression.BestTier(25, "GT3"));
        Assert.Equal(3, Progression.BestTier(25, "LMP3"));
    }

    [Fact]
    public void Signing_an_offer_starts_the_next_season()
    {
        var career = CareerWith(0, "GT3", Season(8, _ => 1));
        Progression.EndSeason(career, Catalog, install: null, seed: 1);
        var offer = career.Offers.First(o => o.Kind == OfferKind.Promotion);
        var rounds = CalendarBuilder.DefaultSeason(Catalog, offer.CarClass, DriverRating.Silver, AllPacks);

        var next = Progression.StartNextSeason(career, offer.Id, rounds, Catalog);

        Assert.Same(next, career.CurrentSeason);
        Assert.Equal(2, next.Number);
        Assert.Equal("LMP3", next.Car.CarClass);
        Assert.Equal("", next.Car.CarNumber);
        Assert.Equal(offer.TeamName, next.Contract!.TeamName);
        Assert.Equal(offer.TargetPosition, next.Contract.TargetPosition);
        Assert.Single(career.PastSeasons);
        Assert.Empty(career.Offers);
        Assert.Equal(Enumerable.Range(1, rounds.Count), next.Rounds.Select(r => r.Number));
    }

    [Fact]
    public void Re_signing_keeps_the_number_and_raises_the_target_after_a_title()
    {
        var career = CareerWith(0, "GT3", Season(8, _ => 1));
        Progression.EndSeason(career, Catalog, install: null, seed: 1);
        var offer = career.Offers.Single(o => o.Kind == OfferKind.ReSign);
        Assert.Equal(3, offer.TargetPosition);

        var next = Progression.StartNextSeason(career, offer.Id, [new Round()], Catalog);

        Assert.Equal(("69", "Sample Racing"), (next.Car.CarNumber, next.Car.TeamName));
    }

    [Fact]
    public void Under_contract_the_team_keeps_you_and_only_a_step_up_can_buy_you_out()
    {
        var career = CareerWith(30, "GT3", Season(6, _ => 3));
        career.CurrentSeason.Contract = new Contract { TeamName = "Sample Racing", Tier = 2, TargetPosition = 6, SeasonsLeft = 2 };

        Progression.EndSeason(career, Catalog, install: null, seed: 1);

        var stay = career.Offers.Single(o => o.Kind == OfferKind.ReSign);
        Assert.True(stay.UnderContract);
        Assert.Equal((6, 1), (stay.TargetPosition, stay.Seasons));
        Assert.DoesNotContain(career.Offers, o => o.Kind == OfferKind.Move);
        Assert.Contains(career.Offers, o => o.Kind == OfferKind.Promotion);

        var next = Progression.StartNextSeason(career, stay.Id, [new Round()], Catalog);
        Assert.Equal(1, next.Contract!.SeasonsLeft);
    }

    [Fact]
    public void A_bad_season_ends_a_contract_early()
    {
        var career = CareerWith(30, "GT3", Season(6, _ => 10));
        career.CurrentSeason.Contract = new Contract { TeamName = "Sample Racing", Tier = 2, TargetPosition = 3, SeasonsLeft = 2 };

        Progression.EndSeason(career, Catalog, install: null, seed: 1);

        Assert.DoesNotContain(career.Offers, o => o.Kind == OfferKind.ReSign);
        Assert.Contains(career.Offers, o => o.Kind == OfferKind.Move);
    }

    [Fact]
    public void A_big_win_gets_you_noticed_and_that_team_calls_at_the_end_of_the_season()
    {
        var career = CareerWith(20, "GT3", Counted(1, 1, weight: 2), Counted(2, 4), Counted(3, 1), Counted(4, 2), Counted(5, 2), Counted(6, 1));

        Assert.Null(Progression.NoticeResult(career, career.CurrentSeason.Rounds[2], Catalog, install: null));
        var interest = Progression.NoticeResult(career, career.CurrentSeason.Rounds[0], Catalog, install: null);

        Assert.NotNull(interest);
        Assert.Equal("your win at the Le Mans 24 Hours", interest.Reason);
        // Reputation 20 is within 15 of LMP3's bar: an LMP3 team takes a look.
        Assert.Equal("LMP3", interest.CarClass);

        // The team also invited them to a test day; skipped, the call still comes.
        RoundFlow.Skip(Assert.Single(career.CurrentSeason.Rounds, r => r.Test is not null));
        Progression.EndSeason(career, Catalog, install: null, seed: 1);
        var offer = career.Offers.Single(o => o.Reason.Length > 0);
        Assert.Equal((interest.TeamName, OfferKind.Promotion), (offer.TeamName, offer.Kind));
    }

    [Fact]
    public void A_step_up_team_calling_never_takes_away_the_seat_in_your_own_class()
    {
        // Promoted on reputation, let go by the team, and an LMP3 team noticed a big win: that call
        // used to fill the one GT3 seat on offer, leaving only step-up seats.
        var career = CareerWith(40, "GT3", Season(6, _ => 10));
        career.Interest.Add(new TeamInterest
        {
            TeamName = "Sample Prototypes", CarClass = "LMP3", CarFolder = "Ligier_JSP325_2025", Tier = 2, Reason = "your win at the Le Mans 24 Hours",
        });

        Progression.EndSeason(career, Catalog, install: null, seed: 1);

        Assert.DoesNotContain(career.Offers, o => o.Kind == OfferKind.ReSign);
        Assert.Contains(career.Offers, o => o.Kind == OfferKind.Promotion && o.TeamName == "Sample Prototypes");
        Assert.Contains(career.Offers, o => o.Kind == OfferKind.Move && o.CarClass == "GT3");
    }

    [Fact]
    public void The_pace_check_compares_best_laps_with_the_fastest_ai_in_class()
    {
        // In the test races best laps are 100.5 + position: a winner is 1 s quicker than P2.
        var winning = CareerWith(0, "GT3", Season(4, _ => 1)).CurrentSeason;
        var summary = PaceCheck.Summarize(winning);
        Assert.Equal(-1.0, summary.Last!.Gap, 3);
        Assert.Equal((3, PaceAdvice.TooEasy), (summary.RecentRounds, summary.Advice));

        var midfield = PaceCheck.Summarize(CareerWith(0, "GT3", Season(3, _ => 3)).CurrentSeason);
        Assert.Equal(2.0, midfield.RecentGap!.Value, 3);
        Assert.Equal(PaceAdvice.TooHard, midfield.Advice);

        Assert.Null(PaceCheck.Summarize(CareerWith(0, "GT3").CurrentSeason).Advice);
    }

    [Fact]
    public void Every_catalog_team_runs_a_catalog_car_in_its_class()
    {
        foreach (var team in Catalog.Teams)
        {
            // GTE teams race GTE Classic careers, off the ladder; another sim's classes are on the tier ladder.
            if (team.Sim == Sim.Lmu) Assert.Contains(team.Class, Progression.Ladder.Append("GTE"));
            else Assert.True(LmuLadder.IsOtherSim(team.Class), $"{team.Name}: {team.Class} has no series");
            Assert.All(team.Cars, folder => Assert.Equal(team.Class, Catalog.Car(folder)?.Class));
        }
    }
}
