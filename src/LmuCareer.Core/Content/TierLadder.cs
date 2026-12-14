using System.Text.Json;
using System.Text.Json.Serialization;

namespace LmuCareer.Core.Content;

public enum Era { Modern, Historic }

/// <summary>One championship a Factory Seat driver can race a season in.</summary>
public sealed record SeriesInfo
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public Sim Sim { get; init; }
    public Tier Tier { get; init; }
    public Discipline Discipline { get; init; }

    /// <summary>The car class as the sim's results files name it.</summary>
    public string CarClass { get; init; } = "";

    /// <summary>
    /// The championship the rounds come from: LMU's "WEC", "ELMS" or "IMSA", or the key of an
    /// rFactor 2 calendar in its catalog ("rf2-indycar"), which several series can share.
    /// </summary>
    public string? Championship { get; init; }
    public Era Era { get; init; }

    /// <summary>Only a make's factory team races it: in GT, the top seat.</summary>
    public bool Factory { get; init; }

    /// <summary>
    /// The series this one takes the place of when that one can't be raced: the factory team's WEC
    /// seat is the top GT seat for a player who owns too little of IMSA to race GTD Pro.
    /// </summary>
    public string? StandIn { get; init; }
}

/// <summary>
/// The four tiers and which series sit in each. Seats are offered one tier up inside a discipline;
/// from another discipline only at the same tier or lower, because a name from another world gets
/// a team's attention, not its top seat.
/// </summary>
public sealed class TierLadder
{
    private static readonly Lazy<TierLadder> Embedded = new(LoadEmbedded);

    public TierLadder(IEnumerable<SeriesInfo> series) => Series = series.ToList();

    public static TierLadder Default => Embedded.Value;

    public IReadOnlyList<SeriesInfo> Series { get; }

    public SeriesInfo? Get(string id) => Series.FirstOrDefault(s => s.Id.Equals(id, StringComparison.OrdinalIgnoreCase));

    public IEnumerable<SeriesInfo> InTier(Tier tier, Func<SeriesInfo, bool> playable) =>
        Series.Where(s => s.Tier == tier && playable(s));

    /// <summary>
    /// The tier a new career starts in: Junior. LMU has no Junior series, so a player who can only
    /// race LMU starts at the lowest tier with something playable.
    /// </summary>
    public Tier StartTier(Func<SeriesInfo, bool> playable) =>
        Series.Where(s => s.Era == Era.Modern && s.StandIn is null && playable(s)).Select(s => s.Tier).DefaultIfEmpty(Tier.Junior).Min();

    /// <summary>Whether a team racing in <paramref name="to"/> could offer a driver now racing in <paramref name="from"/> a seat.</summary>
    public static bool CanMove(SeriesInfo from, SeriesInfo to) =>
        to.Discipline == from.Discipline ? to.Tier <= from.Tier + 1 : to.Tier <= from.Tier;

    private static TierLadder LoadEmbedded()
    {
        using var stream = typeof(TierLadder).Assembly.GetManifestResourceStream("LmuCareer.Core.Content.series.json")
            ?? throw new InvalidOperationException("series.json is missing from the build.");
        var file = JsonSerializer.Deserialize<SeriesFile>(stream, FileJson) ?? throw new InvalidOperationException("series.json is empty.");
        return new TierLadder(file.Series);
    }

    private static readonly JsonSerializerOptions FileJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() },
    };

    private sealed record SeriesFile(List<SeriesInfo> Series);
}
