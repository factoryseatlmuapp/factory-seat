using LmuCareer.Core.Careers;
using LmuCareer.Core.Content;

namespace LmuCareer.Core.Tests;

/// <summary>
/// 1.5.1: a calendar mixing WEC and ELMS rounds. LMU lists each championship's season with its own
/// layouts and grid, so the car's number on one grid isn't on the other (Reddit report, 11/20).
/// </summary>
public class ChampionshipTests
{
    private static readonly ContentCatalog Catalog = ContentCatalog.Default;

    [Theory]
    [InlineData("le-castellet-4", "ELMS")]
    [InlineData("spa-4", "ELMS")]
    [InlineData("monza-4", "ELMS")]
    [InlineData("spa-6", "WEC")]
    [InlineData("le-mans-24", "WEC")]
    [InlineData("silverstone-6", "WEC")]
    [InlineData("sebring-12", null)]
    [InlineData("daytona-24", null)]
    public void Each_event_belongs_to_its_championship(string eventId, string? championship) =>
        Assert.Equal(championship, Championships.Of(Catalog.Event(eventId)!, Catalog));

    [Theory]
    [InlineData("Silverstone_2025", "layoutELMS", "ELMS")]
    [InlineData("Silverstone_2025", "layoutWEC", "WEC")]
    [InlineData("PortimaoWEC_2023", "layoutPortimaoELMS", "ELMS")]
    [InlineData("LeMans_2023", "layoutLeMans", null)]
    [InlineData("Silverstone_2025", "layoutNational", null)]
    public void A_custom_event_goes_by_its_layout(string folder, string layout, string? championship) =>
        Assert.Equal(championship, Championships.Of(new Round { TrackFolder = folder, LayoutFile = layout }, Catalog));

    private static Career MixedSeason(string number, params string[] eventIds)
    {
        var rounds = eventIds.Select(id => CalendarBuilder.RoundFor(Catalog, Catalog.Event(id)!, "GT3", DriverRating.Silver, minutes: 30)).ToList();
        return new Career
        {
            Name = "Mixed calendar",
            CreatedAt = DateTimeOffset.Now,
            LastPlayedAt = DateTimeOffset.Now,
            CurrentSeason = new Season
            {
                Number = 1,
                Car = new CareerCar("Ferrari 296 LMGT3", "GT3", number, number.Length > 0 ? "AF Corse" : "")
                {
                    OtherCarTypes = ["Ferrari 296 LMGT3 Evo"],
                    Folder = "Ferrari_296GT3_2023",
                },
                Rounds = CalendarBuilder.Number(rounds),
            },
        };
    }

    private static void SaveRace(DirectoryInfo results, Round round, string number, string file)
    {
        new ResultsXml
        {
            Course = round.TrackCourse,
            TrackData = $@"C:\LMU\Installed\Locations\{round.TrackFolder}\1.0\{round.LayoutFile}.mas",
            RaceMinutes = round.RaceMinutes,
            Fuel = round.FuelMultiplier,
            Tires = round.TireMultiplier,
        }
            .Car("Me", carType: "Ferrari 296 LMGT3", player: true, number: number, team: "Some ELMS team")
            .Build().Save(Path.Combine(results.FullName, file));
    }

    [Fact]
    public void An_ELMS_round_counts_any_livery_of_a_WEC_numbered_car_and_keeps_the_number()
    {
        var root = Directory.CreateTempSubdirectory("lmucareer-champ-");
        try
        {
            var store = new CareerStore(Path.Combine(root.FullName, "saves"));
            var results = Directory.CreateDirectory(Path.Combine(root.FullName, "Results"));
            var career = MixedSeason("21", "spa-6", "le-castellet-4");
            var season = career.CurrentSeason;
            season.Rounds[0].State = RoundState.Completed; // raced as #21 before 1.5.1: no NumberChampionship yet

            Assert.False(Championships.AnyLivery(season, season.Rounds[0], Catalog));
            Assert.True(Championships.AnyLivery(season, season.Rounds[1], Catalog));

            var round = RoundFlow.Arm(season, DateTimeOffset.Now.AddMinutes(-5));
            Assert.Equal("le-castellet-4", round.EventId);
            SaveRace(results, round, "50", "R2.xml");

            var evaluation = CareerActions.CheckArmedRound(store, career, results.FullName);
            Assert.Equal(RoundStatus.Ready, evaluation.Status);

            CareerActions.AcceptArmedRound(store, career, evaluation, takeDnf: false, acceptDifferences: false, DateTimeOffset.Now);
            Assert.Equal("21", season.Car.CarNumber);
            Assert.Equal("AF Corse", season.Car.TeamName);
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [Fact]
    public void A_GT3_season_opening_in_the_ELMS_counts_any_livery_and_learns_the_number_in_the_WEC()
    {
        var root = Directory.CreateTempSubdirectory("lmucareer-champ-");
        try
        {
            var store = new CareerStore(Path.Combine(root.FullName, "saves"));
            var results = Directory.CreateDirectory(Path.Combine(root.FullName, "Results"));
            var career = MixedSeason("", "le-castellet-4", "spa-6", "spa-4");
            var season = career.CurrentSeason;

            // The contract's numbers are the WEC grid's, so Le Castellet takes any livery.
            Assert.True(Championships.AnyLivery(season, season.Rounds[0], Catalog));

            var first = RoundFlow.Arm(season, DateTimeOffset.Now.AddMinutes(-5));
            SaveRace(results, first, "50", "R1.xml");
            var evaluation = CareerActions.CheckArmedRound(store, career, results.FullName);
            Assert.Equal(RoundStatus.Ready, evaluation.Status);
            CareerActions.AcceptArmedRound(store, career, evaluation, takeDnf: false, acceptDifferences: false, DateTimeOffset.Now);

            Assert.Equal("", season.Car.CarNumber);
            Assert.Equal("WEC", season.Car.NumberChampionship);
            Assert.False(Championships.AnyLivery(season, season.Rounds[1], Catalog)); // Spa WEC: the first race there sets the number
            Assert.True(Championships.AnyLivery(season, season.Rounds[2], Catalog));  // Spa ELMS

            File.Delete(Path.Combine(results.FullName, "R1.xml"));
            var second = RoundFlow.Arm(season, DateTimeOffset.Now.AddMinutes(-5));
            SaveRace(results, second, "21", "R2.xml");
            evaluation = CareerActions.CheckArmedRound(store, career, results.FullName);
            CareerActions.AcceptArmedRound(store, career, evaluation, takeDnf: false, acceptDifferences: true, DateTimeOffset.Now);
            Assert.Equal("21", season.Car.CarNumber);
            Assert.Equal("WEC", season.Car.NumberChampionship);
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [Fact]
    public void LMP2_numbers_are_the_ELMS_grid_unless_the_season_is_full_WEC()
    {
        Season Lmp2(params string[] ids) => new()
        {
            Number = 1,
            Car = new CareerCar("Oreca 07", "LMP2", "22", "United Autosports"),
            Rounds = CalendarBuilder.Number(ids.Select(id => CalendarBuilder.RoundFor(Catalog, Catalog.Event(id)!, "LMP2", DriverRating.Silver, 30))),
        };

        var elms = Lmp2("barcelona-4", "le-mans-24");
        Assert.False(Championships.AnyLivery(elms, elms.Rounds[0], Catalog));
        Assert.True(Championships.AnyLivery(elms, elms.Rounds[1], Catalog));

        var fullWec = Lmp2("spa-6", "le-mans-24");
        Assert.All(fullWec.Rounds, r => Assert.False(Championships.AnyLivery(fullWec, r, Catalog)));
    }

    [Fact]
    public void A_home_round_still_asks_about_another_number()
    {
        var root = Directory.CreateTempSubdirectory("lmucareer-champ-");
        try
        {
            var store = new CareerStore(Path.Combine(root.FullName, "saves"));
            var results = Directory.CreateDirectory(Path.Combine(root.FullName, "Results"));
            var career = MixedSeason("21", "spa-6", "le-castellet-4");
            var round = RoundFlow.Arm(career.CurrentSeason, DateTimeOffset.Now.AddMinutes(-5));
            SaveRace(results, round, "54", "R1.xml");

            var evaluation = CareerActions.CheckArmedRound(store, career, results.FullName);
            Assert.Equal(RoundStatus.NeedsConfirmation, evaluation.Status);
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [Fact]
    public void The_briefing_file_asks_for_no_number_in_the_other_championship()
    {
        var career = MixedSeason("21", "spa-6", "le-castellet-4");
        career.CurrentSeason.Rounds[0].State = RoundState.Completed;

        var briefing = BriefingFile.For(career, Catalog, "test", DateTimeOffset.Now, null);
        Assert.Null(briefing.Round!.Car.Number);
        Assert.Empty(briefing.Round.Car.LiveryNumbers);
    }
}
