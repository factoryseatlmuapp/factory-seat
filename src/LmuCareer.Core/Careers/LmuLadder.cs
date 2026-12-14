namespace LmuCareer.Core.Careers;

/// <summary>
/// LMU's classes as its results files name them, the order a career climbs them and the reputation
/// each asks for. Everything that only holds for LMU's classes names them through here, so a
/// Factory Seat career, which climbs tiers instead, can tell which rules aren't its own.
/// </summary>
public static class LmuLadder
{
    public const string Gt3 = "GT3";
    public const string Lmp3 = "LMP3";
    public const string Lmp2 = "LMP2";
    public const string Hyper = "Hyper";

    /// <summary>GTE Classic: a side road, never on the ladder.</summary>
    public const string Gte = "GTE";

    /// <summary>IMSA's names for Hypercar and GT3, as some cars carry them.</summary>
    public const string Gtp = "GTP";
    public const string Gtd = "GTD";

    /// <summary>Every class in order, and the road for a career from before 1.3 that hasn't picked a path.</summary>
    public static readonly IReadOnlyList<string> Classes = [Gt3, Lmp3, Lmp2, Hyper];

    public static IReadOnlyList<string> For(CareerPath? path) => path switch
    {
        CareerPath.Gt => [Gt3, Hyper],
        CareerPath.Prototype => [Lmp3, Lmp2, Hyper],
        _ => Classes,
    };

    /// <summary>Reputation a team in the class looks for before offering a seat.</summary>
    public static decimal Threshold(string carClass) => carClass switch
    {
        Lmp3 => 25,
        Lmp2 => 40,
        Hyper => 60,
        _ => OtherSimBar(carClass),
    };

    // Another sim's class asks for what LMU's prototype class of its tier does.
    private static decimal OtherSimBar(string carClass) =>
        Content.TierLadder.Default.Series.FirstOrDefault(s => s.Sim != Sim.Lmu && s.CarClass == carClass)?.Tier switch
        {
            Tier.Mid => 25,
            Tier.Advanced => 40,
            Tier.Expert => 60,
            _ => 0,
        };

    /// <summary>A class of another sim's: it has a series of its own on the tier ladder, and none of LMU's rules.</summary>
    public static bool IsOtherSim(string carClass) =>
        !Classes.Contains(carClass) && carClass != Gte
        && Content.TierLadder.Default.Series.Any(s => s.Sim != Sim.Lmu && s.CarClass == carClass);

    /// <summary>The class a career is on the ladder at: its own, or GT3 for a class off LMU's ladder.</summary>
    public static string On(string carClass) => Classes.Contains(carClass) || IsOtherSim(carClass) ? carClass : Gt3;

    /// <summary>Whether <paramref name="to"/> is a class up from <paramref name="from"/>: on LMU's ladder by its order, otherwise by tier.</summary>
    public static bool Above(string to, string from)
    {
        var classes = Classes.ToList();
        if (classes.Contains(to) && classes.Contains(from)) return classes.IndexOf(to) > classes.IndexOf(from);
        Tier? Top(string c) => Content.TierLadder.Default.Series.Where(s => s.CarClass == c && s.Era == Content.Era.Modern && s.StandIn is null)
            .Select(s => (Tier?)s.Tier).Max();
        return Top(to) > Top(from);
    }

    /// <summary>Hypercar through loyalty: a factory driver of a make (or outfit) with a Hypercar gets a seat at this reputation.</summary>
    public const decimal LoyaltyHypercarAt = 50;

    /// <summary>Hypercar on reputation alone, from any class: the tougher road, mostly smaller teams.</summary>
    public const decimal ReputationHypercarAt = 70;
}
