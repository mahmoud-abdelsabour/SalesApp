using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Dukkan.Tests.Infrastructure;
using static Dukkan.Tests.Infrastructure.TestData;

namespace Dukkan.Tests.Actions;

/// <summary>
/// What the web framework does by itself: unusual addresses and numbers, cookies, headers, refused input.
/// Recorded from the .NET Framework version, so another framework can't change it unnoticed.
/// </summary>
[Collection(nameof(ActionsSite))]
public sealed class EdgeTests(ActionsSite site)
{
    private const string ArabicSearch = "%D9%85%D9%86%D9%89";

    private TestDatabase Db => site.Db;

    private static string Line(string address, Reply reply) =>
        $"{address}: {(int)reply.Status}{(reply.Location == null ? "" : " -> " + reply.Location)}";

    [Fact]
    public async Task Wrong_addresses_get_the_same_answer()
    {
        var admin = await site.As("admin");
        var text = new StringBuilder();
        foreach (var address in new[]
        {
            "/Products/Edit", "/Products/Edit/abc", "/Products/Edit/12345", $"/Products/Edit/{Guid.Empty}", "/Categories/Edit", "/Customers/Edit/x", "/Users/Edit", "/Users/ResetPassword",
            "/Roles/Edit/x", "/Invoices/Details", "/Invoices/Details/x", "/Invoices/Print/x", "/Invoices/ExportDetails", "/Activity/ByUser", "/Activity/Record", $"/Activity/Record/{Quotes}", "/Activity/Record/x?type=Product",
            "/Products?page=abc", "/Products?page=-5", "/Products?page=0", "/Products?categoryId=abc", "/Invoices?page=", "/Invoices?customerId=x&status=Nothing", "/Invoices?dateFrom=notadate",
            "/Reports/ByDate?page=x", "/Reports/ByPeriod?granularity=nothing", "/Reports/Inventory?threshold=abc&lowOnly=maybe", "/Reports/Inventory?threshold=-1", "/Reports/Export?type=nothing",
            "/Activity?userId=x", "/Activity?page=99999", "/RecycleBin?type=Nothing", "/products/index", "/PRODUCTS", "/Products/", "/Home", "/Home/Index/5",
            "/Nothing", "/Products/Nothing", "/Products/Index/1/2"
        })
            text.AppendLine(Line(address, await admin.Get(address)));
        foreach (var address in new[] { "/Products/Delete", "/Products/Delete/abc", "/Categories/Delete/x", "/Customers/Delete", "/Roles/Delete/x", "/Invoices/Cancel", "/Users/ToggleActive/x", "/RecycleBin/Restore/x?type=Product", "/RecycleBin/Restore" })
            text.AppendLine("POST " + Line(address, await admin.Post(address)));
        Approved.Check("Actions", "wrong-addresses", text.ToString());
    }

    [Fact]
    public async Task Wrong_method_is_not_found()
    {
        var admin = await site.As("admin");
        foreach (var address in new[] { $"/Products/Delete/{Quotes}", $"/Invoices/Cancel/{Id('f', 5)}", "/Pos/Checkout", "/Auth/KeepAlive", $"/Users/ToggleActive/{Manager}" })
            Assert.Equal((address, HttpStatusCode.NotFound), (address, (await admin.Get(address)).Status));
    }

    [Theory, InlineData("en"), InlineData("ar")]
    public async Task Numbers_are_read_the_same_way(string language)
    {
        var manager = await site.As("manager", language);
        var text = new StringBuilder();
        foreach (var number in new[] { "1500.50", "1500,50", "1,500", "1,500.50", " 12.5 ", "+5", "1e3", "0x10", "٥", "٥٫٥", "5٫5", "5.", ".5", "12.345", "$5", "(5)" })
        {
            var name = $"Number {language} {number}";
            var reply = await manager.Post("/Products/Create", new { NameEn = name, NameAr = "رقم", CategoryId = Drinks, Price = number, CostPrice = "1", StockQuantity = "1" });
            text.AppendLine($"price '{number}': " + (reply.Status == HttpStatusCode.Redirect ? Convert.ToString(Db.Value<decimal>("SELECT Price FROM Products WHERE NameEn = @name", new { name }), System.Globalization.CultureInfo.InvariantCulture) : string.Join(" + ", reply.Errors)));
        }
        foreach (var number in new[] { "1,000", " 7 ", "7.0", "0x10", "٧", "" })
        {
            var name = $"Stock {language} {number}";
            var reply = await manager.Post("/Products/Create", new { NameEn = name, NameAr = "رقم", CategoryId = Drinks, Price = "2", CostPrice = "1", StockQuantity = number });
            text.AppendLine($"stock '{number}': " + (reply.Status == HttpStatusCode.Redirect ? Db.Value<int>("SELECT StockQuantity FROM Products WHERE NameEn = @name", new { name }).ToString() : string.Join(" + ", reply.Errors)));
        }
        Approved.Check("Actions", "numbers." + language, text.ToString());
    }

    [Theory, InlineData("en"), InlineData("ar")]
    public async Task Payment_is_read_the_same_way(string language)
    {
        var cashier = await site.As("cashier", language);
        var product = AddProduct(Db, "Payment " + language, 20m, 12m, 100);
        var text = new StringBuilder();
        foreach (var paid in new[] { "50.5", "1,000", "٥٠", "abc", "", "-5", "10" })
        {
            var reply = await cashier.Post("/Pos/Checkout", new Dictionary<string, string> { ["AmountPaid"] = paid, ["Items[0].ProductId"] = product.ToString(), ["Items[0].Quantity"] = "1", ["Items[0].DiscountPct"] = "2.5" });
            text.AppendLine($"paid '{paid}': " + (reply.Success ? $"{reply.Json.GetProperty("total")} {reply.Json.GetProperty("paid")} {reply.Json.GetProperty("change")}" : reply.Message));
        }
        Approved.Check("Actions", "payments." + language, text.ToString());
    }

    [Fact]
    public async Task Email_and_phone_rules_stay_the_same()
    {
        var manager = await site.As("manager");
        var text = new StringBuilder();
        int phone = 0;
        foreach (var email in new[] { "a@b.com", "a@b", "a b@c.com", "a@@b.com", "@b.com", "a@b.com.", "a.@b.com", "a@b..com", "ahmed@متجر.com", "a@b.com ", "a+b@c-d.co.uk", "a@1.2.3.4", "a@[1.2.3.4]", "\"a\"@b.com", "a@b_c.com", "" })
        {
            var reply = await manager.Post("/Customers/Create", new { FullName = "Email rules", Phone = "0777" + (++phone).ToString("D5"), Email = email });
            text.AppendLine($"email '{email}': " + (reply.Status == HttpStatusCode.Redirect ? "saved as '" + Db.Value<string>("SELECT ISNULL(Email, 'null') FROM Customers WHERE Phone = @phone", new { phone = "0777" + phone.ToString("D5") }) + "'" : string.Join(" + ", reply.Errors)));
        }
        foreach (var number in new[] { "٠١٢٣", "0777 1", "0777-1", "+20777", " 077799 ", "077798\n", new string('7', 51) })
        {
            var reply = await manager.Post("/Customers/Create", new { FullName = "Phone rules", Phone = number });
            text.AppendLine($"phone '{number.Replace("\n", "\\n")}': " + (reply.Status == HttpStatusCode.Redirect ? "saved" : string.Join(" + ", reply.Errors)));
        }
        Approved.Check("Actions", "emails-and-phones", text.ToString());
    }

    [Fact]
    public async Task Markup_in_a_field_is_refused()
    {
        var manager = await site.As("manager");
        foreach (var name in new[] { "Bad <b>name</b>", "<script>alert(1)</script>", "Bad &#60; name" })
        {
            var reply = await manager.Post("/Categories/Create", new { NameEn = name, NameAr = "سيئ" });
            Assert.True((int)reply.Status >= 400, $"{name}: {reply.Status}");
        }
        Assert.True((int)(await manager.Get("/Customers?search=%3Cb%3E")).Status >= 400);
        Assert.Equal(0, Db.Value<int>("SELECT COUNT(*) FROM Categories WHERE NameEn LIKE 'Bad %' OR NameEn LIKE '%script%'"));

        // harmless uses of the same characters
        Assert.Equal(HttpStatusCode.Redirect, (await manager.Post("/Categories/Create", new { NameEn = "Under 5 < 10 & more > 3", NameAr = "أقل" })).Status);
        Assert.Equal(1, Db.Value<int>("SELECT COUNT(*) FROM Categories WHERE NameEn = 'Under 5 < 10 & more > 3'"));
    }

    [Fact]
    public async Task Signed_out_visitors_are_sent_to_sign_in()
    {
        using var stranger = site.Stranger();
        var text = new StringBuilder();
        foreach (var address in new[] { "/", "/Products", "/Products/Edit/abc?x=1&y=2", "/Customers?search=" + ArabicSearch, "/Nothing", "/Home/Index", "/Auth/Logout", "/Auth", "/Auth/Nothing", "/Auth/Login?ReturnUrl=%2fProducts" })
            text.AppendLine(Line(address, await stranger.Get(address)));
        text.AppendLine("script: " + Line("/Pos/Catalog", await stranger.GetAjax("/Pos/Catalog")));
        text.AppendLine("POST " + Line("/Products/Create", await stranger.PostWithoutToken("/Products/Create")));
        text.AppendLine("POST " + Line("/Auth/KeepAlive", await stranger.PostWithoutToken("/Auth/KeepAlive")));
        Approved.Check("Actions", "signed-out", text.ToString());
    }

    [Fact]
    public async Task Taken_over_session_is_sent_to_sign_in_and_can_sign_in_again()
    {
        AddUser(Db, "taken", CashierRole);
        using Visitor first = site.Stranger(), second = site.Stranger();
        await first.SignIn("taken");
        await second.SignIn("taken");
        Assert.Equal("/Auth/Login", (await first.Get("/Pos")).Location);   // told once, and the old cookie is dropped
        Assert.Equal(HttpStatusCode.OK, (await first.Get("/Auth/Login")).Status);
    }

    [Fact]
    public async Task Cookies_last_as_long_as_before()
    {
        AddUser(Db, "cookies", CashierRole);
        using var visitor = site.Stranger();
        await visitor.SignIn("cookies");
        var login = Assert.Single(visitor.Cookies, c => c.Name == ".VTSAuth");
        Assert.Equal(("/", DateTime.MinValue), (login.Path, login.Expires));   // gone when the browser closes

        await visitor.Get("/Auth/SetLanguage?lang=ar");
        var language = Assert.Single(visitor.Cookies, c => c.Name == "lang");
        Assert.Equal(("ar", "/"), (language.Value, language.Path));
        Assert.InRange(language.Expires, DateTime.Now.AddDays(360), DateTime.Now.AddDays(370));
    }

    [Fact]
    public async Task Language_link_returns_to_the_page_it_was_on()
    {
        using var stranger = site.Stranger();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/Auth/SetLanguage?lang=ar");
        request.Headers.Referrer = new Uri(site.Address, "/Auth/Login?x=1");
        using var reply = await stranger.Http.SendAsync(request, TestContext.Current.CancellationToken);
        Assert.Equal("/Auth/Login?x=1", new Uri(site.Address, reply.Headers.Location).PathAndQuery);
    }

    [Fact]
    public async Task Pages_are_private_and_files_are_public()
    {
        var admin = await site.As("admin", "ar");
        using var page = await admin.Http.GetAsync("/Products/Create", TestContext.Current.CancellationToken);
        Assert.True(page.Headers.CacheControl is { Private: true, NoStore: false, NoCache: false }, page.Headers.CacheControl?.ToString());
        Assert.Equal("text/html; charset=utf-8", page.Content.Headers.ContentType.ToString());
        Assert.Equal("SAMEORIGIN", page.Headers.GetValues("X-Frame-Options").Single());

        using var stranger = site.Stranger();
        foreach (var (file, type) in new[] { ("/Content/vts/app.css", "text/css"), ("/Content/vts/tokens.css?v=34", "text/css"), ("/Scripts/vts/app.js", "javascript"), ("/Content/logo.svg", "image/svg+xml"), ("/favicon.ico", "image/x-icon") })
        {
            var reply = await stranger.Get(file);
            Assert.True(reply.Status == HttpStatusCode.OK && reply.ContentType.Contains(type), $"{file}: {reply.Status} {reply.ContentType}");
        }
    }

    [Fact]
    public async Task Settings_and_code_are_never_served()
    {
        var admin = await site.As("admin");
        foreach (var file in new[] { "/Web.config", "/web.config", "/appsettings.json", "/appsettings.Production.json", "/bin/Dukkan.Web.dll", "/Dukkan.Web.dll", "/Views/Auth/Login.cshtml", "/Views/Web.config", "/App_Data/keys", "/Global.asax", "/Content/../Web.config", "/Content/..%2f..%2fappsettings.json" })
            Assert.True((int)(await admin.Get(file)).Status >= 400, file);
    }

    [Fact]
    public async Task Log_says_where_a_request_came_from()
    {
        var user = AddUser(Db, "origin", AddRole(Db, "Origin", "customers.view"));
        using var visitor = site.Stranger("ar");
        await visitor.SignIn("origin");
        await visitor.Get("/Customers/Export?search=" + ArabicSearch);
        await visitor.Get("/Customers/Create?x=1");   // refused

        var rows = Db.Rows("SELECT Action, Label, IpAddress, Browser, Url FROM AuditLogs WHERE UserId = @user ORDER BY OccurredOn", new { user });
        Assert.All(rows, r => Assert.Contains((string)r["IpAddress"], new[] { "::1", "127.0.0.1" }));
        Assert.All(rows, r => Assert.StartsWith("Mozilla/5.0 (Windows NT 10.0", (string)r["Browser"]));
        Approved.Check("Actions", "origin", string.Join("\n", rows.Select(r => $"{r["Action"]} '{r["Label"]}' at {r["Url"]}")));
    }

    [Fact]
    public async Task Arabic_is_sent_as_letters()
    {
        var admin = await site.As("admin", "ar");
        foreach (var address in new[] { "/Home/Index", "/Pos", "/Products", "/Settings", "/Reports/Index", "/Invoices/Create", "/Activity" })
        {
            var text = (await admin.Get(address)).Text;
            Assert.Matches("[\u0621-\u064A]{3}", text);
            Assert.False(Regex.IsMatch(text, "&#(x0?6[0-9A-F]{2}|1[5-7][0-9]{2});", RegexOptions.IgnoreCase), address + " sends Arabic as codes");
        }
    }
}
