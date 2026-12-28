using System.Reflection;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;

namespace Dukkan.Tests.Infrastructure;

/// <summary>A temporary database. It can only be named DukkanTests_..., so a real one is never touched.</summary>
public sealed class TestDatabase
{
    /// <summary>The SQL Server to use: the one on this computer, or the one named in DUKKAN_SQL.</summary>
    private static readonly string Server = Environment.GetEnvironmentVariable("DUKKAN_SQL") ?? ".";
    private const string Prefix = "DukkanTests_";

    public string Name { get; }

    public TestDatabase(string name)
    {
        if (!name.All(char.IsLetter)) throw new ArgumentException("Letters only.", nameof(name));
        Name = Prefix + name;
    }

    public string ConnectionString => $"Data Source={Server};Initial Catalog={Name};Integrated Security=True;MultipleActiveResultSets=True;TrustServerCertificate=True";

    // Beside the tests, not on SQL Server's own drive
    private static string Folder => Directory.CreateDirectory(Path.Combine(Paths.Temp, "databases")).FullName;
    private string DataFile => Path.Combine(Folder, Name + ".mdf");
    private string LogFile => Path.Combine(Folder, Name + "_log.ldf");

    // ---------- life ----------

    public void Create()
    {
        CreateEmpty();
        RunScript(File.ReadAllText(Path.Combine(Paths.Tests, "Approved", "Database", "tables.txt")));
    }

    /// <summary>A script in parts, separated by GO.</summary>
    public void RunScript(string script)
    {
        foreach (var batch in Regex.Split(script, @"^GO\s*$", RegexOptions.Multiline).Where(b => b.Trim() != ""))
            Execute(batch);
    }

    /// <summary>A database without tables.</summary>
    public void CreateEmpty()
    {
        Drop();
        Master($"CREATE DATABASE [{Name}] ON (NAME = data, FILENAME = '{DataFile}') LOG ON (NAME = log, FILENAME = '{LogFile}') COLLATE SQL_Latin1_General_CP1_CI_AS; ALTER DATABASE [{Name}] SET READ_COMMITTED_SNAPSHOT ON");
        SaveDiskWork();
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

    /// <summary>Someone else's change that isn't finished yet, to test two people saving at the same moment.</summary>
    public OpenChange Begin(string sql, object values = null)
    {
        var connection = Open(Name);
        var transaction = connection.BeginTransaction();
        var command = Command(connection, sql, values);
        command.Transaction = transaction;
        command.ExecuteNonQuery();
        return new OpenChange(connection, transaction);
    }

    public sealed class OpenChange(SqlConnection connection, SqlTransaction transaction) : IDisposable
    {
        /// <summary>Finishes the change once the app is waiting for it.</summary>
        public async Task CommitWhenAwaited()
        {
            using var waiting = new SqlCommand("SELECT COUNT(*) FROM sys.dm_exec_requests WHERE blocking_session_id = @@SPID", connection, transaction);
            for (int i = 0; i < 200; i++)
            {
                if ((int)waiting.ExecuteScalar() > 0)
                {
                    transaction.Commit();
                    return;
                }
                await Task.Delay(50);
            }
            throw new TimeoutException("The app never waited for this change, so the two didn't meet.");
        }

        public void Dispose()
        {
            transaction.Dispose();   // undone unless it was finished
            connection.Dispose();
        }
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
