using LmuCareer.Core.Sims;

namespace LmuCareer.Core.Tests;

public sealed class SimAdapterTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "lmucareer-steam-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    /// <summary>A Steam folder whose second library holds LMU, laid out the way Steam writes it.</summary>
    private (string Steam, string Lmu) SteamWithLmuInSecondLibrary(string? installDir)
    {
        var steam = Path.Combine(_root, "Steam");
        var library = Path.Combine(_root, "Games");
        Directory.CreateDirectory(Path.Combine(steam, "steamapps"));
        Directory.CreateDirectory(Path.Combine(library, "steamapps"));
        File.WriteAllText(Path.Combine(steam, "steamapps", "libraryfolders.vdf"), $$"""
            "libraryfolders"
            {
                "0" { "path"		"{{steam.Replace(@"\", @"\\")}}" }
                "1"
                {
                    "path"		"{{library.Replace(@"\", @"\\")}}"
                }
            }
            """);
        File.WriteAllText(Path.Combine(library, "steamapps", "appmanifest_2399420.acf"),
            installDir is null ? "\"AppState\" { }" : $"\"AppState\"\n{{\n\t\"installdir\"\t\t\"{installDir}\"\n}}");

        var lmu = Path.Combine(library, "steamapps", "common", installDir ?? "Le Mans Ultimate");
        Directory.CreateDirectory(Path.Combine(lmu, "Installed", "Locations"));
        Directory.CreateDirectory(Path.Combine(lmu, "UserData"));
        return (steam, lmu);
    }

    [Fact]
    public void Lmu_is_found_in_any_steam_library_under_the_folder_its_manifest_names()
    {
        var (steam, lmu) = SteamWithLmuInSecondLibrary("LMU Renamed");

        Assert.Equal(lmu, LmuAdapter.Instance.FindViaSteam(steam));
    }

    [Fact]
    public void A_manifest_with_no_install_folder_falls_back_to_the_default_name()
    {
        var (steam, lmu) = SteamWithLmuInSecondLibrary(installDir: null);

        Assert.Equal(lmu, LmuAdapter.Instance.FindViaSteam(steam));
    }

    [Fact]
    public void A_folder_that_isnt_an_install_is_not_returned()
    {
        var (steam, lmu) = SteamWithLmuInSecondLibrary("Le Mans Ultimate");
        Directory.Delete(Path.Combine(lmu, "UserData"));

        Assert.Null(LmuAdapter.Instance.FindViaSteam(steam));
    }

    [Fact]
    public void Lmu_results_live_where_1_5_always_looked()
    {
        var root = Path.Combine("D:", "LMU");

        Assert.Equal(Path.Combine(root, "UserData", "Log", "Results"), LmuAdapter.Instance.ResultsFolder(root));
        Assert.Equal("*.xml", LmuAdapter.Instance.ResultsPattern);
        Assert.Same(LmuAdapter.Instance, SimAdapter.For(Sim.Lmu));
    }

    [Fact]
    public void Every_sim_has_an_adapter()
    {
        Assert.All(Enum.GetValues<Sim>(), sim => Assert.Equal(sim, SimAdapter.For(sim).Sim));
    }
}
