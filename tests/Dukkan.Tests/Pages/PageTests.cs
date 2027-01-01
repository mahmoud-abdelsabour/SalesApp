using Dukkan.Tests.Infrastructure;

namespace Dukkan.Tests.Pages;

/// <summary>The small shop, only looked at: no test here changes its data.</summary>
public sealed class PagesSite() : Site("Pages")
{
    protected override void Fill(TestDatabase db)
    {
        db.Create();
        TestData.Fill(db);
    }
}

[CollectionDefinition(nameof(PagesSite))]
public sealed class PagesCollection : ICollectionFixture<PagesSite>;

/// <summary>Every page, report and export shows exactly what was approved, in both languages.</summary>
[Collection(nameof(PagesSite))]
public sealed class PageTests(PagesSite site)
{
    public static IEnumerable<TheoryDataRow<string, string>> FixedPages => InBothLanguages(ShopPages.Fixed.Keys);
    public static IEnumerable<TheoryDataRow<string, string>> RelativePages => InBothLanguages(ShopPages.Relative.Keys);

    [Theory, MemberData(nameof(FixedPages))]
    public async Task Page_is_unchanged(string name, string language)
    {
        var admin = await site.As("admin", language);
        var page = await admin.Get(ShopPages.Fixed[name]);
        if (page.Location != null)
            await admin.Get(page.Location);   // reads the message a refused page leaves, or the next test's page would show it
        Approved.Check("Pages", $"{name}.{language}", Readable.Of(page));
    }

    [Theory]
    [InlineData("en", "You can only reset your own password."), InlineData("ar", "يمكنك تغيير كلمة مرورك فقط.")]
    public async Task Page_that_refuses_says_why_once(string language, string message)
    {
        var admin = await site.As("admin", language);
        var refused = await admin.Get(ShopPages.Fixed["user-password-other"]);
        Assert.Contains(message, Readable.Of(await admin.Get(refused.Location!)));
        Assert.DoesNotContain(message, Readable.Of(await admin.Get(refused.Location!)));
    }

    [Theory, MemberData(nameof(RelativePages))]
    public async Task Page_without_dates_is_unchanged(string name, string language)
    {
        var admin = await site.As("admin", language);
        Approved.Check("Pages", $"{name}.{language}", Readable.WithRelativeDates(Readable.Of(await admin.Get(ShopPages.Relative[name]))));
    }

    [Theory]
    [InlineData("admin", "en"), InlineData("admin", "ar"), InlineData("manager", "en"), InlineData("cashier", "en"), InlineData("cashier", "ar")]
    public async Task Menu_and_top_bar_are_unchanged(string user, string language)
    {
        var visitor = await site.As(user, language);
        Approved.Check("Pages", $"whole-page-{user}.{language}", Readable.Whole((await visitor.Get("/Invoices/Create")).Page));
    }

    [Theory]
    [InlineData("manager", "/Home/Index", "dashboard"), InlineData("manager", "/Products/Index", "products"), InlineData("manager", "/Invoices/Index", "invoices")]
    [InlineData("cashier", "/Shifts/Mine", "shift-mine"), InlineData("cashier", "/Pos", "pos-without-shift")]
    [InlineData("cashier", "/Invoices/Index", "invoices"), InlineData("cashier", "/Settings", "refused")]
    public async Task Page_shows_only_what_the_role_allows(string user, string path, string name)
    {
        var visitor = await site.As(user);
        Approved.Check("Pages", $"{name}-{user}.en", Readable.Of(await visitor.Get(path)));
    }

    [Theory, InlineData("en"), InlineData("ar")]
    public async Task Sign_in_page_is_unchanged(string language)
    {
        using var stranger = site.Stranger(language);
        Approved.Check("Pages", $"sign-in.{language}", Readable.Of(await stranger.Get("/Auth/Login")));
    }

    private static IEnumerable<TheoryDataRow<string, string>> InBothLanguages(IEnumerable<string> names) =>
        from name in names from language in new[] { "en", "ar" } select new TheoryDataRow<string, string>(name, language);
}
