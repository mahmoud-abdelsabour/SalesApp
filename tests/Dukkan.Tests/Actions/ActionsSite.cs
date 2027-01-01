using System.Text.RegularExpressions;
using Dukkan.Tests.Infrastructure;

namespace Dukkan.Tests.Actions;

/// <summary>The small shop, for tests that change things. Each test adds the records it works on, so the order doesn't matter.</summary>
public sealed partial class ActionsSite() : Site("Actions")
{
    protected override void Fill(TestDatabase db)
    {
        db.Create();
        TestData.Fill(db);
        foreach (var n in Enumerable.Range(1, 8)) TestData.AddUser(db, "seller" + (char)('a' + n), TestData.CashierRole);
        TestData.OpenShifts(db);

        // for AuditTests.Old_activity_is_deleted: a limit set long ago, and activity on both sides of it
        db.Insert("AppSettings", new { Id = Guid.NewGuid(), Key = "ActivityMonths", Value = "24", CreatedOn = new DateTime(2020, 1, 1), CreatedBy = TestData.Admin, IsDeleted = false });
        foreach (var months in new[] { 60, 30, 25, 23 })
            db.Insert("AuditLogs", new { Id = Guid.NewGuid(), OccurredOn = DateTime.UtcNow.AddMonths(-months), RequestId = Guid.NewGuid(), UserName = $"{months} months ago", Action = "Login" });
    }

    // ---------- the audit log ----------

    private DateTime mark;

    public void MarkAudit() => mark = Db.Value<DateTime>("SELECT ISNULL(MAX(OccurredOn), '2000-01-01') FROM AuditLogs");

    /// <summary>What was recorded since <see cref="MarkAudit"/>, as text; ids and invoice numbers are replaced because they are new every time.</summary>
    public string AuditSinceMark(Guid user)
    {
        var lines = Db.Rows("SELECT Action, EntityType, ParentType, Label, UserName, Changes, Url FROM AuditLogs WHERE OccurredOn > @mark AND UserId = @user", new { mark, user })
            .Select(r => $"{r["Action"]} {r["EntityType"]}{(r["ParentType"] == null ? "" : " of " + r["ParentType"])} '{r["Label"]}' by {r["UserName"]} at {r["Url"]}\n    {r["Changes"]}")
            .Select(l => Ids().Replace(Numbers().Replace(Dates().Replace(l, "{time}"), "{invoice number}"), "{id}").TrimEnd())
            .Order(StringComparer.Ordinal);
        return string.Join("\n", lines);
    }

    [GeneratedRegex("[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}")] private static partial Regex Ids();
    [GeneratedRegex(@"(?:INV|SH)-\d{8}-\d{4}")] private static partial Regex Numbers();
    [GeneratedRegex(@"\d{4}-\d{2}-\d{2}[T ]\d{2}:\d{2}(:\d{2}(\.\d+)?)?")] private static partial Regex Dates();
}

[CollectionDefinition(nameof(ActionsSite))]
public sealed class ActionsCollection : ICollectionFixture<ActionsSite>;
