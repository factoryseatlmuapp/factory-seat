using LmuCareer.Core.Careers;
using LmuCareer.Core.Content;

namespace LmuCareer.Core.Tests;

/// <summary>What the season says about itself: race numbers around test days, names in sentences, what a sponsor really pays.</summary>
public class SeasonWordingTests
{
    private static Season SeasonOf(params Round[] rounds) => SeasonOn(Progression.CurrentReputationRules, rounds);

    private static Season SeasonOn(int rules, params Round[] rounds) => new() { Number = 1, Rounds = [.. rounds], ReputationRules = rules };

    [Fact]
    public void Test_days_dont_take_a_race_number()
    {
        var first = new Round { Number = 1, EventName = "A" };
        var test = new Round { Number = 2, EventName = "B", Test = new TestDay() };
        var second = new Round { Number = 3, EventName = "C" };
        var season = SeasonOf(first, test, second);
        Assert.Equal(1, season.RaceNumber(first));
        Assert.Equal(2, season.RaceNumber(second));
    }

    [Theory]
    [InlineData("Imola 6 Hours")]
    [InlineData("Indianapolis 500")]
    [InlineData("My own event")]
    [InlineData("")]
    public void A_race_name_stays_as_it_is(string name) => Assert.Null(EventNames.Round(name));

    [Fact]
    public void A_round_named_after_its_track_reads_as_a_round()
    {
        Assert.Equal("RaceRoom Raceway round", EventNames.Round("RaceRoom Raceway (Grand Prix)")?.ToString());
        Assert.Equal("After the Donington Park round.", Phrase.Of("After the {event}.", ("event", "Donington Park")).ToString());
        Assert.Equal("After the Imola 6 Hours.", Phrase.Of("After the {event}.", ("event", "Imola 6 Hours")).ToString());
    }

    [Fact]
    public void Lmu_event_names_are_never_touched() =>
        Assert.All(ContentCatalog.Default.Events.Where(e => ContentCatalog.Default.Track(e.Folder)?.Sim is not (Sim.Rf2 or Sim.RaceRoom)),
            e => Assert.Null(EventNames.Round(e.Name)));

    [Fact]
    public void A_sponsor_in_a_season_of_short_races_shows_what_it_really_pays()
    {
        Assert.Equal(2m, Sponsorship.Pays(SeasonOf(new Round { Number = 1, RaceMinutes = 60 }), 2));
        Assert.Equal(0.7m, Sponsorship.Pays(SeasonOf(new Round { Number = 1, RaceMinutes = 15 }), 2));

        // A Factory Seat season pays gains gentler still, and losses in full: 20-minute races gave +0.7 for a "+2".
        var climb = SeasonOn(Progression.ClimbReputationRules, new Round { Number = 1, RaceMinutes = 20 });
        Assert.Equal(0.7m, Sponsorship.Pays(climb, 2));
        Assert.Equal(-0.9m, Sponsorship.Pays(climb, -2));
    }

    [Fact]
    public void Raceroom_never_says_who_was_penalized_so_a_clean_season_only_asks_for_no_disqualification()
    {
        var deal = new SponsorDeal { Objective = ObjectiveKind.CleanSeason };
        var lmu = SeasonOf(new Round { Number = 1 });
        Assert.Equal("no disqualification all season", Sponsorship.Describe(deal, SeasonOf(new Round { Number = 1, Sim = Sim.RaceRoom })).ToString());
        Assert.Equal(Sponsorship.Describe(deal).ToString(), Sponsorship.Describe(deal, lmu).ToString());
    }

    [Fact]
    public void A_team_is_judged_on_a_whole_season()
    {
        var career = new Career { Name = "x", CurrentSeason = SeasonOf(new Round { Number = 1, State = RoundState.Completed }, new Round { Number = 2 }) };
        Assert.Null(Teams.Judged(career));
        var last = SeasonOf(new Round { Number = 1, State = RoundState.Completed });
        career.PastSeasons.Add(last);
        Assert.Same(last, Teams.Judged(career));
    }
}
