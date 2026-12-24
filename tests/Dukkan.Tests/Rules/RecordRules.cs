using System.Data.SqlTypes;
using Dukkan.Data.Helpers;
using Dukkan.Data.Security;
using Microsoft.EntityFrameworkCore;

namespace Dukkan.Tests.Rules;

/// <summary>What holds for every record, whichever page changes it.</summary>
[Collection(nameof(Shop))]
public sealed class RecordRules(Shop shop)
{
    [Fact]
    public void Deleting_only_hides_a_record()
    {
        var id = shop.Product("Hidden", 1m);
        using (var db = shop.Open())
        {
            db.Products.Remove(db.Products.Single(p => p.Id == id));
            db.SaveChanges();
        }

        using var after = shop.Open();
        bool Found() => after.Products.AsNoTracking().Any(p => p.Id == id);
        Assert.False(Found());
        using (after.IncludeDeleted())
        {
            Assert.True(Found());
            using (after.IncludeDeleted()) Assert.True(Found());
            Assert.True(Found());   // still inside the outer one
        }
        Assert.False(Found());

        var row = shop.Db.Row("SELECT IsDeleted, DeletedOn, DeletedBy FROM Products WHERE Id = @id", new { id });
        Assert.Equal((true, CurrentUser.SystemId), ((bool)row["IsDeleted"], (Guid)row["DeletedBy"]));
        Assert.InRange((DateTime)row["DeletedOn"], DateTime.UtcNow.AddMinutes(-1), DateTime.UtcNow.AddMinutes(1));
    }

    [Fact]
    public void Who_added_a_record_and_when_never_changes()
    {
        var id = shop.Product("Stamped", 1m);
        var before = shop.Db.Row("SELECT CreatedOn, CreatedBy, ModifiedOn FROM Products WHERE Id = @id", new { id });
        Assert.Null(before["ModifiedOn"]);
        using (var db = shop.Open())
        {
            var product = db.Products.Single(p => p.Id == id);
            (product.Price, product.CreatedOn, product.CreatedBy) = (2m, DateTime.UtcNow, Guid.NewGuid());
            db.SaveChanges();
        }
        var after = shop.Db.Row("SELECT CreatedOn, CreatedBy, ModifiedOn, ModifiedBy, Price FROM Products WHERE Id = @id", new { id });
        Assert.Equal((before["CreatedOn"], before["CreatedBy"], CurrentUser.SystemId, 2m), (after["CreatedOn"], after["CreatedBy"], (Guid)after["ModifiedBy"], (decimal)after["Price"]));
        Assert.NotNull(after["ModifiedOn"]);
    }

    [Fact]
    public void New_ids_follow_each_other_in_the_database_order()
    {
        var ids = Enumerable.Range(0, 5000).Select(_ => SequentialGuid.NewGuid()).ToList();
        Assert.Equal(ids, ids.OrderBy(id => new SqlGuid(id)));   // SqlGuid compares the way SQL Server does

        var together = new System.Collections.Concurrent.ConcurrentBag<Guid>();
        Parallel.For(0, 5000, _ => together.Add(SequentialGuid.NewGuid()));
        Assert.Equal(5000, together.Distinct().Count());
    }

    // Egypt is 2 hours ahead of UTC, 3 in summer (from the last Friday of April to the last Thursday of October)
    [Theory]
    [InlineData("2026-01-15 22:00", "2026-01-16 00:00")]
    [InlineData("2026-07-15 21:00", "2026-07-16 00:00")]
    [InlineData("2026-04-23 21:59", "2026-04-23 23:59")]
    [InlineData("2026-04-23 22:00", "2026-04-24 01:00")]   // the clock jumps over the first hour of the day
    public void Times_are_shown_in_Egypt_time(string utc, string egypt)
    {
        Assert.Equal(DateTime.Parse(egypt), AppTime.ToLocal(DateTime.Parse(utc)));
        Assert.Equal(DateTime.Parse(utc), AppTime.ToUtc(DateTime.Parse(egypt)));
    }

    [Fact]
    public void Day_without_a_first_hour_starts_when_the_clock_jumps() =>
        Assert.Equal(new DateTime(2026, 4, 23, 22, 0, 0), AppTime.ToUtc(new DateTime(2026, 4, 24)));

    [Fact]
    public void Password_is_kept_only_as_a_salted_hash()
    {
        string first = PasswordHelper.Hash("Secret1"), second = PasswordHelper.Hash("Secret1");
        Assert.NotEqual(first, second);
        Assert.DoesNotContain("Secret1", first);
        Assert.True(PasswordHelper.Verify("Secret1", first) && PasswordHelper.Verify("Secret1", second));
        foreach (var wrong in new[] { "secret1", "Secret1 ", "", null }) Assert.False(PasswordHelper.Verify(wrong, first));
        foreach (var damaged in new[] { null, "", "PBKDF2$", "PBKDF2$x$y$z", "PBKDF2$1000$not base64$AAAA", first[..^4] }) Assert.False(PasswordHelper.Verify("Secret1", damaged));
        Assert.False(PasswordHelper.NeedsUpgrade(first));
    }

    [Fact]
    public void Every_permission_is_listed_once_with_both_names()
    {
        var constants = typeof(Permissions).GetFields().Where(f => f.IsLiteral && !f.Name.StartsWith("Group")).Select(f => (string)f.GetRawConstantValue()).ToList();
        Assert.Equal(constants.Order(), Permissions.All.Select(p => p.Key).Order());
        Assert.All(Permissions.All, p => Assert.False(string.IsNullOrWhiteSpace(p.NameEn) || string.IsNullOrWhiteSpace(p.NameAr)));
        Assert.All(Permissions.Implies, rule => Assert.True(Permissions.IsKnown(rule.Key) && Permissions.IsKnown(rule.Value)));
        Assert.DoesNotContain(Permissions.StoreManagerDefaults, key => Permissions.All.Single(p => p.Key == key).Group == Permissions.GroupAdmin);
        Assert.All(Permissions.CashierDefaults, key => Assert.True(Permissions.IsKnown(key)));
    }
}
