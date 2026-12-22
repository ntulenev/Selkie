using Selkie.App.Hosting;
using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Windows.Controls.Primitives;
using Selkie.App.Views;
using System.Windows.Input;
using Selkie.Models.Board;
using Selkie.Presentation.ViewModels;
using Selkie.Presentation;

namespace Selkie.App;

/// <summary>
/// Owns the board refresh timer for the lifetime of the WPF window.
/// </summary>
public partial class MainWindow : Window
{
    /// <summary>
    /// Attaches the live workspace to its screen.
    /// </summary>
    /// <param name="screen">
    /// Board commands and observable state.
    /// </param>
    /// <param name="services">
    /// Shared lifetime of approved prototype services.
    /// </param>
    internal MainWindow(IBoardScreen screen, IRunSession services)
    {
        ArgumentNullException.ThrowIfNull(screen);
        ArgumentNullException.ThrowIfNull(services);
        _services = services;
        InitializeComponent();
        WindowBounds.Fit(this);
        VersionLabel.Text = _version;
        BoardLanes.ItemContainerGenerator.StatusChanged += (_, _) =>
        {
            if (BoardLanes.ItemContainerGenerator.Status == GeneratorStatus.ContainersGenerated)
                UpdateLaneVisibility();
        };
        DataContext = screen;
        if (screen is BoardViewModel model)
        {
            _timer.Tick += async (_, _) => await Sample(model);
            model.TaskNavigationRequested += RevealSelection;
            Closed += (_, _) => model.TaskNavigationRequested -= RevealSelection;
            model.PropertyChanged += FollowSelection;
            Closed += (_, _) => model.PropertyChanged -= FollowSelection;
            model.DiscussionRequested += OpenDiscussion;
            model.BoardChanged += _services.Observe;
            void RememberLaunch(IRunHandle run)
            {
                var history = model.Workspace.LaunchHistory;
                history.Insert(0, new LaunchEntry { Root = run.Root, Name = run.Profile.Name, Started = run.Started });
                if (history.Count > WorkspaceData.LaunchCapacity) history.RemoveAt(history.Count - 1);
                model.SaveLayout();
            }
            _services.Started += RememberLaunch;
            Closed += (_, _) => _services.Started -= RememberLaunch;
            Closed += (_, _) => model.BoardChanged -= _services.Observe;
            Closed += (_, _) => model.DiscussionRequested -= OpenDiscussion;
        }
        _timer.Tick += (_, _) => screen.RefreshIfChanged();
        _timer.Tick += (_, _) =>
        {
            var count = _services.Running;
            var armed = _services.ArmedCount;
            StopAll.Visibility = armed > 0 || _services.NeedsStop ? Visibility.Visible : Visibility.Collapsed;
            StudioButton.Content = armed > 0 ? $"Auto · {armed}" : count > 0 ? $"▷  Run app · {count}" : "▷  Run app";
            if (_services.Notice.Length > 0) StudioButton.ToolTip = _services.Notice;
        };
        Closing += async (_, args) =>
        {
            if (screen is BoardViewModel { Available: false } || _shutdown ||
                !_services.NeedsStop && !_services.Closing && !_services.Busy) return;
            args.Cancel = true;
            if (_services.Closing) return;
            try { await _services.Shutdown(); }
            catch (Exception ex) { Dialogs.Confirm(this, ex.Message); }
            _shutdown = true;
            _ = Dispatcher.BeginInvoke(Close);
        };
        Loaded += (_, _) =>
        {
            ApplyLayout();
            _timer.Start();
        };
        AddHandler(Keyboard.GotKeyboardFocusEvent, new KeyboardFocusChangedEventHandler((_, args) =>
        {
            if (screen is BoardViewModel { Editing: false } && args.NewFocus is UIElement element &&
                element != this && !Palette.IsVisible)
                _lastBoardFocus = new WeakReference<UIElement>(element);
        }), true);
        TaskEditor.IsVisibleChanged += (_, _) =>
        {
            if (TaskEditor.IsVisible || !IsVisible) return;
            var previous = _lastBoardFocus;
            Dispatcher.InvokeAsync(() =>
            {
                if (TaskEditor.IsVisible || !IsActive || Palette.IsVisible) return;
                if (previous != null && previous.TryGetTarget(out var control) &&
                    control.IsVisible && control.IsEnabled && control.Focus()) return;
                SearchButton.Focus();
            }, System.Windows.Threading.DispatcherPriority.Input);
        };
        SizeChanged += (_, _) => ApplyLayout();
        Closing += async (_, args) =>
        {
            if (screen is BoardViewModel { Available: false })
            {
                args.Cancel = true;
                return;
            }
            if (screen is BoardViewModel board)
            {
                board.GenerateCommand.Cancel();
                if (!args.Cancel && !_flushed)
                {
                    args.Cancel = true;
                    if (_flushing) return;
                    _flushing = true;
                    IsEnabled = false;
                    try
                    {
                        if (await board.FlushDraftAsync())
                        {
                            _flushed = true;
                            _ = Dispatcher.BeginInvoke(Close);
                        }
                    }
                    catch (Exception error) { Dialogs.Confirm(this, error.GetBaseException().Message, "Save failed"); }
                    finally { _flushing = false; IsEnabled = true; }
                    return;
                }
            }
            screen.RefreshIfChanged();
        };
        Closed += (_, _) => _timer.Stop();
    }

    private async Task Sample(BoardViewModel model)
    {
        if (_sampling || DateTime.UtcNow < _sampleAt) return;
        _sampling = true;
        try
        {
            var pressure = await Task.Run(_probe.Sample);
            var reason = await model.SampleAsync(pressure);
            VersionLabel.ToolTip = $"{_probe.Status}\n{reason}";
            VersionLabel.Text = reason.Length == 0 ? _version : _version + "  ⏸";
        }
        catch (Exception ex) { VersionLabel.ToolTip = ex.Message; }
        finally
        {
            _sampleAt = DateTime.UtcNow.AddSeconds(SampleInterval);
            _sampling = false;
        }
    }

    private void ToggleProjects(object sender, RoutedEventArgs e)
    {
        if (DataContext is not BoardViewModel board) return;
        if (_compact)
        {
            _showCompactProjects = !Projects.IsVisible;
            ApplyLayout();
            return;
        }
        board.Workspace.SidebarHidden = Projects.IsVisible;
        ApplyLayout();
        board.SaveLayout();
    }

    private void Layout(string name, bool save)
    {
        if (DataContext is not BoardViewModel board) return;
        var data = board.Workspace;
        if (save)
        {
            data.Layouts[name] = new PaneLayout { Sidebar = data.SidebarWidth, Height = data.InspectorHeight,
                Split = data.DetailsShare, Hidden = data.SidebarHidden, Pinned = data.LogPinned };
        }
        else if (data.Layouts.TryGetValue(name, out var layout))
        {
            data.SidebarWidth = layout.Sidebar;
            data.InspectorHeight = layout.Height;
            data.DetailsShare = layout.Split;
            data.SidebarHidden = layout.Hidden;
            data.LogPinned = layout.Pinned;
            ApplyLayout();
        }
        board.SaveLayout();
    }

    private void FloatLog()
    {
        if (_logWindow != null) { _logWindow.Activate(); return; }
        var log = new System.Windows.Controls.TextBox { IsReadOnly = true, TextWrapping = TextWrapping.Wrap,
            FontFamily = new System.Windows.Media.FontFamily("Consolas"),
            VerticalScrollBarVisibility = System.Windows.Controls.ScrollBarVisibility.Auto };
        log.SetBinding(System.Windows.Controls.TextBox.TextProperty,
            new System.Windows.Data.Binding("History") { Mode = System.Windows.Data.BindingMode.OneWay });
        const int logWidth = 820;
        const int logHeight = 540;
        _logWindow = new Window { Owner = this, DataContext = DataContext, Content = log,
            Background = Background, Width = logWidth, Height = logHeight, Title = "Selkie · selected task log · UTC" };
        _logWindow.Closed += (_, _) => _logWindow = null;
        _logWindow.Show();
    }

    internal void ResetLayout()
    {
        if (DataContext is not BoardViewModel board) return;
        var defaults = new WorkspaceData();
        board.Workspace.SidebarWidth = defaults.SidebarWidth;
        board.Workspace.InspectorHeight = defaults.InspectorHeight;
        board.Workspace.DetailsShare = defaults.DetailsShare;
        board.Workspace.LogPinned = false;
        board.Workspace.SidebarHidden = false;
        ApplyLayout();
        board.SaveLayout();
    }

    private void FollowSelection(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
    {
        if (!_compact || sender is not BoardViewModel board) return;
        if (args.PropertyName == nameof(BoardViewModel.Selected))
        {
            if (board.Selected is { } task && _followedTask == task.Id &&
                _followedStage != task.Stage && StagePicker.SelectedIndex == (int?)_followedStage)
                SelectStage(board);
            UpdateReturnAction();
        }
        if (args.PropertyName == nameof(BoardViewModel.Lanes))
            Dispatcher.InvokeAsync(() => { if (_compact) SelectStage(board); }, DispatcherPriority.DataBind);
    }

    private void ShowSelectedCard(object sender, RoutedEventArgs e) => RevealSelection();

    private void RevealSelection()
    {
        if (DataContext is not BoardViewModel { Selected: { } task } board) return;
        if (_compact) SelectStage(board);
        var stage = (int)task.Stage;
        Dispatcher.InvokeAsync(() =>
        {
            if (!IsLoaded || board.Selected?.Id != task.Id || board.Selected.Stage != task.Stage ||
                _compact && StagePicker.SelectedIndex != stage || stage >= board.Lanes.Length) return;
            if (BoardLanes.ItemContainerGenerator.ContainerFromIndex(stage) is not FrameworkElement container ||
                !container.IsVisible || FindPanel(container) is not { } panel) return;
            var cards = board.Lanes[stage].Cards;
            var selected = cards.FirstOrDefault(card => card.Selected);
            if (selected != null) panel.BringIndexIntoViewPublic(cards.IndexOf(selected));
        }, DispatcherPriority.Loaded);
    }

    private static VirtualizingStackPanel? FindPanel(DependencyObject owner)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(owner); i++)
        {
            var child = VisualTreeHelper.GetChild(owner, i);
            if (child is VirtualizingStackPanel panel) return panel;
            if (FindPanel(child) is { } nested) return nested;
        }
        return null;
    }

    private void UpdateReturnAction()
    {
        if (_compact && DataContext is BoardViewModel { Selected: { } task } board &&
            (int)task.Stage != StagePicker.SelectedIndex && (int)task.Stage < board.Lanes.Length)
        {
            RevealCard.Content = $"Show card · {board.Lanes[(int)task.Stage].Name}";
            RevealCard.Visibility = Visibility.Visible;
        }
        else RevealCard.Visibility = Visibility.Collapsed;
    }

    private void SelectStage(BoardViewModel board)
    {
        _followedTask = board.Selected?.Id;
        _followedStage = board.Selected?.Stage;
        if (StagePicker.Items.Count == 0) return;
        StagePicker.SelectedIndex = _followedStage is { } stage ? (int)stage :
            Math.Max(0, Array.FindIndex(board.Lanes, lane => lane.Cards.Count != 0));
    }

    private void ChangeStage(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (BoardLanes != null) UpdateLaneVisibility();
    }

    private void UpdateLaneVisibility()
    {
        UpdateReturnAction();
        var index = Math.Max(0, StagePicker.SelectedIndex);
        for (var i = 0; i < BoardLanes.Items.Count; i++)
            if (BoardLanes.ItemContainerGenerator.ContainerFromIndex(i) is UIElement container)
                container.Visibility = !_compact || index == i ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ApplyLayout()
    {
        if (DataContext is not BoardViewModel board) return;
        var data = board.Workspace;
        Brand.Width = ActualWidth < COMPACT_HEADER ? double.NaN : BRAND_WIDTH;
        TaskEditor.Tag = ActualHeight < COMPACT_EDITOR_HEIGHT;
        var compact = ActualWidth < COMPACT_BOARD_WIDTH;
        if (_compact != compact)
        {
            _compact = compact;
            _showCompactProjects = false;
            StagePicker.Visibility = _compact ? Visibility.Visible : Visibility.Collapsed;
            if (_compact) SelectStage(board);
            UpdateLaneVisibility();
        }
        var showProjects = _compact ? _showCompactProjects : !data.SidebarHidden;
        Projects.Visibility = showProjects ? Visibility.Visible : Visibility.Collapsed;
        Projects.Width = Math.Clamp(data.SidebarWidth, MIN_SIDE, Math.Max(MIN_SIDE, ActualWidth - MIN_BOARD));
        Inspector.Height = Math.Clamp(data.InspectorHeight, MIN_INSPECTOR,
            Math.Max(MIN_INSPECTOR, ActualHeight - BOARD_RESERVE));
        Inspector.RestoreSplit(data.DetailsShare);
    }

    private void ResizeSidebar(object sender, DragDeltaEventArgs e)
    {
        if (DataContext is not BoardViewModel board) return;
        board.Workspace.SidebarWidth = Math.Clamp(Projects.Width + e.HorizontalChange,
            MIN_SIDE, Math.Max(MIN_SIDE, ActualWidth - MIN_BOARD));
        ApplyLayout();
    }

    private void ResizeInspector(object sender, DragDeltaEventArgs e)
    {
        if (DataContext is not BoardViewModel board) return;
        board.Workspace.InspectorHeight = Math.Clamp(Inspector.Height - e.VerticalChange, MIN_INSPECTOR,
            Math.Max(MIN_INSPECTOR, ActualHeight - BOARD_RESERVE));
        ApplyLayout();
    }

    private void RememberLayout(object sender, DragCompletedEventArgs e)
    {
        if (DataContext is BoardViewModel board) board.SaveLayout();
    }

    internal void OpenMemory()
    {
        if (DataContext is not BoardViewModel { Project: not null, Available: true, Editing: false, Planning: false } board)
            return;
        Dialogs.Open(new MemoryWindow(this, board.EditMemory()));
        board.RefreshIfChanged();
    }

    internal void OpenActivity()
    {
        if (DataContext is not BoardViewModel { Project: not null } board) return;
        var activity = new ActivityWindow(this, board, HistoryReader);
        Dialogs.Open(activity);
        activity.OpenSelected?.Invoke();
    }

    internal void OpenHistory()
    {
        if (HistoryReader != null && DataContext is BoardViewModel { Project: { } project })
            Dialogs.Open(new GitHistoryWindow(this, new ProjectHistory(HistoryReader, project)));
    }

    private void Survey(object sender, RoutedEventArgs e)
    {
        if (DataContext is BoardViewModel { Project: not null } board)
            Dialogs.Open(new SurveyWindow(this, board));
    }

    private void Checkpoints(object sender, RoutedEventArgs e)
    {
        if (DataContext is BoardViewModel { Project: not null } board)
            Dialogs.Open(new CheckpointsWindow(this, board));
    }

    internal void Plans(object sender, RoutedEventArgs e)
    {
        if (DataContext is BoardViewModel { Project: not null } board)
            Dialogs.Open(new PlanMonitor(this, board));
    }

    internal void Ideas(object sender, RoutedEventArgs e)
    {
        if (DataContext is not BoardViewModel { Project: not null, Editing: false, Planning: false } board) return;
        OpenDiscussion(board.EditIdeas());
    }

    private void Chat(object sender, RoutedEventArgs e)
    {
        if (DataContext is not BoardViewModel { Project: not null, Editing: false, Planning: false } board) return;
        var editor = board.EditIdeas();
        editor.ProjectChat = true;
        OpenDiscussion(editor);
    }

    private void OpenDiscussion(IdeaEditor editor)
    {
        if (DataContext is not BoardViewModel board) return;
        var window = new IdeaWindow(this, editor);
        Dialogs.Open(window);
        board.ReturnFromIdeas(window.LinkedTask);
    }

    internal void OpenStudio(object sender, RoutedEventArgs e)
    {
        if (DataContext is not BoardViewModel { Project: not null, Editing: false, Planning: false } board) return;
        var studio = new StudioWindow(this, board, _services);
        Dialogs.Open(studio);
        if (!studio.FollowUp) return;
        var reader = new TaskReader(this, false);
        reader.ChatTab.IsChecked = true;
        Dialogs.Open(reader);
    }

    private async void StopServices(object sender, RoutedEventArgs e)
    {
        var running = _services.Services.Where(s => s.NeedsStop).ToArray();
        if (running.Length == 0 && _services.ArmedCount == 0) return;
        var list = string.Join("\n", running.Select(s => $"{s.Profile.Name} · {s.Root}"));
        if (Dialogs.Confirm(this, $"Disable {_services.ArmedCount} automatic runs and stop these services?\n{list}",
            "Stop all services", MessageBoxButton.YesNo) != MessageBoxResult.Yes)
            return;
        try { await _services.StopAll(); }
        catch (Exception ex) { Dialogs.Confirm(this, ex.Message); }
    }

    private void OpenTools(object sender, RoutedEventArgs e) => Projects.OpenTools(sender, e);

    internal void Workspace(object sender, RoutedEventArgs e)
    {
        if (DataContext is not BoardViewModel { Project: not null, Editing: false, Planning: false } board) return;
        Dialogs.Open(new DeveloperWindow(this, board));
    }

    private void OpenSearch(object sender, RoutedEventArgs e)
    {
        if (DataContext is not BoardViewModel { Editing: false, Planning: false } board) return;
        var entries = new List<PaletteEntry>();
        var actions = new Dictionary<PaletteCommand, PaletteEntry>();
        void Add(PaletteCommand command, string label, Action run, string hint = "Command")
        {
            var entry = new PaletteEntry(label, hint, () =>
            {
                board.RememberCommand(command);
                run();
            });
            actions.Add(command, entry);
            entries.Add(entry);
        }
        if (board.HasProject)
        {
            Add(PaletteCommand.QuickTask, "Quick task", () => board.EditCommand.Execute(EditorMode.Quick), "Ctrl+Alt+N");
            Add(PaletteCommand.NewTask, "New task", () => board.EditCommand.Execute(EditorMode.New), "Ctrl+N");
            Add(PaletteCommand.NewIdea, "New idea", () => Ideas(this, e), "Ctrl+I");
            Add(PaletteCommand.AskProject, "Ask project", () => Survey(this, e), "Ctrl+Shift+A");
            Add(PaletteCommand.GitCheckpoints, "Git checkpoints", () => Checkpoints(this, e));
            Add(PaletteCommand.RunPlan, "Run plan", () => Plans(this, e), "Ctrl+Shift+R");
            Add(PaletteCommand.PlanWithCodex, "Plan with Codex", () => board.OpenPlanCommand.Execute(null));
            Add(PaletteCommand.RunAndPreview, "Run and preview", () => OpenStudio(this, e), "F5");
            Add(PaletteCommand.ProjectChat, "Project chat", () => Chat(this, e), "Ctrl+Shift+C");
            Add(PaletteCommand.ProjectMemory, "Project memory", OpenMemory, "Ctrl+Shift+M");
            Add(PaletteCommand.ProjectActivity, "Project activity", OpenActivity, "Ctrl+Shift+T");
            foreach (var task in board.Roadmap.Where(t => t.Block == Block.Interrupted))
                entries.Add(new PaletteEntry($"Interrupted · {task.Title}", "Recovery",
                    () => board.OpenAlert(new TaskAlert(board.Project!, task))));
            Add(PaletteCommand.GitHistory, "Git history", OpenHistory, "Ctrl+Shift+G");
            Add(PaletteCommand.DeveloperWorkspace, "Developer workspace", () => Workspace(this, e), "Ctrl+Shift+P");
            if (board.HasTask) Add(PaletteCommand.FloatSelectedTaskLog, "Float selected task log", FloatLog);
            foreach (var (name, save, restore) in new[]
            {
                ("Develop", PaletteCommand.SaveDevelop, PaletteCommand.RestoreDevelop),
                ("Review", PaletteCommand.SaveReview, PaletteCommand.RestoreReview),
                ("Focus", PaletteCommand.SaveFocus, PaletteCommand.RestoreFocus)
            })
            {
                Add(save, $"Save {name} layout", () => Layout(name, true));
                if (board.Workspace.Layouts.ContainsKey(name))
                    Add(restore, $"Restore {name} layout", () => Layout(name, false));
            }
            Add(PaletteCommand.ProjectSettings, "Project settings", () => board.EditCommand.Execute(EditorMode.Settings));
            Add(PaletteCommand.LocalStorageAndShortcuts, "Local storage and shortcuts", () => Dialogs.Open(new DailyWindow(this, board)));
            Add(PaletteCommand.PowerShellTerminals, "PowerShell terminals", () => new ShellWindow(this, board.Project!.Path.Value).Show());
            Add(PaletteCommand.ProjectTools, "Project tools", () => OpenTools(this, e));
            if (board.HasTask) Add(PaletteCommand.ReadTaskFullscreen, "Read task fullscreen", () => Dialogs.Open(new TaskReader(this, false)), "F11");
        }
        Add(PaletteCommand.NewProject, "New project", () => board.EditCommand.Execute(EditorMode.Add), "Ctrl+Shift+N");
        if (board.NextRequest != null && board.CanLeaveQuestion)
            Add(PaletteCommand.NextItemNeedingAttention, "Next item needing attention", () => board.NextAttentionCommand.Execute(null), "F8");
        if (board.Connected) Add(PaletteCommand.Overview, "Overview", () => board.ShowOverviewCommand.Execute(null), "Ctrl+1");
        Add(PaletteCommand.AppSettings, "App settings", () => board.EditCommand.Execute(EditorMode.Defaults));
        Add(PaletteCommand.AgentsWorkflows, "Agents & workflows", () => Projects.OpenAgents(this, e));
        Add(PaletteCommand.WorkflowDesigner, "Workflow designer", () => Projects.OpenDesigner(this, e));
        Add(PaletteCommand.ResetLayout, "Reset layout", ResetLayout);
        const int recentPerGroup = 3;
        var recent = new List<PaletteEntry>();
        foreach (var id in board.RecentActions())
        {
            if (!actions.TryGetValue(id, out var command)) continue;
            entries.Remove(command);
            recent.Add(command);
            if (recent.Count == recentPerGroup) break;
        }
        var cards = board.RecentCards().Take(recentPerGroup).ToArray();
        foreach (var card in cards)
            recent.Add(new PaletteEntry(card.Item.Title, $"Recent · {card.Project.Name}",
                () => board.PickMatchCommand.Execute(card)));
        var projects = board.Workspace.RecentProjects.Take(recentPerGroup).ToList();
        foreach (var link in board.Sidebar.OrderBy(l =>
            board.Workspace.RecentProjects.IndexOf(l.Project.Id.Value) is var index && index >= 0 ? index : int.MaxValue))
        {
            var seen = projects.Contains(link.Project.Id.Value);
            (seen ? recent : entries).Add(new PaletteEntry(link.Project.Name, seen ? "Recent project" : "Project",
                () => board.ChooseCommand.Execute(link.Project)));
        }
        if (board.Project is { } project)
            foreach (var item in board.Roadmap)
                if (!cards.Any(card => card.Item.Id == item.Id))
                    entries.Add(new PaletteEntry(item.Title, project.Name,
                        () => board.PickMatchCommand.Execute(new TaskAlert(project, item))));
        entries.InsertRange(0, recent);
        Palette.Open(entries);
    }

    private void HandleShortcut(object sender, KeyEventArgs e)
    {
        if (!e.Handled && !e.IsRepeat)
            e.Handled = TryShortcut(e.Key == Key.System ? e.SystemKey : e.Key, Keyboard.Modifiers,
                Keyboard.FocusedElement is TextBoxBase { IsReadOnly: false });
    }

    internal bool TryShortcut(Key key, ModifierKeys modifiers, bool editingText)
    {
        if (Palette.IsVisible || DataContext is not BoardViewModel { Editing: false, Planning: false } board ||
            editingText && key != Key.K) return false;
        var e = new RoutedEventArgs();
        if (board.Project is { } active && modifiers == (ModifierKeys.Control | ModifierKeys.Alt) &&
            board.Workspace.QuickKeys.TryGetValue(key.ToString(), out var command))
        {
            switch (command)
            {
                case "Terminals": new ShellWindow(this, active.Path.Value).Show(); break;
                case "Studio": OpenStudio(this, e); break;
                case "Memory": OpenMemory(); break;
                case "New task": board.EditCommand.Execute(EditorMode.New); break;
                case "Project chat": Chat(this, e); break;
                default: return false;
            }
            return true;
        }
        switch (modifiers, key)
        {
            case (ModifierKeys.Control | ModifierKeys.Shift, Key.C) when board.HasProject:
                Chat(this, e);
                break;
            case (ModifierKeys.Control | ModifierKeys.Shift, Key.R) when board.HasProject:
                Plans(this, e);
                break;
            case (ModifierKeys.Control | ModifierKeys.Shift, Key.A) when board.HasProject:
                Survey(this, e);
                break;
            case (ModifierKeys.Control | ModifierKeys.Shift, Key.P) when board.HasProject:
                Workspace(this, e);
                break;
            case (ModifierKeys.Control, Key.K):
                OpenSearch(this, e);
                break;
            case (ModifierKeys.Control | ModifierKeys.Shift, Key.M) when board.HasProject:
                OpenMemory();
                break;
            case (ModifierKeys.Control | ModifierKeys.Shift, Key.T) when board.HasProject:
                OpenActivity();
                break;
            case (ModifierKeys.Control | ModifierKeys.Shift, Key.G) when board.HasProject:
                OpenHistory();
                break;
            case (ModifierKeys.Control, Key.I) when board.HasProject:
                Ideas(this, e);
                break;
            case (ModifierKeys.Control | ModifierKeys.Shift, Key.N):
                board.EditCommand.Execute(EditorMode.Add);
                break;
            case (ModifierKeys.Control | ModifierKeys.Alt, Key.N) when board.HasProject:
                board.EditCommand.Execute(EditorMode.Quick);
                break;
            case (ModifierKeys.Control, Key.N) when board.HasProject:
                board.EditCommand.Execute(EditorMode.New);
                break;
            case (ModifierKeys.Control, Key.D1) when board.Connected:
                board.ShowOverviewCommand.Execute(null);
                break;
            case (ModifierKeys.None, Key.F8) when board.NextRequest != null && board.CanLeaveQuestion:
                board.NextAttentionCommand.Execute(null);
                break;
            case (ModifierKeys.None, Key.F5) when board.HasProject:
                OpenStudio(this, e);
                break;
            case (ModifierKeys.None, Key.F11) when board.HasTask:
                Dialogs.Open(new TaskReader(this, false));
                break;
            default:
                return false;
        }
        return true;
    }

    private void MinimizeWindow(object sender, RoutedEventArgs e) => SystemCommands.MinimizeWindow(this);

    private void ToggleMaximized(object sender, RoutedEventArgs e)
    {
        if (WindowState == WindowState.Maximized) SystemCommands.RestoreWindow(this);
        else SystemCommands.MaximizeWindow(this);
    }

    private void CloseWindow(object sender, RoutedEventArgs e) => SystemCommands.CloseWindow(this);

    private void StartDrag(object sender, MouseButtonEventArgs e)
    {
        _origin = e.GetPosition(this);
        _dragged = (e.OriginalSource as FrameworkElement)?.DataContext as Card;
    }

    private void DragCard(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || _dragged?.Task.Stage != Stage.Todo) return;
        var distance = e.GetPosition(this) - _origin;
        if (Math.Abs(distance.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(distance.Y) < SystemParameters.MinimumVerticalDragDistance) return;
        var card = _dragged;
        _dragged = null;
        DragDrop.DoDragDrop((DependencyObject)sender, card, DragDropEffects.Move);
    }

    private async void DropCard(object sender, DragEventArgs e)
    {
        if (DataContext is BoardViewModel board && e.Data.GetData(typeof(Card)) is Card source &&
            (e.OriginalSource as FrameworkElement)?.DataContext is Card target)
            await board.DropCardAsync(source.Task, target.Task);
    }

    internal DesktopDialogs Dialogs { get; init; } = new();
    internal Abstractions.IGitHistory? HistoryReader { get; init; }
    internal Abstractions.IEnvironmentProbe? Probe { get; init; }
    internal Hosting.IWorkspaceArchive? Archive { get; init; }

    private bool _flushed;
    private bool _flushing;
    private bool _shutdown;
    private const int VersionComponents = 3;
    private const int SampleInterval = 10;
    private readonly string _version = $"v{typeof(MainWindow).Assembly.GetName().Version!.ToString(VersionComponents)}";
    private readonly MachineProbe _probe = new();
    private DateTime _sampleAt;
    private Window? _logWindow;
    private bool _sampling;
    private readonly IRunSession _services;
    private const double COMPACT_BOARD_WIDTH = 1160;
    private const double COMPACT_EDITOR_HEIGHT = 700;
    private bool _compact;
    private bool _showCompactProjects;
    private WorkItemId? _followedTask;
    private Stage? _followedStage;
    private const double COMPACT_HEADER = 1360;
    private const double BRAND_WIDTH = 190;
    private WeakReference<UIElement>? _lastBoardFocus;
    private const double MIN_SIDE = 186;
    private const double MIN_BOARD = 754;
    private const double MIN_INSPECTOR = 236;
    private const double BOARD_RESERVE = 365;
    private Card? _dragged;
    private Point _origin;
    private static readonly TimeSpan _refreshInterval = TimeSpan.FromMilliseconds(350);
    private readonly DispatcherTimer _timer = new() { Interval = _refreshInterval };
}
