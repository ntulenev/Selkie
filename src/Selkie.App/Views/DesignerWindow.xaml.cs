using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;
using Selkie.Models.Board;
using Selkie.Models.Workflows;
using Selkie.Presentation;
using Selkie.Presentation.ViewModels;

namespace Selkie.App.Views;

/// <summary>
/// Visual template editing and read-only task execution display.
/// </summary>
public partial class DesignerWindow : Window
{
    internal DesktopDialogs Dialogs { get; init; } = new();

    internal DesignerWindow(Window owner, BoardViewModel board, bool live = false)
    {
        InitializeComponent();
        Owner = owner;
        _board = board;
        _draft = board.Design();
        _live = live;
        Width = Math.Min(Width, SystemParameters.WorkArea.Width);
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
        if (live)
        {
            _draft.Load(board.Selected!.Workflow!);
            Heading.Text = $"Workflow   /   {_draft.Name}   /   {board.Selected.Title}";
            Actions.Visibility = Inspector.Visibility = Tools.Visibility = Visibility.Collapsed;
            _timer.Tick += (_, _) => RefreshProgress();
            _timer.Start();
            Closed += (_, _) => _timer.Stop();
        }
        else
        {
            foreach (var kind in Enum.GetValues<NodeKind>()) AddTool(kind);
            Status.Text = "Drag a teal output to the next node. Use the orange port for failure or decline.";
        }
        Display();
        Loaded += (_, _) => FitCanvas();
    }

    private void Display()
    {
        _port = null;
        _preview = null;
        _loading = true;
        Templates.ItemsSource = _draft.Templates.Select(w => new Choice(w.Name, w.Name)).ToList();
        Templates.SelectedIndex = _draft.Templates.ToList().IndexOf(_draft.Original!);
        FlowName.Text = _draft.Name;
        Minutes.Text = _draft.Minutes.ToString();
        Turns.Text = _draft.Turns.ToString();
        Retries.Text = _draft.Retries.ToString();
        _loading = false;
        SelectNode(_draft.Nodes.FirstOrDefault(n => n.Kind == NodeKind.Implement));
        if (_live) RefreshProgress();
    }

    private void SelectNode(GraphNode? node)
    {
        _selected = node?.Id;
        Details.Visibility = node == null ? Visibility.Collapsed : Visibility.Visible;
        if (node != null)
        {
            Kind.Text = $"{node.Kind}   ·   #{node.Id}";
            NodeLabel.Text = node.Label;
            Prompt.Text = node.Prompt;
            RetryLimit.Text = node.Retries.ToString();
            ProfilePanel.Visibility = GraphNode.UsesAgent(node.Kind) ? Visibility.Visible : Visibility.Collapsed;
            Policy.Visibility = GraphNode.CanFail(node.Kind) && !IsBranch(node)
                ? Visibility.Visible : Visibility.Collapsed;
            InstructionPanel.Visibility = GraphNode.UsesAgent(node.Kind) || node.Kind == NodeKind.Approval
                ? Visibility.Visible : Visibility.Collapsed;
            _profiles = _draft.Profiles.ToList();
            Profiles.ItemsSource = _profiles.Select(p => new Choice(p.Name, p.Name +
                (_board.Workspace.Agents.Profiles.Contains(p) ? "" : " (saved)"))).ToArray();
            Profiles.SelectedIndex = _profiles.IndexOf(node.Profile!);
            ProfileChanged(this, null);
            Outputs.Children.Clear();
            foreach (var link in _draft.Links.Where(l => l.From == node.Id))
            {
                var target = _draft.Nodes.Single(n => n.Id == link.To);
                var button = new Button
                {
                    Content = $"{(link.Failure ? "Fail" : "Pass")} → #{target.Id}  ×", ToolTip = target.Label
                };
                button.Click += (_, _) => Try(() =>
                {
                    ApplyNode();
                    _draft.Links.Remove(link);
                    SelectNode(Current);
                });
                Outputs.Children.Add(button);
            }
        }
        Paint();
    }

    private void ProfileChanged(object sender, SelectionChangedEventArgs? e)
    {
        if (Profiles.SelectedIndex < 0) return;
        var profile = _profiles[Profiles.SelectedIndex];
        Permissions.Text = $"{profile.Access}  ·  {(profile.Model == "" ? "Task model" : profile.Model)}";
        Permissions.ToolTip = $"{profile.Instructions}\n{profile.Skills}";
    }

    private void ApplyNode()
    {
        if (Current is not { } node) return;
        if (!int.TryParse(RetryLimit.Text, out var retries))
            throw new ArgumentException("Enter a whole number for retries.");
        _draft.Nodes[_draft.Nodes.IndexOf(node)] = node with
        {
            Label = NodeLabel.Text.Trim(), Prompt = Prompt.Text, Retries = retries,
            Profile = Profiles.SelectedIndex < 0 ? null : _profiles[Profiles.SelectedIndex]
        };
    }

    private void Apply()
    {
        ApplyNode();
        if (!int.TryParse(Minutes.Text, out var minutes) || !int.TryParse(Turns.Text, out var turns) ||
            !int.TryParse(Retries.Text, out var retries)) throw new ArgumentException("Use whole numbers for limits.");
        _draft.Name = FlowName.Text;
        _draft.Minutes = minutes;
        _draft.Turns = turns;
        _draft.Retries = retries;
        Paint();
    }

    private async Task EditAsync(Func<Task> edit)
    {
        IsEnabled = false;
        try { await edit(); }
        catch (Exception error) { Status.Text = error.GetBaseException().Message; }
        finally { IsEnabled = true; }
    }

    private void Try(Action action)
    {
        try { action(); }
        catch (Exception error) { Status.Text = error.GetBaseException().Message; }
    }

    private void Choose(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || Templates.SelectedIndex < 0) return;
        var next = _draft.Templates[Templates.SelectedIndex];
        if (!MayDiscard())
        {
            _loading = true;
            Templates.SelectedIndex = _draft.Templates.ToList().IndexOf(_draft.Original!);
            _loading = false;
            return;
        }
        _draft.Load(next);
        Display();
        FitCanvas();
        Status.Text = "Template loaded. Edit the graph and save to update the library.";
    }

    private void Copy(object sender, RoutedEventArgs e) => Try(() =>
    {
        Apply();
        _draft.Load(_draft.Snapshot() with { Name = _draft.Name + " copy" });
        Display();
        Status.Text = "New copy. Choose a unique name and save.";
    });

    private async void Delete(object sender, RoutedEventArgs e) => await EditAsync(async () =>
    {
        if (_draft.Original == null || Dialogs.Confirm(this, $"Remove {_draft.Original.Name} from the library?",
            Title, MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
        await _draft.DeleteAsync();
        Display();
        Status.Text = "Template removed. Queued tasks keep their snapshot.";
    });

    private void Validate(object sender, RoutedEventArgs e) => Try(() =>
    {
        Apply();
        _draft.Snapshot();
        Status.Text = "Valid workflow. Build and Test require the corresponding project settings.";
    });

    private async void Save(object sender, RoutedEventArgs e) => await EditAsync(async () =>
    {
        Apply();
        await _draft.SaveAsync(false);
        Display();
        Status.Text = "Saved. Select this graph in New task → Workflow or agent.";
    });

    private void Remove(object sender, RoutedEventArgs e)
    {
        if (_selected != null) _draft.Remove(_selected.Value);
        SelectNode(null);
    }

    private async void Import(object sender, RoutedEventArgs e) => await EditAsync(async () =>
    {
        if (!MayDiscard()) return;
        var dialog = new OpenFileDialog { Filter = FILE_FILTER };
        if (!Dialogs.Pick(this, dialog)) return;
        var path = dialog.FileName;
        _draft.Load(await Task.Run(() =>
        {
            using var source = File.OpenRead(path);
            if (source.Length > GraphDocument.MAX_BYTES)
                throw new InvalidDataException("Choose a workflow under 1 MiB.");
            using var reader = new StreamReader(source);
            return GraphDocument.Read(reader.ReadToEnd(), IsYaml(path));
        }));
        Display();
        FitCanvas();
        Status.Text = "Imported draft. Review each profile, its skills and its permissions before saving.";
    });

    private async void Export(object sender, RoutedEventArgs e) => await EditAsync(async () =>
    {
        Apply();
        var dialog = new SaveFileDialog { Filter = FILE_FILTER, AddExtension = true };
        if (!Dialogs.Pick(this, dialog)) return;
        var path = dialog.FileName;
        var snapshot = _draft.Snapshot();
        await Task.Run(() => File.WriteAllText(path, GraphDocument.Write(snapshot, IsYaml(path))));
        Status.Text = "Exported workflow including profile instructions and skill names.";
    });

    private static bool IsYaml(string file) => Path.GetExtension(file).ToLowerInvariant() is ".yaml" or ".yml";

    private void RefreshProgress()
    {
        var item = _board.Selected;
        if (item == null) return;
        _states.Clear();
        foreach (var (id, status) in _board.NodeStates) _states[id] = status;
        if (item.Stage == Stage.Blocked && !item.AwaitingInput)
            foreach (var id in _states.Keys.ToArray())
                if (_states[id] == "Running") _states[id] = "Stopped";
        Status.Text = $"Attempt {item.Attempt}   ·   {item.Stage}   ·   " +
            (item.AwaitingInput ? "Close this view to respond on the board."
                : "Gold running   ·   Green passed   ·   Red stopped or retrying");
        Paint();
    }

    private void MoveWindow(object sender, MouseButtonEventArgs e)
    {
        const int doubleClick = 2;
        if (e.ClickCount == doubleClick)
            WindowState = WindowState == WindowState.Normal ? WindowState.Maximized : WindowState.Normal;
        else DragMove();
    }

    private bool MayDiscard()
    {
        if (_live) return true;
        try
        {
            Apply();
            if (_draft.Snapshot() == _draft.Original) return true;
        }
        catch (ArgumentException) { }
        return Dialogs.Confirm(this, "Discard unsaved graph edits?", Title, MessageBoxButton.YesNo)
            == MessageBoxResult.Yes;
    }

    /// <inheritdoc/>
    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        if (!IsEnabled || !MayDiscard()) e.Cancel = true;
        base.OnClosing(e);
    }

    private void Exit(object sender, RoutedEventArgs e) => Close();

    private void KeyPressed(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;
        if (_port != null) CancelConnection();
        else Close();
    }

    private GraphNode? Current => _draft.Nodes.FirstOrDefault(n => n.Id == _selected);

    private const string FILE_FILTER = "JSON workflow|*.json|YAML workflow|*.yaml;*.yml";
    private readonly GraphDesigner _draft;
    private readonly BoardViewModel _board;
    private readonly bool _live;
    private readonly Dictionary<int, string> _states = [];
    private readonly System.Windows.Threading.DispatcherTimer _timer = new()
        { Interval = TimeSpan.FromMilliseconds(500) };
    private List<AgentProfile> _profiles = [];
    private bool _loading;
    private int? _selected;
}
