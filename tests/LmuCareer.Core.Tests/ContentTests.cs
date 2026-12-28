using LmuCareer.Core.Careers;
using LmuCareer.Core.Content;

namespace LmuCareer.Core.Tests;

public class ContentTests
{
    private static readonly ContentCatalog Catalog = ContentCatalog.Default;
    private static readonly string[] AllPacks = Catalog.Packs.Select(p => p.Id).ToArray();

    [Fact]
    public void Every_event_points_at_a_catalogued_track_and_layout()
    {
        foreach (var e in Catalog.Events)
        {
            var track = Catalog.Track(e.Folder);
            Assert.True(track is not null, $"{e.Id}: no track {e.Folder}");
            Assert.Equal(e.Sim, track!.Sim);
            // An older rFactor 2 track has no layout files: its events name none.
            if (e.Layout.Length == 0 && e.Sim != Sim.Lmu) Assert.Empty(track.Layouts);
            else Assert.True(track.Layouts.ContainsKey(e.Layout), $"{e.Id}: no layout {e.Layout} at {e.Folder}");
        }
    }

    [Fact]
    public void Every_track_and_car_names_a_known_pack()
    {
        var packs = Catalog.Packs.Select(p => p.Id).ToHashSet();
        Assert.All(Catalog.Tracks, t => Assert.Contains(t.Pack, packs));
        // A car with no pack is never offered (Progression.CanOffer), so every car must name one.
        Assert.All(Catalog.Cars, c => Assert.True(c.Pack is not null && packs.Contains(c.Pack), $"{c.Folder}: pack {c.Pack ?? "null"}"));
    }

    [Fact]
    public void Every_team_can_offer_a_seat_with_every_pack_owned()
    {
        var career = new Career { OwnedContent = [.. AllPacks], Rf2Content = [.. Catalog.Cars.Where(c => c.Sim == Sim.Rf2).Select(c => c.Folder)] };
        // A team with no cars listed runs whatever its class has (the LMP3 customer teams).
        Assert.All(Catalog.Teams, t => Assert.True(
            (t.Cars.Count > 0 ? t.Cars.Select(Catalog.Car).OfType<CarInfo>() : Catalog.Cars.Where(c => c.Class == t.Class))
                .Any(car => Progression.CanOffer(car, career, null)),
            $"{t.Name}: no car it can offer"));
    }

    [Fact]
    public void Every_car_says_which_LMU_seasons_list_it()
    {
        Assert.All(Catalog.Cars.Where(c => c.Sim == Sim.Lmu), c =>
        {
            Assert.True(c.Seasons is { Count: > 0 }, $"{c.Folder}: no seasons");
            Assert.All(c.Seasons!, s => Assert.Contains(s.Key, new[] { "WEC", "ELMS" }));
        });
        Assert.Equal([2023], Catalog.Car("SGC_007_2023")!.Seasons!["WEC"]);
        Assert.Equal([2023, 2024, 2025], Catalog.Car("Porsche_963_2023")!.Seasons!["WEC"]);
        Assert.Equal([2025], Catalog.Car("Ginetta_G61Evo_2025")!.Seasons!["ELMS"]);
        Assert.False(Catalog.Car("Ginetta_G61Evo_2025")!.Seasons!.ContainsKey("WEC"));
    }

    [Fact]
    public void Owning_everything_gives_the_eight_round_world_season_in_calendar_order()
    {
        var rounds = CalendarBuilder.DefaultSeason(Catalog, "GT3", DriverRating.Silver, AllPacks);

        Assert.Equal(
            ["qatar-1812", "imola-6", "spa-6", "le-mans-24", "interlagos-6", "cota-6", "fuji-6", "bahrain-8"],
            rounds.Select(r => r.EventId));
        Assert.Equal(Enumerable.Range(1, 8), rounds.Select(r => r.Number));
    }

    [Fact]
    public void Base_game_only_fills_the_world_season_with_base_track_rounds()
    {
        var rounds = CalendarBuilder.DefaultSeason(Catalog, "Hyper", DriverRating.Silver, []);

        Assert.Equal(
            ["sebring-1000", "portimao-6", "spa-6", "le-mans-24", "monza-6", "fuji-6", "bahrain-8"],
            rounds.Select(r => r.EventId));
    }

    [Fact]
    public void Lmp2_runs_the_european_season_plus_le_mans_on_elms_layouts()
    {
        var rounds = CalendarBuilder.DefaultSeason(Catalog, "LMP2", DriverRating.Silver, AllPacks);

        Assert.Equal(
            ["barcelona-4", "le-castellet-4", "le-mans-24", "imola-4", "spa-4", "silverstone-4", "portimao-4"],
            rounds.Select(r => r.EventId));
        Assert.Equal("layoutSpaELMS", rounds.Single(r => r.EventId == "spa-4").LayoutFile);
    }

    [Fact]
    public void Lmp2_can_race_the_full_wec_instead()
    {
        var world = CalendarBuilder.DefaultSeason(Catalog, "Hyper", DriverRating.Silver, AllPacks).Select(r => r.EventId);
        var lmp2 = CalendarBuilder.DefaultSeason(Catalog, "LMP2", DriverRating.Silver, AllPacks, fullWec: true).Select(r => r.EventId);
        Assert.Equal(world, lmp2);
        Assert.Single(lmp2, id => id == "le-mans-24");
    }

    [Fact]
    public void Lmp3_leaves_out_le_mans()
    {
        var rounds = CalendarBuilder.DefaultSeason(Catalog, "LMP3", DriverRating.Silver, AllPacks);
        Assert.DoesNotContain(rounds, r => r.EventId == "le-mans-24");
    }

    [Theory]
    [InlineData(24, null, 360, 4, 2, true)]
    [InlineData(12, null, 180, 4, 2, true)]
    [InlineData(10, null, 30, 20, 3, false)]
    [InlineData(8, null, 30, 16, 3, false)]
    [InlineData(6, null, 30, 12, 3, false)]
    [InlineData(4, null, 30, 8, 3, false)]
    [InlineData(24, 45, 45, 32, 2, false)]
    [InlineData(6, 60, 60, 6, 1, false)]
    [InlineData(24, 50, 45, 32, 2, false)]
    [InlineData(24, 1440, 1440, 1, 1, true)]
    [InlineData(12, 720, 720, 1, 1, true)]
    [InlineData(12, 600, 600, 1, 1, true)]
    [InlineData(24, 720, 720, 2, 2, true)]
    [InlineData(12, 360, 360, 2, 2, true)]
    public void Formats_use_only_values_lmus_menus_offer(
        double hours, int? minutes, int length, int timeScale, int fuel, bool fullPlan)
    {
        var format = RaceFormats.For(hours, minutes);

        Assert.Equal((length, timeScale, fuel, fuel, fullPlan),
            (format.RaceMinutes, format.TimeScale, format.FuelMultiplier, format.TireMultiplier, format.FullStintPlan));
        Assert.Contains(format.RaceMinutes, RaceFormats.RaceLengths);
    }

    [Theory]
    [InlineData(2.67, 160, 160, 1)]
    [InlineData(1.67, 100, 100, 1)]
    [InlineData(2.67, 144, 144, 1)]
    [InlineData(2.67, 180, 180, 1)]
    [InlineData(2.67, null, 30, 5)]
    [InlineData(6, 160, 144, 2)]
    public void A_race_can_run_its_real_length_between_lmus_steps(double hours, int? minutes, int length, int timeScale)
    {
        var format = RaceFormats.For(hours, minutes);
        Assert.Equal((length, timeScale), (format.RaceMinutes, format.TimeScale));
    }

    [Fact]
    public void A_24_hour_race_in_6_hours_has_about_fifteen_stints_of_25_minutes()
    {
        var format = RaceFormats.For(24);
        Assert.Equal(25, format.TankMinutes);
        Assert.Equal(15, format.Stints);
    }

    [Fact]
    public void Time_scale_is_capped_at_x60()
    {
        Assert.Equal(60, RaceFormats.For(24, 5).TimeScale);
    }

    [Theory]
    [InlineData("Hyper", DriverRating.Silver, 6, 0.125)]
    [InlineData("GT3", DriverRating.Silver, 6, 1.75 / 6)]
    [InlineData("GT3", DriverRating.Bronze, 24, 0.25)]
    [InlineData("LMP2", DriverRating.Gold, 4, 0.125)]
    public void Minimum_drive_share_follows_the_wec_rules(string carClass, DriverRating rating, double hours, double expected)
    {
        Assert.Equal(expected, RaceFormats.MinimumDriveShare(carClass, rating, hours), 6);
    }

    [Fact]
    public void Changing_a_rounds_length_keeps_its_name_and_weight()
    {
        var round = CalendarBuilder.RoundFor(Catalog, Catalog.Event("le-mans-24")!, "GT3", DriverRating.Silver);
        CalendarBuilder.ApplyLength(round, 45);

        Assert.Equal(("Le Mans 24 Hours", 2m, 45, 32), (round.EventName, round.PointsWeight, round.RaceMinutes, (int)round.TimeScale));
    }

    [Fact]
    public void Tank_times_come_from_the_class_and_track_with_a_margin()
    {
        Assert.Equal(44.2 * TankTimes.Margin, TankTimes.For("GT3", "LeMans_2023", "layoutLeMans"), 6);
        Assert.Equal(42.8 * TankTimes.Margin, TankTimes.For("GT3", "LeMans_2023", "layoutMulsanne"), 6);
        // A track not measured for the class: the class's median.
        Assert.Equal(44.6 * TankTimes.Margin, TankTimes.For("LMP2", "Interlagos_2024", "layoutInterlagos"), 6);
        Assert.Equal(TankTimes.Fallback, TankTimes.For("Unknown", "Spa_2023", "layoutSpa"));
    }

    [Fact]
    public void A_60_minute_LMP3_race_plans_a_stop_it_will_need()
    {
        // Promo_714 (Oct 15): Imola ELMS, LMP3, 60 minutes. On the old 50-minute guess the plan said
        // Real fuel and one stop; the car went the distance without one.
        var round = new Round { TrackFolder = "ImolaWEC_2024", LayoutFile = "layoutImolaELMS", RealDurationHours = 4 };
        CalendarBuilder.ApplyLength(round, 60, "LMP3");
        Assert.Equal(2, round.FuelMultiplier);
        Assert.Equal(2, round.Stints);
    }

    [Fact]
    public void A_season_planned_before_1_4_drops_the_unneeded_stop_on_rounds_still_to_race()
    {
        Round Short(RoundState state) => new()
        {
            TrackFolder = "Spa_2023", LayoutFile = "", RealDurationHours = 6, RaceMinutes = 15,
            FuelMultiplier = 3, TireMultiplier = 3, Stints = 2, State = state,
        };
        var season = new Season { Car = new CareerCar("Porsche 911 GT3 R", "GT3", "", "") };
        season.Rounds = [Short(RoundState.Completed), Short(RoundState.Upcoming), Short(RoundState.Armed),
            new Round { TrackFolder = "Spa_2023", RealDurationHours = 6, RaceMinutes = 30, FuelMultiplier = 3, Stints = 2 }];

        Assert.True(CalendarBuilder.RefreshPitPlans(season));
        Assert.Equal([2, 1, 1, 2], season.Rounds.Select(r => r.Stints));
        Assert.False(CalendarBuilder.RefreshPitPlans(season));
    }

    [Fact]
    public void A_60_minute_run_of_a_6_hour_race_offers_one_to_three_stops()
    {
        // Mauro (Oct 31): 6 h rounds at 60 minutes, wanting x3 for strategy; the usual plan is Real with one stop.
        var round = new Round { TrackFolder = "Spa_2023", LayoutFile = "", RealDurationHours = 6 };

        var options = CalendarBuilder.PitOptions(round, 60, "GT3");
        Assert.Equal([(1, 2), (2, 3), (3, 4)], options.Select(o => (o.FuelMultiplier, o.Stints)));
        Assert.Equal(2, CalendarBuilder.UsualPlan(round, 60, "GT3").Stints);

        CalendarBuilder.ApplyLength(round, 60, "GT3", fuel: 3);
        Assert.Equal((60, 3, 3, 4), (round.RaceMinutes, round.FuelMultiplier, round.TireMultiplier, round.Stints));
    }

    [Fact]
    public void A_short_race_offers_only_the_no_stop_plan()
    {
        var round = new Round { TrackFolder = "Spa_2023", LayoutFile = "", RealDurationHours = 6 };
        var only = Assert.Single(CalendarBuilder.PitOptions(round, 15, "GT3"));
        Assert.Equal((3, 1), (only.FuelMultiplier, only.Stints));
    }

    [Fact]
    public void A_long_race_at_real_fuel_plans_a_stop_each_time_the_tank_runs_out()
    {
        // Before 1.5 a 2-hour run of a 6-hour race said "pit around halfway" though a tank lasts under an hour.
        var format = RaceFormats.For(6, 120, tankMinutes: 50);
        Assert.Equal((1, 3), (format.FuelMultiplier, format.Stints));
    }

    [Theory]
    // Reddit, Nov 2: a 15/20-minute race planned a stop no one needed; the AI ran it on one tank at x3.
    [InlineData("GT3", "Spa_2023", 15, 1)]    // 51.5 min at Real: ~17 min at x3
    [InlineData("GT3", "Spa_2023", 20, 2)]
    [InlineData("LMP3", "Barcelona_2025", 20, 1)] // 73.2: ~24 min at x3
    [InlineData("LMP3", "Barcelona_2025", 30, 2)]
    [InlineData("LMP2", "Monza_2023", 15, 2)] // 42.2: ~14 min at x3, too close to call it
    public void Short_races_skip_the_stop_only_when_a_tank_clearly_lasts(string carClass, string track, int minutes, int stints)
    {
        var round = new Round { TrackFolder = track, LayoutFile = "", RealDurationHours = 6 };
        CalendarBuilder.ApplyLength(round, minutes, carClass);
        Assert.Equal(3, round.FuelMultiplier);
        Assert.Equal(stints, round.Stints);
    }

    [Theory]
    // TrackData exactly as LMU 1.5 wrote it in offline races on Dec 8 (US Track Pack 3).
    [InlineData(@"H:\SteamLibrary\steamapps\common\Le Mans Ultimate\Installed\Locations\Indianapolis_2026\1.01\layoutIndianapolis_RC.mas", "Road course")]
    [InlineData(@"H:\SteamLibrary\steamapps\common\Le Mans Ultimate\Installed\Locations\WatkinsGlen_2026\1.01\layoutWatkinsGlen.mas", "Full course")]
    [InlineData(@"H:\SteamLibrary\steamapps\common\Le Mans Ultimate\Installed\Locations\WatkinsGlen_2026\1.01\layoutWatkinsGlenShort.mas", "Short course")]
    public void Track_pack_3_results_find_their_layout(string trackData, string layoutName)
    {
        var session = new ResultsXml { TrackData = trackData }.Car("A", player: true).Parse();
        var track = Catalog.Track(session.TrackFolder);
        Assert.NotNull(track);
        Assert.Equal("us-3", track!.Pack);
        Assert.Equal(layoutName, track.Layouts[session.LayoutFile]);
    }
}
