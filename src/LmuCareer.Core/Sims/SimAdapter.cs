using LmuCareer.Core.Results;

namespace LmuCareer.Core.Sims;

/// <summary>
/// What every sim has to answer for the season engine: where it's installed, where it writes its
/// results, and what a results file says. Everything above this only sees a <see cref="SessionResult"/>.
/// </summary>
public abstract class SimAdapter
{
    public abstract Sim Sim { get; }

    public abstract string SteamAppId { get; }

    /// <summary>The install folder's name under steamapps\common when the app manifest doesn't say.</summary>
    protected abstract string DefaultInstallDir { get; }

    public abstract bool LooksLikeInstall(string root);

    /// <summary>Not always inside the install: RaceRoom writes its reports under Documents.</summary>
    public abstract string ResultsFolder(string root);

    /// <summary>The file pattern a results file matches in <see cref="ResultsFolder"/>.</summary>
    public abstract string ResultsPattern { get; }

    /// <summary>Throws IOException or InvalidDataException when the file can't be read yet or isn't a results file.</summary>
    public abstract SessionResult Read(string path);

    public string? FindViaSteam(string steamRoot) => SteamLibrary.Find(steamRoot, SteamAppId, DefaultInstallDir, LooksLikeInstall);

    /// <summary>The adapter for a sim. RaceRoom has none yet.</summary>
    public static SimAdapter For(Sim sim) => sim switch
    {
        Sim.Lmu => LmuAdapter.Instance,
        Sim.Rf2 => Rf2Adapter.Instance,
        _ => throw new NotSupportedException($"{sim} isn't supported yet."),
    };
}
