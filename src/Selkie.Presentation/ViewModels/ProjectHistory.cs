using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Selkie.Abstractions;
using Selkie.Models.Projects;

namespace Selkie.Presentation.ViewModels;

/// <summary>
/// Coordinates paged history, graph search and cancellable selection of commit patches.
/// </summary>
public sealed partial class ProjectHistory : ObservableObject
{
    /// <summary>
    /// Opens a read-only history browser for one project.
    /// </summary>
    /// <param name="git">
    /// Local Git reader.
    /// </param>
    /// <param name="project">
    /// Selected project.
    /// </param>
    public ProjectHistory(IGitHistory git, Project project)
    {
        ArgumentNullException.ThrowIfNull(git);
        ArgumentNullException.ThrowIfNull(project);
        _git = git;
        _project = project;
    }

    [RelayCommand]
    private Task Refresh()
    {
        if (_closed) return Task.CompletedTask;
        _ = ReadStatusAsync();
        return LoadAsync(false);
    }

    private async Task ReadStatusAsync()
    {
        _statusRequest?.Cancel();
        using var request = new CancellationTokenSource();
        _statusRequest = request;
        Checkout = "";
        Pending = [];
        WorkingTree = "Reading working tree…";
        try
        {
            var status = await Task.Run(() => _git.StatusAsync(_project.Path, request.Token));
            if (request.IsCancellationRequested) return;
            Checkout = status.Checkout;
            Pending = status.Pending;
            WorkingTree = status.More ? $"Showing first {Pending.Length} changes" :
                Pending.Length == 0 ? "Clean working tree" : $"{Pending.Length} pending";
        }
        catch (Exception error)
        {
            if (!request.IsCancellationRequested) WorkingTree = $"Status unavailable · {error.Message}";
        }
        finally { if (ReferenceEquals(_statusRequest, request)) _statusRequest = null; }
    }

    [RelayCommand]
    private Task Older() => LoadAsync(true);

    private async Task LoadAsync(bool append)
    {
        if (Loading || _closed || (append && !More)) return;
        Loading = true;
        Status = "Reading history…";
        using var request = new CancellationTokenSource();
        _reading = request;
        try
        {
            var skip = append ? Rows.Count - 1 : 0;
            var count = append ? PAGE + 1 : PAGE;
            var page = await Task.Run(() =>
                _git.TimelineAsync(_project.Path, CurrentOnly, skip, count, request.Token));
            if (_closed) return;
            if (append && page.Commits.FirstOrDefault()?.Id != Rows[^1].Commit.Id)
                throw new InvalidOperationException("History changed. Refresh before loading older commits.");
            var graph = append ? _graph : new CommitGraph();
            var result = await Task.Run(() => graph.Append(page.Commits.Skip(append ? 1 : 0)));
            if (_closed) return;
            _graph = graph;
            GraphWidth = graph.Width * SPACING + PADDING;
            More = page.More;
            if (append)
            {
                foreach (var row in result) Rows.Add(row);
            }
            else
            {
                var selected = Selected?.Commit.Id;
                Rows = new ObservableCollection<CommitRow>(result);
                Selected = Rows.FirstOrDefault(r => r.Commit.Id == selected) ?? Rows.FirstOrDefault();
            }
            UpdateCount();
        }
        catch (OperationCanceledException) { }
        catch (Exception error)
        {
            if (!append)
            {
                Selected = null;
                Rows = [];
                More = false;
            }
            Status = error.Message;
        }
        finally { Loading = false; _reading = null; }
    }

    partial void OnCurrentOnlyChanged(bool value)
    {
        if (!Loading) _ = LoadAsync(false);
    }

    partial void OnQueryChanged(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) UpdateCount();
        else Find(0);
    }

    [RelayCommand]
    private void Next() => Find(1);

    [RelayCommand]
    private void Previous() => Find(-1);

    private void Find(int direction)
    {
        var term = Query.Trim();
        var matches = Rows.Where(r => r.Matches(term)).ToArray();
        if (matches.Length == 0) { Status = "No matches in loaded history."; return; }
        var index = Array.IndexOf(matches, Selected);
        index = index < 0 ? 0 : (index + direction + matches.Length) % matches.Length;
        Selected = matches[index];
        UpdateCount();
    }

    private void UpdateCount()
    {
        var term = Query.Trim();
        Status = term.Length == 0 ? $"{Rows.Count} commits loaded" :
            $"{Rows.Count(r => r.Matches(term))} matches in {Rows.Count} loaded commits";
    }

    partial void OnSelectedChanged(CommitRow? value)
    {
        _listing?.Cancel();
        File = null;
        Files = [];
        Patch = "";
        Detail = "";
        if (value != null && !_closed) _ = ListAsync(value.Commit);
    }

    private async Task ListAsync(GitCommit commit)
    {
        using var request = new CancellationTokenSource();
        _listing = request;
        Detail = "Reading changes…";
        try
        {
            var files = await Task.Run(() => _git.FilesAsync(_project.Path, commit, request.Token));
            if (request.IsCancellationRequested) return;
            Files = files;
            Detail = files.Length == 0 ? "No file changes" : $"Changed files  ·  {files.Length}";
            File = files.FirstOrDefault();
        }
        catch (Exception error) { if (!request.IsCancellationRequested) Detail = error.Message; }
        finally { if (ReferenceEquals(_listing, request)) _listing = null; }
    }

    partial void OnPatchChanged(string value) =>
        Lines = value.Replace("\r\n", "\n").Split('\n').Select(text => new PatchLine(text)).ToArray();

    partial void OnFileChanged(GitChange? value)
    {
        _patch?.Cancel();
        Patch = "";
        if (value != null && Selected != null && !_closed) _ = ReadPatchAsync(Selected.Commit, value);
    }

    private async Task ReadPatchAsync(GitCommit commit, GitChange file)
    {
        using var request = new CancellationTokenSource();
        _patch = request;
        Patch = "Reading patch…";
        try
        {
            var text = await Task.Run(() => _git.PatchAsync(_project.Path, commit, file, request.Token));
            if (!request.IsCancellationRequested) Patch = text;
        }
        catch (Exception error) { if (!request.IsCancellationRequested) Patch = error.Message; }
        finally { if (ReferenceEquals(_patch, request)) _patch = null; }
    }

    /// <summary>
    /// Cancels active reads when the window closes.
    /// </summary>
    public void Close()
    {
        _closed = true;
        _reading?.Cancel();
        _statusRequest?.Cancel();
        _listing?.Cancel();
        _patch?.Cancel();
    }

    public string Name => _project.Name;
    [ObservableProperty] public partial string WorkingTree { get; set; } = "";
    [ObservableProperty] public partial bool Loading { get; set; }
    [ObservableProperty] public partial bool More { get; set; }
    [ObservableProperty] public partial bool CurrentOnly { get; set; }
    [ObservableProperty] public partial string Checkout { get; set; } = "";
    [ObservableProperty] public partial string[] Pending { get; set; } = [];
    [ObservableProperty] public partial string Query { get; set; } = "";
    [ObservableProperty] public partial string Status { get; set; } = "";
    [ObservableProperty] public partial int GraphWidth { get; set; }
    [ObservableProperty] public partial ObservableCollection<CommitRow> Rows { get; set; } = [];
    [ObservableProperty] public partial CommitRow? Selected { get; set; }
    [ObservableProperty] public partial string Detail { get; set; } = "";
    [ObservableProperty] public partial GitChange[] Files { get; set; } = [];
    [ObservableProperty] public partial GitChange? File { get; set; }
    [ObservableProperty] public partial string Patch { get; set; } = "";

    [ObservableProperty] public partial PatchLine[] Lines { get; set; } = [];

    public const int SPACING = 18;
    private const int PADDING = 22;
    private const int PAGE = 200;
    private CommitGraph _graph = new();
    private readonly IGitHistory _git;
    private readonly Project _project;
    private CancellationTokenSource? _reading;
    private CancellationTokenSource? _statusRequest;
    private CancellationTokenSource? _listing;
    private CancellationTokenSource? _patch;
    private bool _closed;
}
