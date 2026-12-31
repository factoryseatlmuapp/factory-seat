using System.Text.Json;
using System.Text.Json.Nodes;
using LmuCareer.Core.Results;
using LmuCareer.Core.Sims;

namespace LmuCareer.Core.Tests;

/// <summary>RaceRoom session reports, in the shape 0.9.9.38 writes them (schemaVersion 1).</summary>
public sealed class RaceRoomTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "lmucareer-r3e-" + Guid.NewGuid().ToString("N"));

    public RaceRoomTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    // A slice of r3e-data.json: the free Formula RaceRoom Junior and Alpine Cup, and Sepang.
    private static readonly R3eData Names = R3eData.Parse("""
        {
          "cars": {
            "4865": { "Name": "Formula RaceRoom Junior", "Id": 4865, "Class": 253 },
            "13394": { "Name": "Alpine A110 Cup", "Id": 13394, "Class": 13397 }
          },
          "classes": {
            "253": { "Name": "FRJ Cup", "Id": 253 },
            "13397": { "Name": "Alpine A110 Cup", "Id": 13397 }
          },
          "tracks": {
            "6340": { "Name": "Sepang International Circuit", "Id": 6340,
              "layouts": [ { "Name": "Grand Prix", "Track": 6340, "MaxNumberOfVehicles": 38, "Id": 6341 } ] }
          },
          "liveries": {
            "5001": { "Name": "#7", "Team": 900, "Car": 4865, "Id": 5001, "TeamName": "Sample Motorsport" },
            "5002": { "Name": "#12", "Team": 901, "Car": 4865, "Id": 5002, "TeamName": "Other Racing" },
            "5003": { "Name": "#3", "Team": 902, "Car": 4865, "Id": 5003, "TeamName": "Third Team" }
          },
          "teams": { "900": { "Name": "Sample Motorsport", "Id": 900 } },
          "manufacturers": {}
        }
        """);

    private sealed record Driver(string Name, int Livery, int Position, string Status = "FINISHED", bool Player = false, long UserId = 0, int[]? LapMs = null, int BestMs = 0, int StartPosition = 0);

    private static string Report(string session, IEnumerable<Driver> drivers, string length = "lap_based", int laps = 5, long createdAt = 1797190000) =>
        new JsonObject
        {
            ["id"] = Guid.NewGuid().ToString("N"),
            ["schemaVersion"] = 1,
            ["gameVersion"] = "0.9.9.38 64-bit",
            ["createdAt"] = createdAt,
            ["sessionType"] = session,
            ["sessionIteration"] = 1,
            ["championshipId"] = "",
            ["track"] = new JsonObject { ["trackId"] = 6340, ["trackName"] = "Sepang International Circuit", ["layoutId"] = 6341, ["layoutName"] = "Grand Prix", ["lapLengthCm"] = 554300 },
            ["conditions"] = new JsonObject
            {
                ["tireWear"] = "normal", ["fuelUse"] = "off", ["mechanicalDamage"] = true,
                ["sessionLengthFormat"] = length, ["sessionMinutes"] = length == "lap_based" ? 0 : 20, ["sessionLaps"] = length == "lap_based" ? laps : 0,
            },
            ["drivers"] = new JsonArray([.. drivers.Select(d =>
            {
                var lapMs = d.LapMs ?? Enumerable.Repeat(130000 + d.Position * 500, laps).ToArray();
                return (JsonNode)new JsonObject
                {
                    ["name"] = d.Name, ["userId"] = d.UserId, ["carId"] = 4865, ["classId"] = 253, ["teamId"] = d.Livery == 5001 ? 900 : 0, ["liveryId"] = d.Livery,
                    ["isPlayer"] = d.Player, ["startPosition"] = d.StartPosition, ["positionOverall"] = d.Position, ["positionClass"] = d.Position,
                    ["finishStatus"] = d.Status, ["totalTimeMs"] = lapMs.Where(x => x > 0).Sum(), ["bestLapTimeMs"] = d.BestMs != 0 ? d.BestMs : lapMs.Where(x => x > 0).DefaultIfEmpty(-1).Min(),
                    ["penaltyWeightHg"] = d.Player ? 600 : 0, ["numPitStops"] = 0,
                    ["laps"] = new JsonArray([.. lapMs.Select((ms, i) => (JsonNode)new JsonObject
                    {
                        ["lapNumber"] = i + 1, ["lapTimeMs"] = ms, ["valid"] = true, ["lapStartEtMs"] = -1,
                        ["sector1Ms"] = ms / 3, ["sector2Ms"] = ms / 3, ["sector3Ms"] = ms - 2 * (ms / 3),
                    })]),
                };
            })]),
        }.ToJsonString();

    private static readonly Driver[] Grid =
    [
        new("AI One", 5002, 1),
        new("Sam Sample", 5001, 2, Player: true),
        new("AI Two", 5003, 3),
    ];

    [Fact]
    public void A_name_raceroom_repeats_scores_once_and_nobody_moves()
    {
        // Past the car's liveries RaceRoom reuses names: the copies race, but only the best one scores.
        Driver[] grid = [new("AI One", 5002, 1), new("AI One", 5002, 2), new("Sam Sample", 5001, 3, Player: true), new("AI One", 5002, 4), new("AI Two", 5003, 5)];
        var scored = Scoring.RaceScorer.Score(RaceRoomReports.Parse(Report("race", grid), Names, "race.json"));

        Assert.Equal(["AI One", "Sam Sample", "AI Two"], scored.Entries.Select(e => e.Entry.Name));
        Assert.Equal([1, 3, 5], scored.Entries.Select(e => e.ClassRank ?? 0));
    }

    [Fact]
    public void The_list_knows_each_cars_liveries_and_each_layouts_grid()
    {
        Assert.Equal(3, Names.LiveriesOf(4865));
        Assert.Equal(0, Names.LiveriesOf(13394));
        Assert.Equal(38, Names.MaxCars(6341));
        Assert.Equal(0, Names.MaxCars(1));
    }

    [Fact]
    public void A_race_report_reads_into_a_session_with_raceroom_names_for_its_ids()
    {
        var race = RaceRoomReports.Parse(Report("race", Grid), Names, "race.json");

        Assert.Equal(SessionKind.Race, race.Kind);
        Assert.True(race.IsSinglePlayer);
        Assert.True(race.IsComplete);
        Assert.Equal("6340", race.TrackFolder);
        Assert.Equal("6341", race.LayoutFile);
        Assert.Equal("Sepang International Circuit - Grand Prix", race.TrackCourse);
        Assert.Equal(5, race.RaceLaps);
        Assert.Equal(0, race.RaceMinutes);
        Assert.Equal(1, race.TireMultiplier);
        Assert.Equal(0, race.FuelMultiplier);

        var me = race.Player!;
        Assert.Equal("Sam Sample", me.Name);
        Assert.Equal("FRJ Cup", me.CarClass);
        Assert.Equal("Formula RaceRoom Junior", me.CarType);
        Assert.Equal("Sample Motorsport", me.TeamName);
        Assert.Equal("7", me.CarNumber);
        Assert.Equal(2, me.Position);
        Assert.Equal(2, me.ClassPosition);
        Assert.Equal(5, me.Laps);
        Assert.Equal(5, me.LapsUnder(Controller.Player));
        Assert.Equal(FinishStatus.Finished, me.Status);
        // Each lap's place comes from when the cars crossed the line.
        Assert.All(me.LapRecords, lap => Assert.Equal(2, lap.Position));
        Assert.All(me.LapRecords, lap => Assert.Equal(2, lap.ClassPosition));
        // A team with no entry of its own still has the livery's name for it.
        Assert.Equal("Other Racing", race.Entries[0].TeamName);
    }

    [Fact]
    public void Another_raceroom_account_in_the_session_makes_it_online()
    {
        var race = RaceRoomReports.Parse(Report("race", [.. Grid, new Driver("Someone Online", 5003, 4, UserId: 42)]), Names);

        Assert.False(race.IsSinglePlayer);
    }

    [Fact]
    public void A_race_with_every_lap_invalid_has_no_best_lap_but_keeps_its_laps()
    {
        var race = RaceRoomReports.Parse(Report("race", [new Driver("Sam Sample", 5001, 1, Player: true, BestMs: -1)]), Names);

        Assert.Null(race.Player!.BestLapSeconds);
        Assert.Equal(5, race.Player.Laps);
    }

    [Fact]
    public void A_retired_car_keeps_the_laps_it_ran()
    {
        var race = RaceRoomReports.Parse(Report("race", [.. Grid.Take(2), new Driver("AI Two", 5003, 3, Status: "DNF", LapMs: [131000, -1])]), Names);

        var out_ = race.Entries.Single(e => e.Name == "AI Two");
        Assert.Equal(FinishStatus.Dnf, out_.Status);
        Assert.Equal(1, out_.Laps);
    }

    [Fact]
    public void A_timed_race_reads_its_minutes()
    {
        var race = RaceRoomReports.Parse(Report("race", Grid, length: "time_based"), Names);

        Assert.Equal(20, race.RaceMinutes);
        Assert.Null(race.RaceLaps);
    }

    [Fact]
    public void The_grid_comes_from_the_qualifying_before_the_race()
    {
        // Qualifying ran in the reverse order, and two AI share a name, as RaceRoom's grids do.
        var drivers = Grid.Append(new Driver("AI One", 5003, 4)).ToArray();
        var qualifying = drivers.Select(d => d with { Position = drivers.Length + 1 - d.Position }).ToArray();
        Write("q.json", Report("qualify", qualifying), DateTime.UtcNow.AddMinutes(-20));
        Write("p.json", Report("practice", drivers), DateTime.UtcNow.AddMinutes(-40));
        var path = Write("r.json", Report("race", drivers), DateTime.UtcNow);

        var race = RaceRoomReports.Load(path, Names);

        Assert.Equal(3, race.Player!.GridPosition);
        Assert.Equal(3, race.Player.ClassGridPosition);
        Assert.Equal(4, race.Entries.Single(e => e.Name == "AI One" && e.Position == 1).GridPosition);
        Assert.Equal(1, race.Entries.Single(e => e.Name == "AI One" && e.Position == 4).GridPosition);
    }

    [Fact]
    public void Qualifying_with_other_drivers_or_long_before_is_not_the_grid()
    {
        Write("q1.json", Report("qualify", Grid.Take(2)), DateTime.UtcNow.AddMinutes(-20));
        Write("q2.json", Report("qualify", Grid), DateTime.UtcNow.AddDays(-2));
        var path = Write("r.json", Report("race", Grid), DateTime.UtcNow);

        Assert.Equal(0, RaceRoomReports.Load(path, Names).Player!.GridPosition);
    }

    [Fact]
    public void Without_raceroom_s_list_the_ids_stand_in_for_names()
    {
        var race = RaceRoomReports.Parse(Report("race", Grid), R3eData.Empty);

        Assert.Equal("Class 253", race.Player!.CarClass);
        Assert.Equal("Car 4865", race.Player.CarType);
    }

    [Fact]
    public void A_file_that_isnt_a_report_says_so()
    {
        Assert.Throws<InvalidDataException>(() => RaceRoomReports.Parse("{ \"half\": ", Names, "x.json"));
        Assert.Throws<InvalidDataException>(() => RaceRoomReports.Parse("{}", Names, "x.json"));
    }

    [Fact]
    public void Raceroom_reports_live_under_documents_and_names_come_from_the_install()
    {
        var adapter = RaceRoomAdapter.Instance;
        var before = adapter.DocumentsFolder;
        try
        {
            adapter.DocumentsFolder = _root;
            Assert.Equal(Path.Combine(_root, "My Games", "SimBin", "RaceRoom Racing Experience", "UserData", "Player1", "SessionReports"), adapter.ResultsFolder("H:\\RaceRoom"));
            Assert.Equal("*.json", adapter.ResultsPattern);
        }
        finally { adapter.DocumentsFolder = before; }

        var install = Path.Combine(_root, "raceroom racing experience");
        Directory.CreateDirectory(Path.Combine(install, "Game", "GameData", "General"));
        Assert.False(adapter.LooksLikeInstall(install));
        File.WriteAllText(Path.Combine(install, "Game", "RRRE64.exe"), "");
        Assert.True(adapter.LooksLikeInstall(install));
        File.WriteAllText(R3eData.PathIn(install), """{ "classes": { "253": { "Name": "FRJ Cup", "Id": 253 } } }""");
        Assert.Equal("FRJ Cup", R3eData.Load(install).ClassName(253));
    }

    [Fact]
    public void Under_proton_the_reports_are_in_the_games_own_prefix()
    {
        var steamapps = Path.Combine(_root, "steamapps");
        Assert.Equal(
            Path.Combine(steamapps, "compatdata", "211500", "pfx", "drive_c", "users", "steamuser", "Documents"),
            RaceRoomAdapter.ProtonDocuments(Path.Combine(steamapps, "common", "raceroom racing experience")));
        Assert.Null(RaceRoomAdapter.ProtonDocuments(Path.Combine(_root, "games", "raceroom")));
    }

    private string Write(string name, string json, DateTime written)
    {
        var path = Path.Combine(_root, name);
        File.WriteAllText(path, json);
        File.SetLastWriteTimeUtc(path, written);
        return path;
    }
}
