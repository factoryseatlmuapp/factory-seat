using System.Text.RegularExpressions;

namespace LmuCareer.Core.Content;

/// <summary>
/// Event names that go into a sentence. LMU's are races ("Imola 6 Hours"), but rFactor 2's and
/// RaceRoom's rounds are mostly named after the track, and nobody wins "the Portland".
/// </summary>
public static partial class EventNames
{
    private static readonly Lazy<HashSet<string>> Places = new(() =>
        ContentCatalog.Default.Events
            .Where(e => ContentCatalog.Default.Track(e.Folder)?.Sim is Sim.Rf2 or Sim.RaceRoom && !Race().IsMatch(Short(e.Name)))
            .Select(e => e.Name).ToHashSet());

    /// <summary>The name without RaceRoom's layout in brackets.</summary>
    public static string Short(string name) => Layout().Replace(name, "");

    /// <summary>"Portland round" for a round named after its track; null for one that's already a race.</summary>
    public static Phrase? Round(string name) =>
        name.Length > 0 && Places.Value.Contains(name) ? Phrase.Of("{place} round", ("place", Short(name))) : null;

    [GeneratedRegex(@" \([^)]*\)$")]
    private static partial Regex Layout();

    [GeneratedRegex(@"\d|\bof\b|Prix|finale")]
    private static partial Regex Race();
}
