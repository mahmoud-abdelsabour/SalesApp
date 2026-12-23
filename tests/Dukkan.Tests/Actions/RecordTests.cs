using System.Net;
using Dukkan.Tests.Infrastructure;
using static Dukkan.Tests.Infrastructure.TestData;

namespace Dukkan.Tests.Actions;

/// <summary>Adding, changing, deleting and restoring products, categories and customers.</summary>
[Collection(nameof(ActionsSite))]
public sealed class RecordTests(ActionsSite site)
{
    private TestDatabase Db => site.Db;

    private static void Saved(Reply reply, string to)
    {
        Assert.True(reply.Status == HttpStatusCode.Redirect, string.Join(" + ", reply.Errors));
        Assert.Equal(to, reply.Location);
    }

    private static object Product(string name, string price = "12.50", Guid? category = null, string stock = "7", string cost = "8.25") =>
        new { NameEn = name, NameAr = "منتج", CategoryId = category ?? Drinks, Price = price, CostPrice = cost, StockQuantity = stock, Description = "a & b" };

    // ---------- products ----------

    [Theory, InlineData("en"), InlineData("ar")]
    public async Task Product_can_be_added_and_changed(string language)
    {
        var manager = await site.As("manager", language);
        Saved(await manager.Post("/Products/Create", Product("New product " + language)), "/Products");
        Assert.Contains(language == "ar" ? "تم" : "success", (await manager.Get("/Products")).Page.QuerySelector(".alert-success").TextContent, StringComparison.OrdinalIgnoreCase);
        Assert.Null((await manager.Get("/Products")).Page.QuerySelector(".alert-success"));   // the message shows once

        var row = Db.Row("SELECT * FROM Products WHERE NameEn = @name", new { name = "New product " + language });
        Assert.Equal((12.50m, 8.25m, 7, "a & b", Manager), ((decimal)row["Price"], (decimal)row["CostPrice"], (int)row["StockQuantity"], (string)row["Description"], (Guid)row["CreatedBy"]));
        Assert.Null(row["ModifiedOn"]);

        Saved(await manager.Post($"/Products/Edit/{row["Id"]}", Product("Changed product " + language, "99.95", Food)), "/Products");
        row = Db.Row("SELECT * FROM Products WHERE Id = @id", new { id = row["Id"] });
        Assert.Equal(("Changed product " + language, 99.95m, Food, Manager), ((string)row["NameEn"], (decimal)row["Price"], (Guid)row["CategoryId"], (Guid)row["ModifiedBy"]));
        Assert.InRange((DateTime)row["ModifiedOn"], DateTime.UtcNow.AddMinutes(-2), DateTime.UtcNow.AddMinutes(1));
    }

    [Theory, InlineData("en"), InlineData("ar")]
    public async Task Wrong_product_is_refused(string language)
    {
        var manager = await site.As("manager", language);
        AddProduct(Db, "Taken name " + language, 5m, category: Food);
        async Task<string> Errors(object form)
        {
            var reply = await manager.Post("/Products/Create", form);
            Assert.Equal(HttpStatusCode.OK, reply.Status);
            return string.Join(" + ", reply.Errors);
        }

        Approved.Check("Actions", "product-errors." + language, string.Join("\n",
            "empty: " + await Errors(new { }),
            "price 0: " + await Errors(Product("P", "0")),
            "price text: " + await Errors(Product("P", "abc")),
            "negative cost: " + await Errors(Product("P", cost: "-1")),
            "negative stock: " + await Errors(Product("P", stock: "-1")),
            "stock 1.5: " + await Errors(Product("P", stock: "1.5")),
            "unknown category: " + await Errors(Product("P", category: Guid.NewGuid())),
            "long name: " + await Errors(Product(new string('x', 201))),
            "same name in other case: " + await Errors(Product("TAKEN NAME " + language.ToUpperInvariant(), category: Food))));

        Saved(await manager.Post("/Products/Create", Product("Taken name " + language)), "/Products");   // another category may use it
    }

    // ---------- categories and customers ----------

    [Fact]
    public async Task Category_can_be_added_changed_and_deleted_when_empty()
    {
        var manager = await site.As("manager");
        Saved(await manager.Post("/Categories/Create", new { NameEn = "Garden", NameAr = "حديقة", Description = "" }), "/Categories");
        var id = Db.Value<Guid>("SELECT Id FROM Categories WHERE NameEn = 'Garden'");
        Assert.Equal(new[] { "A category with this English name already exists." }, (await manager.Post("/Categories/Create", new { NameEn = "GARDEN", NameAr = "حديقة" })).Errors);

        Saved(await manager.Post($"/Categories/Edit/{id}", new { NameEn = "Garden tools", NameAr = "أدوات", Description = "New" }), "/Categories");
        var product = AddProduct(Db, "Spade", 50m, category: id);
        var refused = await manager.Post($"/Categories/Delete/{id}");
        Assert.Equal((false, "Cannot delete a category that has active products."), (refused.Success, refused.Message));

        Assert.True((await manager.Post($"/Products/Delete/{product}")).Success);
        Assert.True((await manager.Post($"/Categories/Delete/{id}")).Success);
        var row = Db.Row("SELECT * FROM Categories WHERE Id = @id", new { id });
        Assert.Equal((true, Manager), ((bool)row["IsDeleted"], (Guid)row["DeletedBy"]));   // kept, only marked
        Assert.Equal(HttpStatusCode.NotFound, (await manager.Get($"/Categories/Edit/{id}")).Status);
    }

    [Theory, InlineData("en"), InlineData("ar")]
    public async Task Customer_rules(string language)
    {
        var manager = await site.As("manager", language);
        var phone = language == "en" ? "01555000001" : "01555000002";
        Saved(await manager.Post("/Customers/Create", new { FullName = "سارة Sara", Phone = phone, Email = "sara@example.com", Address = "Giza" }), "/Customers");
        var id = Db.Value<Guid>("SELECT Id FROM Customers WHERE Phone = @phone", new { phone });

        async Task<string> Errors(string path, object form) => string.Join(" + ", (await manager.Post(path, form)).Errors);
        Approved.Check("Actions", "customer-errors." + language, string.Join("\n",
            "empty: " + await Errors("/Customers/Create", new { }),
            "phone with letters: " + await Errors("/Customers/Create", new { FullName = "A", Phone = "01-555" }),
            "bad email: " + await Errors("/Customers/Create", new { FullName = "A", Phone = "0155", Email = "nope" }),
            "same phone: " + await Errors("/Customers/Create", new { FullName = "A", Phone = phone }),
            "same phone on edit: " + await Errors($"/Customers/Edit/{Ahmed}", new { FullName = "A", Phone = phone })));

        Saved(await manager.Post($"/Customers/Edit/{id}", new { FullName = "Sara", Phone = phone, Address = "" }), "/Customers");   // keeping your own phone is fine
        Assert.Null(Db.Row("SELECT * FROM Customers WHERE Id = @id", new { id })["Email"]);
        Assert.True((await manager.Post($"/Customers/Delete/{id}")).Success);
        Saved(await manager.Post("/Customers/Create", new { FullName = "New owner", Phone = phone }), "/Customers");   // a deleted customer's phone is free
    }

    [Fact]
    public async Task Unknown_records_are_not_found()
    {
        var manager = await site.As("manager");
        var id = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.NotFound, (await manager.Post($"/Products/Edit/{id}", Product("Nobody"))).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await manager.Post($"/Categories/Edit/{id}", new { NameEn = "Nobody", NameAr = "ا" })).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await manager.Post($"/Customers/Edit/{id}", new { FullName = "Nobody", Phone = "0159" })).Status);
        Assert.Equal("Product not found.", (await manager.Post($"/Products/Delete/{id}")).Message);
        Assert.Equal("Category not found.", (await manager.Post($"/Categories/Delete/{id}")).Message);
        Assert.Equal("Customer not found.", (await manager.Post($"/Customers/Delete/{id}")).Message);
        Assert.Equal(HttpStatusCode.NotFound, (await manager.Get($"/Invoices/Details/{id}")).Status);
    }

    // ---------- the recycle bin ----------

    [Fact]
    public async Task Deleted_product_can_be_restored_unless_something_is_in_the_way()
    {
        var admin = await site.As("admin");
        var category = AddCategory(Db, "Bin category", deleted: true);
        var product = AddProduct(Db, "Bin product", 5m, category: category, deleted: true);
        async Task<(bool, string)> Restore(string type, Guid id)
        {
            var reply = await admin.Post($"/RecycleBin/Restore/{id}", new { type });
            return (reply.Success, reply.Message);
        }

        Assert.Equal((false, "Its category \"Bin category\" is deleted. Restore the category first."), await Restore("Product", product));
        var twin = AddCategory(Db, "Bin category");
        Assert.Equal((false, "A category with this name already exists."), await Restore("Category", category));
        Db.Execute("UPDATE Categories SET NameEn = 'Twin' WHERE Id = @twin", new { twin });
        Assert.Equal((true, "Restored."), await Restore("Category", category));

        AddProduct(Db, "Bin product", 6m, category: category);
        Assert.Equal((false, "A product with this name already exists in its category."), await Restore("Product", product));
        Db.Execute("UPDATE Products SET NameEn = 'Bin product, old' WHERE Id = @product", new { product });
        Assert.Equal((true, "Restored."), await Restore("Product", product));
        var row = Db.Row("SELECT IsDeleted, DeletedOn, DeletedBy FROM Products WHERE Id = @product", new { product });
        Assert.Equal(new object[] { false, null, null }, row.Values);

        Assert.Equal((false, "This record is no longer in the recycle bin."), await Restore("Product", product));
        Assert.Equal((false, "This record is no longer in the recycle bin."), await Restore("Invoice", Id('f', 1)));
    }

    [Fact]
    public async Task Deleted_customer_and_role_can_be_restored_unless_something_is_in_the_way()
    {
        var admin = await site.As("admin");
        var customer = AddCustomer(Db, "Bin customer", "01666000001", deleted: true);
        var blocker = AddCustomer(Db, "Uses the phone", "01666000001");
        var reply = await admin.Post($"/RecycleBin/Restore/{customer}", new { type = "Customer" });
        Assert.Equal((false, "Another customer uses this phone number: Uses the phone."), (reply.Success, reply.Message));
        Db.Execute("UPDATE Customers SET Phone = '01666000002' WHERE Id = @blocker", new { blocker });
        Assert.True((await admin.Post($"/RecycleBin/Restore/{customer}", new { type = "Customer" })).Success);

        var role = AddRole(Db, "Bin role", "products.view", "reports.inventory");
        Assert.True((await admin.Post($"/Roles/Delete/{role}")).Success);
        Assert.Equal(0, Db.Value<int>("SELECT COUNT(*) FROM RolePermissions WHERE RoleId = @role AND IsDeleted = 0", new { role }));
        AddRole(Db, "Bin role", "products.view");
        Assert.Equal("A role with this name already exists.", (await admin.Post($"/RecycleBin/Restore/{role}", new { type = "Role" })).Message);
        Db.Execute("UPDATE Roles SET NameEn = 'Other', NameAr = N'آخر' WHERE NameEn = 'Bin role' AND Id <> @role", new { role });
        Assert.True((await admin.Post($"/RecycleBin/Restore/{role}", new { type = "Role" })).Success);
        Assert.Equal(2, Db.Value<int>("SELECT COUNT(*) FROM RolePermissions WHERE RoleId = @role AND IsDeleted = 0", new { role }));   // with its permissions
    }
}
