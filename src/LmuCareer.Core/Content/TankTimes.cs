using LmuCareer.Core.Careers;
namespace LmuCareer.Core.Content;

/// <summary>
/// How long a tank lasts at Fuel Usage Real, by class and track, so the pit plan picks a Fuel
/// Usage that makes the stops fall where they should. Measured Oct 15, 2026 from 288 results
/// files: LMU logs fuel (and virtual energy) for every car every lap, AI included; the figures are
/// the median AI car at AI Strength 90, dry, by day (tank_minutes.py in the project's notes).
/// </summary>
/// <remarks>
/// Pace moves these: slower drivers stretch a tank (about 30% longer at AI Strength 75), quicker
/// ones shorten it. The plan errs long (see <see cref="Margin"/>): one stop too many is just a
/// stop; a planned stop the race never needs is what broke an LMP3 race in 1.1 (Promo_714, Oct 15).
/// </remarks>
public static class TankTimes
{
    /// <summary>Planned as if a tank lasted this much longer than measured, so a planned stop is always needed.</summary>
    public const double Margin = 1.10;

    /// <summary>For a class nothing's known about.</summary>
    public const double Fallback = 50;

    // Indianapolis and Watkins Glen: Dec 8, one 10-minute race per layout on LMU 1.5 (Barcelona LMP3 rerun the same day:
    // 72.0 against 73.2 in October).
    // Qatar GT3/Hyper: Oct 20, pooled per car with a second race (davehenrie, #17): 31 GT3 and 29 Hyper cars.
    // Minutes at Real by "folder/layout" (a layout of its own) or "folder" (the track's main layout).
    private static readonly Dictionary<string, Dictionary<string, double>> Measured = new(StringComparer.OrdinalIgnoreCase)
    {
        [LmuLadder.Gt3] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["PortimaoWEC_2023"] = 52.3, ["ImolaWEC_2024"] = 51.1, ["Monza_2023"] = 48.5, ["Monza_2023/layoutGrande"] = 45.8,
            ["BahrainWEC_2023"] = 54.4, ["BahrainWEC_2023/layoutOuter"] = 50.4, ["Spa_2023"] = 51.5,
            ["LeMans_2023"] = 44.2, ["LeMans_2023/layoutMulsanne"] = 42.8, ["Daytona_2026"] = 54.0, ["FujiWEC_2023"] = 58.4,
            ["Qatar_2024"] = 58.0, ["RoadAtlanta_2026"] = 59.0, ["Sebring_2023"] = 50.3, ["Sebring_2023/layoutSchool"] = 47.2,
            ["Silverstone_2025/layoutNational"] = 71.3, ["LagunaSeca_2026"] = 64.1,
            ["Indianapolis_2026"] = 64.8, ["WatkinsGlen_2026"] = 63.1, ["WatkinsGlen_2026/layoutWatkinsGlenShort"] = 53.5,
        },
        [LmuLadder.Hyper] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["ImolaWEC_2024"] = 49.7, ["Monza_2023"] = 49.5, ["Spa_2023"] = 51.9, ["LeMans_2023"] = 42.7,
            ["Daytona_2026"] = 47.6, ["Qatar_2024"] = 58.8, ["Sebring_2023"] = 51.0, ["WatkinsGlen_2026/layoutWatkinsGlenShort"] = 46.3,
        },
        [LmuLadder.Lmp2] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["ImolaWEC_2024"] = 43.9, ["Monza_2023"] = 42.2, ["Spa_2023"] = 44.6, ["LeMans_2023"] = 47.2,
            ["Daytona_2026"] = 46.4, ["Qatar_2024"] = 46.9, ["Sebring_2023"] = 42.7,
            // Indianapolis and Watkins Glen full: ELMS-spec LMP2s, the only ones on those grids (about 5% shorter than the WEC car at the short course).
            ["Indianapolis_2026"] = 53.8, ["WatkinsGlen_2026"] = 48.7, ["WatkinsGlen_2026/layoutWatkinsGlenShort"] = 47.5,
        },
        [LmuLadder.Gte] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["Monza_2023"] = 60.9, ["Sebring_2023"] = 79.2, ["WatkinsGlen_2026/layoutWatkinsGlenShort"] = 78.0,
        },
        // Oct 18: the median of 22 car-runs in one race (71.5 to 76.9 minutes).
        [LmuLadder.Lmp3] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["Barcelona_2025"] = 73.2,
            ["Indianapolis_2026"] = 73.0, ["WatkinsGlen_2026"] = 68.8, ["WatkinsGlen_2026/layoutWatkinsGlenShort"] = 59.8,
        },
    };

    // A class's figure at tracks not measured: the median of its measured tracks.
    private static readonly Dictionary<string, double> ClassMedian = new(StringComparer.OrdinalIgnoreCase)
    {
        [LmuLadder.Gt3] = 51.5,
        [LmuLadder.Hyper] = 49.7,
        [LmuLadder.Lmp2] = 44.6,
        [LmuLadder.Gte] = 70,
        // Barcelona, Indianapolis and the Glen run 69 to 73 (the short course 60, a layout of its own); LMP3
        // also ran past 60 minutes at Imola on Real without a stop (Promo_714, Oct 15).
        [LmuLadder.Lmp3] = 70,
    };

    /// <summary>Minutes a tank lasts at Real for the plan, margin included.</summary>
    public static double For(string carClass, string trackFolder, string layoutFile)
    {
        double measured;
        if (Measured.TryGetValue(carClass, out var tracks)
            && (tracks.TryGetValue($"{trackFolder}/{layoutFile}", out measured) || tracks.TryGetValue(trackFolder, out measured)))
        {
            return measured * Margin;
        }
        return ClassMedian.TryGetValue(carClass, out var median) ? median * Margin : Fallback;
    }
}
