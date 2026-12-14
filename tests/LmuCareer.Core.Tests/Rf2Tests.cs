using LmuCareer.Core.Careers;
using LmuCareer.Core.Results;
using LmuCareer.Core.Sims;

namespace LmuCareer.Core.Tests;

/// <summary>rF2 results and installs, in the shapes rF2 1.1134 writes them (an IndyCar weekend at Indianapolis).</summary>
public sealed class Rf2Tests : IDisposable
{
    private static readonly DateTimeOffset ArmedAt = new(2026, 12, 13, 12, 0, 0, TimeSpan.Zero);
    private static readonly CareerCar Indycar = new("Dallara IR18", "Dallara IR18", "30", "Sample Racing");
    private const string IndyTrackData = @"D:\Steam\steamapps\common\rFactor 2\Installed\Locations\Indianapolis_2020\1.23\layout400.mas";

    private readonly string _root = Path.Combine(Path.GetTempPath(), "lmucareer-rf2-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    private static ResultsXml IndyRace(int laps = 20, string session = "Race") => new()
    {
        Session = session,
        Course = "Indianapolis -- Brickyard",
        TrackData = IndyTrackData,
        RaceMinutes = 0,
        RaceLaps = laps,
        Fuel = 1,
        Tires = 1,
    };

    private static Round IndyRound() => new()
    {
        Number = 1,
        Sim = Sim.Rf2,
        EventName = "Indianapolis 500",
        TrackFolder = "Indianapolis_2020",
        LayoutFile = "layout400",
        TrackCourse = "Indianapolis -- Brickyard",
        RaceMinutes = 40,
        RaceLaps = 20,
        State = RoundState.Armed,
        ArmedAt = ArmedAt,
    };

    private static SessionResult Race(int laps = 20, string status = "Finished Normally", int playerLaps = 20) =>
        IndyRace(laps)
            .Car("Sam Sample", carClass: "Dallara IR18", carType: "Dallara IR18", classPos: 4, laps: playerLaps, status: status, number: "30", player: true)
            .Car("AI Driver", carClass: "Dallara IR18", carType: "Dallara IR18", classPos: 1, laps: playerLaps, status: status == "None" ? "None" : "Finished Normally", number: "5")
            .Parse("2026_12_13_13_29_11-70R1.xml");

    [Fact]
    public void An_rf2_results_file_reads_with_the_lmu_parser()
    {
        var race = Race();

        Assert.Equal(SessionKind.Race, race.Kind);
        Assert.Equal("Indianapolis_2020", race.TrackFolder);
        Assert.Equal("layout400", race.LayoutFile);
        Assert.Equal(0, race.RaceMinutes);
        Assert.Equal(20, race.RaceLaps);
        Assert.True(race.IsComplete);
        Assert.Equal("Dallara IR18", race.Player!.CarClass);
    }

    [Fact]
    public void A_lap_race_matches_on_laps_not_minutes()
    {
        var check = RoundMatcher.Check(Race(), ArmedAt.AddMinutes(50), IndyRound(), Indycar);

        Assert.Equal(MatchVerdict.Match, check.Verdict);
    }

    [Fact]
    public void A_lap_race_of_another_length_is_a_near_miss()
    {
        var check = RoundMatcher.Check(Race(laps: 30), ArmedAt.AddMinutes(50), IndyRound(), Indycar);

        Assert.Equal(MatchVerdict.NearMiss, check.Verdict);
        Assert.Equal(["race length 30 laps, briefing says 20"], check.Reasons.Select(r => r.ToString()));
    }

    [Fact]
    public void After_restarts_only_the_race_that_finished_counts()
    {
        // rF2 writes a new R1 file each restart: two abandoned starts, then the one run to the flag.
        var round = IndyRound();
        SessionCheck At(SessionResult s, int minutes) => RoundMatcher.Check(s, ArmedAt.AddMinutes(minutes), round, Indycar);
        var checks = new[]
        {
            At(Race(status: "None", playerLaps: 0), 10),
            At(Race(status: "None", playerLaps: 3), 20),
            At(Race(), 60),
        };

        var evaluation = RoundFlow.Evaluate(checks);

        Assert.Equal(RoundStatus.Ready, evaluation.Status);
        Assert.Same(checks[2], evaluation.Race);
    }

    [Fact]
    public void A_restart_quit_after_the_finished_race_does_not_replace_it()
    {
        var round = IndyRound();
        var finished = RoundMatcher.Check(Race(), ArmedAt.AddMinutes(60), round, Indycar);
        var quit = RoundMatcher.Check(Race(status: "None", playerLaps: 2), ArmedAt.AddMinutes(70), round, Indycar);

        Assert.Same(finished, RoundFlow.Evaluate([finished, quit]).Race);
    }

    [Fact]
    public void Rf2_files_are_claimed_apart_from_lmu_files_of_the_same_name()
    {
        Assert.Equal("Rf2/2026_12_13_13_29_11-70R1.xml", CareerStore.ClaimKey(Sim.Rf2, "2026_12_13_13_29_11-70R1.xml"));
        Assert.Equal("2026_12_13_13_29_11-70R1.xml", CareerStore.ClaimKey(Sim.Lmu, "2026_12_13_13_29_11-70R1.xml"));
    }

    private string Install(string name, bool rf2Exe)
    {
        var root = Path.Combine(_root, name);
        Directory.CreateDirectory(Path.Combine(root, "Installed", "Locations"));
        Directory.CreateDirectory(Path.Combine(root, "Installed", "Vehicles", "DallaraIR18_2020"));
        Directory.CreateDirectory(Path.Combine(root, "UserData"));
        var track = Path.Combine(root, "Installed", "Locations", "Indianapolis_2020", "1.23");
        Directory.CreateDirectory(track);
        File.WriteAllText(Path.Combine(track, "Indianapolis_2020.mft"), "[Component]\nMASFile=layout400.mas abc\nMASFile=layoutGP.mas def\nMASFile=assetsGMTs.mas 123\n");
        if (rf2Exe)
        {
            Directory.CreateDirectory(Path.Combine(root, "Bin64"));
            File.WriteAllText(Path.Combine(root, "Bin64", "rFactor2.exe"), "");
        }
        return root;
    }

    [Fact]
    public void An_rf2_install_lists_the_tracks_and_cars_the_player_has()
    {
        var install = Rf2Adapter.Scan(Install("rFactor 2", rf2Exe: true));

        Assert.True(install.HasLayout("Indianapolis_2020", "layout400"));
        Assert.True(install.HasLayout("Indianapolis_2020", "layoutGP"));
        Assert.Equal(["DallaraIR18_2020"], install.CarFolders);
    }

    [Fact]
    public void An_lmu_folder_is_not_an_rf2_install()
    {
        var lmu = Install("Le Mans Ultimate", rf2Exe: false);

        Assert.False(Rf2Adapter.Instance.LooksLikeInstall(lmu));
        Assert.Throws<DirectoryNotFoundException>(() => Rf2Adapter.Scan(lmu));
    }

    [Fact]
    public void The_rf2_adapter_is_the_one_for_rf2()
    {
        Assert.Same(Rf2Adapter.Instance, SimAdapter.For(Sim.Rf2));
        Assert.Equal("365960", Rf2Adapter.Instance.SteamAppId);
    }
}
