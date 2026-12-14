using System.Text.Json.Nodes;
using LmuCareer.Core.Careers;
using LmuCareer.Core.Content;
using LmuCareer.Core.Results;
using LmuCareer.Core.Sims;

namespace LmuCareer.Core.Tests;

/// <summary>RaceRoom seasons in a Factory Seat career: its free content, calendars, series and results.</summary>
public sealed class RaceRoomCareerTests
{
    private static readonly ContentCatalog Catalog = ContentCatalog.Default;
    private static readonly TierLadder Ladder = TierLadder.Default;
    private static readonly DateTimeOffset ArmedAt = new(2026, 12, 13, 12, 0, 0, TimeSpan.Zero);

    private static SeriesInfo S(string id) => Ladder.Get(id)!;

    [Fact]
    public void Every_raceroom_series_has_cars_teams_and_a_season_of_free_tracks()
    {
        var series = Ladder.Series.Where(s => s.Sim == Sim.RaceRoom).ToList();

        Assert.NotEmpty(series);
        foreach (var s in series)
        {
            Assert.True(Catalog.Cars.Any(c => c.Sim == Sim.RaceRoom && c.Class == s.CarClass), $"{s.Id}: no car in {s.CarClass}");
            Assert.True(Catalog.Teams.Count(t => t.Class == s.CarClass) >= 5, $"{s.Id}: too few teams in {s.CarClass}");
            Assert.True(CalendarBuilder.RaceRoomEvents(Catalog, s.Championship!, []).Count >= CalendarBuilder.Rf2MinRounds, $"{s.Id}: too few events");
        }
        Assert.Equal(series.Count, series.Select(s => s.CarClass).Distinct().Count());
        // Each event's layout is one of its track's, by RaceRoom's own ids.
        Assert.All(Catalog.Events.Where(e => e.Sim == Sim.RaceRoom), e => Assert.Contains(e.Layout, Catalog.Track(e.Folder)!.Layouts.Keys));
    }

    [Fact]
    public void Raceroom_classes_never_share_a_name_with_another_sims()
    {
        var raceRoom = Catalog.Cars.Where(c => c.Sim == Sim.RaceRoom).Select(c => c.Class).ToHashSet();

        Assert.DoesNotContain(Catalog.Cars, c => c.Sim != Sim.RaceRoom && raceRoom.Contains(c.Class));
        Assert.All(raceRoom, c => Assert.True(LmuLadder.IsOtherSim(c), c));
    }

    [Fact]
    public void A_raceroom_series_is_playable_only_with_raceroom_installed()
    {
        Assert.False(FactorySeatRules.Playable(S("r3e-frj"), new Career(), Ladder, Catalog));
        Assert.True(FactorySeatRules.Playable(S("r3e-frj"), new Career { RaceRoom = true }, Ladder, Catalog));
        Assert.True(FactorySeatRules.Playable(S("r3e-p2"), new Career { RaceRoom = true }, Ladder, Catalog));
    }

    [Fact]
    public void A_paid_raceroom_series_is_playable_once_one_of_its_cars_is_ticked()
    {
        var gt4 = Catalog.Cars.First(c => c.Sim == Sim.RaceRoom && c.Class == "GTR 4");

        Assert.False(FactorySeatRules.Playable(S("r3e-gt4"), new Career { RaceRoom = true }, Ladder, Catalog));
        Assert.True(FactorySeatRules.Playable(S("r3e-gt4"), new Career { RaceRoom = true, OwnedContent = [gt4.Pack!] }, Ladder, Catalog));
        Assert.False(FactorySeatRules.Playable(S("r3e-gt4"), new Career { OwnedContent = [gt4.Pack!] }, Ladder, Catalog));
    }

    [Fact]
    public void Owned_paid_raceroom_tracks_lead_the_season_and_free_rounds_fill_the_rest()
    {
        var free = CalendarBuilder.RaceRoomEvents(Catalog, "r3e-sprint", []);
        var some = CalendarBuilder.RaceRoomEvents(Catalog, "r3e-sprint", ["r3e-track-1692", "r3e-track-2517"]);

        Assert.Equal(CalendarBuilder.Rf2SeasonRounds, free.Count);
        Assert.All(free, e => Assert.Equal("base", Catalog.Track(e.Folder)!.Pack));
        Assert.Equal(CalendarBuilder.Rf2SeasonRounds, some.Count);
        Assert.Equal(3, some.Count(e => e.Folder is "1692" or "2517"));
        Assert.Equal(some.OrderBy(e => e.Month), some);
    }

    [Fact]
    public void A_new_driver_who_owns_the_f4_car_can_start_in_raceroom_f4()
    {
        var f4 = Catalog.Cars.Single(c => c.Sim == Sim.RaceRoom && c.Class == "Tatuus F4 Cup");
        var start = FactorySeatRules.StartSeries(new Career { RaceRoom = true, OwnedContent = [f4.Pack!] }, Ladder, Catalog);

        Assert.Contains("r3e-f4", start.Select(s => s.Id));
    }

    [Fact]
    public void A_free_raceroom_car_is_always_the_players_and_an_lmu_tick_never_makes_one_theirs()
    {
        var frj = Catalog.Car("4865")!;

        Assert.Equal(Sim.RaceRoom, frj.Sim);
        Assert.True(Progression.CanOffer(frj, new Career { RaceRoom = true }, null));
        var paid = frj with { Pack = "r3e-some-pack" };
        Assert.False(Progression.CanOffer(paid, new Career { OwnedContent = [.. Catalog.Packs.Select(p => p.Id)] }, null));
        Assert.True(Progression.CanOffer(paid, new Career { OwnedContent = ["r3e-some-pack"] }, null));
    }

    [Fact]
    public void A_new_driver_with_raceroom_starts_in_its_free_junior_series()
    {
        var start = FactorySeatRules.StartSeries(new Career { RaceRoom = true }, Ladder, Catalog);

        Assert.Equal(["r3e-frj", "r3e-alpine-cup", "r3e-aquila-cup"], start.Select(s => s.Id));
    }

    [Fact]
    public void A_raceroom_season_runs_its_free_tracks_as_sprints_with_raceroom_s_defaults()
    {
        var rounds = CalendarBuilder.DefaultSeason(Catalog, "FRJ Cup", DriverRating.Silver, [], championship: "r3e-sprint");

        Assert.Equal(CalendarBuilder.Rf2SeasonRounds, rounds.Count);
        Assert.Equal(Enumerable.Range(1, rounds.Count), rounds.Select(r => r.Number));
        Assert.All(rounds, r =>
        {
            Assert.Equal(Sim.RaceRoom, r.Sim);
            Assert.Equal((20, 1, 0.0, 0.0, 1), (r.RaceMinutes, r.TimeScale, r.FuelMultiplier, r.TireMultiplier, r.Stints));
            Assert.Equal(0, r.MinimumDriveShare);
        });
        Assert.DoesNotContain(CalendarBuilder.DefaultSeason(Catalog, "GT3", DriverRating.Silver, [.. Catalog.Packs.Select(p => p.Id)]), r => r.Sim == Sim.RaceRoom);
    }

    [Fact]
    public void The_class_up_from_a_raceroom_class_is_a_tier_up_in_its_discipline()
    {
        Assert.Equal("LMP3", Progression.NextClass("Aquila CR1 Cup", _ => true));
        Assert.Equal("GT3", Progression.NextClass("Alpine A110 Cup", c => c == "GT3"));
        Assert.Equal("Hyper", Progression.NextClass("P2", c => c == "Hyper"));
        // Free RaceRoom has no open-wheel step past Junior: its juniors go to the Silhouette Series,
        // unless rF2 has an open-wheel seat for them.
        bool FreeOnly(string c) => Catalog.Cars.Any(car => car.Class == c && Progression.CanOffer(car, new Career { RaceRoom = true }, null));
        Assert.Equal("Silhouette Series", Progression.NextClass("FRJ Cup", FreeOnly));
        Assert.Equal("USF Pro 2000", Progression.NextClass("FRJ Cup", c => FreeOnly(c) || c == "USF Pro 2000"));
        Assert.Equal(25, Progression.Threshold("Silhouette Series"));
        Assert.Equal(40, Progression.Threshold("P2"));
    }

    [Fact]
    public void A_raceroom_junior_who_meets_the_target_moves_up_to_an_lmu_season()
    {
        var rounds = Enumerable.Range(1, 8).Select(n => ProgressionTests.Counted(n, 1, "Aquila CR1 Cup")).ToArray();
        foreach (var r in rounds) { r.Sim = Sim.RaceRoom; r.EventId = "r3e-sprint-raceroom-gp"; }
        var career = ProgressionTests.CareerWith(0, "Aquila CR1 Cup", rounds);
        career.Kind = CareerKind.FactorySeat;
        career.RaceRoom = true;

        Progression.EndSeason(career, Catalog, install: null, seed: 1, pace: Drivers.Pace.QuickClimb);
        var offer = career.Offers.First(o => o.Kind == OfferKind.Promotion);
        Assert.Equal("LMP3", offer.CarClass);

        var calendar = CalendarBuilder.DefaultSeason(Catalog, offer.CarClass, DriverRating.Silver, career.OwnedContent);
        var next = Progression.StartNextSeason(career, offer.Id, calendar, Catalog);

        Assert.Equal("LMP3", next.Car.CarClass);
        Assert.Equal(Sim.Lmu, Catalog.Car(next.Car.Folder!)!.Sim);
        Assert.All(next.Rounds, r => Assert.Equal(Sim.Lmu, r.Sim));
        Assert.Equal(Sim.RaceRoom, career.PastSeasons.Single().Rounds[0].Sim);
    }

    // A RaceRoom report of an FRJ race at RaceRoom Raceway, built the way 0.9.9.38 writes them.
    private static SessionResult Report(int layout, int laps = 0, double raceSeconds = 1200) =>
        RaceRoomReports.Parse(new JsonObject
        {
            ["schemaVersion"] = 1,
            ["createdAt"] = ArmedAt.AddMinutes(30).ToUnixTimeSeconds(),
            ["sessionType"] = "race",
            ["track"] = new JsonObject { ["trackId"] = 262, ["trackName"] = "RaceRoom Raceway", ["layoutId"] = layout, ["layoutName"] = "Grand Prix", ["lapLengthCm"] = 400000 },
            ["conditions"] = new JsonObject { ["tireWear"] = "off", ["fuelUse"] = "off", ["mechanicalDamage"] = true, ["sessionLengthFormat"] = laps > 0 ? "lap_based" : "time_based", ["sessionMinutes"] = laps > 0 ? 0 : 20, ["sessionLaps"] = laps },
            ["drivers"] = new JsonArray(
                Driver("Sam Sample", 1, 5001, player: true, raceSeconds),
                Driver("AI Driver", 2, 5002, player: false, raceSeconds)),
        }.ToJsonString(), Names);

    private static readonly R3eData Names = R3eData.Parse("""
        { "cars": { "4865": { "Name": "Formula RaceRoom Junior", "Id": 4865, "Class": 253 } }, "classes": { "253": { "Name": "FRJ Cup", "Id": 253 } },
          "liveries": { "5001": { "Name": "#7", "Car": 4865, "Id": 5001, "TeamName": "Team Samsung" }, "5002": { "Name": "#12", "Car": 4865, "Id": 5002, "TeamName": "Castrol Edge Racing" } } }
        """);

    private static JsonObject Driver(string name, int position, int livery, bool player, double raceSeconds) => new()
    {
        ["name"] = name, ["userId"] = 0, ["carId"] = 4865, ["classId"] = 253, ["liveryId"] = livery, ["isPlayer"] = player,
        ["startPosition"] = 0, ["positionOverall"] = position, ["positionClass"] = position, ["finishStatus"] = "FINISHED",
        ["totalTimeMs"] = (long)(raceSeconds * 1000) + position, ["bestLapTimeMs"] = 95000,
        ["laps"] = new JsonArray([.. Enumerable.Range(1, 12).Select(i => (JsonNode)new JsonObject { ["lapNumber"] = i, ["lapTimeMs"] = 100000, ["valid"] = true, ["lapStartEtMs"] = -1 })]),
    };

    [Fact]
    public void A_raceroom_race_counts_for_its_round_on_the_right_layout_only()
    {
        var car = new CareerCar("Formula RaceRoom Junior", "FRJ Cup", "7", "Team Samsung") { Folder = "4865" };
        var round = CalendarBuilder.RoundFor(Catalog, Catalog.Event("r3e-sprint-raceroom-gp")!, "FRJ Cup", DriverRating.Silver);
        round.State = RoundState.Armed;
        round.ArmedAt = ArmedAt;

        var check = RoundMatcher.Check(Report(263), ArmedAt.AddMinutes(50), round, car);
        Assert.True(check.Verdict == MatchVerdict.Match, string.Join("; ", check.Reasons.Select(r => r.ToString())));
        Assert.Equal(MatchVerdict.NearMiss, RoundMatcher.Check(Report(264), ArmedAt.AddMinutes(50), round, car).Verdict);
    }

    [Fact]
    public void A_lap_race_passes_when_it_ran_within_half_a_lap_of_the_briefing()
    {
        var car = new CareerCar("Formula RaceRoom Junior", "FRJ Cup", "7", "Team Samsung") { Folder = "4865" };
        var round = CalendarBuilder.RoundFor(Catalog, Catalog.Event("r3e-sprint-raceroom-gp")!, "FRJ Cup", DriverRating.Silver);
        round.State = RoundState.Armed;
        round.ArmedAt = ArmedAt;

        MatchVerdict Verdict(int laps, double seconds) => RoundMatcher.Check(Report(263, laps, seconds), ArmedAt.AddMinutes(50), round, car).Verdict;

        // The briefing is 20 min: 5 laps of 3:50 come 50 s short, under half a lap.
        Assert.Equal(MatchVerdict.Match, Verdict(5, 1150));
        Assert.Equal(MatchVerdict.Match, Verdict(7, 1610));
        // 4 laps of 4:20 come 2:40 short, more than half a lap: another lap was closer.
        Assert.Equal(MatchVerdict.NearMiss, Verdict(4, 1040));
        var shortRace = RoundMatcher.Check(Report(263, laps: 5, raceSeconds: 646), ArmedAt.AddMinutes(50), round, car);
        Assert.Contains("race ran 10:46, briefing says 20 min", shortRace.Reasons.Select(r => r.ToString()));
    }
}
