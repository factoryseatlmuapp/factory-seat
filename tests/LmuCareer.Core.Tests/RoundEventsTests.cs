using LmuCareer.Core.Careers;
using LmuCareer.Core.Content;

namespace LmuCareer.Core.Tests;

public sealed class RoundEventsTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "lmucareer-events-" + Guid.NewGuid().ToString("N"));
    private readonly CareerStore _store;

    public RoundEventsTests() => _store = new CareerStore(_root);

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    private static Career Sebring() => new()
    {
        Name = "Events",
        CurrentSeason = new Season
        {
            Number = 3,
            Car = new CareerCar("Lexus RCF LMGT3", "GT3", "69", "Sample Racing"),
            Contract = new Contract { TeamName = "Sample Racing", TargetPosition = 4 },
            Rounds =
            [
                new Round { Number = 1, TrackCourse = "Sebring International Raceway", RaceMinutes = 30, FuelMultiplier = 3, TireMultiplier = 3 },
                new Round { Number = 2, TrackCourse = "Sebring International Raceway", RaceMinutes = 30, FuelMultiplier = 3, TireMultiplier = 3 },
            ],
        },
    };

    [Fact]
    public void A_round_logs_each_session_once_and_its_count_with_the_class_place()
    {
        var results = Path.Combine(_root, "Results");
        Directory.CreateDirectory(results);
        var career = Sebring();
        var round = RoundFlow.Arm(career.CurrentSeason, DateTimeOffset.Now.AddMinutes(-5));
        RoundEvents.Armed(_root, career, round, DateTimeOffset.Now.AddMinutes(-5));

        new ResultsXml { Course = "Sebring International Raceway", Fuel = 3, Tires = 3 }
            .Car("Rival", classPos: 1, number: "7").Car("Me", classPos: 2, player: true, number: "69", team: "Sample Racing")
            .Build().Save(Path.Combine(results, "R1.xml"));
        CareerActions.CheckArmedRound(_store, career, results);
        var evaluation = CareerActions.CheckArmedRound(_store, career, results);
        CareerActions.AcceptArmedRound(_store, career, evaluation, takeDnf: false, acceptDifferences: true, DateTimeOffset.Now);

        var events = RoundEvents.Read(_root);
        Assert.Equal([RoundEventKind.Armed, RoundEventKind.Session, RoundEventKind.Counted], events.Select(e => e.Kind));
        Assert.All(events, e => Assert.Equal((career.Id, 3, 1), (e.Career, e.Season, e.Round)));
        Assert.Equal(("Race", "R1.xml"), (events[1].Session, events[1].File));
        Assert.Equal(2, events[2].Finish);
        Assert.Equal("Finished", events[2].Status);
    }

    [Fact]
    public void A_line_cut_short_is_skipped_and_the_file_stays_short()
    {
        var career = Sebring();
        var round = career.CurrentSeason.Rounds[0];
        for (var i = 0; i < 450; i++) RoundEvents.Armed(_root, career, round, DateTimeOffset.Now);
        File.AppendAllText(Path.Combine(_root, RoundEvents.FileName), "{\"at\":\"2026-12");

        var events = RoundEvents.Read(_root);
        Assert.InRange(events.Count, 200, 400);
        RoundEvents.Disarmed(_root, career, round, DateTimeOffset.Now);
        Assert.Equal(RoundEventKind.Disarmed, RoundEvents.Read(_root)[^1].Kind);
    }

    [Fact]
    public void The_briefing_carries_the_last_counted_race_for_a_debrief()
    {
        var results = Path.Combine(_root, "Results");
        Directory.CreateDirectory(results);
        var career = Sebring();
        Assert.Null(BriefingFile.For(career, ContentCatalog.Default, null, DateTimeOffset.Now).LastRound);

        RoundFlow.Arm(career.CurrentSeason, DateTimeOffset.Now.AddMinutes(-5));
        new ResultsXml { Course = "Sebring International Raceway", Fuel = 3, Tires = 3 }
            .Car("Rival", classPos: 1, number: "7").Car("Me", classPos: 2, player: true, number: "69", team: "Sample Racing")
            .Build().Save(Path.Combine(results, "R1.xml"));
        CareerActions.AcceptArmedRound(_store, career, CareerActions.CheckArmedRound(_store, career, results),
            takeDnf: false, acceptDifferences: true, DateTimeOffset.Now);

        var briefing = BriefingFile.For(career, ContentCatalog.Default, null, DateTimeOffset.Now);
        var last = briefing.LastRound!;
        Assert.Equal((3, 1, 2, 4, false), (last.Season, last.Round, last.Finish, last.Target, last.Guest));
        Assert.Equal(2, briefing.Round!.Number);
        Assert.Null(briefing.Seat);
    }

    [Fact]
    public void A_Factory_Seat_briefing_says_where_the_driver_sits()
    {
        var career = Sebring();
        career.Kind = CareerKind.FactorySeat;
        var season = career.CurrentSeason;
        season.Rounds = CalendarBuilder.DefaultSeason(ContentCatalog.Default, "GT3", DriverRating.Silver,
            ContentCatalog.Default.Packs.Select(p => p.Id).ToList(), championship: Imsa.Championship);
        season.Car = new CareerCar(ContentCatalog.Default.Car("Vantage_AMR_GT3Evo_2024")!.CarTypes[0], "GT3", "23", "Heart of Racing Team") { Folder = "Vantage_AMR_GT3Evo_2024" };
        season.Contract = new Contract { TeamName = "Heart of Racing Team" };
        FactorySeatRules.Signed(career, season, season, new TeamOffer { SeriesId = "lmu-imsa-gtdpro" }, null, TierLadder.Default, ContentCatalog.Default);

        var briefing = BriefingFile.For(career, ContentCatalog.Default, null, DateTimeOffset.Now, driver: new Drivers.Driver { Name = "Doc" });
        var seat = briefing.Seat!;
        Assert.Equal(("Doc", "lmu-imsa-gtdpro", Tier.Expert, Discipline.SportsGt, true), (seat.Driver, seat.Id, seat.Tier, seat.Discipline, seat.Factory));
        Assert.Equal(["IMSA GTD Pro"], seat.Series);
        Assert.Equal(ImsaGt.GtdPro, briefing.Round!.GtClass);
    }
}
