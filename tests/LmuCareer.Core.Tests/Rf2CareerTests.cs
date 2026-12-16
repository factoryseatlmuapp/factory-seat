using LmuCareer.Core.Careers;
using LmuCareer.Core.Content;
using LmuCareer.Core.Results;
using LmuCareer.Core.Sims;

namespace LmuCareer.Core.Tests;

/// <summary>rFactor 2 seasons in a Factory Seat career: its catalog, calendars, series and results.</summary>
public sealed class Rf2CareerTests
{
    private static readonly ContentCatalog Catalog = ContentCatalog.Default;
    private static readonly TierLadder Ladder = TierLadder.Default;
    private static readonly DateTimeOffset ArmedAt = new(2026, 12, 13, 12, 0, 0, TimeSpan.Zero);

    /// <summary>What a player with only the free base game has installed.</summary>
    private static List<string> BaseGame() =>
    [
        .. Catalog.Tracks.Where(t => t.Pack == "rf2-base").Select(t => t.Folder),
        .. Catalog.Cars.Where(c => c.Pack == "rf2-base").Select(c => c.Folder),
    ];

    private static List<string> Everything() =>
        [.. Catalog.Tracks.Where(t => t.Sim == Sim.Rf2).Select(t => t.Folder), .. Catalog.Cars.Where(c => c.Sim == Sim.Rf2).Select(c => c.Folder)];

    private static SeriesInfo S(string id) => Ladder.Get(id)!;

    [Fact]
    public void An_rf2_car_tests_at_a_track_on_its_own_series_calendar()
    {
        var career = new Career { Rf2Content = Everything(), RaceRoom = true };
        for (var seed = 0; seed < 20; seed++)
        {
            var venue = TestDays.Venue(career, Catalog, null, "USF Pro 2000", new Random(seed))!;
            Assert.Equal(Sim.Rf2, venue.Sim);
            Assert.StartsWith("rf2-road-to-indy", venue.Series);
        }
    }

    [Fact]
    public void An_rf2_or_raceroom_driver_gets_no_guest_seat_at_an_lmu_race()
    {
        var career = ProgressionTests.CareerWith(60, "FRJ Cup");
        career.Kind = CareerKind.FactorySeat;
        career.RaceRoom = true;
        career.Rf2Content = Everything();
        career.OwnedContent = [.. Catalog.Packs.Select(p => p.Id)];
        Assert.All(GuestDrives.MakeOffers(career, Catalog, null, new Random(1)), o => Assert.Equal(Sim.Lmu, Catalog.Car(o.CarFolder)!.Sim));
    }

    [Fact]
    public void Every_rf2_series_has_cars_and_a_calendar_that_fills_a_season()
    {
        foreach (var s in Ladder.Series.Where(s => s.Sim == Sim.Rf2))
        {
            Assert.True(Catalog.Cars.Any(c => c.Sim == Sim.Rf2 && c.Class == s.CarClass), $"{s.Id}: no car in {s.CarClass}");
            Assert.True(Catalog.Teams.Any(t => t.Class == s.CarClass), $"{s.Id}: no team in {s.CarClass}");
            Assert.True(CalendarBuilder.Rf2Events(Catalog, s.Championship!, null).Count >= CalendarBuilder.Rf2MinRounds, $"{s.Id}: too few events");
        }
        // One series a class, so a season's class says its series.
        Assert.Equal(Ladder.Series.Count(s => s.Sim == Sim.Rf2), Ladder.Series.Where(s => s.Sim == Sim.Rf2).Select(s => s.CarClass).Distinct().Count());
    }

    [Fact]
    public void Rf2_content_never_shows_up_in_an_lmu_calendar()
    {
        var all = Catalog.Packs.Select(p => p.Id).ToList();
        Assert.All(CalendarBuilder.DefaultSeason(Catalog, "GT3", DriverRating.Silver, all), r => Assert.Equal(Sim.Lmu, r.Sim));
        Assert.All(CalendarBuilder.DefaultSeason(Catalog, "LMP2", DriverRating.Silver, all), r => Assert.Equal(Sim.Lmu, r.Sim));
    }

    [Fact]
    public void An_indycar_season_on_the_base_game_runs_its_free_tracks_and_the_500_to_laps()
    {
        var rounds = CalendarBuilder.DefaultSeason(Catalog, "IndyCar", DriverRating.Silver, [], championship: "rf2-indycar", rf2Content: BaseGame());

        Assert.Equal(["NolaMP_2016", "Indianapolis_2020", "Indianapolis_2020", "ISI_Montreal_2000", "Portland_2019"], rounds.Select(r => r.TrackFolder));
        Assert.Equal(Enumerable.Range(1, 5), rounds.Select(r => r.Number));
        Assert.All(rounds, r =>
        {
            Assert.Equal(Sim.Rf2, r.Sim);
            Assert.Equal((1.0, 1.0, 1, 1), (r.FuelMultiplier, r.TireMultiplier, r.TimeScale, r.Stints));
            Assert.Equal(0, r.MinimumDriveShare);
        });
        var indy500 = rounds.Single(r => r.EventId == "rf2-indy-500");
        Assert.Equal(("layout500", 60), (indy500.LayoutFile, indy500.RaceLaps));
        Assert.Null(rounds.Single(r => r.EventId == "rf2-indy-gp").RaceLaps);
        Assert.Equal(45, rounds.Single(r => r.EventId == "rf2-indy-gp").RaceMinutes);
    }

    [Fact]
    public void A_calendar_without_its_dlc_tracks_fills_up_from_the_base_game()
    {
        var gb3 = CalendarBuilder.Rf2Events(Catalog, "rf2-british", BaseGame());
        var full = CalendarBuilder.Rf2Events(Catalog, "rf2-british", Everything());

        Assert.All(gb3, e => Assert.Equal("rf2-british-base", e.Series));
        Assert.Equal(CalendarBuilder.Rf2SeasonRounds, full.Count);
        Assert.Equal(6, full.Count(e => e.Series == "rf2-british"));
        // A substitute never races at a track the real calendar already has.
        var real = full.Where(e => e.Series == "rf2-british").Select(e => e.Folder).ToHashSet();
        Assert.All(full.Where(e => e.Series == "rf2-british-base"), e => Assert.DoesNotContain(e.Folder, real));
    }

    [Fact]
    public void Changing_an_rf2_rounds_length_keeps_it_at_real_time_on_one_tank()
    {
        var round = CalendarBuilder.RoundFor(Catalog, Catalog.Event("rf2-indy-gp")!, "IndyCar", DriverRating.Silver);

        CalendarBuilder.ApplyLength(round, 60, "IndyCar", fuel: 3);

        Assert.Equal((60, 1, 1.0, 1), (round.RaceMinutes, round.TimeScale, round.FuelMultiplier, round.Stints));
    }

    [Fact]
    public void An_rf2_series_is_playable_only_with_rf2_installed_a_car_and_enough_tracks()
    {
        var none = new Career();
        var basic = new Career { Rf2Content = BaseGame() };
        var all = new Career { Rf2Content = Everything() };

        Assert.False(FactorySeatRules.Playable(S("rf2-usf2000"), none, Ladder, Catalog));
        Assert.True(FactorySeatRules.Playable(S("rf2-usf2000"), basic, Ladder, Catalog));
        Assert.True(FactorySeatRules.Playable(S("rf2-indycar"), basic, Ladder, Catalog));
        // The GT3s are DLC, and so is every Formula E track.
        Assert.False(FactorySeatRules.Playable(S("rf2-gt3"), basic, Ladder, Catalog));
        Assert.False(FactorySeatRules.Playable(S("rf2-formula-e"), basic, Ladder, Catalog));
        Assert.True(FactorySeatRules.Playable(S("rf2-gt3"), all, Ladder, Catalog));
        Assert.True(FactorySeatRules.Playable(S("rf2-formula-e"), all, Ladder, Catalog));
    }

    [Fact]
    public void An_rf2_car_can_be_offered_when_its_folder_is_installed()
    {
        var car = Catalog.Car("DallaraIR18_2020")!;

        Assert.False(Progression.CanOffer(car, new Career { OwnedContent = [.. Catalog.Packs.Select(p => p.Id)] }, null));
        Assert.False(Progression.CanOffer(car, new Career { Rf2Content = BaseGame() }, null));
        Assert.True(Progression.CanOffer(car, new Career { Rf2Content = ["dallarair18_2020"] }, null));
        // rF2's list never makes an LMU DLC car the player's.
        var dlc = Catalog.Cars.First(c => c.Sim == Sim.Lmu && c.Pack is not (null or ContentCatalog.BasePack));
        Assert.False(Progression.CanOffer(dlc, new Career { Rf2Content = [dlc.Folder] }, null));
    }

    [Fact]
    public void A_new_driver_with_rf2_starts_in_its_junior_series_and_without_it_in_lmu()
    {
        var withRf2 = FactorySeatRules.StartSeries(new Career { Rf2Content = BaseGame() }, Ladder, Catalog);
        var without = FactorySeatRules.StartSeries(new Career(), Ladder, Catalog);

        Assert.NotEmpty(withRf2);
        Assert.All(withRf2, s => Assert.True(s.Tier == Tier.Junior && s.Sim == Sim.Rf2));
        Assert.All(without, s => Assert.True(s.Tier == Tier.Mid && s.Sim == Sim.Lmu));
        Assert.Contains(without, s => s.CarClass == "LMP3");
    }

    [Fact]
    public void Random_weather_is_rolled_for_lmu_rounds_only()
    {
        var season = CalendarBuilder.DefaultSeason(Catalog, "IndyCar", DriverRating.Silver, [], null, championship: "rf2-indycar", rf2Content: BaseGame());
        var career = new Career { Weather = WeatherMode.Complete, CurrentSeason = new Season { Rounds = CalendarBuilder.Number(season) } };

        Assert.False(Weather.Fill(career, new Random(3)));
        Assert.All(career.CurrentSeason.Rounds, r => Assert.Null(r.Weather));
    }

    [Fact]
    public void An_rf2_class_names_its_own_series()
    {
        Assert.Equal("rf2-indycar", FactorySeatRules.Infer("IndyCar", "WEC", "Team Penske", null, Ladder)?.Id);
        Assert.Equal("rf2-gt3", FactorySeatRules.Infer("rF2 GT3", "WEC", "Team WRT", "bmw", Ladder)?.Id);
        Assert.Equal("lmu-wec-lmgt3", FactorySeatRules.Infer("GT3", "WEC", "Team WRT", "bmw", Ladder)?.Id);
    }

    [Fact]
    public void The_class_up_from_an_rf2_class_is_a_tier_up_in_its_discipline()
    {
        Assert.Equal("USF Pro 2000", Progression.NextClass("USF2000", _ => true));
        Assert.Equal("IndyCar", Progression.NextClass("Formula Renault 3.5", c => c == "IndyCar"));
        // rF2's LMP3 steps up to LMU's LMP2 first: endurance is LMU's home.
        Assert.Equal("LMP2", Progression.NextClass("rF2 LMP3", _ => true));
        Assert.Null(Progression.NextClass("IndyCar", _ => true));
        Assert.True(LmuLadder.Above("USF Pro 2000", "USF2000"));
        Assert.False(LmuLadder.Above("USF2000", "Formula 4"));
        Assert.Equal("IndyCar", LmuLadder.On("IndyCar"));
        Assert.Equal("GT3", LmuLadder.On("Something else"));
    }

    [Fact]
    public void An_rf2_team_asks_for_the_reputation_of_its_tier()
    {
        Assert.Equal(0, Progression.Threshold("USF2000"));
        Assert.Equal(25, Progression.Threshold("USF Pro 2000"));
        Assert.Equal(40, Progression.Threshold("rF2 GT3"));
        Assert.Equal(60, Progression.Threshold("IndyCar"));
        Assert.Equal(0, Progression.Threshold("GT3"));
    }

    [Fact]
    public void Rf2_gt3_loyalty_goes_to_the_make_and_a_cup_car_to_the_team()
    {
        Assert.Equal((LoyaltyKind.Brand, "bmw"), Loyalties.Key("rF2 GT3", "BMW_M4_GT3_2020", "Team WRT", Catalog));
        Assert.Equal((LoyaltyKind.Team, "walkenhorst-motorsport"), Loyalties.Key("M2 Cup", "BMW_M2_CS_2020", "Walkenhorst Motorsport", Catalog));
    }

    private static SessionResult IndyRace(string playerClass, string aiClass = "Dallara IR18") =>
        new ResultsXml
        {
            Course = "Indianapolis -- Brickyard",
            TrackData = @"D:\rFactor 2\Installed\Locations\Indianapolis_2020\1.23\layoutRC.mas",
            RaceMinutes = 45,
            Fuel = 1,
            Tires = 1,
        }
            .Car("Sam Sample", carClass: playerClass, carType: "Dallara IR18", classPos: 2, laps: 30, number: "30", player: true)
            .Car("AI Driver", carClass: aiClass, carType: "Dallara IR18", classPos: 1, laps: 30, number: "5")
            .Car("Other Class", carClass: "Formula Pro", carType: "Formula Pro", classPos: 1, laps: 30, number: "9")
            .Parse("2026_12_13_13_29_11-70R1.xml");

    [Fact]
    public void An_rf2_race_puts_the_players_class_under_the_careers_name_for_it()
    {
        var car = new CareerCar("", "IndyCar", "", "") { Folder = "DallaraIR18_2020" };

        var race = Rf2Adapter.InCareerClass(IndyRace("Dallara IR18"), car, Catalog);

        Assert.Equal(["IndyCar", "IndyCar", "Formula Pro"], race.Entries.Select(e => e.CarClass));
    }

    [Fact]
    public void A_class_the_catalog_knows_the_car_never_writes_is_left_alone()
    {
        var car = new CareerCar("", "IndyCar", "", "") { Folder = "DallaraIR18_2020" };

        var race = Rf2Adapter.InCareerClass(IndyRace("Formula Pro"), car, Catalog);

        Assert.Equal("Formula Pro", race.Player!.CarClass);
    }

    [Fact]
    public void The_first_rf2_race_in_a_car_counts_and_teaches_the_career_its_name()
    {
        // The catalog knows the class the IR18's mod writes, so that check stands in for the name.
        var car = new CareerCar("", "IndyCar", "30", "Sample Racing") { Folder = "DallaraIR18_2020" };
        var round = CalendarBuilder.RoundFor(Catalog, Catalog.Event("rf2-indy-gp")!, "IndyCar", DriverRating.Silver);
        round.State = RoundState.Armed;
        round.ArmedAt = ArmedAt;

        var check = RoundMatcher.Check(Rf2Adapter.InCareerClass(IndyRace("Dallara IR18"), car, Catalog), ArmedAt.AddMinutes(50), round, car);

        Assert.Equal(MatchVerdict.Match, check.Verdict);
        Assert.Equal("Dallara IR18", CareerActions.Learn(car, check.Session.Player!, false, null, null).CarType);
    }

    [Fact]
    public void The_first_rf2_race_in_a_car_whose_class_no_race_has_shown_asks()
    {
        // Without the mod's class on file any class is moved into the career's, so only the player can say.
        var car = new CareerCar("", "IndyCar", "30", "Sample Racing") { Folder = "DallaraDW12_2014" };
        var round = CalendarBuilder.RoundFor(Catalog, Catalog.Event("rf2-indy-gp")!, "IndyCar", DriverRating.Silver);
        round.State = RoundState.Armed;
        round.ArmedAt = ArmedAt;

        var check = RoundMatcher.Check(Rf2Adapter.InCareerClass(IndyRace("Dallara DW12"), car, Catalog), ArmedAt.AddMinutes(50), round, car);

        Assert.Equal(MatchVerdict.NearMiss, check.Verdict);
        Assert.Equal(["first race in this car: rFactor 2 calls it \"Dallara IR18\""], check.Reasons.Select(r => r.ToString()));
    }

    [Fact]
    public void A_round_with_no_layout_matches_any_layout_at_its_track()
    {
        // A custom event at a track the catalog has no layouts for (a Workshop track) names none.
        var car = new CareerCar("Dallara IR18", "IndyCar", "30", "Sample Racing");
        var round = CalendarBuilder.RoundFor(Catalog, Catalog.Event("rf2-indy-montreal")! with { Layout = "" }, "IndyCar", DriverRating.Silver);
        round.State = RoundState.Armed;
        round.ArmedAt = ArmedAt;
        SessionResult At(string folder) => new ResultsXml
        {
            Course = "Montreal 2000",
            TrackData = $@"D:\rFactor 2\Installed\Locations\{folder}\1.0\Montreal.mas",
            RaceMinutes = 45,
            Fuel = 1,
            Tires = 1,
        }.Car("Sam Sample", carClass: "IndyCar", carType: "Dallara IR18", classPos: 1, laps: 30, number: "30", player: true).Parse("R1.xml");

        Assert.Equal("", round.LayoutFile);
        Assert.Equal(MatchVerdict.Match, RoundMatcher.Check(At("ISI_Montreal_2000"), ArmedAt.AddMinutes(50), round, car).Verdict);
        Assert.Equal(MatchVerdict.Ignored, RoundMatcher.Check(At("Portugal_2009"), ArmedAt.AddMinutes(50), round, car).Verdict);
    }

    [Fact]
    public void An_older_rf2_track_names_the_layout_file_its_results_write()
    {
        var round = CalendarBuilder.RoundFor(Catalog, Catalog.Event("rf2-indy-montreal")!, "IndyCar", DriverRating.Silver);
        round.State = RoundState.Armed;
        round.ArmedAt = ArmedAt;
        var raced = new ResultsXml
        {
            Course = "Montreal GP",
            TrackData = @"D:\rFactor 2\Installed\Locations\ISI_Montreal_2000\1.01\Montreal_2006.mas",
            RaceMinutes = 45,
            Fuel = 1,
            Tires = 1,
        }.Car("Sam Sample", carClass: "IndyCar", carType: "Dallara IR18", classPos: 1, laps: 30, number: "30", player: true).Parse("R1.xml");

        Assert.Equal("Montreal_2006", round.LayoutFile);
        Assert.Equal(MatchVerdict.Match, RoundMatcher.Check(raced, ArmedAt.AddMinutes(50), round, new CareerCar("Dallara IR18", "IndyCar", "30", "Sample Racing")).Verdict);
    }

    [Fact]
    public void Rf2_content_lists_the_installed_folders()
    {
        var root = Path.Combine(Path.GetTempPath(), "lmucareer-rf2c-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(Path.Combine(root, "Installed", "Locations", "Portugal_2009"));
            Directory.CreateDirectory(Path.Combine(root, "Installed", "Vehicles", "USF2000_2016"));

            Assert.Equal(["Portugal_2009", "USF2000_2016"], Rf2Adapter.Content(root));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
