using Dukkan.Data;
using Dukkan.Services;
using Dukkan.Services.Models;
using Dukkan.Tests.Infrastructure;

namespace Dukkan.Tests.Rules;

/// <summary>
/// An empty shop for the rule tests, which call the services directly (no website is started). Each test sells its
/// own products on its own dates, so the expected numbers can be worked out by hand.
/// </summary>
public sealed class Shop : IDisposable
{
    public TestDatabase Db { get; } = new("Rules");
    public Guid Category { get; }
    public Guid Customer { get; }

    public Shop()
    {
        Db.Create();
        Category = TestData.AddCategory(Db, "Rules");
        Customer = TestData.AddCustomer(Db, "Rules customer", "0100");
    }

    public void Dispose() => Db.Drop();

    /// <summary>The app's own database class, on this shop's temporary database.</summary>
    public AppDbContext Open()
    {
        AppHost.ConnectionString = Db.ConnectionString;   // never the real one; set each time because SchemaTests changes it too
        return new AppDbContext();
    }

    public T Use<T>(Func<AppDbContext, T> work)
    {
        using var db = Open();
        return work(db);
    }

    public Guid Product(string name, decimal price, decimal cost = 0, int stock = 1000, Guid? category = null) =>
        TestData.AddProduct(Db, name, price, cost, stock, category ?? Category);

    /// <summary>Sells through the app's own rules, then moves the sale to the given date and time.</summary>
    public Guid Sell(string date, decimal discount, params (Guid product, int quantity, decimal discount)[] lines)
    {
        var result = Use(db => new InvoiceService(db).Create(Form(discount, lines)));
        Assert.True(result.Success, result.Error);
        if (date != null) Db.Execute("UPDATE Invoices SET InvoiceDate = @when WHERE Id = @id", new { when = DateTime.Parse(date), id = result.Value });
        return result.Value;
    }

    public InvoiceCreateViewModel Form(decimal discount, params (Guid product, int quantity, decimal discount)[] lines) => new()
    {
        CustomerId = Customer, InvoiceDiscountPct = discount, PaidExact = true,
        Items = lines.Select(l => new InvoiceItemViewModel { ProductId = l.product, Quantity = l.quantity, DiscountPct = l.discount }).ToList()
    };

    public InvoiceDetailsViewModel Invoice(Guid id) => Use(db => new InvoiceService(db).GetDetails(id));
}

/// <summary>These tests set the database for the whole process (AppHost), so they and SchemaTests never run at the same time.</summary>
[CollectionDefinition(nameof(Shop))]
public sealed class ShopCollection : ICollectionFixture<Shop>;
