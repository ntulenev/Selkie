using System.IO;
using System.Windows;
using Selkie.Persistence;
using Selkie.Presentation.ViewModels;

namespace Selkie.App.Views;

/// <summary>
/// Presents local development data with an explicit confirmation for operator SQL and table replacement.
/// </summary>
public partial class DatabaseWindow : Window
{
    internal DesktopDialogs Dialogs { get; init; } = new();

    internal DatabaseWindow(Window owner)
    {
        InitializeComponent();
        Owner = owner;
        WindowBounds.Fit(this);
        Engine.ItemsSource = new[] { "SQLite", "PostgreSQL", "SQL Server" }.Select(s => new Choice(s, s));
        Engine.SelectedIndex = 0;
        Closing += (_, e) => e.Cancel = !Body.IsEnabled;
        Closed += (_, _) => _db?.Dispose();
    }

    private void Browse(object sender, RoutedEventArgs e)
    {
        var picker = new Microsoft.Win32.OpenFileDialog { Filter = "SQLite|*.db;*.sqlite;*.sqlite3|All files|*.*" };
        if (!Dialogs.Pick(this, picker)) return;
        Engine.SelectedIndex = 0;
        Connection.Password = picker.FileName;
        Status.Text = $"Selected {picker.FileName}. Click Connect.";
    }

    private async void Connect(object sender, RoutedEventArgs e)
    {
        var engine = ((Choice)Engine.SelectedItem).Value;
        var address = Connection.Password;
        Connection.Clear();
        if (string.IsNullOrWhiteSpace(address)) { Status.Text = "Choose a file or paste a connection string."; return; }
        Body.IsEnabled = false;
        try
        {
            _db?.Dispose();
            _db = null;
            Tables.ItemsSource = Result.ItemsSource = null;
            var db = await Task.Run(() => new DevelopmentDatabase(engine, address));
            _db = db;
            await RefreshTables(db);
            Title = $"Development database · {db.Target}";
            Status.Text = "Connected. Browse a table or review a query.";
        }
        catch (Exception ex) { Status.Text = ex.GetBaseException().Message; }
        finally { Body.IsEnabled = true; }
    }

    private async Task RefreshTables(DevelopmentDatabase db)
    {
        var current = Tables.SelectedItem;
        var names = await Task.Run(db.Tables);
        Tables.ItemsSource = names.Select(s => new Choice(s, s));
        Tables.SelectedItem = current;
        if (Tables.SelectedIndex < 0) Tables.SelectedIndex = 0;
    }

    private void BrowseTable(object sender, RoutedEventArgs e)
    {
        if (Tables.SelectedItem is Choice table) Query("SELECT * FROM " + table.Value);
    }

    private void Relations(object sender, RoutedEventArgs e)
    {
        if (_db != null) Query(_db.Relationships);
    }

    private void RunQuery(object sender, RoutedEventArgs e)
    {
        if (_db != null && Confirm($"Run all SQL shown in the editor on {_db.Target}? It may change or delete data."))
            Query(Sql.Text);
    }

    private bool Confirm(string message) => Dialogs.Confirm(this, message, "Confirm database change",
        MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes;

    private async void Query(string sql)
    {
        if (_db is not { } db) return;
        Body.IsEnabled = false;
        try
        {
            var data = await Task.Run(() => db.Query(sql));
            if (data.Rows.Count > DevelopmentDatabase.RowLimit) data.Rows.RemoveAt(DevelopmentDatabase.RowLimit);
            Result.ItemsSource = data.DefaultView;
            Status.Text = $"{data.Rows.Count} rows · first result only · limit 1,000";
            await RefreshTables(db);
        }
        catch (Exception ex) { Status.Text = ex.GetBaseException().Message; }
        finally { Body.IsEnabled = true; }
    }

    private async void Snapshot(object sender, RoutedEventArgs e)
    {
        if (_db is not { } db || Tables.SelectedItem is not Choice table) return;
        Body.IsEnabled = false;
        try
        {
            await Task.Run(() => db.Capture(table.Value));
            Status.Text = $"Captured {table.Value}. Closing or reconnecting discards this snapshot.";
        }
        catch (Exception ex) { Status.Text = ex.GetBaseException().Message; }
        finally { Body.IsEnabled = true; }
    }

    private async void Restore(object sender, RoutedEventArgs e)
    {
        if (_db is not { SnapshotTable: { } table } db) { Status.Text = "Capture a table first."; return; }
        if (!Confirm($"Delete all current rows and reinsert the snapshot of {table} on {db.Target}? " +
            "Cascades and triggers may also change other tables.")) return;
        Body.IsEnabled = false;
        try { await Task.Run(db.Restore); Result.ItemsSource = null; Status.Text = $"Restored {table}."; }
        catch (Exception ex) { Status.Text = ex.GetBaseException().Message; }
        finally { Body.IsEnabled = true; }
    }

    private async void Migration(object sender, RoutedEventArgs e)
    {
        var picker = new Microsoft.Win32.OpenFileDialog { Filter = "SQL migration|*.sql" };
        if (!Dialogs.Pick(this, picker)) return;
        var path = picker.FileName;
        Body.IsEnabled = false;
        try
        {
            Sql.Text = await Task.Run(() =>
            {
                using var stream = File.OpenRead(path);
                if (stream.Length > MaxScript) throw new IOException("Choose a script under 1 MiB.");
                using var reader = new StreamReader(stream);
                return reader.ReadToEnd();
            });
            Status.Text = "Review the migration before running it.";
        }
        catch (Exception ex) { Status.Text = ex.Message; }
        finally { Body.IsEnabled = true; }
    }

    private void Sample(object sender, RoutedEventArgs e)
    {
        Sql.Text = "CREATE TABLE demo_orders (id INT PRIMARY KEY, customer VARCHAR(80), total DECIMAL(10,2));\n" +
            "INSERT INTO demo_orders VALUES\n" + string.Join(",\n", Enumerable.Range(1, SampleCount)
                .Select(i => $"({i}, 'Customer {i}', {Random.Shared.Next(MinTotal, MaxTotal)})")) + ";";
    }

    private const int MinTotal = 15;
    private const int MaxTotal = 5000;
    private const int SampleCount = 25;
    private const int MaxScript = 1024 * 1024;
    private DevelopmentDatabase? _db;
}
