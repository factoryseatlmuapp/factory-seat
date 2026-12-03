using System.Runtime.CompilerServices;
using LmuCareer.Core.Careers;

namespace LmuCareer.Core.Tests;

internal static class TestSetup
{
    /// <summary>Test results have a car or two, so weekends the tests start skip the grid-size check; its own tests set it on the round.</summary>
    [ModuleInitializer]
    internal static void Init() => RoundMatcher.GridCheckAtArm = null;
}
