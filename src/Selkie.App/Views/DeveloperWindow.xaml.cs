using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Selkie.Presentation.ViewModels;

namespace Selkie.App.Views;

/// <summary>
/// Hosts an explicit local command palette and a set of independent task snapshots.
/// </summary>
public partial class DeveloperWindow : Window
{
    internal DeveloperWindow(Window owner, BoardViewModel board)
    {
        InitializeComponent();
        Owner = owner;
        _root = board.Project!.Path.Value;
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
        Width = Math.Min(Width, SystemParameters.WorkArea.Width);
        PathLabel.Text = _root;
        Light.IsChecked = board.Workspace.Light;
        Stats.IsChecked = board.Workspace.ShowStats;
        _commands.Add(("PowerShell command", Terminal));
        _commands.Add(("Preview localhost", Preview));
        foreach (var task in board.Roadmap)
            _commands.Add(($"{task.Stage} · {task.Title}", () => Snapshot(task)));
        Search(this, null);
        if (board.Selected is { } selected)
        {
            Commands.SelectedItem = $"{selected.Stage} · {selected.Title}";
            Snapshot(selected);
        }
        else
            Open("Start", new MarkdownText
            {
                SourceText = "## Developer workspace\nChoose a task, a host command or a local browser preview."
            });
        Loaded += (_, _) => Filter.Focus();
        Closed += (_, _) =>
        {
            foreach (var tab in Tabs.Items.Cast<TabItem>()) DisposeTab(tab);
            board.Workspace.Light = Light.IsChecked == true;
            board.Workspace.ShowStats = Stats.IsChecked == true;
            board.SaveLayout();
        };
    }

    private void Snapshot(Selkie.Models.Board.WorkItem item)
    {
        if (Tabs.Items.OfType<TabItem>().FirstOrDefault(t => Equals(t.Tag, item.Id)) is { } current)
        {
            Tabs.SelectedItem = current;
            return;
        }
        var panel = new StackPanel { Margin = new Thickness(INSET) };
        panel.Children.Add(new TextBlock
        {
            Text = $"{item.Stage}   /   {item.Priority} priority   /   Attempt {item.Attempt}",
            Foreground = (Brush)FindResource("Accent")
        });
        panel.Children.Add(new TextBlock
        {
            Text = item.Title, TextWrapping = TextWrapping.Wrap, FontSize = HEADING, FontWeight = FontWeights.SemiBold,
            Foreground = (Brush)FindResource("Ink"), Margin = new Thickness(0, GAP, 0, INSET)
        });
        panel.Children.Add(new MarkdownText { SourceText = item.Description });
        panel.Children.Add(new Border
        {
            Background = (Brush)FindResource("EditorSurface"), Padding = new Thickness(INSET),
            CornerRadius = new CornerRadius(GAP), Margin = new Thickness(0, INSET, 0, 0),
            Child = new MarkdownText { SourceText = "### Result\n\n" + (item.Result ?? item.Reason ?? "Pending") }
        });
        Open(item.Title, new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto })
            .Tag = item.Id;
    }

    private void Search(object sender, TextChangedEventArgs? e)
    {
        Commands.ItemsSource = _commands.Where(c => c.Label.Contains(Filter.Text, StringComparison.OrdinalIgnoreCase))
            .Select(c => c.Label).ToList();
        Commands.SelectedIndex = 0;
    }

    private void Enter(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) Choose(sender, e);
    }

    private void Choose(object sender, RoutedEventArgs e)
    {
        if (Commands.SelectedIndex < 0) return;
        _commands.Where(c => c.Label.Contains(Filter.Text, StringComparison.OrdinalIgnoreCase))
            .ElementAt(Commands.SelectedIndex).Action();
    }

    private TabItem Open(string title, UIElement content)
    {
        var tab = new TabItem { Header = title[..Math.Min(title.Length, TITLE)], ToolTip = title, Content = content };
        Tabs.Items.Add(tab);
        Tabs.SelectedItem = tab;
        return tab;
    }

    private void Dismiss(object sender, RoutedEventArgs e)
    {
        if (Tabs.SelectedItem is not TabItem tab) return;
        DisposeTab(tab);
        Tabs.Items.Remove(tab);
    }

    private static void DisposeTab(TabItem tab)
    {
        if (tab.Tag is Action close) close();
    }

    private void Terminal()
    {
        var panel = new DockPanel();
        var input = new TextBox { ToolTip = "PowerShell command at project root" };
        var run = new Button { Content = "Run on host" };
        var output = new TextBox
        {
            IsReadOnly = true, FontFamily = new FontFamily("Consolas"), TextWrapping = TextWrapping.Wrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Text = "One command per process. No sandbox.\n"
        };
        DockPanel.SetDock(input, Dock.Top);
        DockPanel.SetDock(run, Dock.Top);
        panel.Children.Add(input);
        panel.Children.Add(run);
        panel.Children.Add(output);
        var lifetime = new CancellationTokenSource();
        Open("PowerShell", panel).Tag = (Action)lifetime.Cancel;
        input.KeyDown += (_, args) =>
        {
            if (args.Key != Key.Enter || !run.IsEnabled) return;
            args.Handled = true;
            run.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        };
        run.Click += async (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(input.Text)) return;
            run.IsEnabled = false;
            try
            {
                var shell = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
                var start = new ProcessStartInfo(shell)
                {
                    WorkingDirectory = _root, UseShellExecute = false, CreateNoWindow = true,
                    RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true
                };
                foreach (var arg in new[] { "-NoProfile", "-NonInteractive", "-Command", input.Text })
                    start.ArgumentList.Add(arg);
                output.AppendText($"> {input.Text}\n");
                using var process = Process.Start(start)!;
                process.StandardInput.Close();
                using var stop = lifetime.Token.Register(() =>
                {
                    try { if (!process.HasExited) process.Kill(true); }
                    catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
                    {
                        output.AppendText(ex.Message);
                    }
                });
                await Task.WhenAll(Read(process.StandardOutput), Read(process.StandardError));
                await process.WaitForExitAsync();
                output.AppendText($"Exit {process.ExitCode}\n");
            }
            catch (Exception error) { output.AppendText(error.Message + "\n"); }
            finally { run.IsEnabled = true; }
        };

        async Task Read(StreamReader reader)
        {
            var buffer = new char[BUFFER];
            while (await reader.ReadAsync(buffer.AsMemory(), lifetime.Token) is var length && length > 0)
            {
                output.AppendText(new string(buffer, 0, length));
                if (output.Text.Length > MAX_OUTPUT) output.Text = output.Text[^MAX_OUTPUT..];
                output.ScrollToEnd();
            }
        }
    }

    private void Preview()
    {
        var panel = new DockPanel();
        var address = new TextBox { Text = "http://localhost:5000/" };
        var open = new Button { Content = "Load local preview" };
        DockPanel.SetDock(address, Dock.Top);
        DockPanel.SetDock(open, Dock.Top);
        panel.Children.Add(address);
        panel.Children.Add(open);
        var web = new Microsoft.Web.WebView2.Wpf.WebView2();
        panel.Children.Add(web);
        Open("Preview", panel).Tag = (Action)web.Dispose;
        open.Click += async (_, _) =>
        {
            if (!Local(address.Text)) { MessageBox.Show(this, "Enter a loopback HTTP or HTTPS address."); return; }
            try
            {
                if (web.CoreWebView2 == null)
                {
                    var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                        "Selkie", "Preview");
                    var environment = await Microsoft.Web.WebView2.Core.CoreWebView2Environment.CreateAsync(null, folder);
                    await web.EnsureCoreWebView2Async(environment);
                    var browser = web.CoreWebView2 ?? throw new InvalidOperationException("Preview unavailable.");
                    browser.Settings.AreHostObjectsAllowed = false;
                    browser.Settings.IsWebMessageEnabled = false;
                    browser.NavigationStarting += (_, args) => args.Cancel = !Local(args.Uri);
                    browser.NewWindowRequested += (_, args) => args.Handled = true;
                    browser.DownloadStarting += (_, args) => args.Cancel = true;
                    browser.PermissionRequested += (_, args) =>
                        args.State = Microsoft.Web.WebView2.Core.CoreWebView2PermissionState.Deny;
                }
                web.CoreWebView2?.Navigate(address.Text);
            }
            catch (Exception ex) { if (IsLoaded) MessageBox.Show(this, ex.Message); }
        };
    }

    internal static bool Local(string address) => Uri.TryCreate(address, UriKind.Absolute, out var uri) &&
        uri.IsLoopback && uri.Scheme is "http" or "https" && uri.UserInfo.Length == 0;

    private const int BUFFER = 2048;
    private const int MAX_OUTPUT = 128000;
    private const int INSET = 18;
    private const int HEADING = 23;
    private const int GAP = 7;
    private const int TITLE = 25;
    private readonly List<(string Label, Action Action)> _commands = [];
    private readonly string _root;
}
