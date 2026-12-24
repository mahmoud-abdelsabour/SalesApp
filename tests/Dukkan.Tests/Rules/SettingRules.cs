using Dukkan.Data;
using Dukkan.Data.Auditing;
using Dukkan.Data.Helpers;
using Dukkan.Services;

namespace Dukkan.Tests.Rules;

[Collection(nameof(Shop))]
public sealed class SettingRules(Shop shop)
{
    private void Set(string key, string value, DateTime? changedOn = null)
    {
        shop.Db.Execute("DELETE AppSettings WHERE [Key] = @key", new { key });
        if (value != null)
            shop.Db.Insert("AppSettings", new { Id = Guid.NewGuid(), Key = key, Value = value, CreatedOn = changedOn ?? DateTime.UtcNow, CreatedBy = Guid.NewGuid(), IsDeleted = false });
    }

    [Theory]
    [InlineData("08:00", "17:00", "8-16")]
    [InlineData("10:00", "02:00", "0-1 10-23")]    // closes after midnight
    [InlineData("08:00", "00:00", "8-23")]         // closes at midnight
    [InlineData("09:00", "09:00", "0-23")]         // the same hour twice: open all day
    [InlineData(null, null, "8-23")]               // not chosen yet
    [InlineData("25:00", "nonsense", "8-23")]      // damaged
    public void Shop_is_open_between_its_hours(string opens, string closes, string open)
    {
        Set("ShopOpensAt", opens);
        Set("ShopClosesAt", closes);
        var expected = open.Split(' ').Select(r => r.Split('-').Select(int.Parse).ToArray()).SelectMany(r => Enumerable.Range(r[0], r[1] - r[0] + 1));
        Assert.Equal(expected, shop.Use(db => { var settings = new SettingsService(db); return Enumerable.Range(0, 24).Where(settings.IsOpen).ToList(); }));
    }

    [Theory, InlineData("25", 25), InlineData("0", 0), InlineData("-1", 10), InlineData("many", 10), InlineData(null, 10)]
    public void Low_stock_level_falls_back_to_10_when_damaged(string stored, int level)
    {
        Set("LowStockThreshold", stored);
        Assert.Equal(level, shop.Use(db => new SettingsService(db).GetLowStockThreshold()));
    }

    // ---------- deleting old activity ----------

    private static Func<CancellationToken, Task> clean;

    // The app hands this work to the website once a day; here it is kept, to run it whenever a test needs it
    private Func<CancellationToken, Task> Clean()
    {
        if (clean != null) return clean;
        using (shop.Open()) { }   // chooses the database
        AppHost.RunInBackground = work => clean = work;
        try { Audit.Log("Test"); }
        finally { AppHost.RunInBackground = null; }
        return clean;
    }

    private async Task<string[]> LeftAfterCleaning(string months, int changedDaysAgo)
    {
        shop.Db.Execute("DELETE AuditLogs");
        Set("ActivityMonths", months, DateTime.UtcNow.AddDays(-changedDaysAgo));
        var limit = AppTime.ToUtc(AppTime.Now.Date.AddMonths(-6));   // six months ago, when the day began in Egypt
        foreach (var (name, when) in new[] { ("second before", limit.AddSeconds(-1)), ("on the limit", limit), ("ancient", limit.AddYears(-20)), ("today", DateTime.UtcNow) })
            shop.Db.Insert("AuditLogs", new { Id = Guid.NewGuid(), OccurredOn = when, RequestId = Guid.NewGuid(), UserName = name, Action = "Login" });

        var work = Clean();
        shop.Db.Execute("DELETE AuditLogs WHERE Action = 'Test'");
        using (shop.Open()) { }
        await work(TestContext.Current.CancellationToken);
        return shop.Db.Rows("SELECT UserName FROM AuditLogs WHERE Action <> 'Cleanup' ORDER BY OccurredOn").Select(r => (string)r["UserName"]).ToArray();
    }

    [Fact]
    public async Task Activity_older_than_the_limit_is_deleted_to_the_day()
    {
        Assert.Equal(new[] { "on the limit", "today" }, await LeftAfterCleaning("6", changedDaysAgo: 2));
        var trace = (string)shop.Db.Row("SELECT Label FROM AuditLogs WHERE Action = 'Cleanup'")["Label"];
        Assert.Equal("2|" + AppTime.Now.Date.AddMonths(-6).ToString("yyyy-MM-dd"), trace);
    }

    [Fact]
    public async Task New_limit_counts_from_the_next_day() =>   // a mistyped one can still be corrected
        Assert.Equal(new[] { "ancient", "second before", "on the limit", "today" }, await LeftAfterCleaning("6", changedDaysAgo: 0));

    [Theory, InlineData("0"), InlineData("2"), InlineData("121"), InlineData("-6"), InlineData("six"), InlineData(null)]
    public async Task Nothing_is_deleted_without_a_valid_limit(string months) =>
        Assert.Equal(4, (await LeftAfterCleaning(months, changedDaysAgo: 2)).Length);
}
