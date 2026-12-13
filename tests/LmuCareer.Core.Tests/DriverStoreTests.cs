using LmuCareer.Core.Drivers;

namespace LmuCareer.Core.Tests;

public sealed class DriverStoreTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "lmucareer-tests-" + Guid.NewGuid().ToString("N"));
    private readonly DriverStore _store;

    public DriverStoreTests() => _store = new DriverStore(_root);

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    private static RecordLine Line(Guid career, int season, int round, int? position) => new()
    {
        Year = 2026 + season - 1, Sim = Sim.Lmu, SeriesId = "elms-lmp3", Tier = Tier.Mid,
        Discipline = Discipline.Prototype, EventId = "barcelona", EventName = "4 Hours of Barcelona",
        CareerId = career, Season = season, Round = round, Position = position,
    };

    [Fact]
    public void A_saved_driver_reads_back_with_reputation_and_record()
    {
        var career = Guid.NewGuid();
        var driver = new Driver { Name = "Doc", BirthYear = 2004, Year = 2026, Pace = Pace.LongRoad };
        driver.AddReputation(Discipline.Prototype, 12.5m);
        driver.Write(Line(career, 1, 2, 4));
        driver.Write(Line(career, 1, 1, null));
        _store.Save(driver);

        var read = _store.Load(driver.Id)!;

        Assert.Equal("Doc", read.Name);
        Assert.Equal(22, read.Age);
        Assert.Equal(Pace.LongRoad, read.Pace);
        Assert.Equal(12.5m, read.ReputationIn(Discipline.Prototype));
        Assert.Equal([1, 2], read.Record.Select(l => l.Round));
        Assert.Null(read.Record[0].Position);
        Assert.True(File.Exists(Path.Combine(_root, "drivers", driver.Id.ToString("N") + ".driver.json")));
    }

    [Fact]
    public void A_round_scored_again_replaces_its_line()
    {
        var career = Guid.NewGuid();
        var driver = new Driver();
        driver.Write(Line(career, 1, 1, 9));
        driver.Write(Line(career, 1, 1, 3));

        Assert.Equal(3, Assert.Single(driver.Record).Position);
    }

    [Fact]
    public void Reputation_from_another_discipline_counts_at_half()
    {
        var driver = new Driver();
        driver.AddReputation(Discipline.OpenWheel, 40);
        driver.AddReputation(Discipline.Prototype, 5);

        Assert.Equal(20, driver.ReputationSeenBy(Discipline.Prototype));
        Assert.Equal(40, driver.ReputationSeenBy(Discipline.OpenWheel));
        Assert.Equal(20, driver.ReputationSeenBy(Discipline.Touring));
    }

    [Fact]
    public void Reputation_never_goes_below_zero()
    {
        var driver = new Driver();
        driver.AddReputation(Discipline.SportsGt, 3);
        driver.AddReputation(Discipline.SportsGt, -10);

        Assert.Equal(0, driver.ReputationIn(Discipline.SportsGt));
    }

    [Fact]
    public void A_damaged_driver_file_falls_back_to_its_backup()
    {
        var driver = new Driver { Name = "Doc" };
        _store.Save(driver);
        driver.Name = "Doc H";
        _store.Save(driver);
        File.WriteAllText(Path.Combine(_root, "drivers", driver.Id.ToString("N") + ".driver.json"), "{ not json");

        Assert.Equal("Doc", _store.Load(driver.Id)!.Name);
    }

    [Fact]
    public void Delete_removes_the_driver_and_its_backups()
    {
        var driver = new Driver { Name = "Doc" };
        _store.Save(driver);
        _store.Save(driver);
        _store.Delete(driver.Id);

        Assert.Null(_store.Load(driver.Id));
        Assert.Empty(Directory.EnumerateFiles(Path.Combine(_root, "drivers")));
    }

    [Theory]
    [InlineData(Pace.QuickClimb, 4)]
    [InlineData(Pace.ProperCareer, 6)]
    [InlineData(Pace.LongRoad, 8)]
    public void Pace_sets_the_hidden_minimum_seasons(Pace pace, int seasons) =>
        Assert.Equal(seasons, FactorySeatTuning.MinimumSeasons(pace));
}
