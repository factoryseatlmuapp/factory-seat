using LmuCareer.Core.Careers;
using LmuCareer.Core.Content;

namespace LmuCareer.Core.Tests;

public class RookieTryoutTests
{
    private static readonly ContentCatalog Catalog = ContentCatalog.Default;
    private static readonly DateTimeOffset Now = new(2026, 12, 13, 12, 0, 0, TimeSpan.Zero);

    private static Career NewCareer(string carClass = "GT3")
    {
        var career = ProgressionTests.CareerWith(0, carClass,
            Enumerable.Range(1, 3).Select(n => new Round { Number = n, EventName = $"Round {n}" }).ToArray());
        Assert.True(RookieTryouts.Plan(career, Catalog, null, seed: 1));
        return career;
    }

    private static List<Round> Tryouts(Career career) => career.CurrentSeason.Rounds.Where(r => r.Test?.Tryout == true).ToList();

    private static void Run(Career career, Round round, double mine)
    {
        round.State = RoundState.Armed;
        round.ArmedAt = Now;
        round.Practice = new PracticeRead(1, TestDays.MinLaps, mine, 100, "AI 1", null);
        TestDays.Complete(career, Now);
    }

    [Theory]
    [InlineData(true, false, "GT3", true)]
    [InlineData(true, false, "LMP3", true)]
    [InlineData(true, true, "GT3", false)]
    [InlineData(false, false, "GT3", false)]
    public void A_new_Factory_Seat_driver_starting_in_LMU_must_try_out(bool factorySeat, bool carriedOver, string carClass, bool required) =>
        Assert.Equal(required, RookieTryouts.Required(factorySeat, carriedOver, carClass));

    [Fact]
    public void Another_sims_junior_series_holds_no_tryouts()
    {
        var junior = TierLadder.Default.Series.First(s => s.Sim != Sim.Lmu).CarClass;
        Assert.False(RookieTryouts.Required(true, false, junior));
    }

    [Theory]
    [InlineData("GT3")]
    [InlineData("LMP3")]
    [InlineData("LMP2")]
    public void A_new_career_opens_with_a_front_runner_a_midfield_team_and_a_backmarker(string carClass)
    {
        var career = NewCareer(carClass);
        var tryouts = Tryouts(career);

        Assert.Equal([1, 2, 3], tryouts.Select(r => r.Test!.Tier));
        Assert.Equal([1, 2, 3], tryouts.Select(r => r.Number));
        Assert.All(tryouts, r => Assert.Equal(carClass, r.Test!.CarClass));
        Assert.Single(tryouts.Select(r => r.TrackCourse).Distinct());
        Assert.Equal(TryoutState.Pending, career.CurrentSeason.Tryouts);
        Assert.Equal(3, career.CurrentSeason.Contract!.Tier);
    }

    [Fact]
    public void Tryouts_come_before_any_round_that_counts()
    {
        var career = NewCareer();
        Assert.True(career.CurrentSeason.NextRound!.Test!.Tryout);
        Assert.True(Sponsorship.CanSign(career.CurrentSeason));
    }

    [Fact]
    public void The_best_passed_tryout_is_the_season_1_seat()
    {
        var career = NewCareer();
        var tryouts = Tryouts(career);
        Run(career, tryouts[0], mine: 103);
        Run(career, tryouts[1], mine: 100.5);
        Assert.Equal(TryoutState.Pending, career.CurrentSeason.Tryouts);
        Run(career, tryouts[2], mine: 100);

        var season = career.CurrentSeason;
        Assert.Equal(TryoutState.Settled, season.Tryouts);
        Assert.Equal(tryouts[1].Test!.TeamName, season.Contract!.TeamName);
        Assert.Equal(2, season.Contract.Tier);
        Assert.Equal(Progression.TargetFor(2), season.Contract.TargetPosition);
        Assert.Equal(tryouts[1].GuestCar!.Folder, season.Car.Folder);
        Assert.Equal(tryouts[1].GuestNumbers[0], season.Car.CarNumber);
    }

    [Fact]
    public void No_pass_means_the_backmarkers_seat()
    {
        var career = NewCareer();
        var tryouts = Tryouts(career);
        Run(career, tryouts[0], mine: 105);
        RoundFlow.Skip(tryouts[1]);
        RoundFlow.Skip(tryouts[2]);
        RookieTryouts.Settle(career, Now);

        Assert.Equal(TryoutState.Settled, career.CurrentSeason.Tryouts);
        Assert.Equal(tryouts[2].Test!.TeamName, career.CurrentSeason.Contract!.TeamName);
        Assert.Equal(3, career.CurrentSeason.Contract.Tier);
    }

    [Fact]
    public void A_tryout_doesnt_leave_end_of_season_interest()
    {
        var career = NewCareer();
        Run(career, Tryouts(career)[0], mine: 99);
        Assert.Empty(career.Interest);
    }

    [Fact]
    public void Only_season_1_and_only_once()
    {
        var career = NewCareer();
        Assert.False(RookieTryouts.Plan(career, Catalog, null, seed: 1));

        var championship = ProgressionTests.CareerWith(0, "GT3", new Round { Number = 1 });
        championship.ChampionshipOnly = true;
        Assert.False(RookieTryouts.Plan(championship, Catalog, null));
    }

    [Fact]
    public void The_seat_from_tryouts_cant_be_swapped_for_another_car()
    {
        var career = NewCareer();
        var other = Catalog.Cars.First(c => c.Class == "GT3" && c.Folder != career.CurrentSeason.Car.Folder);
        Assert.Throws<PlayerError>(() => CareerActions.ChangeCar(career, other));
    }

    [Fact]
    public void A_career_without_tryouts_saves_nothing_new()
    {
        var career = ProgressionTests.CareerWith(0, "GT3", new Round { Number = 1 });
        var json = System.Text.Json.JsonSerializer.Serialize(career, new System.Text.Json.JsonSerializerOptions { PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase });
        Assert.DoesNotContain("tryout", json, StringComparison.OrdinalIgnoreCase);
    }
}
