using System.Net;
using Dukkan.Tests.Infrastructure;
using static Dukkan.Tests.Infrastructure.TestData;

namespace Dukkan.Tests.Actions;

/// <summary>Users, roles and settings.</summary>
[Collection(nameof(ActionsSite))]
public sealed class AdminTests(ActionsSite site)
{
    private TestDatabase Db => site.Db;

    private static object User(string name, Guid? role, string password = Password) =>
        new { Username = name, FullName = "Some One", Email = "", Password = password, RoleId = role?.ToString() ?? "" };

    private static Dictionary<string, string> Role(string name, params string[] permissions)
    {
        // the form sends one "Selected" field per ticked box; numbered fields mean the same
        var form = new Dictionary<string, string> { ["NameEn"] = name, ["NameAr"] = "دور " + name, ["Description"] = "" };
        for (int i = 0; i < permissions.Length; i++) form[$"Selected[{i}]"] = permissions[i];
        return form;
    }

    private string[] PermissionsOf(Guid role) =>
        Db.Rows("SELECT Permission FROM RolePermissions WHERE RoleId = @role AND IsDeleted = 0", new { role }).Select(r => (string)r["Permission"]).Order(StringComparer.Ordinal).ToArray();

    // ---------- users ----------

    [Fact]
    public async Task New_user_can_sign_in_and_be_stopped()
    {
        var admin = await site.As("admin");
        Assert.Equal("/Users", (await admin.Post("/Users/Create", User("fresh", CashierRole))).Location);
        var id = Db.Value<Guid>("SELECT Id FROM Users WHERE Username = 'fresh'");
        Assert.StartsWith("PBKDF2$", Db.Value<string>("SELECT PasswordEncrypted FROM Users WHERE Username = 'fresh'"));

        using var visitor = site.Stranger();
        Assert.Equal("/Pos", (await visitor.SignIn("fresh")).Location);

        var stopped = await admin.Post($"/Users/ToggleActive/{id}");
        Assert.Equal((true, false, false), (stopped.Success, stopped.Json.GetProperty("isActive").GetBoolean(), stopped.Json.GetProperty("signOut").GetBoolean()));
        Assert.StartsWith("/Auth/Login", (await visitor.Get("/Pos")).Location);   // signed out at once
        Assert.Equal(HttpStatusCode.OK, (await visitor.SignIn("fresh")).Status);
        Assert.True((await admin.Post($"/Users/ToggleActive/{id}")).Json.GetProperty("isActive").GetBoolean());
        Assert.Equal(HttpStatusCode.Redirect, (await visitor.SignIn("fresh")).Status);
    }

    [Theory, InlineData("en"), InlineData("ar")]
    public async Task Wrong_user_is_refused(string language)
    {
        var admin = await site.As("admin", language);
        async Task<string> Errors(string path, object form) => string.Join(" + ", (await admin.Post(path, form)).Errors);
        Approved.Check("Actions", "user-errors." + language, string.Join("\n",
            "empty: " + await Errors("/Users/Create", new { }),
            "same name in other case: " + await Errors("/Users/Create", User("MANAGER", CashierRole)),
            "no role: " + await Errors("/Users/Create", User("norole", null)),
            "unknown role: " + await Errors("/Users/Create", User("norole", Guid.NewGuid())),
            "bad email: " + await Errors("/Users/Create", new { Username = "x", FullName = "x", Email = "nope", Password, RoleId = CashierRole }),
            "own role: " + await Errors($"/Users/Edit/{Admin}", User("admin", CashierRole)),
            "stopping the last administrator: " + (await admin.Post($"/Users/ToggleActive/{Admin}")).Message));
    }

    [Fact]
    public async Task Renaming_yourself_keeps_you_signed_in()
    {
        var role = AddRole(Db, "Renames", "users.manage", "pos.use");
        var id = AddUser(Db, "before", role);
        using var visitor = site.Stranger();
        await visitor.SignIn("before");
        Assert.Equal("/Users", (await visitor.Post($"/Users/Edit/{id}", User("after", role))).Location);
        visitor.ForgetToken();
        var page = await visitor.Get("/Users");
        Assert.Equal(HttpStatusCode.OK, page.Status);
        Assert.Contains("after", page.Page.QuerySelector(".um-name").TextContent);
    }

    [Fact]
    public async Task Nobody_can_give_or_manage_more_than_they_have()
    {
        var helper = AddRole(Db, "Helper", "users.manage", "roles.manage", "recyclebin.restore", "pos.use", "invoices.create", "invoices.view");
        AddUser(Db, "helper", helper);
        using var visitor = site.Stranger();
        await visitor.SignIn("helper");

        Assert.Equal(new[] { "You can't give a role with more permissions than yours." }, (await visitor.Post("/Users/Create", User("boss", AdminRole))).Errors);
        Assert.Equal(new[] { "You can't give a role with more permissions than yours." }, (await visitor.Post("/Users/Create", User("boss", ManagerRole))).Errors);
        Assert.Equal(HttpStatusCode.Forbidden, (await visitor.Get($"/Users/Edit/{Manager}")).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await visitor.Post($"/Users/Edit/{Admin}", User("hacked", CashierRole))).Status);
        Assert.Equal("You can't manage a user with more permissions than yours.", (await visitor.Post($"/Users/ToggleActive/{Manager}")).Message);
        Assert.Equal("/Users", (await visitor.Post("/Users/Create", User("colleague", CashierRole))).Location);

        // permissions they don't have are left out of a role they make, and kept in one they change
        await visitor.Post("/Roles/Create", Role("By helper", "pos.use", "settings.manage"));
        Assert.Equal(new[] { "pos.use" }, PermissionsOf(Db.Value<Guid>("SELECT Id FROM Roles WHERE NameEn = 'By helper'")));
        var mixed = AddRole(Db, "Mixed", "pos.use", "settings.manage");
        await visitor.Post($"/Roles/Edit/{mixed}", Role("Mixed", "invoices.view"));
        Assert.Equal(new[] { "invoices.view", "settings.manage" }, PermissionsOf(mixed));
        Assert.Equal(HttpStatusCode.NotFound, (await visitor.Get($"/Roles/Edit/{helper}")).Status);   // not their own role
        Assert.Equal("This role has permissions you don't have.", (await visitor.Post($"/RecycleBin/Restore/{DeletedRole}", new { type = "Role" })).Message);
    }

    // ---------- roles ----------

    [Fact]
    public async Task Role_gives_what_it_needs_and_takes_effect_at_once()
    {
        var admin = await site.As("admin");
        Assert.Equal("/Roles", (await admin.Post("/Roles/Create", Role("Stock clerk", "products.manage", "made.up"))).Location);
        var id = Db.Value<Guid>("SELECT Id FROM Roles WHERE NameEn = 'Stock clerk'");
        Assert.Equal(new[] { "products.manage", "products.view" }, PermissionsOf(id));   // managing needs viewing; unknown ones are ignored

        AddUser(Db, "clerk", id);
        using var clerk = site.Stranger();
        await clerk.SignIn("clerk");
        Assert.Equal(HttpStatusCode.OK, (await clerk.Get("/Products/Create")).Status);
        await admin.Post($"/Roles/Edit/{id}", Role("Stock clerk", "products.view"));
        Assert.Equal(HttpStatusCode.Forbidden, (await clerk.Get("/Products/Create")).Status);

        Assert.Equal("This role is assigned to 1 user(s). Give them another role first.", (await admin.Post($"/Roles/Delete/{id}")).Message);
        Db.Execute("UPDATE Users SET RoleId = @CashierRole WHERE Username = 'clerk'", new { CashierRole });
        Assert.True((await admin.Post($"/Roles/Delete/{id}")).Success);
        Assert.Equal("This role can't be deleted.", (await admin.Post($"/Roles/Delete/{AdminRole}")).Message);
    }

    [Theory, InlineData("en"), InlineData("ar")]
    public async Task Wrong_role_is_refused(string language)
    {
        var admin = await site.As("admin", language);
        async Task<string> Errors(object form) => string.Join(" + ", (await admin.Post("/Roles/Create", form)).Errors);
        var sameArabic = Role("Unique", "pos.use");
        sameArabic["NameAr"] = "كاشير";
        Approved.Check("Actions", "role-errors." + language, string.Join("\n",
            "empty: " + await Errors(new { }),
            "no Arabic name: " + await Errors(new { NameEn = "Only English" }),
            "no permissions: " + await Errors(Role("Nothing")),
            "same English name: " + await Errors(Role("cashier", "pos.use")),
            "same Arabic name: " + await Errors(sameArabic)));
    }

    // ---------- settings ----------

    [Theory, InlineData("en"), InlineData("ar")]
    public async Task Settings_are_checked_saved_and_used(string language)
    {
        var admin = await site.As("admin", language);
        object Form(string low = "10", string opens = "9", string closes = "23", string months = "24", string alerts = "true") =>
            new { LowStockThreshold = low, ShowLowStockAlerts = alerts, OpensAt = opens, ClosesAt = closes, ActivityMonths = months };
        async Task<string> Errors(object form) => string.Join(" + ", (await admin.Post("/Settings", form)).Errors);

        Approved.Check("Actions", "settings-errors." + language, string.Join("\n",
            "low stock -1: " + await Errors(Form(low: "-1")), "low stock empty: " + await Errors(Form(low: "")), "low stock 100001: " + await Errors(Form(low: "100001")),
            "opens at 24: " + await Errors(Form(opens: "24")), "closes empty: " + await Errors(Form(closes: "")),
            "2 months: " + await Errors(Form(months: "2")), "121 months: " + await Errors(Form(months: "121")), "months as text: " + await Errors(Form(months: "x"))));

        try
        {
            Assert.Equal("/Settings", (await admin.Post("/Settings", Form(low: "77", opens: "7", closes: "0", alerts: "false"))).Location);
            var saved = Db.Rows("SELECT [Key], Value FROM AppSettings WHERE IsDeleted = 0").ToDictionary(r => (string)r["Key"], r => (string)r["Value"]);
            Assert.Equal(("77", "False", "07:00", "00:00", "24"), (saved["LowStockThreshold"], saved["ShowLowStockAlerts"], saved["ShopOpensAt"], saved["ShopClosesAt"], saved["ActivityMonths"]));
            Assert.Equal(77, (await admin.Get("/Pos/Catalog")).Json.GetProperty("lowStock").GetInt32());
            Assert.Null((await admin.Get("/Home/Index")).Page.QuerySelector(".stock-alert"));
        }
        finally
        {
            await admin.Post("/Settings", Form());
        }
        Assert.NotNull((await admin.Get("/Home/Index")).Page.QuerySelector(".stock-alert"));
    }
}
