using LmuCareer.Core.Careers;
using LmuCareer.Core.Content;
using LmuCareer.Core.Drivers;

namespace LmuCareer.Core.Tests;

public class DriverSyncTests
{
    private static readonly ContentCatalog Catalog = ContentCatalog.Default;
    private static readonly TierLadder Ladder = TierLadder.Default;
    private static readonly DateTimeOffset Now = new(2026, 12, 13, 12, 0, 0, TimeSpan.Zero);

    private static Career Lmp3Career()
    {
        var career = ProgressionTests.CareerWith(18, "LMP3",
            ProgressionTests.Counted(1, 3, "LMP3"), ProgressionTests.Counted(2, 1, "LMP3"), new Round { Number = 3, State = RoundState.Skipped });
        career.Kind = CareerKind.FactorySeat;
        career.CreatedAt = Now;
        foreach (var r in career.CurrentSeason.Rounds) r.EventId = "barcelona-4";
        return career;
    }

    [Fact]
    public void Every_counted_round_goes_on_the_record_once()
    {
        var driver = new Driver();
        var career = Lmp3Career();
        DriverSync.Update(driver, career, Ladder, Catalog);
        DriverSync.Update(driver, career, Ladder, Catalog);

        Assert.Equal([1, 2], driver.Record.Select(l => l.Round));
        Assert.Equal([3, 1], driver.Record.Select(l => l.ClassPosition));
        Assert.All(driver.Record, l => Assert.Equal("lmu-elms-lmp3", l.SeriesId));
        Assert.All(driver.Record, l => Assert.Equal(Tier.Mid, l.Tier));
        Assert.All(driver.Record, l => Assert.Equal(2026, l.Year));
    }

    [Fact]
    public void Reputation_lands_in_the_seasons_discipline()
    {
        var driver = new Driver();
        DriverSync.Update(driver, Lmp3Career(), Ladder, Catalog);
        Assert.Equal(18, driver.ReputationIn(Discipline.Prototype));
        Assert.Equal(9, driver.ReputationSeenBy(Discipline.SportsGt));
    }

    [Fact]
    public void A_test_day_isnt_a_race_on_the_record()
    {
        var career = Lmp3Career();
        career.CurrentSeason.Rounds[0].Test = new TestDay();
        var driver = new Driver();
        DriverSync.Update(driver, career, Ladder, Catalog);
        Assert.Equal([2], driver.Record.Select(l => l.Round));
    }

    [Fact]
    public void An_LMU_career_carries_over_as_a_copy()
    {
        var lmu = ProgressionTests.CareerWith(42, "GT3", ProgressionTests.Counted(1, 2));
        lmu.DriverName = "Doc";
        lmu.Nationality = "US";
        var before = System.Text.Json.JsonSerializer.Serialize(lmu);

        var driver = DriverSync.CarryOver(lmu, Ladder, Catalog, Now);

        Assert.Equal("Doc", driver.Name);
        Assert.Equal("US", driver.Nationality);
        Assert.Equal(42, driver.ReputationIn(Discipline.SportsGt));
        Assert.Equal(lmu.Id, driver.CarriedFrom);
        Assert.Equal(before, System.Text.Json.JsonSerializer.Serialize(lmu));
    }

    [Fact]
    public void Only_a_full_LMU_career_carries_over()
    {
        var fs = Lmp3Career();
        Assert.Throws<PlayerError>(() => DriverSync.CarryOver(fs, Ladder, Catalog, Now));
        var championship = ProgressionTests.CareerWith(0, "GT3");
        championship.ChampionshipOnly = true;
        Assert.Throws<PlayerError>(() => DriverSync.CarryOver(championship, Ladder, Catalog, Now));
    }
}
