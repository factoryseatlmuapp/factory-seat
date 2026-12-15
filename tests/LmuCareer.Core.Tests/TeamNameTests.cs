using LmuCareer.Core.Careers;
using LmuCareer.Core.Results;

namespace LmuCareer.Core.Tests;

/// <summary>2.0: a junior seat's team is the player's to name, whatever the livery says.</summary>
public class TeamNameTests
{
    private static EntryResult Player(string team, string number) =>
        new("Doc", team, number, "Car", "Car", "GT3", true, 1, 1, 1, 1, 10, null, null, 0, FinishStatus.Finished, [], []);

    [Fact]
    public void A_nameless_grid_keeps_the_name_the_player_gave()
    {
        var car = new CareerCar("Car", "GT3", "", "Doc Holliday Racing");

        var learned = CareerActions.Learn(car, Player("", "27"), keepNumber: false, championship: null, home: null);

        Assert.Equal("27", learned.CarNumber);
        Assert.Equal("Doc Holliday Racing", learned.TeamName);
    }

    [Fact]
    public void A_livery_team_does_not_rename_a_team_the_player_named()
    {
        var car = new CareerCar("Aquila CR1 Sports GT", "Aquila CR1 Cup", "", "Silver Line Motorsport") { TeamNamed = true };

        var first = CareerActions.Learn(car, Player("No Regrets Racing", "1"), keepNumber: false, championship: null, home: null);
        var later = CareerActions.Learn(first, Player("Candid Motorsports", "4"), keepNumber: false, championship: null, home: null);

        Assert.Equal("1", first.CarNumber);
        Assert.Equal("Silver Line Motorsport", first.TeamName);
        Assert.Equal("Silver Line Motorsport", later.TeamName);
    }

    [Fact]
    public void A_team_the_player_did_not_name_still_follows_the_livery()
    {
        var learned = CareerActions.Learn(new CareerCar("Car", "GT3", "", ""), Player("No Regrets Racing", "1"), keepNumber: false, championship: null, home: null);

        Assert.Equal("No Regrets Racing", learned.TeamName);
    }

    [Fact]
    public void Naming_the_team_later_keeps_it_through_the_next_race()
    {
        var season = new Season { Car = new CareerCar("Car", "GT3", "", ""), Contract = new Contract { TeamName = "" } };
        CareerActions.NameTeam(season, "Doc Holliday Racing");

        var learned = CareerActions.Learn(season.Car, Player("Brax Racing", "9"), keepNumber: false, championship: null, home: null);

        Assert.Equal("Doc Holliday Racing", learned.TeamName);
    }

    [Fact]
    public void An_unnamed_team_takes_the_players_name_on_the_contract_and_the_car()
    {
        var season = new Season { Car = new CareerCar("Car", "GT3", "", ""), Contract = new Contract { TeamName = "" } };

        CareerActions.NameTeam(season, "  Doc Holliday Racing ");

        Assert.Equal("Doc Holliday Racing", season.Contract!.TeamName);
        Assert.Equal("Doc Holliday Racing", season.Car.TeamName);
    }

    [Fact]
    public void A_team_with_a_name_keeps_it()
    {
        var season = new Season { Car = new CareerCar("Car", "GT3", "7", "Garage 59"), Contract = new Contract { TeamName = "Garage 59" } };

        Assert.Throws<PlayerError>(() => CareerActions.NameTeam(season, "Mine"));
        Assert.Throws<PlayerError>(() => CareerActions.NameTeam(new Season { Car = new CareerCar("Car", "GT3", "", "") }, " "));
    }
}
