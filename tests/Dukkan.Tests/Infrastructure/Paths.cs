using System.Runtime.CompilerServices;
using System.Text.Json;

namespace Dukkan.Tests.Infrastructure;

/// <summary>Where things are: the solution, the app, and the temporary copies the tests run on.</summary>
public static class Paths
{
    public static readonly string Tests = Path.GetFullPath(Path.Combine(ThisFolder(), ".."));
    public static readonly string Solution = Path.GetFullPath(Path.Combine(Tests, "..", ".."));
    /// <summary>The app to test; DUKKAN_APP points the same tests at a published copy of it.</summary>
    public static readonly string App = Environment.GetEnvironmentVariable("DUKKAN_APP") ?? Path.Combine(Solution, "Dukkan.Web");
    public static readonly bool IsOtherBuild = Environment.GetEnvironmentVariable("DUKKAN_APP") != null;
    /// <summary>The compiled app.</summary>
    public static readonly string Build = IsOtherBuild ? App : Path.Combine(App, "bin", "Debug", "net10.0");
    public static readonly string Temp = Path.Combine(Tests, "bin", "sites");

    /// <summary>
    /// The backup of the shop's real-size data (it isn't in Git), or null. Set it in testsettings.local.json
    /// ({ "yearBackup": "D:\\...\\DukkanDB.bak" }) or in the DUKKAN_YEAR_BACKUP environment variable.
    /// </summary>
    public static string YearBackup()
    {
        var path = Environment.GetEnvironmentVariable("DUKKAN_YEAR_BACKUP");
        var local = Path.Combine(Tests, "testsettings.local.json");
        if (string.IsNullOrEmpty(path) && File.Exists(local))
            path = JsonDocument.Parse(File.ReadAllText(local)).RootElement.GetProperty("yearBackup").GetString();
        return File.Exists(path) ? path : null;
    }

    private static string ThisFolder([CallerFilePath] string file = null) => Path.GetDirectoryName(file);
}
