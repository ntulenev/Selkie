using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Selkie.Models.Board;
using Selkie.Models.Projects;
using Selkie.Persistence;
using Selkie.Presentation;
using Selkie.Presentation.ViewModels;

namespace Selkie.App.Views;

/// <summary>
/// Coordinates the selected checkout, run profiles and review drafts.
/// </summary>
public partial class StudioWindow : Window
{
    internal StudioWindow(Window owner, BoardViewModel board, RunSession services)
    {
        Owner = owner;
        _board = board;
        _services = services;
        _project = board.Project!;
        _task = board.Selected;
        _saved = board.Workspace.Launches.GetValueOrDefault(_project.Id.Value) ?? [];
        InitializeComponent();
        Width = Math.Min(Width, SystemParameters.WorkArea.Width);
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
        MinWidth = Math.Min(Width, MIN_WIDTH);
        MinHeight = Math.Min(Height, MIN_HEIGHT);
        Viewport.ItemsSource = new[] { new { Label = "Desktop" }, new { Label = "Tablet" }, new { Label = "Mobile" } };
        Viewport.SelectedIndex = 0;
        Checkout.Items.Add(new { Label = "Project checkout" });
        if (_task?.Isolated == true) Checkout.Items.Add(new { Label = "Task · " + _task.Title });
        Checkout.SelectedIndex = 0;
        ListKits();
        Scenario.Text = _board.Workspace.Scenarios.GetValueOrDefault(_project.Id.Value, "exists body");
        Closed += (_, _) => _check?.Cancel();
        Closed += (_, _) => _package?.Cancel();
        _timer.Tick += (_, _) => RefreshRun();
        Loaded += (_, _) => _timer.Start();
        Closed += (_, _) =>
        {
            _closed = true;
            _timer.Stop();
            _web?.Dispose();
        };
    }

    private async void SwitchRoot(object sender, SelectionChangedEventArgs e)
    {
        var root = Checkout.SelectedIndex == 1 ? GitWorkspace.Location(_project, _task!) : _project.Path.Value;
        _root = root;
        RootLabel.Text = _project.Name;
        RootLabel.ToolTip = root;
        _web?.Dispose();
        _web = null;
        Surface.Children.Clear();
        Message.Clear();
        ResetImage();
        Address.Clear();
        Output.Clear();
        _detected = [];
        Populate();
        ChangedRoot();
        try
        {
            var profiles = await Task.Run(() => CheckoutFiles.Detect(root).Take(MAX_PROFILES).ToList());
            if (_closed || _root != root) return;
            _detected = profiles;
            if (Current() == Profiles.SelectedItem as LaunchProfile) Populate();
        }
        catch (Exception ex) { Notice.Text = ex.Message; }
    }

    partial void ChangedRoot();

    private void Populate(string? name = null)
    {
        var choices = _saved.Concat(_detected).Append(new LaunchProfile()).DistinctBy(p => p.Name).ToList();
        Profiles.ItemsSource = choices;
        Profiles.SelectedItem = choices.FirstOrDefault(p => p.Name == name) ?? choices[0];
    }

    private LaunchProfile Current() => new()
    {
        Name = Label.Text.Trim(), Folder = Folder.Text, Command = Command.Text, Variables = Variables.Text,
        Url = Endpoint.Text.Trim(), Preview = PreviewOnRun.IsChecked == true, StopCommand = StopCommand.Text
    };

    private void PickProfile(object sender, SelectionChangedEventArgs e)
    {
        if (Profiles.SelectedItem is not LaunchProfile profile) return;
        Label.Text = profile.Name;
        Folder.Text = profile.Folder;
        Command.Text = profile.Command;
        Variables.Text = profile.Variables;
        Endpoint.Text = profile.Url;
        StopCommand.Text = profile.StopCommand;
        PreviewOnRun.IsChecked = profile.Preview;
        Output.Clear();
        RefreshRun();
    }

    private void SaveProfile(object sender, RoutedEventArgs e)
    {
        try
        {
            var profile = Current();
            _ = new LocalRun(_root, profile);
            _saved.RemoveAll(p => p.Name == profile.Name);
            _saved.Insert(0, profile);
            _board.Workspace.Launches[_project.Id.Value] = _saved;
            _board.SaveLayout();
            Populate(profile.Name);
            Notice.Text = "Profile saved locally. Environment values are stored in plain text.";
        }
        catch (Exception ex) { Notice.Text = ex.Message; }
    }

    private void Forget(object sender, RoutedEventArgs e)
    {
        _services.Arm(_root, Current(), false);
        _saved.RemoveAll(p => p.Name == Current().Name);
        _board.SaveLayout();
        Populate();
    }

    private bool Confirm(LaunchProfile profile, string title) =>
        MessageBox.Show(this, $"Run directly on Windows in {_root}\\{profile.Folder}?\n\n{profile.Command}\n" +
            $"Stop command: {profile.StopCommand}\n\nOnly approve trusted projects and settings.",
            title, MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes;

    private void Arm(object sender, RoutedEventArgs e)
    {
        var profile = Current();
        try
        {
            if (Automatic.IsChecked == true)
            {
                _ = new LocalRun(_root, profile);
                if (!Confirm(profile, "Allow automatic runs after each implementation in this checkout?"))
                    Automatic.IsChecked = false;
            }
            _services.Arm(_root, profile, Automatic.IsChecked == true);
        }
        catch (Exception ex) { Automatic.IsChecked = false; Notice.Text = ex.Message; }
    }

    private async void Run(object sender, RoutedEventArgs e)
    {
        var profile = Current();
        if (!Confirm(profile, "Launch configuration")) return;
        try
        {
            await _services.Change(_root, profile, true);
            RefreshRun();
        }
        catch (Exception ex) { Notice.Text = ex.Message; }
    }

    private async void Stop(object sender, RoutedEventArgs e)
    {
        var profile = Current();
        _services.Arm(_root, profile, false);
        try { await _services.Change(_root, profile, false); }
        catch (Exception ex) { Notice.Text = ex.Message; }
    }

    private async void RefreshRun()
    {
        ContinueTask.IsEnabled = _board.CanContinue && _task?.Id == _board.Selected?.Id;
        var profile = Current();
        Automatic.IsChecked = _services.Armed(_root, profile);
        var run = _services.Find(_root, profile.Name);
        StartButton.IsEnabled = run?.Running != true;
        if (run == null) { State.Text = "Idle"; return; }
        State.Text = run.Running ? $"Running  ·  {DateTime.UtcNow - run.Started:hh\\:mm\\:ss}" : run.Status;
        if (Output.Text != run.Output)
        {
            Output.Text = run.Output;
            Output.ScrollToEnd();
        }
        if (!run.Running || run.Url.Length == 0 || _previewed == run) return;
        _previewed = run;
        Address.Text = run.Url;
        if (!run.Profile.Preview) return;
        var url = new Uri(run.Url);
        for (var attempt = 0; attempt < READY_TRIES && run.Running && !_closed && _previewed == run; attempt++)
        {
            try
            {
                using var client = new System.Net.Sockets.TcpClient();
                await client.ConnectAsync(url.Host, url.Port).WaitAsync(_delay);
                if (!_closed && run.Running && _services.Find(_root, Current().Name) == run)
                {
                    Notice.Text = $"{profile.Name} is ready";
                    await Navigate();
                }
                return;
            }
            catch (Exception ex) when (ex is System.Net.Sockets.SocketException or TimeoutException)
            {
                await Task.Delay(_delay);
            }
        }
    }

    private void DragTitle(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed) DragMove();
    }

    private void Exit(object sender, RoutedEventArgs e) => Close();

    private void Maximize(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Normal ? WindowState.Maximized : WindowState.Normal;

    private void Shortcut(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && !Header.IsVisible) Full(sender, e);
        else if (e.Key == Key.Escape) Close();
    }

    internal bool FollowUp { get; private set; }

    private const int MIN_WIDTH = 930;
    private const int MIN_HEIGHT = 590;
    private const int MAX_PROFILES = 60;
    private const int READY_TRIES = 60;
    private static readonly TimeSpan _delay = TimeSpan.FromMilliseconds(500);
    private readonly DispatcherTimer _timer = new() { Interval = _delay };
    private readonly BoardViewModel _board;
    private readonly RunSession _services;
    private readonly Project _project;
    private readonly WorkItem? _task;
    private readonly List<LaunchProfile> _saved;
    private List<LaunchProfile> _detected = [];
    private string _root = "";
    private LocalRun? _previewed;
    private bool _closed;
}
