using LmuCareer.Core.Careers;
using LmuCareer.Core.Content;
using LmuCareer.Core.Drivers;

namespace LmuCareer.Core.Tests;

public sealed class FactorySeatCareerTests : IDisposable
{
    private static readonly ContentCatalog Catalog = ContentCatalog.Default;
    private static readonly TierLadder Ladder = TierLadder.Default;
    private readonly string _root = Path.Combine(Path.GetTempPath(), "lmucareer-tests-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    private static Career Fresh(string carClass, params Round[] rounds)
    {
        var career = ProgressionTests.CareerWith(0, carClass, rounds.Length > 0 ? rounds : [new Round { Number = 1, EventId = "barcelona-4" }]);
        career.CreatedAt = new DateTimeOffset(2026, 12, 13, 0, 0, 0, TimeSpan.Zero);
        return career;
    }

    [Fact]
    public void A_new_driver_starts_in_the_ELMS_in_LMP3_or_GT3_while_LMU_is_the_only_sim()
    {
        var driver = new Driver { Name = "Rookie", Nationality = "US" };
        var career = Fresh("LMP3");
        career.CurrentSeason.Contract = new Contract { TeamName = "Sample Racing" };
        FactorySeatRules.Begin(career, driver, Ladder, Catalog);
        Assert.Equal(CareerKind.FactorySeat, career.Kind);
        Assert.Equal(driver.Id, career.DriverId);
        Assert.Equal("Rookie", career.DriverName);
        Assert.Equal("lmu-elms-lmp3", career.CurrentSeason.Contract!.SeriesId);

        var gt = Fresh("GT3");
        FactorySeatRules.Begin(gt, new Driver(), Ladder, Catalog);
        Assert.Equal("lmu-elms-lmgt3", FactorySeatRules.SeriesOf(gt.CurrentSeason, Ladder, Catalog)!.Id);

        var error = Assert.Throws<PlayerError>(() => FactorySeatRules.Begin(Fresh("GT3", new Round { Number = 1, EventId = "spa-6" }), new Driver(), Ladder, Catalog));
        Assert.Contains("LMGT3", error.Message);
        Assert.Throws<PlayerError>(() => FactorySeatRules.Begin(Fresh("LMP2"), new Driver(), Ladder, Catalog));
    }

    [Fact]
    public void A_carried_over_GT3_driver_starts_where_they_left_off_at_a_discount_elsewhere()
    {
        var driver = new Driver { CarriedFrom = Guid.NewGuid(), Reputation = new() { [Discipline.SportsGt] = 50 } };
        var gt3 = Fresh("GT3", new Round { Number = 1, EventId = "spa-6" });
        FactorySeatRules.Begin(gt3, driver, Ladder, Catalog);
        Assert.Equal(50, gt3.Reputation);

        var lmp2 = Fresh("LMP2");
        FactorySeatRules.Begin(lmp2, driver, Ladder, Catalog);
        Assert.Equal(25, lmp2.Reputation);
    }

    [Fact]
    public void Saving_the_career_brings_the_drivers_file_up_to_date()
    {
        var drivers = new DriverStore(_root);
        var driver = new Driver { Name = "Rookie" };
        drivers.Save(driver);
        var career = Fresh("LMP3", ProgressionTests.Counted(1, 2, "LMP3"));
        career.CurrentSeason.Rounds[0].EventId = "barcelona-4";
        FactorySeatRules.Begin(career, driver, Ladder, Catalog);
        career.Reputation = 12;

        new CareerStore(_root).Save(career);

        var saved = drivers.Load(driver.Id)!;
        Assert.Single(saved.Record);
        Assert.Equal(2, saved.Record[0].ClassPosition);
        Assert.Equal(12, saved.ReputationIn(Discipline.Prototype));
    }

    [Fact]
    public void Saving_an_LMU_career_makes_no_drivers_folder()
    {
        new CareerStore(_root).Save(Fresh("GT3"));
        Assert.False(Directory.Exists(Path.Combine(_root, "drivers")));
    }
}
