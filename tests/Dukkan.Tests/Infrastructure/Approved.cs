namespace Dukkan.Tests.Infrastructure;

/// <summary>
/// Compares a text with the approved one in the Approved folder. A difference fails the test and leaves the new
/// text in the Received folder. Run with DUKKAN_APPROVE=1 to accept the new texts, and review them in Git.
/// </summary>
public static class Approved
{
    private static readonly bool Accept = Environment.GetEnvironmentVariable("DUKKAN_APPROVE") == "1";

    public static void Check(string set, string name, string actual, string folder = null)
    {
        actual = actual.Replace("\r\n", "\n").TrimEnd() + "\n";
        var approved = Path.Combine(folder ?? Path.Combine(Paths.Tests, "Approved", set), name + ".txt");
        var received = Path.Combine(Paths.Tests, "Received", set, name + ".txt");
        if (File.Exists(received)) File.Delete(received);

        var expected = File.Exists(approved) ? File.ReadAllText(approved).Replace("\r\n", "\n") : null;
        if (expected == actual) return;

        if (Accept)
        {
            Write(approved, actual);
            Assert.Skip($"Approved the new text of {set}/{name}. Run again without DUKKAN_APPROVE.");   // not a pass: nothing was compared
        }
        Write(received, actual);
        Assert.Fail(expected == null
            ? $"Nothing approved yet for {set}/{name}. Run with DUKKAN_APPROVE=1 to approve it."
            : $"{set}/{name} changed.\n{FirstDifferences(expected, actual)}\nApproved: {approved}\nReceived: {received}");
    }

    private static void Write(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        File.WriteAllText(path, text);
    }

    private static string FirstDifferences(string expected, string actual)
    {
        string[] was = expected.Split('\n'), now = actual.Split('\n');
        int first = Enumerable.Range(0, Math.Max(was.Length, now.Length)).First(i => At(was, i) != At(now, i));
        var lines = Enumerable.Range(first, 4).Where(i => At(was, i) != At(now, i))
            .Select(i => $"  line {i + 1}\n    was: {At(was, i)}\n    now: {At(now, i)}");
        return string.Join("\n", lines);
    }

    private static string At(string[] lines, int i) => i < lines.Length ? lines[i].Trim() : "(nothing)";
}
