using System.Reflection;
using Microsoft.Data.SqlClient;

namespace Dukkan.Tests.Infrastructure;

/// <summary>A temporary database. It can only be named DukkanTests_..., so a real one is never touched.</summary>
public sealed class TestDatabase
{
    public const string Server = ".";
    private const string Prefix = "DukkanTests_";

    public string Name { get; }

    public TestDatabase(string name)
    {
        if (!name.All(char.IsLetter)) throw new ArgumentException("Letters only.", nameof(name));
        Name = Prefix + name;
    }

    public string ConnectionString => $"Data Source={Server};Initial Catalog={Name};Integrated Security=True;MultipleActiveResultSets=True";

    // Beside the tests, not on SQL Server's own drive
    private static string Folder => Directory.CreateDirectory(Path.Combine(Paths.Temp, "databases")).FullName;
    private string DataFile => Path.Combine(Folder, Name + ".mdf");
    private string LogFile => Path.Combine(Folder, Name + "_log.ldf");

    // ---------- life ----------

    public void Create()
    {
        Drop();
        Master($"CREATE DATABASE [{Name}] ON (NAME = data, FILENAME = '{DataFile}') LOG ON (NAME = log, FILENAME = '{LogFile}') COLLATE SQL_Latin1_General_CP1_CI_AS; ALTER DATABASE [{Name}] SET READ_COMMITTED_SNAPSHOT ON");
        SaveDiskWork();
        Execute(File.ReadAllText(Path.Combine(Paths.Tests, "Database", "schema.sql")));
    }

    public void Restore(string backup)
    {
        Drop();
        using var master = Open("master");
        var moves = new List<string>();
        using (var files = Command(master, "RESTORE FILELISTONLY FROM DISK = @backup", new { backup }).ExecuteReader())
            while (files.Read())
                moves.Add($"MOVE N'{files["LogicalName"]}' TO N'{((string)files["Type"] == "L" ? LogFile : DataFile)}'");
        Command(master, $"RESTORE DATABASE [{Name}] FROM DISK = @backup WITH {string.Join(", ", moves)}", new { backup }).ExecuteNonQuery();
        SaveDiskWork();
    }

    // Nothing here has to survive a power cut. Waiting for every write to reach a slow disk only costs time.
    private void SaveDiskWork() => Master($"ALTER DATABASE [{Name}] SET RECOVERY SIMPLE; ALTER DATABASE [{Name}] SET DELAYED_DURABILITY = FORCED");

    public void Drop()
    {
        SqlConnection.ClearAllPools();
        Master($"IF DB_ID('{Name}') IS NOT NULL BEGIN ALTER DATABASE [{Name}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{Name}] END");
    }

    // ---------- reading and writing ----------

    public int Execute(string sql, object values = null)
    {
        using var connection = Open(Name);
        return Command(connection, sql, values).ExecuteNonQuery();
    }

    public T Value<T>(string sql, object values = null)
    {
        using var connection = Open(Name);
        var value = Command(connection, sql, values).ExecuteScalar();
        return value is null or DBNull ? default : (T)value;
    }

    public List<Dictionary<string, object>> Rows(string sql, object values = null)
    {
        using var connection = Open(Name);
        using var reader = Command(connection, sql, values).ExecuteReader();
        var rows = new List<Dictionary<string, object>>();
        while (reader.Read())
            rows.Add(Enumerable.Range(0, reader.FieldCount).ToDictionary(reader.GetName, i => reader.IsDBNull(i) ? null : reader.GetValue(i)));
        return rows;
    }

    public Dictionary<string, object> Row(string sql, object values = null) => Rows(sql, values).Single();

    /// <summary>Adds a row; the properties of <paramref name="row"/> are its columns.</summary>
    public void Insert(string table, object row)
    {
        var columns = row.GetType().GetProperties().Select(p => p.Name).ToList();
        Execute($"INSERT INTO [{table}] ([{string.Join("], [", columns)}]) VALUES (@{string.Join(", @", columns)})", row);
    }

    private static void Master(string sql)
    {
        using var connection = Open("master");
        Command(connection, sql).ExecuteNonQuery();
    }

    private static SqlConnection Open(string database)
    {
        var connection = new SqlConnection($"Data Source={Server};Initial Catalog={database};Integrated Security=True;TrustServerCertificate=True");
        connection.Open();
        return connection;
    }

    private static SqlCommand Command(SqlConnection connection, string sql, object values = null)
    {
        var command = new SqlCommand(sql, connection) { CommandTimeout = 120 };
        foreach (var p in values?.GetType().GetProperties() ?? Array.Empty<PropertyInfo>())
            command.Parameters.AddWithValue("@" + p.Name, p.GetValue(values) ?? DBNull.Value);
        return command;
    }
}
