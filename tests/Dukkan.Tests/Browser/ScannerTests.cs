using Dukkan.Tests.Infrastructure;
using Microsoft.Playwright;
using static Dukkan.Tests.Infrastructure.TestData;
using static Microsoft.Playwright.Assertions;

namespace Dukkan.Tests.Browser;

/// <summary>
/// A barcode scanner is a keyboard that types very fast and presses Enter, so the tests do the same.
/// The cashier may have left the cursor anywhere.
/// </summary>
[Collection(nameof(BrowserSite))]
public sealed class ScannerTests(BrowserSite site)
{
    private TestDatabase Db => site.Db;

    private static async Task Scan(IPage page, string code, string end = "Enter")
    {
        await page.Keyboard.TypeAsync(code);
        await page.Keyboard.PressAsync(end);
    }

    private static ILocator Quantity(IPage page, Guid product) => page.Locator($".ol-qty[data-q='{product}']");

    private async Task<IPage> Cashier(string language = "en")
    {
        var page = await site.Open("cashier", language, "/Pos");
        await Expect(page.Locator(".pos-tile").First).ToBeVisibleAsync();
        await Expect(page.Locator("#posSearch")).ToBeFocusedAsync();
        return page;
    }

    [Theory, InlineData("en"), InlineData("ar")]
    public async Task Scanned_products_are_added_and_sold(string language)
    {
        var milk = AddProduct(Db, "Scan milk " + language, 20m, stock: 9, barcode: "622111100001" + language.Length + language[0]);
        var soap = AddProduct(Db, "Scan soap " + language, 7.5m, stock: 9, category: Food, barcode: "SOAP-" + language);
        var page = await Cashier(language);

        await Scan(page, "622111100001" + language.Length + language[0]);
        await Expect(Quantity(page, milk)).ToHaveValueAsync("1");
        await Scan(page, "622111100001" + language.Length + language[0]);
        await Expect(Quantity(page, milk)).ToHaveValueAsync("2");
        await page.Locator($"#posCats [data-c='{Drinks}']").ClickAsync();   // another category is open
        await Scan(page, "soap-" + language, "Tab");                        // some scanners end with Tab
        await Expect(Quantity(page, soap)).ToHaveValueAsync("1");
        await Expect(page.Locator("#posSearch")).ToHaveValueAsync("");
        await Expect(page.Locator("#posSearch")).ToBeFocusedAsync();
        await Expect(page.Locator("#posTot .amt")).ToHaveTextAsync("47.50");

        await page.Locator("#posAutoPrint").UncheckAsync();
        await page.Keyboard.PressAsync("F9");
        await Expect(page.Locator(".toast-receipt")).ToBeVisibleAsync();
        Assert.Equal((7, 8), (Db.Value<int>("SELECT StockQuantity FROM Products WHERE Id = @milk", new { milk }), Db.Value<int>("SELECT StockQuantity FROM Products WHERE Id = @soap", new { soap })));
        await page.Context.CloseAsync();
    }

    [Fact]
    public async Task Scan_works_wherever_the_cursor_is()
    {
        const string code = "6221111000029";
        var first = AddProduct(Db, "Cursor first", 10m, stock: 50);
        var product = AddProduct(Db, "Cursor scanned", 100m, stock: 50, barcode: code);
        var page = await Cashier();
        int expected = 0;
        async Task ScanFrom(string box, string text = null)
        {
            if (box != null) await page.Locator(box).First.ClickAsync();
            if (text != null) await page.Locator(box).First.FillAsync(text);
            await Scan(page, code);
            await Expect(Quantity(page, product)).ToHaveValueAsync((++expected).ToString());
        }

        await ScanFrom($".pos-tile[data-id='{first}']");      // the tile itself is added once, not again by the scanner's Enter
        await Expect(Quantity(page, first)).ToHaveValueAsync("1");
        await ScanFrom("#posSearch", "half a na");
        await ScanFrom($".ol-qty[data-q='{first}']", "3");    // a typed quantity is kept
        await Expect(Quantity(page, first)).ToHaveValueAsync("3");
        await ScanFrom($".ol-qty[data-q='{product}']");       // the scanned product's own quantity
        await ScanFrom($".ol-idisc[data-i='{first}']", "50");
        await Expect(page.Locator($".ol-idisc[data-i='{first}']")).ToHaveValueAsync("50");
        await ScanFrom("#posCustomerInput");
        await Expect(page.Locator("#posCustomerInput")).ToHaveValueAsync("");
        await ScanFrom("#posPaid", "2000");
        await Expect(page.Locator("#posPaid")).ToHaveValueAsync("2000");
        await ScanFrom("#posAutoPrint");
        await ScanFrom($"[data-m='{first}']");                // the minus button: 3 - 1
        await Expect(Quantity(page, first)).ToHaveValueAsync("2");
        await Expect(page.Locator("#posTot .amt")).ToHaveTextAsync("910.00");   // nine scans, and 2 x 10 at half price
        Assert.Equal(0, Db.Value<int>("SELECT COUNT(*) FROM InvoiceItems WHERE ProductId = @product", new { product }));   // no Enter charged the sale
        await page.Context.CloseAsync();
    }

    [Fact]
    public async Task Number_can_be_typed_by_hand()
    {
        var tea = AddProduct(Db, "Typed tea", 10m, stock: 50, category: Food, barcode: "6221111000036");
        var american = AddProduct(Db, "Typed twelve digits", 10m, stock: 50, barcode: "0712345678904");
        var page = await Cashier();
        var search = page.Locator("#posSearch");

        // part of the number shows the product
        await search.PressSequentiallyAsync("11000036", new() { Delay = 120 });
        await Expect(page.Locator(".pos-tile")).ToHaveCountAsync(1);
        await search.PressAsync("Enter");
        await Expect(Quantity(page, tea)).ToHaveValueAsync("1");

        await page.Locator($"#posCats [data-c='{Drinks}']").ClickAsync();
        await search.FillAsync("٦٢٢١١١١٠٠٠٠٣٦");   // Arabic digits, and another category is open
        await Expect(page.Locator(".pos-tile")).ToHaveCountAsync(1);
        await search.PressAsync("Enter");
        await Expect(Quantity(page, tea)).ToHaveValueAsync("2");

        await search.FillAsync("712345678904");    // without the zero in front
        await search.PressAsync("Enter");
        await Expect(Quantity(page, american)).ToHaveValueAsync("1");

        // a slow scanner, or typing without clicking the search box first
        await page.Locator("#posTot").ClickAsync();
        await page.Keyboard.TypeAsync("6221111000036", new() { Delay = 120 });
        await Expect(search).ToHaveValueAsync("6221111000036");
        await page.Keyboard.PressAsync("Enter");
        await Expect(Quantity(page, tea)).ToHaveValueAsync("3");
        await page.Context.CloseAsync();
    }

    [Theory, InlineData("en", "No product has the barcode 6229999999999.", "Scan gone is out of stock.", "Only 1 in stock."), InlineData("ar", "لا يوجد منتج بالباركود 6229999999999.", "نفد منتج Scan gone من المخزون.", null)]
    public async Task Cashier_is_told_when_a_scan_adds_nothing(string language, string unknown, string gone, string noMore)
    {
        var lower = language == "en" ? "1" : "2";
        AddProduct(Db, "Scan gone", 10m, stock: 0, barcode: "622111100004" + lower);
        var last = AddProduct(Db, "Scan last", 10m, stock: 1, barcode: "622111100005" + lower);
        var page = await Cashier(language);
        await page.EvaluateAsync("() => { const Real = window.AudioContext; window.sounds = 0; window.AudioContext = class extends Real { createOscillator() { window.sounds++; return super.createOscillator(); } }; }");
        var error = page.Locator("#posError");

        await Scan(page, "6229999999999");
        await Expect(error).ToContainTextAsync(unknown);
        await Expect(page.Locator(".cart-empty")).ToBeVisibleAsync();
        await Scan(page, "622111100004" + lower);
        await Expect(error).ToContainTextAsync(gone);
        await Scan(page, "622111100005" + lower);
        await Expect(error).ToBeHiddenAsync();
        await Expect(Quantity(page, last)).ToHaveValueAsync("1");
        await Scan(page, "622111100005" + lower);
        if (noMore != null) await Expect(error).ToContainTextAsync(noMore);
        await Expect(error).ToBeVisibleAsync();
        await Expect(Quantity(page, last)).ToHaveValueAsync("1");
        Assert.Equal(3, await page.EvaluateAsync<int>("window.sounds"));

        // typed by hand: the number stays, to correct it
        await page.Locator("#posSearch").FillAsync("6229999999999");
        await page.Locator("#posSearch").PressAsync("Enter");
        await Expect(error).ToContainTextAsync(unknown);
        await Expect(page.Locator("#posSearch")).ToHaveValueAsync("6229999999999");
        await page.Context.CloseAsync();
    }

    [Fact]
    public async Task Product_added_while_the_screen_is_open_is_found()
    {
        var page = await Cashier();
        var product = AddProduct(Db, "Just arrived", 10m, stock: 5, barcode: "6221111000067");
        await Scan(page, "6221111000067");
        await Expect(Quantity(page, product)).ToHaveValueAsync("1");
        await page.Context.CloseAsync();
    }

    [Fact]
    public async Task Next_customers_first_scan_waits_for_the_sale_being_saved()
    {
        var product = AddProduct(Db, "Queue", 10m, stock: 50, barcode: "6221111000074");
        var page = await Cashier();
        var saved = new TaskCompletionSource();
        await page.RouteAsync("**/Pos/Checkout", async route => { await saved.Task; await route.ContinueAsync(); });
        await page.Locator("#posAutoPrint").UncheckAsync();
        await Scan(page, "6221111000074");
        await Scan(page, "6221111000074");
        await Expect(Quantity(page, product)).ToHaveValueAsync("2");
        await page.Keyboard.PressAsync("F9");
        await Scan(page, "6221111000074");
        saved.SetResult();

        await Expect(page.Locator(".toast-receipt")).ToBeVisibleAsync();
        await Expect(Quantity(page, product)).ToHaveValueAsync("1");
        Assert.Equal(48, Db.Value<int>("SELECT StockQuantity FROM Products WHERE Id = @product", new { product }));
        await page.Context.CloseAsync();
    }

    [Fact]
    public async Task Letters_are_read_with_an_arabic_keyboard_too()
    {
        var product = AddProduct(Db, "Arabic keyboard", 10m, stock: 50, barcode: "AB-12");
        var page = await Cashier("ar");
        // what Windows sends for the keys A B - 1 2 when Arabic is the chosen keyboard
        await page.EvaluateAsync(@"() => [['ِ', 'KeyA'], ['لآ', 'KeyB'], ['-', 'Minus'], ['1', 'Digit1'], ['2', 'Digit2'], ['Enter', 'Enter']]
            .forEach(k => document.activeElement.dispatchEvent(new KeyboardEvent('keydown', { key: k[0], code: k[1], bubbles: true, cancelable: true })))");
        await Expect(Quantity(page, product)).ToHaveValueAsync("1");
        await page.Context.CloseAsync();
    }

    [Fact]
    public async Task Scan_fills_the_product_form_without_sending_it()
    {
        var page = await site.Open("manager", "en", "/Products/Create");
        await page.Locator("#NameEn").FillAsync("Scanned form");
        await Scan(page, "6221111000081");   // the cursor is still in the name
        await Expect(page.Locator("#Barcode")).ToHaveValueAsync("6221111000081");
        await Expect(page.Locator("#NameEn")).ToHaveValueAsync("Scanned form");
        await Scan(page, "6221111000098");   // a second scan replaces the first
        await Expect(page.Locator("#Barcode")).ToHaveValueAsync("6221111000098");
        await page.Locator("#Barcode").PressAsync("Enter");
        await Expect(page.Locator(".field-validation-error")).ToHaveCountAsync(0);   // not sent

        await page.Locator("#NameAr").FillAsync("نموذج");
        await page.Locator("#CategoryId").SelectOptionAsync(Drinks.ToString());
        await page.Locator("#Price").FillAsync("5");
        await page.Locator("button[type=submit].btn-primary").ClickAsync();
        await Expect(page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("/Products$"));
        Assert.Equal("6221111000098", Db.Value<string>("SELECT Barcode FROM Products WHERE NameEn = 'Scanned form'"));
        await page.Context.CloseAsync();
    }
}
