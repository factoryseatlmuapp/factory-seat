using LmuCareer.Core.Content;
using LmuCareer.Core.Results;

namespace LmuCareer.Core.Careers;

/// <summary>
/// IMSA races its GT3 cars as two classes, GTD Pro for the makes' factory teams and GTD for the
/// rest; LMU runs them all as one GT3 class. A 2.0 career splits them back apart: each make has
/// one GTD Pro team, the team that ran (or, where none did, the one that would run) its factory
/// programme. The real ones are Heart of Racing, Iron Lynx, TF Sport and Manthey; the others stand
/// in for programmes LMU has no team for.
/// </summary>
public static class ImsaGt
{
    public const string Gtd = "GTD";
    public const string GtdPro = "GTD Pro";

    /// <summary>Make id to its GTD Pro team, as the catalog names both.</summary>
    public static readonly IReadOnlyDictionary<string, string> ProTeams = new Dictionary<string, string>
    {
        ["aston-martin"] = "Heart of Racing Team",
        ["lamborghini"] = "Iron Lynx",
        ["gm"] = "TF Sport",
        ["porsche"] = "The Bend Manthey",
        ["bmw"] = "Team WRT",
        ["toyota"] = "Akkodis ASP Team",
        ["ford"] = "Proton Competition",
        ["ferrari"] = "Vista AF Corse",
        ["mclaren"] = "United Autosports",
        ["mercedes"] = "Iron Lynx",
    };

    /// <summary>The make's GTD Pro team, or null for a make without one.</summary>
    public static string? ProTeam(string? brand) => brand is not null && ProTeams.TryGetValue(brand, out var team) ? team : null;

    /// <summary>Whether a seat with this team in this make's car is a GTD Pro one.</summary>
    public static bool IsProSeat(string teamName, string? brand) =>
        ProTeam(brand) is { } pro && SameTeam(pro, teamName);

    /// <summary>
    /// Whether two names are the same team: results files and the catalog don't always agree on the
    /// full name ("Heart of Racing" and "Heart of Racing Team"). A team running a make under another
    /// name ("Team Qatar by Iron Lynx") isn't a match.
    /// </summary>
    public static bool SameTeam(string a, string b)
    {
        var x = ContentCatalog.Slug(a);
        var y = ContentCatalog.Slug(b);
        if (x.Length == 0 || y.Length == 0) return false;
        return x == y || x.StartsWith(y + "-", StringComparison.Ordinal) || y.StartsWith(x + "-", StringComparison.Ordinal);
    }

    /// <summary>
    /// Splits an IMSA race's GT3 field for a player racing in <paramref name="seat"/>: the cars of
    /// the other class are moved to it, so the player's class, places and standings are their own.
    /// The player's team decides their own class, whatever its name in the file; places in both
    /// classes are counted again.
    /// </summary>
    public static SessionResult Split(SessionResult race, string seat, ContentCatalog catalog)
    {
        var player = race.Entries.FirstOrDefault(e => e.IsPlayer && e.CarClass.Equals(LmuLadder.Gt3, StringComparison.OrdinalIgnoreCase));
        if (player is null) return race;
        var proSeat = seat == GtdPro;
        var other = proSeat ? Gtd : GtdPro;

        bool Theirs(EntryResult e) =>
            e.IsPlayer || (SameTeam(e.TeamName, player.TeamName) && e.CarType == player.CarType)
            || IsProSeat(e.TeamName, catalog.CarByType(e.CarType)?.Brand) == proSeat;

        var moved = race.Entries
            .Select(e => e.CarClass.Equals(LmuLadder.Gt3, StringComparison.OrdinalIgnoreCase) && !Theirs(e) ? e with { CarClass = other } : e)
            .ToList();
        return race with { Entries = Renumber(Renumber(moved, LmuLadder.Gt3), other) };
    }

    private static List<EntryResult> Renumber(List<EntryResult> entries, string carClass)
    {
        var inClass = entries.Where(e => e.CarClass == carClass).ToList();
        int Place(EntryResult e, Func<EntryResult, int> by) => inClass.Count(o => by(o) < by(e)) + 1;
        return entries.Select(e => e.CarClass == carClass
            ? e with { ClassPosition = Place(e, o => o.ClassPosition), ClassGridPosition = Place(e, o => o.ClassGridPosition) }
            : e).ToList();
    }
}
