using System.Net;
using System.Text;
using Dukkan.Tests.Infrastructure;
using static Dukkan.Tests.Infrastructure.TestData;

namespace Dukkan.Tests.Actions;

/// <summary>Who may open and do what: every address of the app against every permission.</summary>
[Collection(nameof(ActionsSite))]
public sealed class AccessTests(ActionsSite site)
{
    private static readonly Guid Nobody = Id('0', 7);   // unknown ids, so nothing is really changed

    private static readonly string[] AllPermissions = ManagerPermissions.Concat(new[] { "users.manage", "roles.manage", "settings.manage", "activity.view", "recyclebin.restore" }).ToArray();

    private static readonly string[] Gets =
    {
        "/", "/Home/Index", "/Home/GetSalesChart", "/Home/GetTopProducts", "/Home/GetRevenueByCategory", "/Pos", "/Pos/Catalog",
        "/Shifts", "/Shifts/Mine", "/Shifts/Export", "/Shifts/ExportPdf", $"/Shifts/Details/{ShortShift}", $"/Shifts/Print/{ShortShift}", $"/Invoices/CancelInfo/{Id('f', 1)}",
        "/Invoices", "/Invoices/Export", "/Invoices/ExportPdf", $"/Invoices/ExportDetails/{Id('f', 1)}", "/Invoices/Create", $"/Invoices/Details/{Id('f', 1)}", $"/Invoices/Print/{Id('f', 1)}", "/Invoices/GetProducts",
        "/Products", "/Products/Export", "/Products/ExportPdf", "/Products/Labels", "/Products/LabelProducts", "/Products/Create", $"/Products/Edit/{Low}",
        "/Categories", "/Categories/Create", $"/Categories/Edit/{Food}",
        "/Customers", "/Customers/Export", "/Customers/ExportPdf", "/Customers/Create", $"/Customers/Edit/{Ahmed}", "/Customers/Search?term=a",
        "/Reports", "/Reports/ByDate", "/Reports/ByPeriod", "/Reports/ExportPeriod", "/Reports/ExportPeriodPdf", "/Reports/Profit", "/Reports/ExportProfit", "/Reports/ExportProfitPdf",
        "/Reports/ByCustomer", "/Reports/ByProduct", "/Reports/ByCategory", "/Reports/Inventory", "/Reports/ExportInventory", "/Reports/ExportInventoryPdf",
        "/Reports/Export?type=date", "/Reports/Export?type=customer", "/Reports/Export?type=product", "/Reports/Export?type=category",
        "/Reports/ExportPdf?type=date", "/Reports/ExportPdf?type=customer", "/Reports/ExportPdf?type=product", "/Reports/ExportPdf?type=category",
        "/Users", "/Users/Create", $"/Users/Edit/{Cashier}", "/Users/MyPassword",
        "/Roles", "/Roles/Create", $"/Roles/Edit/{CashierRole}", "/RecycleBin", "/Settings",
        "/Activity", $"/Activity/ByUser/{Cashier}", $"/Activity/Record/{Low}?type=Product", "/Activity/Insights", "/Activity/ExportInsights", "/Activity/ExportInsightsPdf", "/Activity/Export", "/Activity/ExportPdf"
    };

    private static readonly string[] Posts =
    {
        "/Pos/Checkout", "/Invoices/Create", $"/Invoices/Cancel/{Nobody}", "/Shifts/Open", "/Shifts/Move", $"/Shifts/Close/{Nobody}", $"/Shifts/Correct/{Nobody}", "/Products/Create", $"/Products/Edit/{Nobody}", $"/Products/Delete/{Nobody}", "/Products/LabelsPrinted",
        "/Categories/Create", $"/Categories/Edit/{Nobody}", $"/Categories/Delete/{Nobody}", "/Customers/Create", $"/Customers/Edit/{Nobody}", $"/Customers/Delete/{Nobody}",
        "/Users/Create", $"/Users/ToggleActive/{Nobody}", "/Roles/Create", $"/Roles/Edit/{Nobody}", $"/Roles/Delete/{Nobody}", $"/RecycleBin/Restore/{Nobody}", "/Settings"
    };

    [Fact]
    public async Task Each_permission_opens_exactly_what_it_should()
    {
        var role = AddRole(site.Db, "One at a time", AllPermissions[0]);
        AddUser(site.Db, "matrix", role);
        var visitor = await site.As("matrix");

        var own = site.Db.Value<Guid>("SELECT Id FROM Users WHERE Username = 'matrix'").ToString();
        var answers = Gets.Select(g => "GET  " + g).Concat(Posts.Select(p => "POST " + p)).ToDictionary(a => a, _ => new List<(string Permission, string Answer)>());
        foreach (var permission in AllPermissions)
        {
            site.Db.Execute("UPDATE RolePermissions SET Permission = @permission WHERE RoleId = @role", new { permission, role });
            foreach (var address in Gets) Note("GET  " + address, permission, await visitor.Get(address));
            foreach (var address in Posts) Note("POST " + address, permission, await visitor.Post(address));
        }

        void Note(string address, string permission, Reply reply)
        {
            Assert.True((int)reply.Status < 500, $"{address} failed for {permission}: {reply.Status}");
            if (reply.Status == HttpStatusCode.Forbidden) return;
            var answer = reply.Status == HttpStatusCode.OK ? "" : $" ({(int)reply.Status} {reply.Location?.Split('?')[0].Replace(own, "{own id}")}".TrimEnd() + ")";
            answers[address].Add((permission, answer));
        }

        var text = new StringBuilder();
        foreach (var (address, opened) in answers)
        {
            bool same = opened.Count == AllPermissions.Length && opened.Select(o => o.Answer).Distinct().Count() == 1;
            text.AppendLine(address).AppendLine("    " + (same ? "everyone" + opened[0].Answer : opened.Count == 0 ? "nobody" : string.Join(", ", opened.Select(o => o.Permission + o.Answer))));
        }
        Approved.Check("Actions", "permissions", text.ToString());
    }

    [Fact]
    public async Task Nothing_opens_without_signing_in()
    {
        using var stranger = site.Stranger();
        foreach (var address in Gets)
        {
            var reply = await stranger.Get(address);
            Assert.True(reply.Status == HttpStatusCode.Redirect && reply.Location.StartsWith("/Auth/Login"), $"{address}: {reply.Status} {reply.Location}");
        }
        foreach (var address in Posts)
        {
            var reply = await stranger.PostWithoutToken(address);
            Assert.True(reply.Status == HttpStatusCode.Redirect && reply.Location.StartsWith("/Auth/Login"), $"{address}: {reply.Status} {reply.Location}");
        }
    }

    [Fact]
    public async Task Forms_without_the_security_token_are_rejected()
    {
        int before = site.Db.Value<int>("SELECT COUNT(*) FROM Categories");
        var admin = await site.As("admin");
        foreach (var address in Posts)
        {
            var reply = await admin.PostWithoutToken(address, new { NameEn = "No token", NameAr = "بدون" });
            Assert.True((int)reply.Status >= 400, $"{address}: {reply.Status}");
        }
        Assert.Equal(before, site.Db.Value<int>("SELECT COUNT(*) FROM Categories"));
    }

    [Theory, InlineData("en"), InlineData("ar")]
    public async Task Refused_script_request_gets_a_message(string language)
    {
        var reply = await (await site.As("cashier", language)).GetAjax("/Users");
        Assert.Equal(HttpStatusCode.Forbidden, reply.Status);
        Assert.Equal((false, language == "ar" ? "ليس لديك صلاحية لتنفيذ هذا الإجراء." : "You don't have permission to do this."), (reply.Success, reply.Message));
    }
}
