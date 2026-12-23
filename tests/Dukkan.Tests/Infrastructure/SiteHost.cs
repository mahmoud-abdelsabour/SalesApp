using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;

namespace Dukkan.Tests.Infrastructure;

/// <summary>
/// Runs a copy of the built app against a test database, with the settings a real host would use.
/// This is the only class that knows how the app is started.
/// </summary>
public sealed partial class SiteHost : IDisposable
{
    /// <summary>The copy's own key for passwords stored before PBKDF2; the real key is never used here.</summary>
    public const string OldPasswordKey = "dukkan-tests-old-password-key";

    private readonly string folder;
    private readonly StringBuilder output = new();
    private Process process;

    public Uri Address { get; private set; }

    public SiteHost(string name) => folder = Path.Combine(Paths.Temp, name);

    public async Task Start(string connectionString)
    {
        CheckBuildIsCurrent();
        StopLeftover();
        Copy();

        Address = new Uri($"http://localhost:{FreePort()}");
        var start = new ProcessStartInfo("dotnet", $"exec \"{Path.Combine(folder, "Dukkan.Web.dll")}\"")
        {
            WorkingDirectory = Paths.App,   // where wwwroot is
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true
        };
        start.Environment["ASPNETCORE_ENVIRONMENT"] = "Production";
        start.Environment["ASPNETCORE_URLS"] = Address.ToString();
        start.Environment["ConnectionStrings__DefaultConnection"] = connectionString;
        start.Environment["EncryptionKey"] = OldPasswordKey;
        start.Environment["KeysFolder"] = folder + "-keys";   // not the user's own keys
        process = Process.Start(start);
        process.OutputDataReceived += (_, line) => Keep(line.Data);
        process.ErrorDataReceived += (_, line) => Keep(line.Data);
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        File.WriteAllText(PidFile, process.Id.ToString());

        await WaitUntilReady();
    }

    public void Dispose()
    {
        if (process is { HasExited: false })
        {
            process.Kill(true);
            process.WaitForExit(10000);
        }
        File.Delete(PidFile);
    }

    private void Keep(string line)
    {
        lock (output)
            if (output.Length < 20000) output.AppendLine(line);
    }

    private async Task WaitUntilReady()
    {
        using var http = new HttpClient { BaseAddress = Address, Timeout = TimeSpan.FromSeconds(90) };
        string problem = null;
        for (int i = 0; i < 120 && !process.HasExited; i++)
        {
            try
            {
                var reply = await http.GetAsync("/Auth/Login");
                if (reply.IsSuccessStatusCode) return;
                problem = TextOf(await reply.Content.ReadAsStringAsync());
                break;   // it runs, but with an error: waiting won't help
            }
            catch (HttpRequestException ex)
            {
                problem = ex.Message;
                await Task.Delay(250);
            }
        }
        Dispose();
        throw new InvalidOperationException($"The app didn't start: {problem}\n{output}");
    }

    private static string TextOf(string html)
    {
        var text = WebUtility.HtmlDecode(Tags().Replace(html, " "));
        return text[..Math.Min(600, text.Length)];
    }

    // The tests run what is in bin, so an old build would test old code
    private static void CheckBuildIsCurrent()
    {
        if (Paths.IsOtherBuild) return;   // its source isn't here to compare with
        foreach (var project in new[] { "Dukkan.Data", "Dukkan.Services", "Dukkan.Web" })
        {
            var built = new FileInfo(Path.Combine(Paths.Build, project + ".dll"));
            if (!built.Exists)
                throw new InvalidOperationException($"Build the solution first: {project}.dll isn't there.");

            var newer = new DirectoryInfo(Path.Combine(Paths.Solution, project)).EnumerateFiles("*.*", SearchOption.AllDirectories)
                .Where(f => f.Extension is ".cs" or ".resx" or ".cshtml" && !f.FullName.Contains(@"\obj\") && f.LastWriteTimeUtc > built.LastWriteTimeUtc)
                .Select(f => f.Name).FirstOrDefault();
            if (newer != null)
                throw new InvalidOperationException($"Build the solution first: {newer} changed after the last build.");
        }
    }

    // A copy, so that the app can be built while the tests run
    private void Copy()
    {
        if (Directory.Exists(folder)) Directory.Delete(folder, true);
        foreach (var file in new DirectoryInfo(Paths.Build).EnumerateFiles("*", SearchOption.AllDirectories))
        {
            var target = Path.Combine(folder, Path.GetRelativePath(Paths.Build, file.FullName));
            Directory.CreateDirectory(Path.GetDirectoryName(target));
            file.CopyTo(target);
        }
    }

    private string PidFile => folder + ".pid";

    // From a run that was stopped half way
    private void StopLeftover()
    {
        Directory.CreateDirectory(Paths.Temp);
        if (!File.Exists(PidFile)) return;
        try
        {
            using var old = Process.GetProcessById(int.Parse(File.ReadAllText(PidFile)));
            if (old.ProcessName == "dotnet" && old.StartTime.ToUniversalTime() <= File.GetLastWriteTimeUtc(PidFile).AddSeconds(5))
            {
                old.Kill(true);
                old.WaitForExit(10000);
            }
        }
        catch (ArgumentException) { }   // already gone
        File.Delete(PidFile);
    }

    private static int FreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    [GeneratedRegex("<(style|script)[^>]*>.*?</\\1>|<[^>]+>", RegexOptions.Singleline)]
    private static partial Regex Tags();
}
