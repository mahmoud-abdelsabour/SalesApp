using System.Text;
using System.Text.RegularExpressions;
using Dukkan.Data;
using Dukkan.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Dukkan.Tests.Database;

/// <summary>
/// The tables and the starting data. Like the rule tests, they use the app's own classes, on a temporary database.
/// </summary>
[Collection(nameof(Rules.Shop))]   // both set the database for the whole process
public sealed partial class SchemaTests : IDisposable
{
    private readonly TestDatabase database = new("Schema");

    public SchemaTests() => AppHost.ConnectionString = database.ConnectionString;   // never the real one

    public void Dispose() => database.Drop();

    /// <summary>The other tests create their databases from this script.</summary>
    [Fact]
    public void Tables_are_unchanged()
    {
        using var db = new AppDbContext();
        Approved.Check("Database", "tables", db.Database.GenerateCreateScript());
    }

    [Fact]
    public void Every_change_to_the_tables_has_a_migration()
    {
        using var db = new AppDbContext();
        Assert.SkipUnless(db.Database.GetMigrations().Any(), "There are no migrations yet.");
        Assert.False(db.Database.HasPendingModelChanges(), "The classes in Dukkan.Data/Entities changed: add a migration (Add-Migration).");
    }

    [Fact]
    public void New_database_gets_the_starting_data()
    {
        database.CreateEmpty();
        using (var db = new AppDbContext()) db.Database.EnsureCreated();
        Approved.Check("Database", "starting-data", Contents());

        using (var db = new AppDbContext()) db.Database.EnsureCreated();   // like a second Update-Database
        Assert.Equal(3, database.Value<int>("SELECT COUNT(*) FROM Roles"));
    }

    private string Contents()
    {
        var text = new StringBuilder();
        void Add(string title, string sql)
        {
            text.AppendLine(title);
            foreach (var row in database.Rows(sql))
                text.AppendLine("  " + Ids().Replace(string.Join(" | ", row.Values.Select(v => v == null ? "-" : Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture))), "{id}"));
        }
        Add("Roles", "SELECT NameEn, NameAr, Description, IsSystem, CreatedBy, IsDeleted, (SELECT COUNT(*) FROM RolePermissions p WHERE p.RoleId = r.Id) Permissions FROM Roles r ORDER BY Id");
        Add("Permissions", "SELECT r.NameEn, p.Permission FROM RolePermissions p JOIN Roles r ON r.Id = p.RoleId ORDER BY p.Id");
        Add("Users", "SELECT Username, FullName, Email, IsActive, LEFT(PasswordEncrypted, 14) Password, r.NameEn FROM Users u JOIN Roles r ON r.Id = u.RoleId");
        Add("Settings", "SELECT [Key], Value FROM AppSettings ORDER BY Id");
        Add("Categories", "SELECT NameEn, NameAr, Description FROM Categories ORDER BY Id");
        Add("Products", "SELECT p.NameEn, p.NameAr, p.Barcode, c.NameEn Category, Price, CostPrice, StockQuantity, p.Description FROM Products p JOIN Categories c ON c.Id = p.CategoryId ORDER BY p.Id");
        Add("Customers", "SELECT FullName, Phone, Email, Address FROM Customers ORDER BY Id");
        Add("Log", "SELECT Action, EntityType, ParentType, Label, UserName, Changes, IpAddress, Url FROM AuditLogs ORDER BY Id");
        Add("Not stamped by the system", "SELECT NameEn FROM Products WHERE CreatedBy <> '00000000-0000-0000-0000-000000000001' OR ModifiedOn IS NOT NULL OR ABS(DATEDIFF(minute, CreatedOn, GETUTCDATE())) > 5");
        return text.ToString();
    }

    [GeneratedRegex("[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}")] private static partial Regex Ids();
}
