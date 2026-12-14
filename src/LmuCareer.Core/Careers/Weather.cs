using LmuCareer.Core.Content;

namespace LmuCareer.Core.Careers;

/// <summary>
/// 1.5.1, random weather (Mauro's idea, GitHub Discussion #31): how much of each weekend's weather
/// Factory Seat rolls for the player to set in LMU. Picked per career, changeable any time.
/// </summary>
public enum WeatherMode
{
    /// <summary>The player's choice, as before.</summary>
    Off,

    /// <summary>Each session dry or wet, the same all session long.</summary>
    Simplified,

    /// <summary>A sky and a temperature for each of the five parts LMU splits a session into.</summary>
    Complete,
}

/// <summary>
/// One of the five parts of a session in LMU's weather editor. <paramref name="Sky"/> is LMU's own
/// number (the .wet files' "Sky"): 0 to 4 dry, from clear to overcast; 5 to 10 rain, from drizzle
/// to a storm. <paramref name="Temperature"/> is in °C, as LMU stores it.
/// </summary>
public sealed record WeatherSlot(int Sky, int Temperature)
{
    public bool Wet => Weather.IsWet(Sky);
}

/// <summary>The weather rolled for a round, five slots per session.</summary>
public sealed record RoundWeather(WeatherMode Mode, IReadOnlyList<WeatherSlot> Practice, IReadOnlyList<WeatherSlot> Qualifying, IReadOnlyList<WeatherSlot> Race)
{
    public IReadOnlyList<WeatherSlot> For(string session) => session switch
    {
        Weather.Practice => Practice,
        Weather.Qualifying => Qualifying,
        _ => Race,
    };
}

/// <summary>A slot whose sky in LMU wasn't the briefing's kind (dry or wet).</summary>
/// <param name="Slot">1 to 5.</param>
public sealed record WeatherMiss(string Session, int Slot, bool WantedWet);

/// <summary>How the weather LMU had measured up to the briefing. A note only: the race counts either way.</summary>
public sealed class WeatherCheck
{
    /// <summary>Where LMU's weather was read: "save" (the weekend's save), "file" (the track's weather file), or null when neither could be found.</summary>
    public string? Source { get; set; }

    public List<WeatherMiss> Misses { get; set; } = [];

    /// <summary>LMU's last exit after the weekend started had its weather on something other than the scripted (custom) weather.</summary>
    public bool NotScripted { get; set; }

    public bool Matched => Source is not null && Misses.Count == 0 && !NotScripted;
}

public static class Weather
{
    public const string Practice = "Practice";
    public const string Qualifying = "Qualifying";
    public const string Race = "Race";
    public static readonly string[] Sessions = [Practice, Qualifying, Race];

    /// <summary>Parts LMU splits each session's weather into.</summary>
    public const int Slots = 5;

    /// <summary>Highest dry sky (overcast); everything above it rains.</summary>
    public const int LastDrySky = 4;
    public const int MaxSky = 10;

    public static bool IsWet(int sky) => sky > LastDrySky;

    /// <summary>
    /// A warm day at each track in the real race's season, in °C (climate norms, like
    /// <see cref="Floor.RainWeight"/>). Flavour for the briefing: temperature isn't checked.
    /// </summary>
    public static int TypicalTemperature(string trackFolder) => trackFolder.Split('_')[0].ToLowerInvariant() switch
    {
        "spa" => 19,
        "fujiwec" => 22,
        "silverstone" => 20,
        "interlagos" => 25,
        "lemans" => 23,
        "imolawec" => 21,
        "monza" => 28,
        "sebring" => 27,
        "roadatlanta" => 25,
        "watkinsglen" => 24,
        "indianapolis" => 27,
        "cotawec" => 30,
        "daytona" => 21,
        "paulricard" => 24,
        "barcelona" => 24,
        "portimaowec" => 22,
        "lagunaseca" => 20,
        "longbeach" => 21,
        "bahrainwec" => 27,
        "qatar" => 26,
        _ => 22,
    };

    /// <summary>
    /// Rolls the weather for every round still to run that hasn't any, in a career with random
    /// weather on. New Game+ rounds get their floor first: a wet round rains all race long.
    /// </summary>
    /// <returns>True if any round changed.</returns>
    public static bool Fill(Career career, Random? random = null)
    {
        if (career.Weather == WeatherMode.Off) return false;
        var changed = false;
        // The rolls are written for LMU's weather editor; other sims race their own weather.
        foreach (var round in career.CurrentSeason.Rounds.Where(r => r.Sim == Sim.Lmu && r.State is RoundState.Upcoming or RoundState.Armed))
        {
            if (round.Weather is { } w && (w.Mode == career.Weather || round.State == RoundState.Armed)) continue;
            round.Weather = Roll(round, career.Weather, random ?? Random.Shared);
            changed = true;
        }
        return changed;
    }

    /// <summary>
    /// Switches the career's random weather. Rounds still to start are rolled again (or cleared);
    /// a weekend already started keeps the weather it was briefed with.
    /// </summary>
    public static void SetMode(Career career, WeatherMode mode, Random? random = null)
    {
        career.Weather = mode;
        foreach (var round in career.CurrentSeason.Rounds.Where(r => r.State == RoundState.Upcoming))
            round.Weather = null;
        Fill(career, random);
    }

    public static RoundWeather Roll(Round round, WeatherMode mode, Random random)
    {
        var rain = Floor.RainWeight(round.TrackFolder);
        var temperature = TypicalTemperature(round.TrackFolder);
        // New Game+'s wet rounds stay wet: rain in every part of the race (test days have no race).
        var wetRace = round.Floor?.Wet == true && round.Test is null;
        return new RoundWeather(mode,
            Session(mode, rain, temperature, false, random),
            Session(mode, rain, temperature, false, random),
            Session(mode, rain, temperature, wetRace, random));
    }

    private static IReadOnlyList<WeatherSlot> Session(WeatherMode mode, double rain, int baseTemperature, bool forceWet, Random random)
    {
        var wet = forceWet || random.NextDouble() < rain;
        var temperature = baseTemperature + random.Next(-3, 4);

        if (mode == WeatherMode.Simplified)
        {
            // One kind of sky all session: the briefing says "dry" or "rain", the sky number is a representative one.
            var sky = wet ? 8 : 1;
            return Enumerable.Repeat(new WeatherSlot(sky, wet ? temperature - 3 : temperature), Slots).ToList();
        }

        // Complete: a dry sky drifting a step at a time, with a spell of rain in a wet session
        // (all of it when the rain is forced), the sky closing in around it.
        var start = 0;
        var length = 0;
        if (wet)
        {
            length = forceWet ? Slots : random.Next(1, Slots + 1);
            start = random.Next(0, Slots - length + 1);
        }

        var slots = new List<WeatherSlot>(Slots);
        var drySky = random.Next(0, 3);
        var rainSky = random.Next(5, 10);
        for (var i = 0; i < Slots; i++)
        {
            var raining = wet && i >= start && i < start + length;
            int sky;
            if (raining)
            {
                sky = rainSky;
                rainSky = Math.Clamp(rainSky + random.Next(-1, 2), LastDrySky + 1, MaxSky);
            }
            else
            {
                var nearRain = wet && (i == start - 1 || i == start + length);
                sky = nearRain ? Math.Max(drySky, 3 + random.Next(0, 2)) : drySky;
                drySky = Math.Clamp(drySky + random.Next(-1, 2), 0, LastDrySky);
            }
            slots.Add(new WeatherSlot(sky, temperature - (raining ? 3 : 0)));
            temperature += random.Next(-1, 2);
        }
        return slots;
    }

    /// <summary>
    /// Checks LMU's weather for a counted race against the round's briefing: the weekend's save
    /// when there's one, else the track's weather file. Only the sessions the player ran are
    /// checked, and only dry against wet in each slot. Null when the round had no weather rolled.
    /// </summary>
    public static WeatherCheck? Check(Round round, LmuInstall? install, bool qualified)
    {
        if (round.Weather is not { } briefed || install is null || round.Test is not null) return null;
        var since = round.ArmedAt ?? DateTimeOffset.MinValue;
        var seen = WeatherProof.NewestSave([install.RaceSavesFolder, install.BackupSavesFolder], since)
            ?? WeatherProof.WetFile(install.WeatherFolder, round.TrackFolder, round.LayoutFile);
        var check = new WeatherCheck { Source = seen?.Source };

        if (File.Exists(install.SettingsFile) && File.GetLastWriteTimeUtc(install.SettingsFile) >= since.UtcDateTime
            && WeatherProof.WeatherSetting(install.SettingsFile) is { } setting && setting != WeatherProof.Scripted)
            check.NotScripted = true;

        if (seen is null) return check;
        var sessions = new List<string> { Race };
        if (qualified) sessions.Add(Qualifying);
        if (round.Practice is not null) sessions.Add(Practice);
        foreach (var session in sessions)
            check.Misses.AddRange(Compare(session, briefed.For(session), seen.Sessions.GetValueOrDefault(session)));
        check.Misses.Sort((a, b) => Array.IndexOf(Sessions, a.Session).CompareTo(Array.IndexOf(Sessions, b.Session)) is var c and not 0 ? c : a.Slot.CompareTo(b.Slot));
        return check;
    }

    public static IEnumerable<WeatherMiss> Compare(string session, IReadOnlyList<WeatherSlot> briefed, IReadOnlyList<LmuWeatherSlot>? seen)
    {
        if (seen is null) yield break;
        for (var i = 0; i < Math.Min(briefed.Count, seen.Count); i++)
            if (briefed[i].Wet != IsWet(seen[i].Sky))
                yield return new WeatherMiss(session, i + 1, briefed[i].Wet);
    }
}
