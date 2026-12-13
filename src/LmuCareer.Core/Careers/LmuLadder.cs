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
        _ => 0,
    };

    /// <summary>Hypercar through loyalty: a factory driver of a make (or outfit) with a Hypercar gets a seat at this reputation.</summary>
    public const decimal LoyaltyHypercarAt = 50;

    /// <summary>Hypercar on reputation alone, from any class: the tougher road, mostly smaller teams.</summary>
    public const decimal ReputationHypercarAt = 70;
}
