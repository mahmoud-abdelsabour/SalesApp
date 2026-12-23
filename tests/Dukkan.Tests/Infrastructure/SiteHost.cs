using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;

namespace Dukkan.Tests.Infrastructure;

/// <summary>
/// Runs a copy of the app against a test database. This is the only class that knows how the app is started:
/// the .NET 10 version needs a different one, and every test stays the same.
/// </summary>
public sealed partial class SiteHost : IDisposable
{
    /// <summary>The copy's own key for passwords stored before PBKDF2; the real key is never used here.</summary>
    public const string OldPasswordKey = "dukkan-tests-old-password-key";

    private const string IisExpress = @"C:\Program Files\IIS Express\iisexpress.exe";

    private readonly string folder;
    private Process process;

    public Uri Address { get; private set; }

    public SiteHost(string name) => folder = Path.Combine(Paths.Temp, name);

    public async Task Start(string connectionString)
    {
        CheckBuildIsCurrent();
        StopLeftover();
        Copy(connectionString);

        Address = new Uri($"http://localhost:{FreePort()}");
        process = Process.Start(new ProcessStartInfo(IisExpress, $"/path:\"{folder}\" /port:{Address.Port} /systray:false")
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true
        });
        process.OutputDataReceived += (_, _) => { };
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

    private async Task WaitUntilReady()
    {
        using var http = new HttpClient { BaseAddress = Address, Timeout = TimeSpan.FromSeconds(90) };
        string problem = null;
        for (int i = 0; i < 60; i++)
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
                await Task.Delay(500);
            }
        }
        Dispose();
        throw new InvalidOperationException("The app didn't start: " + problem);
    }

    private static string TextOf(string html) => WebUtility.HtmlDecode(Tags().Replace(html, " "))[..Math.Min(600, html.Length / 2)];

    // The tests run what is in bin, so an old build would test old code
    private static void CheckBuildIsCurrent()
    {
        if (Paths.IsOtherBuild) return;   // its source isn't here to compare with
        foreach (var project in new[] { "Dukkan.Data", "Dukkan.Services", "Dukkan.Web" })
        {
            var built = new FileInfo(Path.Combine(Paths.App, "bin", project + ".dll"));
            if (!built.Exists)
                throw new InvalidOperationException($"Build the solution first: {project}.dll isn't there.");

            var newer = new DirectoryInfo(Path.Combine(Paths.Solution, project)).EnumerateFiles("*.*", SearchOption.AllDirectories)
                .Where(f => f.Extension is ".cs" or ".resx" && !f.FullName.Contains(@"\obj\") && f.LastWriteTimeUtc > built.LastWriteTimeUtc)
                .Select(f => f.Name).FirstOrDefault();
            if (newer != null)
                throw new InvalidOperationException($"Build the solution first: {newer} changed after the last build.");
        }
    }

    private void Copy(string connectionString)
    {
        if (Directory.Exists(folder)) Directory.Delete(folder, true);

        foreach (var part in new[] { "bin", "Views", "Content", "Scripts", "fonts" })
        {
            var source = new DirectoryInfo(Path.Combine(Paths.App, part));
            if (!source.Exists) continue;
            foreach (var file in source.EnumerateFiles("*", SearchOption.AllDirectories))
            {
                var target = Path.Combine(folder, Path.GetRelativePath(Paths.App, file.FullName));
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                file.CopyTo(target);
            }
        }
        foreach (var file in new[] { "Global.asax", "favicon.ico" })
            if (File.Exists(Path.Combine(Paths.App, file)))
                File.Copy(Path.Combine(Paths.App, file), Path.Combine(folder, file));

        var config = File.ReadAllText(Path.Combine(Paths.App, "Web.config"));
        config = ReplaceOnce(ConnectionSetting(), config, connectionString);
        config = ReplaceOnce(KeySetting(), config, OldPasswordKey);
        // compiled pages stay beside the copy too, not in the user's Temp folder
        Directory.CreateDirectory(folder + "-compiled");
        config = ReplaceOnce(CompilationSetting(), config, $" tempDirectory=\"{folder}-compiled\"");
        File.WriteAllText(Path.Combine(folder, "Web.config"), config);
    }

    private static string ReplaceOnce(Regex setting, string config, string value)
    {
        if (setting.Matches(config).Count != 1)
            throw new InvalidOperationException("Web.config changed: the tests can't point the app at the test database.");
        return setting.Replace(config, m => m.Groups[1].Value + value + m.Groups[2].Value);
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
            if (old.ProcessName == "iisexpress" && old.StartTime.ToUniversalTime() <= File.GetLastWriteTimeUtc(PidFile).AddSeconds(5))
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

    [GeneratedRegex("(name=\"DefaultConnection\" connectionString=\")[^\"]*(\")")]
    private static partial Regex ConnectionSetting();

    [GeneratedRegex("(key=\"EncryptionKey\" value=\")[^\"]*(\")")]
    private static partial Regex KeySetting();

    [GeneratedRegex("(<compilation debug=\"true\" targetFramework=\"[^\"]*\")( />)")]
    private static partial Regex CompilationSetting();

    [GeneratedRegex("<(style|script)[^>]*>.*?</\\1>|<[^>]+>", RegexOptions.Singleline)]
    private static partial Regex Tags();
}
