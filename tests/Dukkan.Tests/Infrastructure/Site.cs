using System.Collections.Concurrent;

namespace Dukkan.Tests.Infrastructure;

/// <summary>The app running on its own temporary database, shared by the tests of one collection.</summary>
public abstract class Site(string name) : IAsyncLifetime
{
    private readonly SiteHost host = new(name);
    private readonly ConcurrentDictionary<string, Task<Visitor>> visitors = new();

    public TestDatabase Db { get; } = new(name);
    public Uri Address => host.Address;

    protected abstract void Fill(TestDatabase db);

    /// <summary>False when what this site needs isn't on this computer.</summary>
    protected virtual bool CanRun => true;

    public async ValueTask InitializeAsync()
    {
        if (!CanRun) return;
        Fill(Db);
        await host.Start(Db.ConnectionString);
    }

    /// <summary>For what a site opened besides the app, such as a browser.</summary>
    protected virtual Task Closing() => Task.CompletedTask;

    public async ValueTask DisposeAsync()
    {
        await Closing();
        foreach (var visitor in visitors.Values.Where(v => v.IsCompletedSuccessfully)) visitor.Result.Dispose();
        host.Dispose();
        if (CanRun) Db.Drop();
    }

    /// <summary>Someone who hasn't signed in.</summary>
    public Visitor Stranger(string language = "en") => new(Address, language);

    /// <summary>This user, signed in (once for the whole collection). A user has one session, so don't sign them in again.</summary>
    public async Task<Visitor> As(string username, string language = "en")
    {
        if (visitors.TryGetValue(username, out var earlier) && earlier.IsFaulted) visitors.TryRemove(username, out _);   // try again, don't repeat the old error
        var visitor = await visitors.GetOrAdd(username, async name =>
        {
            var v = Stranger();
            await v.SignIn(name);
            Assert.Equal(username, v.Username);
            return v;
        });
        // One hiccup of the database signs a user out (the app can't check the session); that must fail one test, not all that follow.
        // Losing a session for any other reason is what SignInTests check.
        var own = await visitor.Get("/Users/MyPassword");
        if (own.Location?.StartsWith("/Users/ResetPassword/") != true)
        {
            visitor.ForgetToken();
            await visitor.SignIn(username);
        }
        visitor.Language = language;
        return visitor;
    }
}
