using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Selkie.App.Hosting;

namespace Selkie.App.Views;

/// <summary>
/// Hosts independent local terminal tabs without copying shell output into project memory.
/// </summary>
public partial class ShellWindow : Window
{
    internal ShellWindow(Window owner, string root)
    {
        InitializeComponent();
        Owner = owner;
        WindowBounds.Fit(this);
        _root = root;
        Loaded += Add;
        _timer.Tick += (_, _) => Refresh();
        _timer.Start();
        Closed += (_, _) =>
        {
            _timer.Stop();
            foreach (TabItem tab in Terminals.Items) ((ShellSession)tab.Tag).Dispose();
        };
    }

    private void Add(object sender, RoutedEventArgs e)
    {
        try
        {
            var tab = new TabItem
            {
                Header = $"PowerShell {++_index}", Tag = new ShellSession(_root),
                Content = new TextBox
                {
                    IsReadOnly = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                    FontFamily = new System.Windows.Media.FontFamily("Consolas")
                }
            };
            Terminals.Items.Add(tab);
            Terminals.SelectedItem = tab;
            Line.Focus();
        }
        catch (Exception ex) { Title = ex.Message; }
    }

    private void Refresh()
    {
        if (Terminals.SelectedItem is not TabItem { Tag: ShellSession session, Content: TextBox text }) return;
        var output = session.Transcript();
        if (output == text.Text) return;
        text.Text = output;
        text.ScrollToEnd();
    }

    private void Enter(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        Send(sender, e);
    }

    private async void Send(object sender, RoutedEventArgs e)
    {
        if (Terminals.SelectedItem is not TabItem { Tag: ShellSession session } ||
            string.IsNullOrWhiteSpace(Line.Text)) return;
        try
        {
            var text = Line.Text;
            Line.Clear();
            await session.Send(text);
            Line.Focus();
        }
        catch (Exception ex) { Title = ex.Message; }
    }

    private void Stop(object sender, RoutedEventArgs e)
    {
        if (Terminals.SelectedItem is not TabItem { Tag: ShellSession session } tab) return;
        session.Dispose();
        Terminals.Items.Remove(tab);
    }

    private readonly string _root;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private int _index;
}
