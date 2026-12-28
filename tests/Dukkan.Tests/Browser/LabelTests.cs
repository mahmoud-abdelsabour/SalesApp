using System.Text;
using System.Text.RegularExpressions;
using Dukkan.Services.Helpers;
using Dukkan.Tests.Infrastructure;
using Microsoft.Playwright;
using static Dukkan.Tests.Infrastructure.TestData;
using static Microsoft.Playwright.Assertions;

namespace Dukkan.Tests.Browser;

/// <summary>The labels page, up to the printed sheet: what comes out has to be readable by a scanner and in its place on the paper.</summary>
[Collection(nameof(BrowserSite))]
public sealed class LabelTests(BrowserSite site)
{
    private TestDatabase Db => site.Db;

    private static async Task<IPage> Loaded(IPage page)
    {
        await Expect(page.Locator("#lbRail .bl").First).ToBeVisibleAsync();   // the products have arrived
        return page;
    }

    private static async Task Add(IPage page, string name, int labels = 1)
    {
        await page.Locator("#lbSearch").FillAsync(name);
        await page.Locator("#lbFound [data-add]").First.ClickAsync();
        if (labels == 1) return;
        await page.Locator("#lbLines input").First.FillAsync(labels.ToString());
        await page.Locator("#lbLines input").First.PressAsync("Tab");
    }

    // What the printer gets: the page as it is while printing
    private static async Task ToPaper(IPage page)
    {
        await page.EmulateMediaAsync(new() { Media = Media.Print });
        await page.EvaluateAsync("document.fonts.ready.then(() => window.dispatchEvent(new Event('beforeprint')))");
        await page.EvaluateAsync("document.fonts.ready");
    }

    private static async Task BackToScreen(IPage page)
    {
        await page.EvaluateAsync("window.dispatchEvent(new Event('afterprint'))");
        await page.EmulateMediaAsync(new() { Media = Media.Screen });
    }

    // One dot of the picture for each dot of a label printer (8 in a mm)
    private const float PrinterDots = 8 * 25.4f / 96;

    /// <summary>Every label on the paper as a picture, in grey (one byte per dot).</summary>
    private static async Task<List<(byte[] Grey, int Width, int Height)>> Pictures(IPage page)
    {
        var picture = Convert.ToBase64String(await page.ScreenshotAsync(new() { FullPage = true }));
        var labels = await page.EvaluateAsync<string[]>("""
            async png => {
                const image = new Image(); image.src = 'data:image/png;base64,' + png; await image.decode();
                const canvas = document.createElement('canvas'); canvas.width = image.width; canvas.height = image.height;
                const drawing = canvas.getContext('2d'); drawing.drawImage(image, 0, 0);
                return [...document.querySelectorAll('#labelPaper .bl')].map(label => {
                    const box = label.getBoundingClientRect(), dot = devicePixelRatio, width = Math.floor(box.width * dot), height = Math.floor(box.height * dot);
                    const dots = drawing.getImageData(Math.round((box.left + scrollX) * dot), Math.round((box.top + scrollY) * dot), width, height).data; let text = '';
                    for (let i = 0; i < dots.length; i += 4) text += String.fromCharCode(Math.round((dots[i] + dots[i + 1] + dots[i + 2]) / 3));
                    return width + ' ' + height + ' ' + btoa(text);
                });
            }
            """, picture);
        return labels.Select(l => l.Split(' ')).Select(l => (Convert.FromBase64String(l[2]), int.Parse(l[0]), int.Parse(l[1]))).ToList();
    }

    // The widths of the bars in dots, to see what is wrong with a label
    private static string Dots((byte[] Grey, int Width, int Height) label)
    {
        var line = label.Grey.Skip(label.Width * (int)(label.Height * 0.66)).Take(label.Width).Select(g => g < 128).ToList();
        var widths = new List<int>();
        for (int i = line.IndexOf(true), from = i; i <= line.Count; i++)
            if (i == line.Count || line[i] != line[from]) { widths.Add(i - from); from = i; }
        return string.Join(" ", widths);
    }

    // The digits with the right last one behind them
    private static string Checked(string digits) => Enumerable.Range(0, 10).Select(last => digits + last).Single(BarcodeHelper.HasCheckDigit);

    [Theory, InlineData("en", "black", true), InlineData("ar", "colour", true), InlineData("en", "black", false)]
    public async Task Printed_barcodes_can_be_scanned_on_every_paper_and_design(string language, string ink, bool names)
    {
        string mark = !names ? "3" : language == "en" ? "1" : "2", paper = "Paper " + mark;
        var codes = new Dictionary<string, (string, string)>
        {
            [Checked("62299900000" + mark)] = ("EAN13", null),
            [Checked("20099900000" + mark)] = ("EAN13", null),
            [Checked("7123456789" + mark)] = ("EAN13", "0" + Checked("7123456789" + mark)),
            ["Lb-" + mark + "/3.4"] = ("CODE128", null)
        };
        int n = 0;
        foreach (var code in codes.Keys)
            AddProduct(Db, $"{paper} number {++n} with a rather long name", n == 1 ? 12345.75m : 9.5m, stock: 9, barcode: code, arabic: $"منتج الورق {language} رقم {n} باسم طويل نوعاً ما");

        var page = await Loaded(await site.Open("manager", language, "/Products/Labels", PrinterDots));
        for (int i = 1; i <= n; i++) await Add(page, $"{paper} number {i}");
        await page.Locator($"[data-opt=ink] [data-v={ink}]").ClickAsync();
        await page.Locator("[data-opt=lang] [data-v=both]").ClickAsync();
        if (!names) await page.Locator("[data-check=name] + label").ClickAsync();

        var problems = new List<string>();
        foreach (var size in new[] { "a21", "a24", "a40", "a65", "r60", "r50", "r5025", "r40" })
            foreach (var style in new[] { "awning", "price", "plain" })
            {
                await page.Locator("#lbSize").SelectOptionAsync(size);
                await page.Locator($"[data-opt=style] [data-v={style}]").ClickAsync();
                var fitting = await page.Locator("#lbLines li:not(.is-bad) .num").AllTextContentsAsync();
                if (fitting.Count < 3) problems.Add($"{size}: only {fitting.Count} fit");

                await ToPaper(page);
                var labels = page.Locator("#labelPaper .bl");
                Assert.Equal(fitting.Count, await labels.CountAsync());
                if (await page.EvaluateAsync<double>("document.querySelector('.lb-print').getBoundingClientRect().left") != 0) problems.Add($"{size}: the paper doesn't start at the left edge");
                Assert.Equal(names ? 2 * fitting.Count : 0, await labels.Locator(".bl-name").CountAsync());
                var pictures = await Pictures(page);
                for (int i = 0; i < fitting.Count; i++)
                {
                    var (kind, other) = codes[fitting[i]];
                    var read = BarcodeScanner.Read(pictures[i].Grey, pictures[i].Width, pictures[i].Height);
                    if (read != (kind, other ?? fitting[i])) problems.Add($"{size} {style} {fitting[i]}: {read?.ToString() ?? "not readable"}, bars in dots: {Dots(pictures[i])}");
                }
                // nothing is cut off by the edge of the label or lies over the bars
                foreach (var cut in await page.EvaluateAsync<string[]>("""
                    () => [...document.querySelectorAll('#labelPaper .bl')].flatMap(label => {
                        const pad = parseFloat(getComputedStyle(label).paddingLeft), box = label.getBoundingClientRect(), bars = label.querySelector('.bl-bars path').getBoundingClientRect();
                        return [...label.querySelectorAll('.bl-name, .bl-price b, .bl-price small, .bl-corner, .bl-awning, .bl-bars path')].filter(e => {
                            const r = e.getBoundingClientRect();
                            return r.left < box.left + pad - 1 || r.right > box.right - pad + 1 || r.top < box.top + pad - 2 || r.bottom > box.bottom - pad + 2 ||
                                (!e.matches('.bl-bars path') && r.top < bars.bottom - 1 && r.bottom > bars.top + 1);
                        }).map(e => (e.getAttribute('class') || e.tagName) + ' "' + e.textContent + '"');
                    })
                    """)) problems.Add($"{size} {style}: {cut} is outside its place");
                // the code under the bars, with room for letters that hang down: under the bars, and inside the label, which cuts off the rest
                foreach (var cut in await page.EvaluateAsync<string[]>("""
                    () => [...document.querySelectorAll('#labelPaper .bl')].flatMap(label => {
                        const box = label.getBoundingClientRect(), text = label.querySelector('.bl-bars text').getBoundingClientRect(), under = label.querySelector('.bl-under');
                        const mm = [text.left - box.left, box.right - text.right, box.bottom - text.bottom].map(x => x * 25.4 / 96);
                        const baseline = text.bottom - text.height * 0.21;
                        return mm.some(x => x < 0.3) || (under && under.getBoundingClientRect().top < baseline - 1) ? [label.querySelector('.bl-bars').getAttribute('aria-label') + ' ' + mm.map(x => x.toFixed(2)).join(' ')] : [];
                    })
                    """)) problems.Add($"{size} {style}: digits too near the edge (mm left, right, below): {cut}");
                if (Environment.GetEnvironmentVariable("DUKKAN_LABEL_PICTURES") is { } folder)   // to look at them
                    await page.ScreenshotAsync(new() { Path = Path.Combine(folder, $"{size}-{style}-{language}{(names ? "" : "-no-name")}.png"), FullPage = true });
                await BackToScreen(page);
            }
        Assert.True(problems.Count == 0, string.Join("\n", problems));
        await page.Context.CloseAsync();
    }

    [Theory]
    [InlineData("a21", 25, 2, 210, 297), InlineData("a65", 66, 2, 210, 297), InlineData("a40", 40, 1, 210, 297)]
    [InlineData("r50", 5, 5, 50, 30), InlineData("r40", 3, 3, 40, 30)]
    public async Task Paper_has_the_right_size_and_number_of_pages(string size, int labels, int pages, double width, double height)
    {
        AddProduct(Db, "Pages " + size, 10m, barcode: "PG-" + size);
        var page = await Loaded(await site.Open("manager", "en", "/Products/Labels"));
        await page.Locator("#lbSize").SelectOptionAsync(size);
        await Add(page, "Pages " + size, labels);
        await Expect(page.Locator("#lbPrint")).ToHaveTextAsync($"Print labels ({labels})");

        var pdf = Encoding.Latin1.GetString(await page.PdfAsync(new() { PreferCSSPageSize = true }));   // the browser's own printing
        var sizes = Regex.Matches(pdf, @"/MediaBox\s*\[\s*0 0 ([\d.]+) ([\d.]+)\s*\]").Select(m => (double.Parse(m.Groups[1].Value) / 72 * 25.4, double.Parse(m.Groups[2].Value) / 72 * 25.4)).ToList();
        Assert.Equal(pages, sizes.Count);
        Assert.All(sizes, s => Assert.True(Math.Abs(s.Item1 - width) < 0.5 && Math.Abs(s.Item2 - height) < 0.5, $"{s}"));
        await page.Context.CloseAsync();
    }

    [Fact]
    public async Task Labels_are_in_their_place_on_the_sheet()
    {
        AddProduct(Db, "Placed", 10m, barcode: "PLACED-1");
        var page = await Loaded(await site.Open("manager", "ar", "/Products/Labels"));   // a sheet is the same in Arabic
        await Add(page, "Placed", 20);
        await page.Locator("#lbPages [data-start='4']").ClickAsync();                    // four stickers are gone
        await Expect(page.Locator("#lbStart")).ToHaveValueAsync("5");
        await Expect(page.Locator("#lbPages .is-used")).ToHaveCountAsync(4);
        await Expect(page.Locator(".lb-page")).ToHaveCountAsync(2);

        const string places = "() => [...document.querySelectorAll('.lb-print')].map(p => [...p.querySelectorAll('.bl')].map(l => { const a = l.getBoundingClientRect(), b = p.getBoundingClientRect(); return [a.left - b.left, a.top - b.top, a.width, a.height].map(x => (x * 25.4 / 96).toFixed(1)).join(' '); }).join(', '))";
        await ToPaper(page);
        var sheets = await page.EvaluateAsync<string[]>(places);
        Assert.Equal(2, sheets.Length);
        Assert.StartsWith("73.2 53.2 63.5 38.1, 139.3 53.2 63.5 38.1, 7.2 91.3 63.5 38.1", sheets[0]);   // the middle of the second row, then on
        Assert.Equal(17, sheets[0].Split(", ").Length);
        Assert.StartsWith("7.2 15.1 63.5 38.1, 73.2 15.1", sheets[1]);
        Assert.Equal(3, sheets[1].Split(", ").Length);
        await BackToScreen(page);

        // moved for a printer that is off
        await page.Locator(".lb-fit summary").ClickAsync();
        await page.Locator("[data-nudge=x]").FillAsync("1.5");
        await page.Locator("[data-nudge=y]").FillAsync("-2");
        await page.Locator("[data-nudge=y]").PressAsync("Tab");
        await ToPaper(page);
        Assert.StartsWith("74.7 51.2 ", (await page.EvaluateAsync<string[]>(places))[0]);
        await page.Context.CloseAsync();
    }

    [Theory, InlineData("en"), InlineData("ar")]
    public async Task Products_are_chosen_and_printed(string language)
    {
        string tag = "Chosen " + language;
        var shelf = Db.Value<Guid>("SELECT TOP 1 CategoryId FROM Products WHERE Id = @p", new { p = Quotes });
        var first = AddProduct(Db, tag + " one", 10m, stock: 7, category: shelf, barcode: "CH1-" + language);
        AddProduct(Db, tag + " two", 20m, stock: 0, category: shelf, barcode: "CH2-" + language);
        AddProduct(Db, tag + " none", 20m, category: shelf);

        var page = await Loaded(await site.Open("manager", language, "/Products/Labels?id=" + first));
        await page.EvaluateAsync("window.print = () => { window.dispatchEvent(new Event('beforeprint')); window.printed = document.querySelectorAll('#labelPaper .bl').length; window.dispatchEvent(new Event('afterprint')); }");
        var lines = page.Locator("#lbLines li");
        var count = page.Locator("#lbLines input");
        await Expect(lines).ToHaveCountAsync(1);

        await page.Keyboard.TypeAsync("ch1-" + language);     // a scanner, with the cursor nowhere
        await page.Keyboard.PressAsync("Enter");
        await Expect(count).ToHaveValueAsync("2");
        await page.Keyboard.TypeAsync("CH2-" + language);
        await page.Keyboard.PressAsync("Enter");
        await Expect(lines).ToHaveCountAsync(2);
        await page.Keyboard.TypeAsync("UNKNOWN-99");
        await page.Keyboard.PressAsync("Enter");
        await Expect(page.Locator("#lbError")).ToContainTextAsync("UNKNOWN-99");

        await page.Locator("#lbSearch").FillAsync(tag + " none");   // without a barcode: shown, but can't be added
        await Expect(page.Locator("#lbFound button")).ToBeDisabledAsync();
        await page.Locator("#lbSearch").FillAsync("");

        await page.Locator("#lbStock").ClickAsync();                // 7 in stock; none of the other, so it keeps its 1
        await Expect(page.Locator("#lbPrint")).ToContainTextAsync("8");
        await page.Locator("[data-check=price] + label").ClickAsync();
        await Expect(page.Locator("#lbRail .bl-price")).ToHaveCountAsync(0);

        await page.Locator("#lbPrint").ClickAsync();
        await page.WaitForFunctionAsync("window.printed === 8");
        for (int i = 0; i < 50 && Db.Value<int>("SELECT COUNT(*) FROM AuditLogs WHERE Action = 'Print' AND Label = '8|2'") == 0; i++) await Task.Delay(100);
        Assert.True(Db.Value<int>("SELECT COUNT(*) FROM AuditLogs WHERE Action = 'Print' AND Label = '8|2'") > 0);

        await count.First.FillAsync("1000");                        // more than 1,000 altogether
        await count.First.PressAsync("Tab");
        await Expect(page.Locator("#lbPrint")).ToBeDisabledAsync();
        await page.Locator("#lbClear").ClickAsync();
        await Expect(page.Locator("#lbError")).ToBeHiddenAsync();
        await Expect(page.Locator("#lbLines .empty")).ToBeVisibleAsync();

        await page.Locator("#lbCategory").SelectOptionAsync(shelf.ToString());
        await Expect(lines).ToHaveCountAsync(Db.Value<int>("SELECT COUNT(*) FROM Products WHERE CategoryId = @shelf AND Barcode IS NOT NULL AND IsDeleted = 0", new { shelf }));

        await page.ReloadAsync();                                   // the choices of paper and design are kept
        await Loaded(page);
        await Expect(page.Locator("#lbPrice")).Not.ToBeCheckedAsync();
        await page.SetViewportSizeAsync(375, 812);
        Assert.False(await page.EvaluateAsync<bool>("document.documentElement.scrollWidth > document.documentElement.clientWidth + 1"));
        await page.Context.CloseAsync();
    }

    [Fact]
    public async Task Missing_barcodes_are_given_on_the_page()
    {
        AddProduct(Db, "Given on the page", 10m);
        var page = await Loaded(await site.Open("manager", "en", "/Products/Labels"));
        await page.Locator("#lbGive").ClickAsync();
        await page.Locator(".swal2-cancel").ClickAsync();
        await Expect(page.Locator("#lbMissing")).ToBeVisibleAsync();
        await page.Locator("#lbGive").ClickAsync();
        await page.Locator(".swal2-confirm").ClickAsync();
        await Expect(page.Locator("#lbMissing")).ToBeHiddenAsync();
        await Add(page, "Given on the page");
        await Expect(page.Locator("#lbLines .num")).ToHaveTextAsync(new Regex("^200[0-9]{10}$"));
        await page.Context.CloseAsync();
    }
}
