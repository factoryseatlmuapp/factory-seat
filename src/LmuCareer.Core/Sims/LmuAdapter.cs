using LmuCareer.Core.Content;
using LmuCareer.Core.Results;

namespace LmuCareer.Core.Sims;

/// <summary>LMU, read the way 1.5 always has: <see cref="LmuInstall"/> for the install, <see cref="ResultsParser"/> for results.</summary>
public sealed class LmuAdapter : SimAdapter
{
    public static readonly LmuAdapter Instance = new();

    private LmuAdapter() { }

    public override Sim Sim => Sim.Lmu;
    public override string SteamAppId => LmuInstall.SteamAppId;
    protected override string DefaultInstallDir => "Le Mans Ultimate";
    public override bool LooksLikeInstall(string root) => LmuInstall.LooksLikeInstall(root);
    public override string ResultsFolder(string root) => Path.Combine(root, "UserData", "Log", "Results");
    public override string ResultsPattern => "*.xml";
    public override SessionResult Read(string path) => ResultsParser.Load(path);
}
