using LmuCareer.Core.Careers;

namespace LmuCareer.Core.Content;

/// <summary>The settings a briefing prescribes for one race, in values LMU's menus actually offer.</summary>
public sealed record RaceFormat(
    int RaceMinutes,
    int TimeScale,
    int FuelMultiplier,
    int TireMultiplier,
    // True for 12 and 24 hour races run at 2 hours or more: several driver swaps on a stint plan.
    // Otherwise the race is split down the middle with one swap.
    bool FullStintPlan,
    int Stints,
    double TankMinutes);

/// <summary>
/// Works out race length, Time Scale, Fuel Usage and Tyre Wear for an event. Only values LMU's
/// menus offer come out: race lengths from <see cref="RaceLengths"/> or the real race's own, Time
/// Scale X1 to X60, and Fuel Usage and Tyre Wear Real, x2 or x3.
/// </summary>
public static class RaceFormats
{
    /// <summary>The steps the arrows on LMU's race length take, in minutes. Its slider also stops in between.</summary>
    public static readonly IReadOnlyList<int> RaceLengths = [5, 10, 15, 20, 30, 45, 60, 72, 90, 120, 144, 180, 240, 360, 480, 600, 720, 1440];

    public static readonly IReadOnlyList<int> Multipliers = [1, 2, 3];

    public const int MaxTimeScale = 60;

    /// <summary>How long a tank lasts at Fuel Usage Real when the class isn't known; <see cref="TankTimes"/> has the measured figures.</summary>
    public const double DefaultTankMinutes = 50;

    /// <summary>The length a round runs at unless the player changes it: 6 h for 24 h races, 3 h for 12 h, else 30 min.</summary>
    public static int DefaultMinutes(double realHours) => realHours switch
    {
        >= 24 => 360,
        >= 12 => 180,
        _ => 30,
    };

    /// <summary>Points multiplier for an event: 24-hour races pay double, 10 and 12 hour races half again.</summary>
    public static decimal DefaultWeight(double realHours) => realHours switch
    {
        >= 24 => 2,
        >= 10 => 1.5m,
        _ => 1,
    };

    /// <summary>The nearest length to race: one of LMU's steps, or the real race's own (2 h 40 for IMSA's sprints).</summary>
    public static int SnapLength(int minutes, double realHours = 0)
    {
        var real = (int)Math.Round(realHours * 60);
        return (real >= RaceLengths[0] ? RaceLengths.Append(real) : RaceLengths).MinBy(l => Math.Abs(l - minutes));
    }

    /// <param name="fuel">
    /// 1.5: the Fuel Usage (and Tyre Wear) the player picked for more or fewer stops, from
    /// <see cref="PitOptions"/>; null for the usual plan.
    /// </param>
    public static RaceFormat For(double realHours, int? minutes = null, double tankMinutes = DefaultTankMinutes, int? fuel = null)
    {
        var length = SnapLength(minutes ?? DefaultMinutes(realHours), realHours);
        var timeScale = (int)Math.Clamp(Math.Round(realHours * 60 / length), 1, MaxTimeScale);
        var fullPlan = realHours >= 12 && length >= 120;

        int multiplier;
        if (fuel is { } chosen)
        {
            multiplier = Multipliers.Contains(chosen) ? chosen : throw new ArgumentOutOfRangeException(nameof(fuel), "Fuel Usage is Real, x2 or x3.");
        }
        else if (fullPlan && timeScale == 1)
        {
            // Raced at (about) its real length: real fuel use gives the real race's stops.
            multiplier = 1;
        }
        else if (fullPlan)
        {
            // Stints of about 22 minutes keep roughly half the real race's stops.
            multiplier = Multipliers.MinBy(m => Math.Abs(tankMinutes / m - 22));
        }
        else
        {
            // One swap at halfway: use the heaviest fuel usage whose tank still reaches halfway,
            // so the fuel stop lands near the middle and doubles as the swap.
            multiplier = Multipliers.Where(m => tankMinutes / m >= length / 2.0).DefaultIfEmpty(1).Max();
        }

        var tank = tankMinutes / multiplier;
        // A tank reaching halfway gives the usual one stop; a heavier Fuel Usage (or a long race
        // at Real) needs a stop each time the tank runs out.
        var stints = fullPlan ? (int)Math.Ceiling(length / tank)
            : TankReachesFlag(tank, length) ? 1 : Math.Max(2, (int)Math.Ceiling(length / tank));
        return new RaceFormat(length, timeScale, multiplier, multiplier, fullPlan, stints, tank);
    }

    /// <summary>
    /// 1.5 ("more stops"): the pit plans a race can be run on at this length, fewest stops first.
    /// One per number of stops, each at the heaviest Fuel Usage that gives it (the usual plan's
    /// rule), so the list reads as real choices: no stop, 1 stop, 2 stops, 3 stops.
    /// </summary>
    public static IReadOnlyList<RaceFormat> PitOptions(double realHours, int? minutes = null, double tankMinutes = DefaultTankMinutes) =>
        Multipliers.Select(m => For(realHours, minutes, tankMinutes, m))
            .GroupBy(f => f.Stints)
            .Select(g => g.MaxBy(f => f.FuelMultiplier)!)
            .OrderBy(f => f.Stints)
            .ToList();

    /// <summary>
    /// True when a full tank clearly lasts the race even at x3, LMU's heaviest Fuel Usage: short
    /// races (15 to 20 minutes in most classes) where no one needs to stop, the AI included.
    /// </summary>
    /// <remarks>
    /// The plan's tank already errs long by <see cref="TankTimes.Margin"/> (so a planned stop is
    /// always needed). Saying no stop is needed has to err the other way, so the tank as measured
    /// must outlast the race by that margin too: running dry is worse than an extra stop.
    /// </remarks>
    public static bool TankReachesFlag(double tankMinutes, int raceMinutes) =>
        tankMinutes >= raceMinutes * TankTimes.Margin * TankTimes.Margin;

    /// <summary>
    /// Share of the race the player must drive to score driver points, from WEC's rules: 45 minutes
    /// of 6 hours for Hypercar drivers, 1 h 45 of 6 hours for Silver and Bronze drivers elsewhere
    /// (6 of 24 hours at Le Mans). Gold and Platinum drivers outside Hypercar get the Hypercar floor.
    /// </summary>
    public static double MinimumDriveShare(string carClass, DriverRating rating, double realHours)
    {
        const double floor = 0.75 / 6;
        if (carClass.Equals(LmuLadder.Hyper, StringComparison.OrdinalIgnoreCase)) return floor;
        if (rating is DriverRating.Gold or DriverRating.Platinum) return floor;
        return realHours >= 24 ? 0.25 : 1.75 / 6;
    }
}
