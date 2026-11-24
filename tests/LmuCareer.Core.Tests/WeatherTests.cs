using System.IO.Compression;
using System.Text;
using System.Text.Json;
using LmuCareer.Core.Careers;
using LmuCareer.Core.Content;

namespace LmuCareer.Core.Tests;

public sealed class WeatherTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "fs-weather-" + Guid.NewGuid().ToString("N"));

    public WeatherTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    private static Career Career(WeatherMode mode, params string[] tracks) => new()
    {
        Weather = mode,
        CurrentSeason = new Season
        {
            Number = 1, Car = new CareerCar("Car", "GT3", "1", "Team"),
            Rounds = [.. tracks.Select((track, i) => new Round { Number = i + 1, TrackFolder = track, LayoutFile = "layoutX", RaceMinutes = 60 })],
        },
    };

    /// <summary>A .wet file as LMU writes it, one sky per slot for every session.</summary>
    private static string Wet(int[] practice, int[] qualifying, int[] race)
    {
        object Session(int[] skies) => new
        {
            Road = new { LoadTemperaturesFromRealRoadFile = false, RealRoad = "preset:Medium.rrbin", WaterDepth = -0.0099 },
            Weather = skies.Select(s => new { Humidity = 60, RainChance = s > 4 ? 75 : 0, Sky = s, Temperature = 21, WindDirection = 3, WindSpeed = 8 }),
        };
        return JsonSerializer.Serialize(new { Practice = Session(practice), Qualifying = Session(qualifying), Race = Session(race) });
    }

    private static readonly int[] Dry = [1, 1, 0, 0, 2];

    [Fact]
    public void Off_rolls_nothing()
    {
        var career = Career(WeatherMode.Off, "Spa_2023");
        Assert.False(Weather.Fill(career));
        Assert.Null(career.CurrentSeason.Rounds[0].Weather);
    }

    [Fact]
    public void Complete_rolls_five_slots_per_session_once()
    {
        var career = Career(WeatherMode.Complete, "Spa_2023", "Qatar_2024", "Monza_2023");
        Assert.True(Weather.Fill(career, new Random(3)));
        foreach (var round in career.CurrentSeason.Rounds)
            foreach (var session in Weather.Sessions)
            {
                var slots = round.Weather!.For(session);
                Assert.Equal(Weather.Slots, slots.Count);
                Assert.All(slots, s => Assert.InRange(s.Sky, 0, Weather.MaxSky));
            }
        Assert.False(Weather.Fill(career)); // rolled once
    }

    [Fact]
    public void Simplified_keeps_one_kind_of_sky_all_session()
    {
        for (var seed = 0; seed < 50; seed++)
        {
            var weather = Weather.Roll(new Round { TrackFolder = "Spa_2023" }, WeatherMode.Simplified, new Random(seed));
            foreach (var session in Weather.Sessions)
                Assert.Single(weather.For(session).Select(s => s.Wet).Distinct());
        }
    }

    [Fact]
    public void It_rains_more_at_spa_than_in_qatar()
    {
        int WetSessions(string track) => Enumerable.Range(0, 400)
            .Select(seed => Weather.Roll(new Round { TrackFolder = track }, WeatherMode.Complete, new Random(seed)))
            .Sum(w => Weather.Sessions.Count(s => w.For(s).Any(slot => slot.Wet)));
        Assert.True(WetSessions("Spa_2023") > 3 * WetSessions("Qatar_2024"));
    }

    [Fact]
    public void A_new_game_plus_wet_round_rains_all_race_long()
    {
        for (var seed = 0; seed < 30; seed++)
        {
            var round = new Round { TrackFolder = "Qatar_2024", Floor = new RoundFloor(93, Wet: true, MinDamage: 75) };
            var weather = Weather.Roll(round, WeatherMode.Complete, new Random(seed));
            Assert.All(weather.Race, s => Assert.True(s.Wet));
        }
    }

    [Fact]
    public void Switching_mode_rerolls_rounds_to_come_but_not_the_started_weekend()
    {
        var career = Career(WeatherMode.Complete, "Spa_2023", "Monza_2023");
        Weather.Fill(career, new Random(1));
        var armed = career.CurrentSeason.Rounds[0];
        armed.State = RoundState.Armed;
        var kept = armed.Weather;

        Weather.SetMode(career, WeatherMode.Simplified, new Random(2));
        Assert.Same(kept, armed.Weather);
        Assert.Equal(WeatherMode.Simplified, career.CurrentSeason.Rounds[1].Weather!.Mode);

        Weather.SetMode(career, WeatherMode.Off);
        Assert.Null(career.CurrentSeason.Rounds[1].Weather);
        Assert.Same(kept, armed.Weather);
    }

    [Fact]
    public void Reads_a_wet_file()
    {
        var weather = WeatherProof.Parse(Wet(Dry, Dry, [2, 6, 9, 8, 3]), "file")!;
        Assert.Equal([2, 6, 9, 8, 3], weather.Sessions["Race"].Select(s => s.Sky));
        Assert.Equal(21, weather.Sessions["Practice"][0].Temperature);
    }

    [Fact]
    public void Reads_the_weather_out_of_a_weekend_save()
    {
        var text = "{\"Race Conditions\":{\"Weather\":4},\"SCENE\":{\"Scene Description\":\"SPAWEC\"},\"Weather\":"
            + Wet(Dry, Dry, [5, 5, 5, 5, 5]) + ",\"Other\":{\"Weather\":[{\"Nodes\":\"x\"}]}}";
        var weather = WeatherProof.FromSaveText(text)!;
        Assert.Equal("save", weather.Source);
        Assert.All(weather.Sessions["Race"], s => Assert.Equal(5, s.Sky));
    }

    [Theory]
    [InlineData("Spa_2023", "layoutSpa", @"Spa\SPAWECs.wet")]
    [InlineData("Spa_2023", "layoutSpaELMS", @"Spa\SPAELMSs.wet")]
    [InlineData("Daytona_2026", "layoutDaytona", @"Daytonarc\DAYTONARCs.wet")]
    [InlineData("CotAWEC_2024", "layoutCota", @"Circuit Of The Americas\COTAs.wet")]
    [InlineData("Silverstone_2025", "layoutNational", @"Silverstone_National\SILVERSTONENATIONALs.wet")]
    [InlineData("Silverstone_2025", "layoutWEC", @"Silverstonewec\SILVERSTONEWECs.wet")]
    [InlineData("PaulRicard_2025", "layoutELMS", @"Paulricard\PAULRICARDELMSs.wet")]
    public void Finds_the_layouts_weather_file(string track, string layout, string expected)
    {
        foreach (var file in new[]
        {
            @"Spa\SPAWECs.wet", @"Spa\SPAELMSs.wet", @"Daytonarc\DAYTONARCs.wet", @"Circuit Of The Americas\COTAs.wet",
            @"Silverstone_National\SILVERSTONENATIONALs.wet", @"Silverstonewec\SILVERSTONEWECs.wet", @"Silverstone\SILVERSTONEELMSs.wet",
            @"Paulricard\PAULRICARDELMSs.wet", @"Showroom\LIVERYSHOWROOMs.wet",
        })
        {
            var path = Path.Combine(_dir, file);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, Wet(Dry, Dry, Dry));
        }
        Assert.Equal(Path.Combine(_dir, expected), WeatherProof.FindWetFile(_dir, track, layout));
    }

    [Fact]
    public void No_file_for_the_season_is_no_file()
    {
        var path = Path.Combine(_dir, "Spa", "SPAWECs.wet");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, Wet(Dry, Dry, Dry));
        Assert.Null(WeatherProof.FindWetFile(_dir, "Spa_2023", "layoutSpaELMS"));
    }

    private (LmuInstall Install, Round Round) Weekend(int[] raceSkies)
    {
        var root = Path.Combine(_dir, "lmu");
        var install = new LmuInstall(root, [], []);
        Directory.CreateDirectory(Path.Combine(install.WeatherFolder, "Spa"));
        File.WriteAllText(Path.Combine(install.WeatherFolder, "Spa", "SPAWECs.wet"), Wet(Dry, Dry, raceSkies));
        var dry = Enumerable.Repeat(new WeatherSlot(1, 20), 5).ToList();
        var round = new Round
        {
            TrackFolder = "Spa_2023", LayoutFile = "layoutSpa", ArmedAt = DateTimeOffset.Now.AddHours(-2),
            Weather = new RoundWeather(WeatherMode.Complete, dry, dry,
                [new(1, 20), new(6, 17), new(8, 17), new(4, 19), new(2, 20)]),
        };
        return (install, round);
    }

    [Fact]
    public void Weather_set_as_briefed_matches_dry_against_wet()
    {
        // Different skies, same kind in each slot: a match.
        var (install, round) = Weekend([0, 9, 5, 3, 1]);
        var check = Weather.Check(round, install, qualified: true)!;
        Assert.Equal("file", check.Source);
        Assert.True(check.Matched);
    }

    [Fact]
    public void A_slot_of_the_wrong_kind_is_a_miss()
    {
        var (install, round) = Weekend([0, 1, 5, 6, 1]);
        var check = Weather.Check(round, install, qualified: false)!;
        Assert.False(check.Matched);
        Assert.Equal([new WeatherMiss("Race", 2, true), new WeatherMiss("Race", 4, false)], check.Misses);
    }

    [Fact]
    public void The_weekend_save_wins_over_the_track_file()
    {
        var (install, round) = Weekend([0, 1, 1, 1, 1]);
        Directory.CreateDirectory(install.BackupSavesFolder);
        var inner = "{\"Weather\":" + Wet(Dry, Dry, [1, 7, 7, 1, 1]) + "}";
        using (var buffer = new MemoryStream())
        {
            using (var zlib = new ZLibStream(buffer, CompressionLevel.Fastest, leaveOpen: true))
                zlib.Write(Encoding.UTF8.GetBytes(inner));
            File.WriteAllText(Path.Combine(install.BackupSavesFolder, "1.json"),
                "{\"compressedData\":\"" + Convert.ToBase64String(buffer.ToArray()) + "\"}signature");
        }

        var check = Weather.Check(round, install, qualified: false)!;
        Assert.Equal("save", check.Source);
        Assert.True(check.Matched);
    }

    [Fact]
    public void Weather_not_on_scripted_at_lmus_last_exit_is_noted()
    {
        var (install, round) = Weekend([0, 9, 5, 3, 1]);
        File.WriteAllText(install.SettingsFile, "{\"Race Conditions\":{\"Weather\":0},\"Graphic Options\":{\"Measurement Units\":1}}");
        var check = Weather.Check(round, install, qualified: false)!;
        Assert.True(check.NotScripted);
        Assert.False(check.Matched);
        Assert.True(WeatherProof.Fahrenheit(install.SettingsFile));
    }

    [Fact]
    public void A_briefing_file_carries_the_weather()
    {
        var career = Career(WeatherMode.Complete, "Spa_2023");
        Weather.Fill(career, new Random(5));
        var briefing = BriefingFile.For(career, ContentCatalog.Default, "test", DateTimeOffset.Now);
        Assert.Same(career.CurrentSeason.Rounds[0].Weather, briefing.Round!.Weather);
    }
}
