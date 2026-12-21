using System.Data;
using System.Data.Common;
using Microsoft.Data.SqlClient;
using Microsoft.Data.Sqlite;
using Npgsql;

namespace Selkie.Persistence;

/// <summary>
/// Runs explicit local development queries. A snapshot belongs to one open connection and one table.
/// </summary>
public sealed class DevelopmentDatabase : IDisposable
{
    /// <summary>
    /// Connects to an existing development database without persisting credentials.
    /// </summary>
    /// <param name="engine">
    /// PostgreSQL, SQL Server or SQLite.
    /// </param>
    /// <param name="address">
    /// Connection string or SQLite path supplied by the operator.
    /// </param>
    public DevelopmentDatabase(string engine, string address)
    {
        _engine = engine;
        _connection = engine switch
        {
            "SQLite" => new SqliteConnection(new SqliteConnectionStringBuilder
            {
                DataSource = Path.GetFullPath(address), Mode = SqliteOpenMode.ReadWrite, Pooling = false
            }.ToString()),
            "PostgreSQL" => new NpgsqlConnection(new NpgsqlConnectionStringBuilder(address) { Pooling = false }.ToString()),
            "SQL Server" => new SqlConnection(new SqlConnectionStringBuilder(address) { Pooling = false }.ToString()),
            _ => throw new ArgumentException("Choose a supported database.")
        };
        try { _connection.Open(); }
        catch { _connection.Dispose(); throw; }
    }

    /// <summary>
    /// Lists quoted names that can be used without interpolating user-controlled identifiers.
    /// </summary>
    public string[] Tables()
    {
        var query = _engine switch
        {
            "SQLite" => "SELECT '', name FROM sqlite_schema WHERE type='table' AND name NOT LIKE 'sqlite_%'",
            "PostgreSQL" => "SELECT table_schema,table_name FROM information_schema.tables " +
                "WHERE table_type='BASE TABLE' AND table_schema NOT IN ('pg_catalog','information_schema')",
            _ => "SELECT TABLE_SCHEMA,TABLE_NAME FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_TYPE='BASE TABLE'"
        };
        var rows = Query(query);
        _tables = rows.Rows.Cast<DataRow>().Select(r =>
            (r[0].ToString() == "" ? "" : Quote((string)r[0]) + ".") + Quote((string)r[1])).Order().ToArray();
        return _tables.ToArray();
    }

    /// <summary>
    /// Shows a bounded first result set from a reviewed statement or migration.
    /// </summary>
    /// <param name="sql">
    /// SQL confirmed by the operator.
    /// </param>
    public DataTable Query(string sql)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sql);
        using var command = _connection.CreateCommand();
        command.CommandText = sql;
        command.CommandTimeout = TimeoutSeconds;
        using var reader = command.ExecuteReader();
        var result = new DataTable();
        for (var index = 0; index < reader.FieldCount; index++)
        {
            var name = reader.GetName(index);
            if (string.IsNullOrWhiteSpace(name)) name = $"Column {index + 1}";
            while (result.Columns.Contains(name)) name += "_";
            result.Columns.Add(name, typeof(object));
        }
        long bytes = 0;
        while (result.Rows.Count <= RowLimit && reader.Read())
        {
            var values = new object[reader.FieldCount];
            reader.GetValues(values);
            foreach (var value in values)
                bytes += value switch { byte[] blob => blob.Length, string s => s.Length * sizeof(char), _ => CellCost };
            if (bytes > ByteLimit) throw new InvalidOperationException("Result exceeds 8 MiB. Narrow the query.");
            result.Rows.Add(values);
        }
        return result;
    }

    /// <summary>
    /// Stores all rows from a small table, refusing partial snapshots.
    /// </summary>
    /// <param name="table">
    /// Exact entry returned by the schema browser.
    /// </param>
    public void Capture(string table)
    {
        if (!_tables.Contains(table)) throw new ArgumentException("Select a table first.");
        var copy = Query("SELECT * FROM " + table);
        if (copy.Rows.Count > RowLimit) throw new InvalidOperationException("Snapshot limit is 1,000 rows.");
        _snapshot = copy;
        SnapshotTable = table;
    }

    /// <summary>
    /// Replaces the captured table rows in one transaction. Schema and constraint failures roll it back.
    /// </summary>
    public void Restore()
    {
        if (_snapshot == null || SnapshotTable == null) throw new InvalidOperationException("Capture a table first.");
        using var transaction = _connection.BeginTransaction();
        using var command = _connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandTimeout = TimeoutSeconds;
        command.CommandText = "DELETE FROM " + SnapshotTable;
        command.ExecuteNonQuery();
        var columns = _snapshot.Columns.Cast<DataColumn>().Select(c => Quote(c.ColumnName));
        var names = Enumerable.Range(0, _snapshot.Columns.Count).Select(i => "@v" + i).ToArray();
        command.CommandText = $"INSERT INTO {SnapshotTable} ({string.Join(",", columns)}) VALUES ({string.Join(",", names)})";
        foreach (DataRow row in _snapshot.Rows)
        {
            command.Parameters.Clear();
            for (var i = 0; i < names.Length; i++)
            {
                var parameter = command.CreateParameter();
                parameter.ParameterName = names[i];
                parameter.Value = row[i];
                command.Parameters.Add(parameter);
            }
            command.ExecuteNonQuery();
        }
        transaction.Commit();
    }

    private string Quote(string name) => _engine == "SQL Server" ?
        "[" + name.Replace("]", "]]") + "]" : "\"" + name.Replace("\"", "\"\"") + "\"";

    /// <inheritdoc/>
    public void Dispose() => _connection.Dispose();

    public string Target => $"{_engine} · {_connection.DataSource} · {_connection.Database}";
    public string? SnapshotTable { get; private set; }
    public string Relationships => _engine == "SQLite" ?
        "SELECT s.name, f.* FROM sqlite_schema s JOIN pragma_foreign_key_list(s.name) f WHERE s.type='table'" :
        "SELECT * FROM INFORMATION_SCHEMA.REFERENTIAL_CONSTRAINTS";
    public const int RowLimit = 1000;
    private const int TimeoutSeconds = 30;
    private const long ByteLimit = 8 * 1024 * 1024;
    private const int CellCost = 32;
    private readonly string _engine;
    private readonly DbConnection _connection;
    private string[] _tables = [];
    private DataTable? _snapshot;
}
