using Dukkan.Services;

namespace Dukkan.Tests.Rules;

[Collection(nameof(Shop))]
public sealed class SaleRules(Shop shop)
{
    [Fact]
    public void Amounts_always_add_up_to_the_total()
    {
        var random = new Random(2026);   // the same sales every run
        var products = Enumerable.Range(1, 12).Select(n => shop.Product($"Sum {n}", random.Next(1, 30000) / 100m)).ToArray();

        for (int sale = 0; sale < 40; sale++)
        {
            var lines = Enumerable.Range(0, random.Next(1, 7)).Select(_ => (products[random.Next(products.Length)], random.Next(1, 9), random.Next(0, 10001) / 100m)).ToArray();
            var invoice = shop.Invoice(shop.Sell(null, random.Next(0, 10001) / 100m, lines));

            foreach (var line in invoice.Items)
            {
                Assert.Equal(line.UnitPrice * line.Quantity - line.DiscountAmt, line.LineTotal);
                Assert.True(Math.Abs(line.UnitPrice * line.Quantity * line.DiscountPct / 100 - line.DiscountAmt) <= 0.005m);
            }
            Assert.Equal(invoice.Items.Sum(l => l.LineTotal), invoice.SubTotal);
            Assert.Equal(invoice.SubTotal - invoice.InvoiceDiscountAmt, invoice.TotalAmount);
            Assert.True(Math.Abs(invoice.SubTotal * invoice.InvoiceDiscountPct / 100 - invoice.InvoiceDiscountAmt) <= 0.005m);
            Assert.True(invoice.TotalAmount >= 0);
            Assert.Equal(0m, invoice.Change);   // paid exactly
        }
    }

    [Theory]
    [InlineData(0.10, 5, 0.01, 0.09)]      // 0.005 rounds up
    [InlineData(0.10, 4.9, 0.00, 0.10)]    // 0.0049 rounds down
    [InlineData(1.00, 100, 1.00, 0.00)]    // free
    [InlineData(99.99, 33.33, 33.33, 66.66)]
    public void Discount_is_rounded_to_the_nearest_piastre(decimal price, decimal percent, decimal discount, decimal total)
    {
        var product = shop.Product("Rounding", price);
        var onLine = shop.Invoice(shop.Sell(null, 0, (product, 1, percent)));
        Assert.Equal((discount, total), (onLine.Items.Single().DiscountAmt, onLine.TotalAmount));
        var onInvoice = shop.Invoice(shop.Sell(null, percent, (product, 1, 0)));
        Assert.Equal((discount, total), (onInvoice.InvoiceDiscountAmt, onInvoice.TotalAmount));
    }

    [Fact]
    public void Price_and_cost_come_from_the_product_and_stay_as_sold()
    {
        var product = shop.Product("Repriced", 50m, 30m);
        var form = shop.Form(0, (product, 2, 0));
        form.Items[0].UnitPrice = 0.01m;   // whatever the browser sends
        form.Items[0].LineTotal = 0.02m;
        var id = shop.Use(db => new InvoiceService(db).Create(form)).Value;

        shop.Db.Execute("UPDATE Products SET Price = 80, CostPrice = 70, NameEn = 'New name' WHERE Id = @product", new { product });
        var line = shop.Invoice(id).Items.Single();
        Assert.Equal(("Repriced", 50m, 100m), (line.ProductName, line.UnitPrice, line.LineTotal));
        Assert.Equal(30m, shop.Db.Value<decimal>("SELECT UnitCost FROM InvoiceItems WHERE InvoiceId = @id", new { id }));
    }

    [Theory]
    [InlineData(100, true)]
    [InlineData(150.505, true)]      // rounded like money: 150.51
    [InlineData(99.995, true)]       // rounds up to 100.00
    [InlineData(99.99, false)]
    public void Payment_must_cover_the_total(decimal paid, bool accepted)
    {
        var product = shop.Product("Paid", 100m);
        var form = shop.Form(0, (product, 1, 0));
        (form.PaidExact, form.AmountPaid) = (false, paid);
        var result = shop.Use(db => new InvoiceService(db).Create(form));

        Assert.Equal(accepted, result.Success);
        if (accepted) Assert.Equal(Math.Round(paid, 2, MidpointRounding.AwayFromZero) - 100m, shop.Invoice(result.Value).Change);
        else Assert.Equal("The amount paid is less than the total: 100.00", result.Error);
        Assert.Equal(accepted ? 999 : 1000, shop.Db.Value<int>("SELECT StockQuantity FROM Products WHERE Id = @product", new { product }));
    }

    [Fact]
    public void Selling_the_last_piece_leaves_none()
    {
        var product = shop.Product("Last", 5m, stock: 3);
        shop.Sell(null, 0, (product, 2, 0), (product, 1, 0));
        Assert.Equal(0, shop.Db.Value<int>("SELECT StockQuantity FROM Products WHERE Id = @product", new { product }));
        var again = shop.Use(db => new InvoiceService(db).Create(shop.Form(0, (product, 1, 0))));
        Assert.EndsWith("(Available: 0)", again.Error);
    }
}
