using LmuCareer.Core.Careers;
using LmuCareer.Core.Results;

namespace LmuCareer.Core.Tests;

/// <summary>2.0: rFactor 2 and RaceRoom grids name no teams, so a junior seat's name is the player's.</summary>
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
