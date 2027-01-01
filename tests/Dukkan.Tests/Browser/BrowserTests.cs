using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using Dukkan.Tests.Infrastructure;
using Microsoft.Playwright;
using static Dukkan.Tests.Infrastructure.TestData;
using static Microsoft.Playwright.Assertions;

namespace Dukkan.Tests.Browser;

/// <summary>The small shop in a real browser (the installed Edge, hidden). Needs the internet: the app loads its libraries from a CDN.</summary>
public sealed class BrowserSite() : Site("Browser")
{
    private IPlaywright playwright;
    private IBrowser browser;

    protected override void Fill(TestDatabase db)
    {
        db.Create();
        TestData.Fill(db);
        TestData.OpenShifts(db);
    }

    public async Task<IPage> Open(string username, string language = "en", string firstPage = null, float scale = 1)
    {
        playwright ??= await Playwright.CreateAsync();
        browser ??= await playwright.Chromium.LaunchAsync(new() { Channel = Environment.GetEnvironmentVariable("DUKKAN_BROWSER") ?? "msedge" });

        var context = await browser.NewContextAsync(new() { BaseURL = Address.ToString(), DeviceScaleFactor = scale, ViewportSize = new() { Width = 1366, Height = 768 }, ColorScheme = ColorScheme.Light });
        // generous: a page's first visit compiles it
        context.SetDefaultTimeout(30000);
        context.SetDefaultNavigationTimeout(60000);
        SetDefaultExpectTimeout(20000);
        await context.RouteAsync(url => !url.StartsWith(Address.ToString()), FromInternetOnce);
        await context.AddInitScriptAsync("window.print = () => { window.top.printed = (window.top.printed || 0) + 1; };");   // no print dialog, but remember it
        if (username != null)
        {
            // sign in without the form, then hand the cookies to the browser
            var visitor = await As(username, language);
            await context.AddCookiesAsync(visitor.Cookies.Select(c => new Microsoft.Playwright.Cookie { Name = c.Name, Value = c.Value, Domain = "localhost", Path = "/" }));
        }
        var page = await context.NewPageAsync();
        if (firstPage != null) await page.GotoAsync(firstPage);
        return page;
    }

    // Every test starts with an empty browser; the libraries and fonts are downloaded only once for all of them.
    // Not with the page's own request: leaving the page would stop the download for everyone waiting for it.
    private static readonly HttpClient Internet = new() { Timeout = TimeSpan.FromSeconds(15) };
    private readonly ConcurrentDictionary<string, Lazy<Task<(string Type, byte[] Body)>>> downloads = new();

    /// <summary>What the internet didn't give, so a bad connection isn't mistaken for a fault in the app.</summary>
    public ConcurrentQueue<string> NotDownloaded { get; } = new();

    private async Task FromInternetOnce(IRoute route)
    {
        try
        {
            var file = await downloads.GetOrAdd(route.Request.Url, url => new(() => Download(url, route.Request.Headers["user-agent"]))).Value;
            await route.FulfillAsync(new() { ContentType = file.Type, Headers = new Dictionary<string, string> { ["access-control-allow-origin"] = "*" }, BodyBytes = file.Body });
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            downloads.TryRemove(route.Request.Url, out _);
            NotDownloaded.Enqueue($"{route.Request.Url} ({ex.Message})");
            await route.AbortAsync();   // the page shows it as a missing file
        }
        catch (PlaywrightException) { }   // the page was left meanwhile
    }

    private static async Task<(string, byte[])> Download(string url, string userAgent)
    {
        for (int attempt = 1; ; attempt++)
        {
            try { return await DownloadOnce(url, userAgent); }
            catch (Exception ex) when (attempt < 3 && ex is (HttpRequestException or TaskCanceledException)) { await Task.Delay(500); }
        }
    }

    private static async Task<(string, byte[])> DownloadOnce(string url, string userAgent)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.TryAddWithoutValidation("User-Agent", userAgent);   // Google picks the font format by it
        using var reply = await Internet.SendAsync(request);
        reply.EnsureSuccessStatusCode();
        return (reply.Content.Headers.ContentType?.ToString(), await reply.Content.ReadAsByteArrayAsync());
    }

    protected override async Task Closing()
    {
        if (browser != null) await browser.CloseAsync();
        playwright?.Dispose();
    }
}

[CollectionDefinition(nameof(BrowserSite))]
public sealed class BrowserCollection : ICollectionFixture<BrowserSite>;

[Collection(nameof(BrowserSite))]
public sealed class BrowserTests(BrowserSite site)
{
    private TestDatabase Db => site.Db;

    private static readonly string[] AllPages =
    {
        "/Home/Index", "/Pos", "/Shifts", "/Shifts/Mine", $"/Shifts/Details/{ShortShift}", $"/Shifts/Print/{ShortShift}", "/Invoices", "/Invoices/Create", $"/Invoices/Details/{Id('f', 6)}", $"/Invoices/Print/{Id('f', 6)}", "/Products", "/Products/Labels", "/Products/Create", $"/Products/Edit/{Quotes}",
        "/Categories", "/Categories/Create", "/Customers", "/Customers/Create", "/Reports?from=2026-01-01&to=2026-03-31", "/Reports/ByDate?from=2026-01-01&to=2026-03-31", "/Reports/ByPeriod?from=2026-01-01&to=2026-03-31",
        "/Reports/ByCustomer?from=2026-01-01&to=2026-03-31", "/Reports/ByProduct?from=2026-01-01&to=2026-03-31", "/Reports/ByCategory?from=2026-01-01&to=2026-03-31", "/Reports/Profit?from=2026-01-01&to=2026-03-31", "/Reports/Inventory",
        "/Reports/ExportPdf?type=date&from=2026-01-01&to=2026-03-31", "/Users", "/Users/Create", "/Users/MyPassword", "/Roles", "/Roles/Create", "/Settings", "/RecycleBin", "/Activity?from=2026-03-01&to=2026-03-31", "/Activity/Insights?from=2026-03-01&to=2026-03-31"
    };

    [Theory, InlineData("en"), InlineData("ar")]
    public async Task No_page_has_script_errors_or_missing_files(string language)
    {
        var page = await site.Open("admin", language);
        var problems = new List<string>();
        page.PageError += (_, error) => problems.Add($"{page.Url}: {error}");
        page.Console += (_, message) => { if (message.Type == "error") problems.Add($"{page.Url}: {message.Text}"); };
        page.Response += (_, reply) => { if (reply.Status >= 400) problems.Add($"{page.Url}: {reply.Status} {reply.Url}"); };

        foreach (var address in AllPages)
        {
            await page.GotoAsync(address, new() { WaitUntil = WaitUntilState.Load });
            await Expect(page.Locator("html")).ToHaveAttributeAsync("dir", language == "ar" ? "rtl" : "ltr");
            bool wide = await page.EvaluateAsync<bool>("document.documentElement.scrollWidth > document.documentElement.clientWidth + 1");
            if (wide) problems.Add($"{address}: wider than the screen");
        }
        Assert.True(problems.Count == 0, string.Join("\n", problems.Concat(site.NotDownloaded.Select(d => "Not downloaded, check the internet connection: " + d))));
        await page.Context.CloseAsync();
    }

    [Fact]
    public async Task Sign_in_language_and_sign_out()
    {
        AddUser(Db, "walker", CashierRole);
        var page = await site.Open(null, firstPage: "/");
        await Expect(page).ToHaveURLAsync(new Regex("/Auth/Login"));

        await page.GetByText("العربية").ClickAsync();
        await Expect(page.Locator("html")).ToHaveAttributeAsync("dir", "rtl");
        await page.GetByText("English").ClickAsync();

        await page.Locator("button[type=submit]").ClickAsync();   // empty: stopped in the browser or by the server, never signed in
        await Expect(page).ToHaveURLAsync(new Regex("/Auth/Login"));
        await page.Locator("[name=Username]").FillAsync("walker");
        await page.Locator("[name=Password]").FillAsync(Password);
        await page.Locator("button[type=submit]").ClickAsync();
        await Expect(page).ToHaveURLAsync(new Regex("/Pos$"));

        await page.Locator(".user-menu > button").ClickAsync();
        await page.Locator(".user-menu a[href='/Auth/Logout']").ClickAsync();
        await Expect(page).ToHaveURLAsync(new Regex("/Auth/Login"));
        await page.Context.CloseAsync();
    }

    // ---------- the cashier ----------

    [Theory, InlineData("en"), InlineData("ar")]
    public async Task Cashier_sells_takes_cash_and_prints(string language)
    {
        var name = language == "ar" ? "شاي المتصفح" : "Browser tea";
        var product = AddProduct(Db, name, 33.35m, 20m, 12, arabic: name);
        var page = await site.Open("cashier", language, "/Pos");
        await page.Locator("#posSearch").FillAsync(language == "ar" ? name : "browser TEA");
        await Expect(page.Locator(".pos-tile")).ToHaveCountAsync(1);
        await page.Locator("#posSearch").PressAsync("Enter");   // one match: added
        await page.Locator($"[data-p='{product}']").ClickAsync();
        await Expect(page.Locator(".ol-qty")).ToHaveValueAsync("2");
        await page.Locator(".ol-idisc").FillAsync("10");         // 66.70 - 6.67 = 60.03
        await page.Locator("#posDisc [data-d='5']").ClickAsync();   // - 3.00 = 57.03
        await Expect(page.Locator("#posTot .amt")).ToHaveTextAsync("57.03");

        // too little: can't be charged
        await page.Keyboard.PressAsync("F4");
        await Expect(page.Locator("#posPaid")).ToBeFocusedAsync();
        await page.Locator("#posPaid").FillAsync("50");
        await Expect(page.Locator("#posCharge")).ToBeDisabledAsync();
        await Expect(page.Locator("#posChange")).ToHaveTextAsync("7.03");
        await page.Locator("#posPaid").FillAsync("abc");
        await Expect(page.Locator("#posCharge")).ToBeDisabledAsync();

        // Arabic digits work, and so do the quick amounts
        await page.Locator("#posPaid").FillAsync("١٠٠");
        await Expect(page.Locator("#posChange")).ToHaveTextAsync("42.97");
        await page.Locator("#posNotes [data-v='60']").ClickAsync();
        await Expect(page.Locator("#posChange")).ToHaveTextAsync("2.97");

        // by card there is nothing to hand over or give back
        await page.Keyboard.PressAsync("F6");
        await Expect(page.Locator("#posPaid")).ToBeHiddenAsync();
        await Expect(page.Locator("#posCharge")).ToBeEnabledAsync();
        await page.Keyboard.PressAsync("F6");
        await page.Locator("#posNotes [data-v='60']").ClickAsync();

        await page.Keyboard.PressAsync("F9");
        await Expect(page.Locator(".toast-receipt")).ToContainTextAsync("2.97");
        await Expect(page.Locator(".cart-empty")).ToBeVisibleAsync();
        await page.WaitForFunctionAsync("window.printed === 1");

        var row = Db.Row("SELECT TOP 1 i.TotalAmount, i.AmountPaid, p.StockQuantity FROM Invoices i JOIN InvoiceItems x ON x.InvoiceId = i.Id JOIN Products p ON p.Id = x.ProductId WHERE p.Id = @product", new { product });
        Assert.Equal(new object[] { 57.03m, 60m, 10 }, row.Values);
        await page.Context.CloseAsync();
    }

    [Theory, InlineData("en"), InlineData("ar")]
    public async Task Cashier_opens_sells_by_card_and_closes_after_counting(string language)
    {
        var product = AddProduct(Db, "Shift lamp " + language, 40m, arabic: "Shift lamp " + language);
        var user = AddUser(Db, "shift" + language, CashierRole);
        var page = await site.Open("shift" + language, language, "/Pos");
        await page.Locator("#openingCash").FillAsync("200");
        await page.Locator("form[action='/Shifts/Open'] button").ClickAsync();
        await page.Locator("#posSearch").FillAsync("Shift lamp " + language);
        await Expect(page.Locator(".pos-tile")).ToHaveCountAsync(1);
        await page.Locator("#posSearch").PressAsync("Enter");
        await page.Locator("#posMethod [data-method='Card']").ClickAsync();
        await page.Locator("#posAutoPrint").UncheckAsync();
        await page.Keyboard.PressAsync("F9");
        await Expect(page.Locator(".toast-receipt")).ToContainTextAsync(language == "ar" ? "بطاقة" : "Card");
        await Expect(page.Locator("#posMethod [data-method='Cash']")).ToHaveAttributeAsync("aria-pressed", "true");   // the next customer starts with cash

        await page.Locator(".pos-shift").ClickAsync();
        await page.Locator("label[for=moveOut]").ClickAsync();
        await page.Locator("#amount").FillAsync("50");
        await page.Locator("#reason").FillAsync("Supplier");
        await page.Locator("form[action='/Shifts/Move'] button").ClickAsync();
        await Expect(page.Locator(".table")).ToContainTextAsync("Supplier");

        await page.Locator("#counted").FillAsync("150");
        await page.Locator("#closeShift button").ClickAsync();
        await Expect(page.Locator(".swal2-popup")).ToContainTextAsync("150.00");
        Assert.DoesNotContain("&#", await page.Locator(".swal2-popup").InnerTextAsync());   // an apostrophe once came out as &#x27;
        await page.Locator(".swal2-cancel").ClickAsync();   // count again
        await Expect(page.Locator(".swal2-popup")).ToHaveCountAsync(0);
        Assert.Null(Db.Value<DateTime?>("SELECT ClosedOn FROM Shifts WHERE UserId = @user", new { user }));
        await page.Locator("#closeShift button").ClickAsync();
        await page.Locator(".swal2-confirm").ClickAsync();
        await Expect(page.Locator(".rl-total.is-exact")).ToContainTextAsync("0.00");   // 200 - 50, and nothing for the card
        Assert.Equal(new object[] { 150m, 150m }, Db.Row("SELECT ExpectedCash, CountedCash FROM Shifts WHERE UserId = @user", new { user }).Values);
        Assert.Equal("Card", Db.Value<string>("SELECT i.PaymentMethod FROM Invoices i JOIN InvoiceItems x ON x.InvoiceId = i.Id WHERE x.ProductId = @product", new { product }));
        await page.Context.CloseAsync();
    }

    [Fact]
    public async Task Cashier_cannot_sell_more_than_the_stock_and_can_pick_a_customer()
    {
        AddProduct(Db, "Only two", 10m, stock: 2);
        var page = await site.Open("cashier", "en", "/Pos");
        await Expect(page.Locator(".pos-tile", new() { HasText = "Baladi bread" })).ToBeDisabledAsync();   // out of stock

        var tile = page.Locator(".pos-tile", new() { HasText = "Only two" });
        for (int i = 0; i < 3; i++) await tile.ClickAsync();
        await Expect(page.Locator(".ol-qty")).ToHaveValueAsync("2");
        await Expect(page.Locator("#posError")).ToContainTextAsync("Only 2 in stock.");

        await page.Locator("#posCustomerInput").PressSequentiallyAsync("ahmed");
        await page.Locator("#posCustomerResults li", new() { HasText = "Ahmed Hassan" }).ClickAsync();
        await Expect(page.Locator("#posCustomerName")).ToContainTextAsync("Ahmed Hassan");
        await page.Locator("#posAutoPrint").UncheckAsync();
        await page.Locator("#posCharge").ClickAsync();
        await Expect(page.Locator(".toast-receipt")).ToBeVisibleAsync();
        await Expect(tile).ToBeDisabledAsync();   // sold out now
        Assert.Equal(Ahmed, Db.Value<Guid>("SELECT TOP 1 CustomerId FROM Invoices ORDER BY InvoiceDate DESC"));
        await page.Context.CloseAsync();
    }

    // ---------- the invoice form ----------

    [Fact]
    public async Task Invoice_form_calculates_like_the_server_and_prints()
    {
        AddProduct(Db, "Form lamp", 10.05m, stock: 9);
        var page = await site.Open("manager", "en", "/Invoices/Create");
        await page.Locator("#customerSelect + .select2").ClickAsync();
        await page.Locator(".select2-search__field").PressSequentiallyAsync("hassan");
        await page.Locator(".select2-results__option", new() { HasText = "Ahmed Hassan" }).ClickAsync();
        await page.Locator("#itemsBody .select2").ClickAsync();
        await page.Locator(".select2-search__field").FillAsync("Form lamp");
        await page.Locator(".select2-results__option", new() { HasText = "Form lamp" }).ClickAsync();
        await page.Locator(".qty-input").FillAsync("10");
        await Expect(page.Locator(".qty-input")).ToHaveClassAsync(new Regex("is-invalid"));   // more than the stock
        await page.Locator(".qty-input").FillAsync("1");
        await page.Locator(".discount-input").FillAsync("50");
        await page.Locator("#invoiceDiscountPct").FillAsync("7.5");
        await Expect(page.Locator("#totalDisplay .amt")).ToHaveTextAsync("4.64");   // 10.05 - 5.03 = 5.02; - 0.38
        await page.Locator("#invoiceForm button[type=submit]").ClickAsync();
        await Expect(page).ToHaveURLAsync(new Regex("/Invoices/Details/.+print=True"));
        await page.WaitForFunctionAsync("window.printed === 1");
        Assert.Equal(4.64m, Db.Value<decimal>("SELECT TOP 1 i.TotalAmount FROM Invoices i JOIN InvoiceItems x ON x.InvoiceId = i.Id WHERE x.ProductName = 'Form lamp'"));
        await page.Context.CloseAsync();
    }

    // ---------- dialogs ----------

    [Fact]
    public async Task Delete_restore_cancel_and_stop_ask_first()
    {
        var product = AddProduct(Db, "AAA dialog", 5m);
        var page = await site.Open("admin", "en", "/Products");
        await page.Locator($"#row-{product} .act-danger").ClickAsync();
        await Expect(page.Locator(".swal2-popup")).ToContainTextAsync("AAA dialog");
        await page.Locator(".swal2-cancel").ClickAsync();
        await Expect(page.Locator(".swal2-popup")).ToHaveCountAsync(0);
        Assert.False(Db.Value<bool>("SELECT IsDeleted FROM Products WHERE Id = @product", new { product }));
        await page.Locator($"#row-{product} .act-danger").ClickAsync();
        await page.Locator(".swal2-confirm").ClickAsync();
        await Expect(page.Locator($"#row-{product}")).ToHaveCountAsync(0);

        await page.GotoAsync("/RecycleBin?q=AAA dialog");
        await page.Locator($"button[data-id='{product}']").ClickAsync();
        await page.Locator(".swal2-confirm").ClickAsync();
        await Expect(page.Locator($"button[data-id='{product}']")).ToHaveCountAsync(0);
        Assert.False(Db.Value<bool>("SELECT IsDeleted FROM Products WHERE Id = @product", new { product }));

        var invoice = Id('f', 43);
        await page.GotoAsync("/Invoices/Index?dateFrom=2026-03-01&dateTo=2026-03-31");
        await page.Locator($"button[data-id='{invoice}']").ClickAsync();
        await page.Locator(".swal2-select").SelectOptionAsync(new SelectOptionValue { Label = "Drawer of Cashier Test" });
        await page.Locator(".swal2-confirm").ClickAsync();
        await Expect(page.Locator($"button[data-id='{invoice}']")).ToBeDisabledAsync();
        Assert.Equal(Cashier, Db.Value<Guid>("SELECT s.UserId FROM CashMovements m JOIN Shifts s ON s.Id = m.ShiftId WHERE m.InvoiceId = @invoice", new { invoice }));
        Assert.Equal("Cancelled", Db.Value<string>("SELECT Status FROM Invoices WHERE Id = @invoice", new { invoice }));

        var user = AddUser(Db, "stopme", CashierRole);
        await page.GotoAsync("/Users");
        await page.Locator($"#row-{user} .act-warn").ClickAsync();
        await page.Locator(".swal2-confirm").ClickAsync();
        await Expect(page.Locator($"#row-{user} .badge-inactive")).ToBeVisibleAsync();
        await page.Context.CloseAsync();
    }

    // ---------- the rest of the screens' scripts ----------

    [Fact]
    public async Task Role_boxes_follow_each_other()
    {
        var page = await site.Open("admin", "en", "/Roles/Create");
        ILocator Box(string key) => page.Locator($".perm input[value='{key}']");
        await Box("products.manage").CheckAsync();
        await Expect(Box("products.view")).ToBeCheckedAsync();
        await Box("products.view").UncheckAsync();
        await Expect(Box("products.manage")).Not.ToBeCheckedAsync();
        await page.Context.CloseAsync();
    }

    [Fact]
    public async Task Settings_tabs_and_the_delete_history_question()
    {
        var page = await site.Open("admin", "en", "/Settings");
        await Expect(page.Locator("#activity")).ToBeHiddenAsync();
        await page.Locator("#tab-activity").ClickAsync();
        await Expect(page.Locator("#activity")).ToBeVisibleAsync();
        await Expect(page.Locator("#inventory")).ToBeHiddenAsync();
        await page.Locator("#ActivityMonths").FillAsync("120");
        await page.Locator("#settingsForm button[type=submit]").ClickAsync();
        await page.Locator(".swal2-cancel").ClickAsync();
        Assert.Equal(0, Db.Value<int>("SELECT COUNT(*) FROM AppSettings WHERE [Key] = 'ActivityMonths'"));
        await page.Context.CloseAsync();
    }

    [Fact]
    public async Task Quick_search_theme_and_charts()
    {
        var page = await site.Open("admin", "en", "/Reports?from=2026-01-01&to=2026-03-31");
        await page.WaitForFunctionAsync("window.Chart && document.querySelector('canvas') && Chart.getChart(document.querySelector('canvas')).data.labels.length > 5");

        await page.Locator(".topbar .theme-toggle").ClickAsync();
        await Expect(page.Locator("html")).ToHaveAttributeAsync("data-theme", "dark");
        await page.ReloadAsync();
        await Expect(page.Locator("html")).ToHaveAttributeAsync("data-theme", "dark");

        await page.Keyboard.PressAsync("Control+K");
        await page.Locator(".qs-input").FillAsync("المنتجات");
        await page.Locator(".qs-input").FillAsync("inventory");
        await page.Locator(".qs-input").PressAsync("Enter");
        await Expect(page).ToHaveURLAsync(new Regex("/Reports/Inventory"));
        await page.Context.CloseAsync();
    }
}
