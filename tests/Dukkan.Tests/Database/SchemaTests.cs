using System.Text.RegularExpressions;
using Dukkan.Tests.Infrastructure;

namespace Dukkan.Tests.Database;

public sealed class SchemaTests
{
    [Fact]
    public void Test_databases_have_every_migration()
    {
        var script = File.ReadAllText(Path.Combine(Paths.Tests, "Database", "schema.sql"));
        var migrations = Directory.GetFiles(Path.Combine(Paths.App, "Migrations"), "*.Designer.cs").Select(f => Path.GetFileName(f).Replace(".Designer.cs", ""));
        var missing = migrations.Where(m => !Regex.IsMatch(script, $"N'{m}'"));
        Assert.True(!missing.Any(), "Run tests/update-schema.ps1: schema.sql doesn't have " + string.Join(", ", missing));
    }
}
