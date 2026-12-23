using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using AngleSharp.Dom;
using AngleSharp.Html.Dom;
using ClosedXML.Excel;

namespace Dukkan.Tests.Infrastructure;

/// <summary>
/// Turns answers into plain text that can be compared and read: what matters to the user stays, and what may differ
/// without meaning anything (spacing, attribute order, encoding style, tokens, the current time) is evened out.
/// </summary>
public static partial class Readable
{
    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public static string Of(Reply reply)
    {
        var head = $"{(int)reply.Status} {(reply.Location == null ? reply.ContentType : "-> " + reply.Location)}";
        var body = reply.ContentType switch
        {
            "text/html" when reply.Status != System.Net.HttpStatusCode.Redirect && (int)reply.Status is 200 or 403 => Page(reply.Page),
            "application/json" => Json(reply.Json),
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet" => FileStamp().Replace(reply.FileName, "_{now}") + "\n" + Excel(reply.Bytes),
            _ => ""   // redirects and "not found" pages have no content of ours
        };
        return head + "\n" + Now(body);
    }

    // ---------- pages ----------

    /// <summary>The page without the parts every page shares (menu, top bar); see <see cref="Whole"/> for those.</summary>
    public static string Page(IDocument page)
    {
        var text = new StringBuilder();
        text.AppendLine($"title: {Spaces(page.Title)}");
        text.AppendLine($"html: lang={page.DocumentElement.GetAttribute("lang")} dir={page.DocumentElement.GetAttribute("dir")} body={page.Body.ClassName}");

        var main = page.QuerySelector("main#main");
        if (main == null)
        {
            Element(page.Body, 0, text);
            return text.ToString();
        }

        Element(main, 0, text);
        // the page's own scripts come after the shared ones, outside <main>
        foreach (var script in page.QuerySelectorAll("body > script, body > style"))
            Element(script, 0, text);
        return text.ToString();
    }

    public static string Whole(IDocument page)
    {
        var text = new StringBuilder();
        Element(page.DocumentElement, 0, text);
        return Now(text.ToString());
    }

    private static void Element(IElement element, int depth, StringBuilder text)
    {
        if (element is IHtmlInputElement { Name: "__RequestVerificationToken" }) return;

        text.Append(' ', depth * 2).Append(element.LocalName);
        foreach (var a in element.Attributes.OrderBy(a => a.Name, StringComparer.Ordinal))
            text.Append(' ').Append(a.Name).Append("=\"").Append(Attribute(element, a)).Append('"');
        text.AppendLine();

        if (element is IHtmlScriptElement or IHtmlStyleElement)
        {
            foreach (var line in element.TextContent.Split('\n').Select(l => Script(l.Trim())).Where(l => l.Length > 0))
                text.Append(' ', depth * 2 + 2).AppendLine(line);
            return;
        }

        var nodes = element is IHtmlTemplateElement template ? template.Content.ChildNodes : element.ChildNodes;
        foreach (var node in nodes)
        {
            if (node is IElement child) Element(child, depth + 1, text);
            else if (node is IText t && Spaces(t.Data) is { Length: > 0 } words) text.Append(' ', depth * 2 + 2).Append("| ").AppendLine(words);
        }
    }

    private static string Attribute(IElement element, IAttr a)
    {
        var value = Spaces(a.Value);
        return a.Name == "class" ? string.Join(' ', value.Split(' ')) : AtSign().Replace(Version().Replace(value, "?v=*"), "%40");
    }

    // JSON inside a script may escape letters or not, and an apostrophe has two codes; both mean the same
    private static string Script(string line) =>
        Spaces(Escaped().Replace(line.Replace("&#x27;", "&#39;"), m => ((char)int.Parse(m.Groups[1].Value, NumberStyles.HexNumber)).ToString()));

    private static string Spaces(string text) => WhiteSpace().Replace(text ?? "", " ").Trim();

    // ---------- other answers ----------

    public static string Json(JsonElement json) => JsonSerializer.Serialize(json, Indented);

    /// <summary>Every cell with its value; number formats, bold and the sheet's settings too. Not column widths: they depend on the fonts installed.</summary>
    public static string Excel(byte[] file)
    {
        using var book = new XLWorkbook(new MemoryStream(file));
        var text = new StringBuilder();
        foreach (var sheet in book.Worksheets)
        {
            text.AppendLine($"sheet: {sheet.Name}{(sheet.RightToLeft ? " (right to left)" : "")}, frozen rows: {sheet.SheetView.SplitRow}, filter: {sheet.AutoFilter?.Range?.RangeAddress.ToString() ?? "none"}");
            foreach (var row in sheet.RowsUsed())
                text.AppendLine($"{row.RowNumber()}: " + string.Join(" | ", row.CellsUsed().Select(Cell)));
        }
        return text.ToString();
    }

    private static string Cell(IXLCell cell)
    {
        var value = cell.Value.Type switch
        {
            XLDataType.DateTime => cell.GetDateTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
            XLDataType.Number => cell.GetDouble().ToString("0.########", CultureInfo.InvariantCulture),
            _ => "'" + cell.Value.ToString(CultureInfo.InvariantCulture)
        };
        var format = cell.Style.NumberFormat.Format;
        return $"{cell.Address.ColumnLetter}={value}{(string.IsNullOrEmpty(format) || format == "General" ? "" : $" [{format}]")}{(cell.Style.Font.Bold ? " [bold]" : "")}";
    }

    // ---------- the current time ----------

    public static DateTime EgyptNow => TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, TimeZoneInfo.FindSystemTimeZoneById("Egypt Standard Time"));

    // Times of the last few minutes are "when this page was made", and change on every run
    private static string Now(string text)
    {
        var now = EgyptNow;
        text = Moment().Replace(text, m =>
        {
            var written = m.Groups[1].Success ? m.Value : $"{m.Groups[4].Value}-{m.Groups[3].Value}-{m.Groups[2].Value} {m.Groups[5].Value}";
            return DateTime.TryParseExact(written, "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time)
                && Math.Abs((now - time).TotalMinutes) < 15 ? "{now}" : m.Value;
        });
        foreach (var culture in new[] { "en-GB", "ar-EG" })
        {
            var c = new CultureInfo(culture);
            c.DateTimeFormat.Calendar = new GregorianCalendar();
            text = text.Replace(now.ToString("dddd, d MMMM yyyy", c), "{today}");
        }
        return text;
    }

    /// <summary>For pages opened without dates: their default range moves with the calendar.</summary>
    public static string WithRelativeDates(string text)
    {
        foreach (var days in new[] { 0, 6, 29 })
            text = text.Replace(EgyptNow.AddDays(-days).ToString("yyyy-MM-dd"), days == 0 ? "{today}" : $"{{today-{days}}}");
        return text;
    }

    [GeneratedRegex(@"\s+")] private static partial Regex WhiteSpace();
    [GeneratedRegex(@"\\u([0-9a-fA-F]{4})")] private static partial Regex Escaped();
    [GeneratedRegex(@"\?v=[^""&]+")] private static partial Regex Version();
    [GeneratedRegex(@"(?<=\?[^ ]*=)@")] private static partial Regex AtSign();   // in a link, "@" and "%40" are the same
    [GeneratedRegex(@"_\d{8}_\d{4}(?=\.xlsx)")] private static partial Regex FileStamp();
    [GeneratedRegex(@"(\d{4}-\d{2}-\d{2} \d{2}:\d{2})|(\d{2})/(\d{2})/(\d{4}) · (\d{2}:\d{2})")] private static partial Regex Moment();
}
