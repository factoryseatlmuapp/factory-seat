using LmuCareer.Core.Content;
using LmuCareer.Core.Results;

namespace LmuCareer.Core.Sims;

/// <summary>
/// rFactor 2. Same isiMotor engine as LMU, so the install has the same Installed\Locations and
/// Installed\Vehicles layout and the results the same XML. Unlike LMU, rF2 only installs what the
/// player owns or subscribed to, so the installed folders are the ownership list.
/// </summary>
public sealed class Rf2Adapter : SimAdapter
{
    public static readonly Rf2Adapter Instance = new();

    private Rf2Adapter() { }

    public override Sim Sim => Sim.Rf2;
    public override string SteamAppId => "365960";
    protected override string DefaultInstallDir => "rFactor 2";

    // The exe tells it apart from an LMU folder, which has the same two subfolders.
    public override bool LooksLikeInstall(string root) =>
        LmuInstall.LooksLikeInstall(root) && File.Exists(Path.Combine(root, "Bin64", "rFactor2.exe"));

    public override string ResultsFolder(string root) => Path.Combine(root, "UserData", "Log", "Results");
    public override string ResultsPattern => "*.xml";
    public override SessionResult Read(string path) => ResultsParser.Load(path);

    /// <summary>The installed tracks and cars, read the same way as an LMU install.</summary>
    public static LmuInstall Scan(string root) => Instance.LooksLikeInstall(root)
        ? LmuInstall.Scan(root)
        : throw new DirectoryNotFoundException($"'{root}' doesn't look like an rFactor 2 install.");
}
