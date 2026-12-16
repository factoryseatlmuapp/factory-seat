using LmuCareer.Core.Results;
using LmuCareer.Core.Scoring;

namespace LmuCareer.Core.Tests;

public class ScoringTests
{
    private static ScoredEntry Of(ScoredRace race, string name) => race.Entries.Single(e => e.Entry.Name == name);

    [Fact]
    public void Each_class_scores_its_own_top_ten()
    {
        var race = new ResultsXml()
            .Car("Hyper winner", carClass: "Hyper")
            .Car("Hyper second", carClass: "Hyper", classPos: 2)
            .Car("GT3 winner", carClass: "GT3")
            .Parse();

        var scored = RaceScorer.Score(race);

        Assert.Equal(25, Of(scored, "Hyper winner").TotalPoints);
        Assert.Equal(18, Of(scored, "Hyper second").TotalPoints);
        Assert.Equal(25, Of(scored, "GT3 winner").TotalPoints);
    }

    [Fact]
    public void Nothing_beyond_tenth()
    {
        var xml = new ResultsXml();
        for (var p = 1; p <= 11; p++) xml.Car($"Car {p}", classPos: p);

        var scored = RaceScorer.Score(xml.Parse());

        Assert.Equal(1, Of(scored, "Car 10").TotalPoints);
        Assert.Equal(0, Of(scored, "Car 11").TotalPoints);
        Assert.Equal(11, Of(scored, "Car 11").ClassRank);
    }

    [Fact]
    public void Weight_scales_race_points_but_not_the_pole_bonus()
    {
        var race = new ResultsXml().Car("Pole and win").Parse();
        var quali = new ResultsXml { Session = "Qualify" }.Car("Pole and win").Parse();

        var scored = Of(RaceScorer.Score(race, quali, weight: 2), "Pole and win");

        Assert.True(scored.ClassPole);
        Assert.Equal(50, scored.RacePoints);
        Assert.Equal(1, scored.PolePoints);
        Assert.Equal(51, scored.TotalPoints);
    }

    [Fact]
    public void One_and_a_half_points_round_half_up_like_wec()
    {
        var xml = new ResultsXml();
        for (var p = 1; p <= 10; p++) xml.Car($"Car {p}", classPos: p);

        var scored = RaceScorer.Score(xml.Parse(), weight: 1.5m);

        // WEC's 1.5x table: 38-27-23-18-15-12-9-6-3-2.
        decimal[] expected = [38, 27, 23, 18, 15, 12, 9, 6, 3, 2];
        for (var p = 1; p <= 10; p++) Assert.Equal(expected[p - 1], Of(scored, $"Car {p}").RacePoints);
    }

    [Fact]
    public void Disqualified_cars_score_nothing_and_move_everyone_up()
    {
        var race = new ResultsXml()
            .Car("Disqualified", status: "DQ")
            .Car("Inherits the win", classPos: 2)
            .Parse();
        var quali = new ResultsXml { Session = "Qualify" }.Car("Disqualified").Parse();

        var scored = RaceScorer.Score(race, quali);

        Assert.Equal(0, Of(scored, "Disqualified").TotalPoints);
        Assert.Null(Of(scored, "Disqualified").ClassRank);
        Assert.Equal(1, Of(scored, "Inherits the win").ClassRank);
        Assert.Equal(25, Of(scored, "Inherits the win").TotalPoints);
    }

    [Fact]
    public void Finishers_under_seventy_percent_of_the_winners_laps_are_not_classified()
    {
        var race = new ResultsXml()
            .Car("Winner", laps: 10)
            .Car("Seven laps", classPos: 2, laps: 7)
            .Car("Six laps", classPos: 3, laps: 6)
            .Car("Retired", classPos: 4, laps: 9, status: "DNF")
            .Parse();

        var scored = RaceScorer.Score(race);

        Assert.True(Of(scored, "Seven laps").Classified);
        Assert.False(Of(scored, "Six laps").Classified);
        Assert.False(Of(scored, "Retired").Classified);
    }

    [Fact]
    public void Player_below_minimum_drive_share_loses_driver_points_but_the_car_keeps_them()
    {
        var race = new ResultsXml()
            .Car("Sam Sample", player: true, laps: 20, control:
            [
                (1, 4, "PlayerControl"),
                (5, 20, "AIControl"),
            ])
            .Parse();

        var scored = Of(RaceScorer.Score(race, playerMinimumDriveShare: 0.25), "Sam Sample");

        Assert.Equal(0.2, scored.DriveShare, 3);
        Assert.False(scored.DriverEligible);
        Assert.Equal(25, scored.TotalPoints);
        Assert.Equal(0, scored.DriverPoints);
    }

    [Fact]
    public void Half_and_half_clears_the_minimum()
    {
        var race = new ResultsXml()
            .Car("Sam Sample", player: true, laps: 20, control:
            [
                (1, 10, "PlayerControl"),
                (11, 20, "AIControl"),
            ])
            .Parse();

        var scored = Of(RaceScorer.Score(race, playerMinimumDriveShare: 0.29), "Sam Sample");

        Assert.True(scored.DriverEligible);
        Assert.Equal(25, scored.DriverPoints);
    }

    // rF2 at 33 AI with a 26-car IndyCar field (Doc's Indy files, 12/13): the #77 ran twice, once with
    // its own driver and once under a filler name that is different every session.
    private static ScoredRace Overrun(string filler, bool fillerAhead) => RaceScorer.Score(new ResultsXml()
        .Car("Doc Holliday", player: true, classPos: 3, vehicle: "Dallara IR18 #2", number: "2", team: "Penske")
        .Car("Josef Newgarden", classPos: fillerAhead ? 5 : 1, vehicle: "Dallara IR18 #2", number: "2", team: "Penske")
        .Car("Callum Ilott", classPos: fillerAhead ? 4 : 2, vehicle: "Dallara IR18 #77", number: "77", team: "Juncos")
        .Car(filler, classPos: fillerAhead ? 1 : 4, vehicle: "Dallara IR18 #77", number: "77", team: "Juncos")
        .Car("Alex Palou", classPos: fillerAhead ? 2 : 5, vehicle: "Dallara IR18 #10", number: "10", team: "Ganassi")
        .Parse());

    [Fact]
    public void The_player_is_one_driver_in_the_table_under_any_name()
    {
        static ScoredRace Race(string me) => RaceScorer.Score(new ResultsXml()
            .Car(me, player: true, vehicle: "Dallara IR18 #2", number: "2", team: "Penske")
            .Car("Alex Palou", classPos: 2, vehicle: "Dallara IR18 #10", number: "10", team: "Ganassi")
            .Parse());

        var table = Standings.Build([Race("Sam Sample"), Race("S. Sample")]).Single();

        var me = Assert.Single(table.Drivers, d => d.IsPlayer);
        Assert.Equal("S. Sample", me.Name);
        Assert.Equal(2, me.Starts);
    }

    [Fact]
    public void Copies_of_a_car_are_wildcards_left_out_of_the_tables()
    {
        var table = Standings.Build([Overrun("Tim Privett", false), Overrun("Brady Buskirk", true), Overrun("Ken Pavlov", false)]).Single();

        Assert.Equal(["Alex Palou", "Callum Ilott", "Doc Holliday", "Josef Newgarden"], table.Drivers.Select(d => d.Name).Order());
        Assert.Equal(3, table.Wildcards);
        // A wildcard's points don't reach the teams' table either.
        Assert.Equal(table.Drivers.Where(d => d.TeamName == "Juncos").Sum(d => d.Points), table.Teams.Single(t => t.TeamName == "Juncos").Points);
    }

    [Fact]
    public void The_player_and_the_cars_regular_both_score_when_they_share_a_car()
    {
        var table = Standings.Build([Overrun("Tim Privett", false)]).Single();

        Assert.Contains(table.Drivers, d => d.Name == "Doc Holliday");
        Assert.Contains(table.Drivers, d => d.Name == "Josef Newgarden");
    }

    [Fact]
    public void A_one_make_grid_is_not_mistaken_for_copies_of_one_car()
    {
        var race = RaceScorer.Score(new ResultsXml()
            .Car("Kurt McClane", vehicle: "Formula RaceRoom Junior", number: "20", team: "Shell Powered")
            .Car("Kate Reese", classPos: 2, vehicle: "Formula RaceRoom Junior", number: "30", team: "Sparco Racing")
            .Car("Jerry Callahan", classPos: 3, vehicle: "Formula RaceRoom Junior", number: "24", team: "Orange Sports")
            .Parse());

        var table = Standings.Build([race]).Single();

        Assert.Equal(3, table.Drivers.Count);
        Assert.Equal(0, table.Wildcards);
    }

    [Fact]
    public void A_raceroom_copy_under_the_same_name_scores_once()
    {
        // RaceRoom copies keep the livery's driver name: 42 AI on 18 liveries put K. van der Linde in twice.
        var race = RaceScorer.Score(new ResultsXml()
            .Car("K. van der Linde", classPos: 2, vehicle: "Audi R8 LMS GT3", number: "1", team: "WRT")
            .Car("K. van der Linde", classPos: 6, vehicle: "Audi R8 LMS GT3", number: "1", team: "WRT")
            .Car("B. Dörr", vehicle: "Audi R8 LMS GT3", number: "7", team: "Phoenix")
            .Parse());

        var driver = Standings.Build([race]).Single().Drivers.Single(d => d.Name == "K. van der Linde");

        Assert.Equal(1, driver.Starts);
        Assert.Equal(18, driver.Points);
    }

    [Fact]
    public void A_crew_listed_under_a_different_driver_each_race_stays_in_the_table()
    {
        var round1 = RaceScorer.Score(new ResultsXml().Car("Nicklas Nielsen", vehicle: "Ferrari 499P #50", number: "50").Parse());
        var round2 = RaceScorer.Score(new ResultsXml().Car("Antonio Fuoco", vehicle: "Ferrari 499P #50", number: "50").Parse());

        var table = Standings.Build([round1, round2]).Single();

        Assert.Equal(2, table.Drivers.Count);
        Assert.Equal(0, table.Wildcards);
    }

    [Fact]
    public void Standings_merge_accented_and_plain_spellings_of_one_driver()
    {
        var round1 = RaceScorer.Score(new ResultsXml()
            .Car("François Hériau", team: "Vista AF Corsa")
            .Car("Dan Harper", classPos: 2)
            .Parse());
        var round2 = RaceScorer.Score(new ResultsXml()
            .Car("Dan Harper")
            .Car("Francois Heriau", classPos: 2, team: "Vista AF Corse")
            .Parse());

        var table = Standings.Build([round1, round2]).Single();

        Assert.Equal(2, table.Drivers.Count);

        // One driver, shown under the most recent spelling and team.
        var heriau = table.Drivers.Single(d => d.Name.StartsWith("Fran"));
        Assert.Equal("Francois Heriau", heriau.Name);
        Assert.Equal("Vista AF Corse", heriau.TeamName);
        Assert.Equal([1, 2], heriau.RoundRanks);
        Assert.Equal(43, heriau.Points);
    }

    [Fact]
    public void Countback_puts_more_wins_ahead_on_equal_points()
    {
        // A: P1 then P10 = 25 + 1. B: P2 then P6 = 18 + 8. Level on 26; A has the win.
        var round1 = RaceScorer.Score(new ResultsXml()
            .Car("A")
            .Car("B", classPos: 2)
            .Parse());
        var xml = new ResultsXml();
        for (var p = 1; p <= 10; p++) xml.Car(p switch { 6 => "B", 10 => "A", _ => $"Filler {p}" }, classPos: p);
        var round2 = RaceScorer.Score(xml.Parse());

        var drivers = Standings.Build([round1, round2]).Single().Drivers;
        var a = drivers.Single(d => d.Name == "A");
        var b = drivers.Single(d => d.Name == "B");

        Assert.Equal(a.Points, b.Points);
        Assert.True(drivers.ToList().IndexOf(a) < drivers.ToList().IndexOf(b));
    }

    [Fact]
    public void Qualifying_match_takes_the_latest_session_at_the_same_course_within_the_weekend()
    {
        var race = new ResultsXml { DateTime = 1_790_010_000 }.Car("A").Parse();
        var earlier = new ResultsXml { Session = "Qualify", DateTime = 1_790_009_000 }.Car("A").Parse();
        var latest = new ResultsXml { Session = "Qualify", DateTime = 1_790_009_500 }.Car("A").Parse();
        var elsewhere = new ResultsXml { Session = "Qualify", DateTime = 1_790_009_900, Course = "Spa" }.Car("A").Parse();
        var lastWeek = new ResultsXml { Session = "Qualify", DateTime = 1_789_400_000 }.Car("A").Parse();
        var afterRace = new ResultsXml { Session = "Qualify", DateTime = 1_790_010_100 }.Car("A").Parse();

        Assert.Same(latest, QualifyingMatcher.Find(race, [earlier, latest, elsewhere, lastWeek, afterRace]));
        Assert.Null(QualifyingMatcher.Find(race, [elsewhere, lastWeek, afterRace]));
    }
}
