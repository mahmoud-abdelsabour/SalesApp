using System.Net;
using Dukkan.Tests.Infrastructure;
using static Dukkan.Tests.Infrastructure.TestData;

namespace Dukkan.Tests.Actions;

/// <summary>Signing in and out, one session per user, and passwords.</summary>
[Collection(nameof(ActionsSite))]
public sealed class SignInTests(ActionsSite site)
{
    private TestDatabase Db => site.Db;

    private int Sessions(Guid user) => Db.Value<int>("SELECT COUNT(*) FROM ConcurrentSessions WHERE UserId = @user", new { user });

    private static async Task<bool> IsSignedIn(Visitor visitor) => (await visitor.Get("/Users/MyPassword")).Location.StartsWith("/Users/ResetPassword/");

    [Fact]
    public async Task Everyone_lands_on_the_first_page_they_may_open()
    {
        AddUser(Db, "lands1", ManagerRole);
        AddUser(Db, "lands2", CashierRole);
        AddUser(Db, "lands3", AddRole(Db, "Only stock", "reports.inventory"));
        AddUser(Db, "lands4", AddRole(Db, "Only bin", "recyclebin.restore"));
        foreach (var (user, page) in new[] { ("lands1", "/Home/Index"), ("lands2", "/Pos"), ("lands3", "/Reports/Inventory"), ("lands4", "/RecycleBin") })
        {
            using var visitor = site.Stranger();
            Assert.Equal(page, (await visitor.SignIn(user)).Location);
            Assert.Equal(page, (await visitor.Get("/Auth/Login")).Location);   // already signed in
        }
    }

    [Theory, InlineData("en"), InlineData("ar")]
    public async Task Wrong_name_password_or_stopped_account_gets_the_same_answer(string language)
    {
        using var stranger = site.Stranger(language);
        var answers = new[] { await stranger.SignIn("cashier", "wrong"), await stranger.SignIn("nobody"), await stranger.SignIn("former") };
        Assert.All(answers, a => Assert.Equal(HttpStatusCode.OK, a.Status));
        var error = Assert.Single(answers.SelectMany(a => a.Errors).Distinct());
        Approved.Check("Actions", "wrong-sign-in." + language, error);
        Assert.Equal(new[] { language == "ar" ? "ar" : "en" }, answers.Select(a => a.Page.DocumentElement.GetAttribute("lang")).Distinct());
    }

    [Fact]
    public async Task Username_ignores_case_but_the_password_does_not()
    {
        AddUser(Db, "casing", CashierRole);
        using var visitor = site.Stranger();
        Assert.Equal(HttpStatusCode.OK, (await visitor.SignIn("casing", Password.ToUpperInvariant())).Status);
        Assert.Equal(HttpStatusCode.Redirect, (await visitor.SignIn("CASING")).Status);
    }

    [Fact]
    public async Task Second_sign_in_is_blocked_until_the_user_takes_over()
    {
        var user = AddUser(Db, "twice", CashierRole);
        using Visitor first = site.Stranger(), second = site.Stranger();
        await first.SignIn("twice");

        var blocked = await second.SignIn("twice", takeOver: false);
        Assert.Equal(HttpStatusCode.OK, blocked.Status);
        Approved.Check("Actions", "second-sign-in.en", Readable.Of(blocked));
        Assert.True(await IsSignedIn(first));

        Assert.Equal(HttpStatusCode.Redirect, (await second.SignIn("twice", takeOver: true)).Status);
        Assert.Equal(1, Sessions(user));
        Assert.True(await IsSignedIn(second));
        Assert.StartsWith("/Auth/Login", (await first.Get("/Pos")).Location);
    }

    [Fact]
    public async Task Sign_out_ends_the_session()
    {
        var user = AddUser(Db, "leaves", CashierRole);
        using var visitor = site.Stranger();
        await visitor.SignIn("leaves");
        var cookies = visitor.Cookies.Select(c => new Cookie(c.Name, c.Value, "/")).ToList();

        Assert.Equal("/Auth/Login", (await visitor.Get("/Auth/Logout")).Location);
        Assert.Equal(0, Sessions(user));
        Assert.StartsWith("/Auth/Login", (await visitor.Get("/Pos")).Location);

        // an old copy of the cookies is worth nothing
        var jar = new CookieContainer();
        foreach (var cookie in cookies) jar.Add(site.Address, cookie);
        using var thief = new HttpClient(new HttpClientHandler { CookieContainer = jar, AllowAutoRedirect = false }) { BaseAddress = site.Address };
        Assert.Contains("/Auth/Login", (await thief.GetAsync("/Pos", TestContext.Current.CancellationToken)).Headers.Location.ToString());
    }

    [Fact]
    public async Task Session_unused_for_three_hours_no_longer_blocks()
    {
        var user = AddUser(Db, "idle", CashierRole);
        using Visitor first = site.Stranger(), second = site.Stranger();
        await first.SignIn("idle");
        Db.Execute("UPDATE ConcurrentSessions SET LastActivity = DATEADD(minute, -181, GETDATE()) WHERE UserId = @user", new { user });
        Assert.Equal(HttpStatusCode.Redirect, (await second.SignIn("idle", takeOver: false)).Status);
    }

    [Fact]
    public async Task Keep_alive_refreshes_the_session()
    {
        var user = AddUser(Db, "stays", CashierRole);
        using var visitor = site.Stranger();
        await visitor.SignIn("stays");
        Db.Execute("UPDATE ConcurrentSessions SET LastActivity = DATEADD(hour, -2, GETDATE()) WHERE UserId = @user", new { user });
        Assert.True((await visitor.PostWithoutToken("/Auth/KeepAlive")).Success);
        Assert.InRange(Db.Value<DateTime>("SELECT LastActivity FROM ConcurrentSessions WHERE UserId = @user", new { user }), DateTime.Now.AddMinutes(-1), DateTime.Now.AddMinutes(1));
    }

    [Fact]
    public async Task Password_from_the_first_versions_works_and_is_upgraded()
    {
        Assert.DoesNotContain("PBKDF2", Db.Value<string>("SELECT PasswordEncrypted FROM Users WHERE Username = 'oldpassword'"));
        using var visitor = site.Stranger();
        Assert.Equal(HttpStatusCode.OK, (await visitor.SignIn("oldpassword", "wrong")).Status);
        Assert.Equal(HttpStatusCode.Redirect, (await visitor.SignIn("oldpassword")).Status);
        Assert.StartsWith("PBKDF2$100000$", Db.Value<string>("SELECT PasswordEncrypted FROM Users WHERE Username = 'oldpassword'"));
        using var again = site.Stranger();
        Assert.Equal(HttpStatusCode.Redirect, (await again.SignIn("oldpassword")).Status);
    }

    [Fact]
    public async Task Users_change_only_their_own_password()
    {
        var user = AddUser(Db, "secret", CashierRole);
        using var visitor = site.Stranger();
        await visitor.SignIn("secret");

        Approved.Check("Actions", "password-errors", string.Join(" + ",
            (await visitor.Post($"/Users/ResetPassword/{user}", new { NewPassword = "12345" })).Errors.Concat((await visitor.Post($"/Users/ResetPassword/{user}", new { NewPassword = "" })).Errors)));

        await visitor.Post($"/Users/ResetPassword/{Admin}", new { NewPassword = "Hacked@123" });
        Assert.Equal("/Pos", (await visitor.Post($"/Users/ResetPassword/{user}", new { NewPassword = "Changed@123" })).Location);

        using var again = site.Stranger();
        Assert.Equal(HttpStatusCode.OK, (await again.SignIn("admin", "Hacked@123")).Status);
        Assert.Equal(HttpStatusCode.OK, (await again.SignIn("secret")).Status);
        Assert.Equal(HttpStatusCode.Redirect, (await again.SignIn("secret", "Changed@123")).Status);
    }

    [Fact]
    public async Task Language_is_remembered_and_returns_to_the_same_page()
    {
        using var stranger = site.Stranger();
        var reply = await stranger.Get("/Auth/SetLanguage?lang=ar");
        Assert.Equal(HttpStatusCode.Redirect, reply.Status);
        Assert.Equal("ar", (await stranger.Get("/Auth/Login")).Page.DocumentElement.GetAttribute("lang"));
        await stranger.Get("/Auth/SetLanguage?lang=fr");   // unknown: ignored
        Assert.Equal("rtl", (await stranger.Get("/Auth/Login")).Page.DocumentElement.GetAttribute("dir"));
    }
}
