using System.Net;
using Dukkan.Tests.Infrastructure;
using static Dukkan.Tests.Infrastructure.TestData;

namespace Dukkan.Tests.Actions;

/// <summary>Cashier shifts: who can sell, what should be in the drawer, and who may close, correct or look.</summary>
[Collection(nameof(ActionsSite))]
public sealed class ShiftTests(ActionsSite site)
{
    private TestDatabase Db => site.Db;

    // ---------- helpers ----------

    /// <summary>A new user without a shift, signed in.</summary>
    private async Task<(Visitor Visitor, Guid Id)> Person(string name, Guid? role = null)
    {
        var id = AddUser(Db, name, role ?? CashierRole);
        return (await site.As(name), id);
    }

    private static Dictionary<string, string> Form(params (string field, string value)[] fields) => fields.ToDictionary(f => f.field, f => f.value);

    private static Dictionary<string, string> Sale(Guid product, int quantity = 1, string method = "Cash", string paid = "") => Form(
        ("InvoiceDiscountPct", "0"), ("AmountPaid", paid), ("PaymentMethod", method),
        ("Items[0].ProductId", product.ToString()), ("Items[0].Quantity", quantity.ToString()), ("Items[0].DiscountPct", "0"));

    private static async Task<Guid> Sell(Visitor visitor, Guid product, int quantity = 1, string method = "Cash")
    {
        var reply = await visitor.Post("/Pos/Checkout", Sale(product, quantity, method));
        Assert.True(reply.Success, reply.Text);
        return reply.Json.GetProperty("id").GetGuid();
    }

    /// <summary>Posts a form of the shift pages and returns the message that the next page shows.</summary>
    private static async Task<string> Send(Visitor visitor, string address, params (string, string)[] fields)
    {
        var reply = await visitor.Post(address, Form(fields));
        Assert.Equal(HttpStatusCode.Redirect, reply.Status);
        for (int hops = 0; reply.Location != null && hops < 3; hops++) reply = await visitor.Get(reply.Location);
        return reply.Page.QuerySelector(".flash-stack .alert-body")?.TextContent.Trim();
    }

    private async Task<Guid> Open(Visitor visitor, Guid user, string cash = "0")
    {
        Assert.Equal("Shift opened.", await Send(visitor, "/Shifts/Open", ("openingCash", cash)));
        return OpenShift(user).Value;
    }

    private Guid? OpenShift(Guid user) => Db.Value<Guid?>("SELECT Id FROM Shifts WHERE UserId = @user AND ClosedOn IS NULL", new { user });
    private Dictionary<string, object> Shift(Guid id) => Db.Row("SELECT * FROM Shifts WHERE Id = @id", new { id });
    private decimal Refunds(Guid invoice) => Db.Value<decimal>("SELECT ISNULL(SUM(Amount), 0) FROM CashMovements WHERE Type = 'Refund' AND InvoiceId = @invoice", new { invoice });

    // ---------- opening ----------

    [Fact]
    public async Task Nobody_sells_before_opening_their_shift()
    {
        var product = AddProduct(Db, "No shift", 10m, stock: 5);
        var (cashier, id) = await Person("noshift");

        Assert.NotNull((await cashier.Get("/Pos")).Page.QuerySelector("form[action='/Shifts/Open']"));
        Assert.Null((await cashier.Get("/Pos")).Page.QuerySelector("#posGrid"));
        Assert.NotNull((await cashier.Get("/Invoices/Create")).Page.QuerySelector("form[action='/Shifts/Open']"));
        var refused = await cashier.Post("/Pos/Checkout", Sale(product));
        Assert.Equal((false, "Open your shift before selling."), (refused.Success, refused.Message));
        var form = Sale(product);
        form["CustomerId"] = Ahmed.ToString();
        Assert.Contains("Open your shift before selling.", (await cashier.Post("/Invoices/Create", form)).Errors);
        Assert.Equal(5, Db.Value<int>("SELECT StockQuantity FROM Products WHERE Id = @product", new { product }));

        // opening from the cashier screen goes back to it
        var opened = await cashier.Post("/Shifts/Open", Form(("openingCash", "150.50"), ("from", "pos")));
        Assert.Equal("/Pos", opened.Location);
        Assert.NotNull((await cashier.Get("/Pos")).Page.QuerySelector("#posGrid"));
        var shift = OpenShift(id).Value;
        Assert.Equal(150.50m, Shift(shift)["OpeningCash"]);
        Assert.StartsWith($"SH-{Readable.EgyptNow:yyyyMMdd}-", (string)Shift(shift)["ShiftNumber"]);

        var sold = Db.Row("SELECT ShiftId, PaymentMethod FROM Invoices WHERE Id = @id", new { id = await Sell(cashier, product) });
        Assert.Equal(new object[] { shift, "Cash" }, sold.Values);
    }

    [Fact]
    public async Task Selling_without_a_shift_can_be_allowed()
    {
        var product = AddProduct(Db, "Free selling", 10m);
        var (cashier, _) = await Person("freeseller");
        Db.Execute("DELETE FROM AppSettings WHERE [Key] = 'RequireShift'");
        Db.Insert("AppSettings", new { Id = Guid.NewGuid(), Key = "RequireShift", Value = "False", CreatedOn = DateTime.UtcNow, CreatedBy = Admin, IsDeleted = false });
        try
        {
            Assert.NotNull((await cashier.Get("/Pos")).Page.QuerySelector("#posGrid"));
            Assert.Null(Db.Value<Guid?>("SELECT ShiftId FROM Invoices WHERE Id = @id", new { id = await Sell(cashier, product) }));
        }
        finally { Db.Execute("DELETE FROM AppSettings WHERE [Key] = 'RequireShift'"); }
    }

    [Fact]
    public async Task Everyone_has_one_open_shift_even_after_a_double_click()
    {
        var (cashier, id) = await Person("doubleclick");
        await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => cashier.Post("/Shifts/Open", Form(("openingCash", "10")))));
        Assert.Equal(1, Db.Value<int>("SELECT COUNT(*) FROM Shifts WHERE UserId = @id", new { id }));
        Assert.Equal("Your shift is already open.", await Send(cashier, "/Shifts/Open", ("openingCash", "10")));
    }

    [Fact]
    public async Task Shifts_opened_at_once_get_their_own_numbers()
    {
        var people = new List<(Visitor Visitor, Guid Id)>();
        foreach (var n in Enumerable.Range(1, 5)) people.Add(await Person("morning" + n));
        await Task.WhenAll(people.Select(p => p.Visitor.Post("/Shifts/Open", Form(("openingCash", "10")))));
        Assert.Equal(5, people.Select(p => OpenShift(p.Id)).Where(s => s.HasValue).Select(s => Shift(s.Value)["ShiftNumber"]).Distinct().Count());
    }

    [Theory]
    [InlineData("/Shifts/Open", "openingCash", "")]
    [InlineData("/Shifts/Open", "openingCash", "-1")]
    [InlineData("/Shifts/Open", "openingCash", "abc")]
    [InlineData("/Shifts/Open", "openingCash", "6221111111111")]   // a barcode scanned into the box
    public async Task Wrong_opening_cash_is_refused(string address, string field, string value)
    {
        var (cashier, id) = await Person("wrong" + Guid.NewGuid().ToString("N")[..8]);
        Assert.Equal("Enter the cash in the drawer (0 if it is empty).", await Send(cashier, address, (field, value)));
        Assert.Null(OpenShift(id));
    }

    // ---------- the drawer ----------

    [Fact]
    public async Task Drawer_is_opening_cash_and_cash_sales_and_movements_less_refunds()
    {
        var product = AddProduct(Db, "Drawer", 57.25m);
        var role = AddRole(Db, "Sells and cancels", "pos.use", "invoices.view", "invoices.cancel");
        var (cashier, user) = await Person("drawer", role);
        var shift = await Open(cashier, user, "200");

        Assert.True((await cashier.Post("/Pos/Checkout", Sale(product, 1, "Cash", "100"))).Success);   // 42.75 goes back as change: 57.25 stays
        var cancelled = await Sell(cashier, product, 2);                 // + 114.50
        await Sell(cashier, product, 3, "Card");                         // not in the drawer
        Assert.Equal("Cash in recorded.", await Send(cashier, "/Shifts/Move", ("type", "In"), ("amount", "50"), ("reason", "More change")));
        Assert.Equal("Cash out recorded.", await Send(cashier, "/Shifts/Move", ("type", "Out"), ("amount", "20.75"), ("reason", "Paid the supplier")));
        Assert.True((await cashier.Post($"/Invoices/Cancel/{cancelled}")).Success);   // - 114.50 from this drawer

        // the cashier counts without being told what should be there
        var mine = (await cashier.Get("/Shifts/Mine")).Page.QuerySelector("main").TextContent;
        Assert.DoesNotContain("286.50", mine);
        Assert.DoesNotContain("171.75", mine);
        Assert.Equal("/Shifts/Mine", (await cashier.Get($"/Shifts/Details/{shift}")).Location);
        Assert.Equal("/Shifts/Mine", (await cashier.Get($"/Shifts/Print/{shift}")).Location);

        Assert.Equal("Shift closed.", await Send(cashier, $"/Shifts/Close/{shift}", ("counted", "280"), ("note", "Short by a little")));
        var row = Shift(shift);
        Assert.Equal((286.50m, 280m, "Short by a little", user), (row["ExpectedCash"], row["CountedCash"], row["ClosingNote"], row["ClosedBy"]));   // 200 + 57.25 + 114.50 + 50 - 20.75 - 114.50

        // and sees the result afterwards
        var details = (await cashier.Get($"/Shifts/Details/{shift}")).Page.QuerySelector("main").TextContent;
        Assert.Contains("Shortage", details);
        Assert.Contains("6.50", details);
        Assert.Contains("171.75", details);   // the card sales
        Assert.Equal("This shift is already closed.", await Send(cashier, $"/Shifts/Close/{shift}", ("counted", "286.50")));
        Assert.Equal(280m, Shift(shift)["CountedCash"]);
    }

    [Theory]
    [InlineData("In", "", "why", "Enter an amount above zero.")]
    [InlineData("Out", "0", "why", "Enter an amount above zero.")]
    [InlineData("Out", "0.004", "why", "Enter an amount above zero.")]
    [InlineData("Out", "-5", "why", "Enter an amount above zero.")]
    [InlineData("Out", "5", "  ", "Write the reason (up to 200 letters).")]
    [InlineData("Refund", "5", "why", "Choose cash in or cash out.")]
    public async Task Wrong_movement_is_refused(string type, string amount, string reason, string message)
    {
        int before = Db.Value<int>("SELECT COUNT(*) FROM CashMovements");
        Assert.Equal(message, await Send(await site.As("cashier"), "/Shifts/Move", ("type", type), ("amount", amount), ("reason", reason)));
        Assert.Equal(before, Db.Value<int>("SELECT COUNT(*) FROM CashMovements"));
    }

    [Fact]
    public async Task Card_always_pays_the_exact_total_and_an_unknown_method_is_refused()
    {
        var product = AddProduct(Db, "By card", 80m);
        var cashier = await site.As("cashier");
        var reply = await cashier.Post("/Pos/Checkout", Sale(product, 1, "Card", "500"));
        Assert.Equal(80m, reply.Json.GetProperty("paid").GetDecimal());
        Assert.Equal(new object[] { "Card", 80m }, Db.Row("SELECT PaymentMethod, AmountPaid FROM Invoices WHERE Id = @id", new { id = reply.Json.GetProperty("id").GetGuid() }).Values);

        var wrong = await cashier.Post("/Pos/Checkout", Sale(product, 1, "Wallet"));
        Assert.Equal((false, "Choose how the customer paid: cash or card."), (wrong.Success, wrong.Message));
    }

    [Fact]
    public async Task Shift_goes_on_after_midnight_and_is_flagged_when_left_open()
    {
        var product = AddProduct(Db, "Late", 10m);
        var (cashier, user) = await Person("latecashier");
        var shift = await Open(cashier, user, "100");
        Db.Execute("UPDATE Shifts SET CreatedOn = DATEADD(hour, -10, CreatedOn) WHERE Id = @shift", new { shift });
        Assert.Null((await cashier.Get("/Pos")).Page.QuerySelector(".pos-shift.is-late"));
        Db.Execute("UPDATE Shifts SET CreatedOn = DATEADD(hour, -10, CreatedOn) WHERE Id = @shift", new { shift });
        Assert.NotNull((await cashier.Get("/Pos")).Page.QuerySelector(".pos-shift.is-late"));

        await Sell(cashier, product);   // still possible: customers don't wait
        await Send(cashier, $"/Shifts/Close/{shift}", ("counted", "110"));
        Assert.Equal(110m, Shift(shift)["ExpectedCash"]);
    }

    [Fact]
    public async Task No_sale_is_missed_when_the_shift_closes_while_selling()
    {
        var product = AddProduct(Db, "Racing", 10m, stock: 1000);
        var (cashier, user) = await Person("racing");
        for (int round = 0; round < 4; round++)
        {
            var shift = await Open(cashier, user, "100");
            var sales = Enumerable.Range(0, 6).Select(_ => cashier.Post("/Pos/Checkout", Sale(product))).ToList();
            var closing = cashier.Post($"/Shifts/Close/{shift}", Form(("counted", "100")));
            await Task.WhenAll(sales.Append(closing));

            var sold = Db.Value<decimal>("SELECT ISNULL(SUM(TotalAmount), 0) FROM Invoices WHERE ShiftId = @shift", new { shift });
            Assert.NotNull(Shift(shift)["ClosedOn"]);
            Assert.Equal(100m + sold, Shift(shift)["ExpectedCash"]);
            Assert.Equal(sold / 10, sales.Count(s => s.Result.Success));
        }
    }

    // ---------- cancelled sales ----------

    [Fact]
    public async Task Manager_chooses_the_drawer_that_gives_the_money_back()
    {
        var product = AddProduct(Db, "Refunded", 30m);
        var (cashier, user) = await Person("refundseller");
        var shift = await Open(cashier, user);
        Guid first = await Sell(cashier, product), second = await Sell(cashier, product), third = await Sell(cashier, product), byCard = await Sell(cashier, product, 1, "Card");
        var manager = await site.As("manager");

        var info = (await manager.Get($"/Invoices/CancelInfo/{first}")).Json;
        var drawers = info.GetProperty("drawers").EnumerateArray().Select(d => (d.GetProperty("id").GetString(), d.GetProperty("name").GetString())).ToList();
        Assert.Equal("My drawer", drawers[0].Item2);
        Assert.Contains((shift.ToString(), "Drawer of Refundseller Test"), drawers);
        Assert.Equal(("none", "Not from a drawer"), drawers[^1]);
        var card = (await manager.Get($"/Invoices/CancelInfo/{byCard}")).Json;
        Assert.True(card.GetProperty("byCard").GetBoolean());
        Assert.Equal(System.Text.Json.JsonValueKind.Null, card.GetProperty("drawers").ValueKind);

        Assert.True((await manager.Post($"/Invoices/Cancel/{first}", Form(("drawer", shift.ToString())))).Success);
        Assert.True((await manager.Post($"/Invoices/Cancel/{second}", Form(("drawer", "")))).Success);
        Assert.True((await manager.Post($"/Invoices/Cancel/{byCard}", Form(("drawer", shift.ToString())))).Success);
        Assert.Equal((30m, 0m, 0m), (Refunds(first), Refunds(second), Refunds(byCard)));
        Assert.False((await manager.Post($"/Invoices/Cancel/{third}", Form(("drawer", "abc")))).Success);

        await Send(cashier, $"/Shifts/Close/{shift}", ("counted", "60"));
        Assert.Equal(60m, Shift(shift)["ExpectedCash"]);   // 3 x 30 - 30
        var closed = await manager.Post($"/Invoices/Cancel/{third}", Form(("drawer", shift.ToString())));
        Assert.Equal((false, "That shift is closed. Choose another drawer."), (closed.Success, closed.Message));
        Assert.Equal("Confirmed", Db.Value<string>("SELECT Status FROM Invoices WHERE Id = @third", new { third }));
    }

    [Fact]
    public async Task Others_give_money_back_only_from_their_own_drawer()
    {
        var product = AddProduct(Db, "Own drawer", 30m);
        var (canceller, user) = await Person("canceller", AddRole(Db, "Only cancels", "invoices.view", "invoices.cancel"));
        Guid cash = await Sell(await site.As("cashier"), product), card = await Sell(await site.As("cashier"), product, 1, "Card");

        const string message = "Open your shift first: the money is given back from your drawer.";
        Assert.Equal(message, (await canceller.Get($"/Invoices/CancelInfo/{cash}")).Message);
        Assert.Equal(message, (await canceller.Post($"/Invoices/Cancel/{cash}")).Message);
        Assert.True((await canceller.Post($"/Invoices/Cancel/{card}")).Success);   // the card machine gives it back

        var shift = await Open(canceller, user, "100");
        Assert.True((await canceller.Get($"/Invoices/CancelInfo/{cash}")).Json.GetProperty("fromMine").GetBoolean());
        var other = OpenShift(Cashier).Value;
        Assert.True((await canceller.Post($"/Invoices/Cancel/{cash}", Form(("drawer", other.ToString())))).Success);   // the choice isn't theirs
        Assert.Equal(shift, Db.Value<Guid>("SELECT ShiftId FROM CashMovements WHERE InvoiceId = @cash", new { cash }));
    }

    [Fact]
    public async Task Money_is_given_back_once_when_two_people_cancel_at_once()
    {
        var product = AddProduct(Db, "Cancelled twice", 30m, stock: 50);
        var manager = await site.As("manager");
        var admin = await site.As("admin");
        for (int round = 0; round < 4; round++)
        {
            var id = await Sell(manager, product, 2);
            var drawer = Form(("drawer", OpenShift(Manager).Value.ToString()));
            var replies = await Task.WhenAll(manager.Post($"/Invoices/Cancel/{id}", drawer), admin.Post($"/Invoices/Cancel/{id}", drawer));
            Assert.Equal(1, replies.Count(r => r.Success));
            Assert.Equal(60m, Refunds(id));
            Assert.Equal(50, Db.Value<int>("SELECT StockQuantity FROM Products WHERE Id = @product", new { product }));
        }
    }

    // ---------- managers ----------

    [Fact]
    public async Task Only_managers_see_close_and_correct_the_shifts_of_others()
    {
        var (cashier, user) = await Person("forgetful");
        var shift = await Open(cashier, user, "100");
        var other = await site.As("cashier");
        foreach (var address in new[] { "/Shifts", "/Shifts/Export", "/Shifts/ExportPdf", $"/Shifts/Details/{shift}", $"/Shifts/Print/{shift}" })
            Assert.Equal(HttpStatusCode.Forbidden, (await other.Get(address)).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await other.Post($"/Shifts/Close/{shift}", Form(("counted", "100"), ("note", "x")))).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await cashier.Post($"/Shifts/Correct/{shift}", Form(("openingCash", "1"), ("counted", "1"), ("note", "x")))).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await other.Get($"/Shifts/Details/{Guid.NewGuid()}")).Status);

        var manager = await site.As("manager");
        Assert.Equal("Only a closed shift can be corrected.", await Send(manager, $"/Shifts/Correct/{shift}", ("openingCash", "1"), ("counted", "1"), ("note", "x")));
        Assert.Equal("Write why you are closing this shift.", await Send(manager, $"/Shifts/Close/{shift}", ("counted", "90")));
        Assert.Equal("Shift closed.", await Send(manager, $"/Shifts/Close/{shift}", ("counted", "90"), ("note", "Went home")));
        Assert.Equal((100m, 90m, Manager), (Shift(shift)["ExpectedCash"], Shift(shift)["CountedCash"], Shift(shift)["ClosedBy"]));
        await Open(cashier, user, "90");   // the next day goes on as usual

        Assert.Equal("Write the reason for the correction.", await Send(manager, $"/Shifts/Correct/{shift}", ("openingCash", "90"), ("counted", "90")));
        Assert.Equal("Nothing was changed.", await Send(manager, $"/Shifts/Correct/{shift}", ("openingCash", "100"), ("counted", "90"), ("note", "x")));
        Assert.Equal("Shift corrected.", await Send(manager, $"/Shifts/Correct/{shift}", ("openingCash", "95"), ("counted", "95"), ("note", "Typed 100 for 95")));
        Assert.Equal((95m, 95m, 95m, "Typed 100 for 95"), (Shift(shift)["OpeningCash"], Shift(shift)["ExpectedCash"], Shift(shift)["CountedCash"], Shift(shift)["CorrectionNote"]));
    }

    [Fact]
    public async Task Everything_about_a_shift_is_recorded()
    {
        var product = AddProduct(Db, "Recorded", 25m);
        var (admin, user) = await Person("recorded", AddRole(Db, "Sees everything", "pos.use", "invoices.cancel", "shifts.manage", "activity.view"));   // not an administrator: other tests need the only one
        site.MarkAudit();
        var shift = await Open(admin, user, "100");
        await Send(admin, "/Shifts/Move", ("type", "Out"), ("amount", "15"), ("reason", "Tea"));
        var sale = await Sell(admin, product);
        await admin.Post($"/Invoices/Cancel/{sale}", Form(("drawer", shift.ToString())));
        await Send(admin, $"/Shifts/Close/{shift}", ("counted", "80"), ("note", "Five less"));
        await Send(admin, $"/Shifts/Correct/{shift}", ("openingCash", "100"), ("counted", "85"), ("note", "Counted again"));
        Approved.Check("Actions", "audit-shift", site.AuditSinceMark(user));

        // the closing time is stored in UTC and shown in Egypt time
        var closed = TimeZoneInfo.ConvertTimeFromUtc(Db.Value<DateTime>("SELECT ClosedOn FROM Shifts WHERE Id = @shift", new { shift }), TimeZoneInfo.FindSystemTimeZoneById("Egypt Standard Time"));
        foreach (var language in new[] { "en", "ar" })
        {
            admin.Language = language;
            var history = (await admin.Get($"/Activity/Record/{shift}?type=Shift")).Page.QuerySelector("main").TextContent;
            Assert.Contains(language == "ar" ? "النقدية المعدودة" : "Counted cash", history);
            Assert.Contains(language == "ar" ? "حركة نقدية" : "Cash movement", history);
            Assert.DoesNotContain("CountedCash", history);
            Assert.Matches((language == "ar" ? "أُغلقت في" : "Closed at") + @"\W*" + closed.ToString("yyyy-MM-dd HH:mm"), history);
        }
    }
}
