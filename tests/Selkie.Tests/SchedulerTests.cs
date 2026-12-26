using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Selkie.Abstractions;
using Selkie.Core;
using Selkie.Models.Ideas;
using Selkie.Models.Board;
using Selkie.Models.Projects;
using Selkie.Models.Workflows;
using Selkie.Persistence;
using Selkie.Presentation.ViewModels;
using Xunit;

namespace Selkie.Tests;

public sealed class SchedulerTests : IAsyncLifetime
{
    [Theory]
    [InlineData("simple", 799, "Mini", "low")]
    [InlineData("complex", 800, "standard", "high")]
    [InlineData("no mini", 0, "standard", "low")]
    [InlineData("limited", 0, "Mini", "medium")]
    [InlineData("empty", 0, "", "")]
    [InlineData("task model", 0, "", "")]
    [InlineData("task effort", 0, "", "")]
    [InlineData("project model", 0, "custom", "")]
    [InlineData("project effort", 0, "", "high")]
    public async Task RoutesOnlyUnpinnedAttemptsUsingAvailableModelsAndEfforts(
        string scenario, int length, string model, string effort)
    {
        var standard = new AgentModel("standard", "Full", ["low", "high"], "high", true);
        var mini = new AgentModel("Mini", "Small", scenario == "limited" ? ["medium"] : ["low"], "medium", false);
        var pinned = scenario.StartsWith("task") || scenario.StartsWith("project");
        var catalog = new TestDesktop
        {
            Folder = _folder.FullName, Offline = pinned,
            Models = scenario switch { "empty" => [], "no mini" => [standard], _ => [standard, mini] }
        };
        var project = _project with
        {
            Policy = _project.Policy with { RouteModels = true },
            Model = scenario == "project model" ? "custom" : "",
            Effort = scenario == "project effort" ? "high" : ""
        };
        var item = NewTask("Route").Edit("Route", new string('a', length), Priority.Normal,
            scenario == "task model" ? "custom" : "", scenario == "task effort" ? "low" : "").Start();
        var routing = new List<string>();
        var attempt = new Attempt(project, item, _ => { },
            (area, message) => { if (area == "Routing") routing.Add(message); },
            (_, _) => throw new InvalidOperationException());
        _agent.Run = (turn, _) =>
        {
            Assert.Equal(model, turn.Project.Model);
            Assert.Equal(effort, turn.Project.Effort);
            Assert.Equal(item.Model, turn.Item.Model);
            Assert.Equal(item.Effort, turn.Item.Effort);
            return Task.FromResult("done");
        };
        var execution = new AttemptExecution(_store, _agent, new StackVerifier(), new GitWorkspace(),
            new GitRepositoryProbe(), new Codex.AgentResponses(), catalog: catalog);
        using var session = new Session();
        Assert.Equal("done", await execution.ExecuteAsync(attempt, session, default));
        if (pinned || scenario == "empty") Assert.Empty(routing);
        else Assert.Equal(model + " · " + effort, Assert.Single(routing));
    }

    public Task InitializeAsync()
    {
        File.WriteAllText(Path.Combine(_folder.CreateSubdirectory(".git").FullName, "HEAD"), "ref: refs/heads/main");
        _project = new Project("Local", new RepositoryPath(_folder.FullName));
        var settings = new StorageOptions { FilePath = Path.Combine(_folder.FullName, "db") };
        _store = new SqliteStore(Options.Create(settings));
        _board = TestBoard.Create(_store, _agent, _logs.CreateLogger<Board>(),
            new GitRepositoryProbe(), new GitWorkspace(), new StackVerifier());
        _board.Save(_project);
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        await _board.DisposeAsync();
        _logs.Dispose();
        foreach (var file in _folder.EnumerateFiles("*", SearchOption.AllDirectories)) file.IsReadOnly = false;
        _folder.Delete(true);
    }

    [Theory]
    [InlineData("quota")]
    [InlineData("hours")]
    [InlineData("tokens")]
    [InlineData("combined")]
    public async Task CompletingHeldRunRestoresIdleStateWithoutStartingOtherWork(string restriction)
    {
        var first = NewTask("First");
        var other = NewTask("Other");
        _board.EnqueuePlan([first, other]);
        _agent.Run = (attempt, _) =>
        {
            attempt.Progress!("Usage", "counts", new EventContext
            {
                ThreadId = "test", TurnId = "turn", Total = new TokenCounts { Total = 40 }
            });
            if (restriction is "quota" or "combined")
                attempt.Limits!([new RateWindow { UsedPercent = 100, Resets = DateTimeOffset.UtcNow.AddHours(1) }]);
            return Task.FromResult("Built");
        };
        _board.RunPlan(_project.Id, new PlanRun { Cards = [first.Id], Tokens = 100 });
        await WaitFor(t => t.Stage == Stage.Review);
        var hour = DateTime.Now.Hour;
        var limits = restriction switch
        {
            "hours" => new MachineLimits { From = (hour + 2) % 24, To = (hour + 3) % 24 },
            "tokens" => new MachineLimits { DailyTokens = 40 },
            "combined" => new MachineLimits { Pressure = true, DailyTokens = 40, Workers = 1 },
            _ => new MachineLimits()
        };
        _board.Machine(limits, "Waiting for memory");
        var status = _board.ReadDispatchStatus(_project.Id);
        Assert.NotEmpty(status!.Hold);
        Assert.NotNull(status.Plan);
        _board.Accept(first.Id);
        Assert.True(_board.CanStartPlan);
        Assert.Null(_board.ActivePlan);
        Assert.False(_board.Running);
        _board.Machine(new MachineLimits(), "");
        Assert.Equal(Stage.Todo, Items().Single(t => t.Id == other.Id).Stage);
        var run = _store.Projects().Single().Policy.LastPlan!;
        Assert.Equal(40, run.Used);
        Assert.Single(run.Timeline, row => row.EndsWith("Completed"));
    }

    [Fact]
    public async Task ProjectCreationAcceptsOnlyAnUnsentIdeaForThatProject()
    {
        var path = RepositoryPath.NewChild(_folder.FullName, "Prototype");
        var project = new Project("Prototype", path);
        var architect = new AgentProfile { Name = "Architect", Instructions = "Ask questions" };
        var original = Idea.Start(project.Id, architect);
        var draft = original.Draft with { Input = "Build a dashboard" };
        foreach (var invalid in new[]
        {
            Idea.Start(_project.Id, architect), original.Next(), original,
            original with { Draft = draft with { ThreadId = "prior" } },
            original with { Draft = draft with { TaskIds = [NewTask("Prior").Id] } },
            original with { Draft = draft with { Messages = [new IdeaMessage { Speaker = "You", Text = "Hi" }] } },
            original with { Draft = draft with { Proposal = [new IdeaTask { Title = "Prototype" }] } }
        })
        {
            var error = await Assert.ThrowsAsync<ArgumentException>(() =>
                _board.CreateProjectAsync(project, invalid, default));
            Assert.Contains("unsent idea", error.Message);
            Assert.False(Directory.Exists(path.Value));
        }
    }

    [Fact]
    public async Task InvalidPlanInputsAndMovesLeaveSavedTasksUntouched()
    {
        var first = NewTask("First");
        var second = NewTask("Second");
        var foreign = new Project("Other", new RepositoryPath(_folder.CreateSubdirectory("other").FullName));
        var external = new WorkItem(foreign.Id, "Other");
        Assert.Throws<ArgumentException>(() => _board.Save(external));
        foreach (WorkItem[] batch in new WorkItem[][]
        {
            [], [external], [first, external], [first.Start()], [first.WithFullAccess(true)]
        })
            Assert.Throws<ArgumentException>(() => _board.EnqueuePlan(batch));
        Assert.Empty(_store.Tasks());
        _board.EnqueuePlan([first, second]);
        Assert.Throws<ArgumentException>(() => _board.EnqueuePlan([first]));
        _board.Machine(new MachineLimits { Pressure = true }, "Busy");
        _board.Schedule(true);
        Assert.Throws<InvalidOperationException>(() => _board.EnqueuePlan([NewTask("Extra")], true));
        _board.Schedule(false);
        _board.Machine(new MachineLimits(), "");
        _board.MoveTo(first.Id, first.Id);
        _board.Move(first.Id, true);
        _board.Move(second.Id, false);
        _agent.Run = (_, _) => Task.FromResult("Built");
        _board.Start(first.Id);
        var review = await WaitFor(t => t.Stage == Stage.Review);
        Assert.Throws<InvalidOperationException>(() => _board.Move(review.Id, false));
        Assert.Throws<InvalidOperationException>(() => _board.MoveTo(first.Id, second.Id));
        Assert.Throws<InvalidOperationException>(() => _board.MoveTo(second.Id, first.Id));
        Assert.Throws<InvalidOperationException>(() => _board.PlanTasks([review], "", Priority.High));
        Assert.Throws<InvalidOperationException>(() =>
            _board.PlanTasks([Items().Single(i => i.Id == second.Id), external], "", Priority.High));
        Assert.Equal(2, _store.Tasks().Count);
        Assert.All(_store.Tasks(), task => Assert.Equal(Priority.Normal, task.Priority));
    }

    [Fact]
    public async Task DependentWaitsForEveryHoldToClearAndStartsExactlyOnce()
    {
        var first = NewTask("Build");
        var next = NewTask("Verify").WithDependencies([first.Id]);
        _board.EnqueuePlan([first, next]);
        _agent.Run = (attempt, _) =>
        {
            attempt.Progress!("Usage", "counts", new EventContext
            {
                ThreadId = attempt.Item.Title, TurnId = "turn", Total = new TokenCounts { Total = 10 }
            });
            return Task.FromResult("Ready");
        };
        _board.RunPlan(_project.Id, new PlanRun { Cards = [first.Id, next.Id] });
        await WaitFor(t => t.Stage == Stage.Review);
        var limits = new MachineLimits { Pressure = true, Workers = 1, DailyTokens = 10 };
        _board.Machine(limits, "Waiting for memory");
        _board.Accept(first.Id);
        Assert.Equal("Daily token limit reached", _board.HoldReason);
        _board.Machine(limits with { DailyTokens = 0 }, null);
        Assert.Equal("Waiting for memory", _board.HoldReason);
        Assert.Equal(Stage.Todo, Items().Single(t => t.Id == next.Id).Stage);
        Assert.True(_board.Running);
        _board.Machine(limits with { DailyTokens = 0 }, "");
        _board.Machine(limits, "");
        var completed = await WaitFor(t => t.Id == next.Id && t.Stage == Stage.Review);
        Assert.Equal(1, completed.Attempt);
        _board.Accept(next.Id);
        Assert.Null(_board.ActivePlan);
        Assert.Equal(20, _store.Projects().Single().Policy.LastPlan!.Used);
    }

    [Fact]
    public async Task ChatTitleStopsBeforeAnEmojiAtTheStorageBoundary()
    {
        _agent.Run = (_, _) => Task.FromResult("Built");
        var prefix = new string('a', 89);
        var text = prefix + "\U0001F680 launch";
        var started = _board.StartSession(_project.Id, text);
        await WaitFor(t => t.Stage == Stage.Review);
        var persisted = _store.Tasks().Single();
        Assert.Equal(text, persisted.Description);
        Assert.Equal(prefix, started.Title);
        Assert.Equal(prefix, persisted.Title);
    }

    [Fact]
    public void TextPreviewsRespectCompletePairsAndEmptyBounds()
    {
        Assert.Equal("🚀", TextPreview.Prefix("🚀x", 2));
        Assert.Empty(TextPreview.Prefix("🚀", 1));
        Assert.Empty(TextPreview.Prefix("text", 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => TextPreview.Prefix("text", -1));
    }

    [Fact]
    public async Task CompletedPlanAllowsNextPlanToWaitForCapacity()
    {
        _agent.Run = (_, _) => Task.FromResult("Built");
        var first = NewTask("First");
        var next = NewTask("Second");
        _board.Save(first);
        _board.Save(next);
        _board.RunPlan(_project.Id, new PlanRun { Cards = [first.Id] });
        await WaitFor(t => t.Stage == Stage.Review);
        _board.Machine(new MachineLimits { Pressure = true }, "Waiting for disk space");
        _board.Accept(first.Id);
        Assert.Equal(Stage.Done, Items().Single(i => i.Id == first.Id).Stage);
        _board.RunPlan(_project.Id, new PlanRun { Cards = [next.Id] });
        Assert.Equal(Stage.Todo, Items().Single(i => i.Id == next.Id).Stage);
    }

    [Fact]
    public async Task FinalAcceptanceClosesRunDuringMachinePressure()
    {
        _agent.Run = (_, _) => Task.FromResult("Built");
        var first = NewTask("First");
        _board.Save(first);
        _board.RunPlan(_project.Id, new PlanRun { Cards = [first.Id] });
        await WaitFor(t => t.Stage == Stage.Review);
        _board.Machine(new MachineLimits { Pressure = true }, "Waiting for disk space");
        _board.Accept(first.Id);
        Assert.Equal(Stage.Done, Items().Single().Stage);
        Assert.False(_board.Running);
        Assert.EndsWith("Completed", _store.Projects().Single().Policy.LastPlan!.Timeline.Last());
    }

    [Fact]
    public void RejectsInvalidInputsAcrossTasksAndSavedIdeas()
    {
        var file = TaskAttachment.Create(Path.Combine(_folder.FullName, "note.txt"), "hello"u8.ToArray());
        var task = NewTask("Inputs");
        Assert.Throws<ArgumentNullException>(() => task.WithAttachments([null!]));
        Assert.Throws<ArgumentException>(() => task.WithAttachments([file, file]));
        var review = task.Start().Attach("thread").Complete("done");
        Assert.Throws<ArgumentException>(() => review.RequestChanges("Update", [file]));
        var idea = Idea.Start(_project.Id, new AgentProfile { Name = "Planner", Instructions = "Plan" });
        var message = new IdeaMessage { Speaker = "You", Text = "Read", Files = [file, file] };
        var draft = idea.Draft with { Messages = [message] };
        Assert.Throws<ArgumentException>(draft.Validate);
    }

    [Fact]
    public void ReservesRoadmapsAndWorkerSlotsWithinOneBatch()
    {
        var project = _project with { UseWorktrees = true, MaxConcurrency = 2 };
        var first = NewTask("First").Plan("API").Place(1);
        var duplicate = NewTask("Duplicate").Plan("api").Place(2);
        var next = NewTask("Next").Plan("UI").Place(3);
        var last = NewTask("Last").Place(4);
        var items = new[] { last, next, duplicate, first }.ToDictionary(t => t.Id);
        Assert.Equal([first, next], QueuePolicy.Select(project, items, []));
        Assert.Empty(QueuePolicy.Select(project with { QueuePaused = true }, items, []));
        items[first.Id] = first.Start();
        Assert.Empty(QueuePolicy.Select(project, items, [first.Id]));
    }

    [Fact]
    public void RejectsStaleSettingsAndPreservesCurrentPolicy()
    {
        var original = _board.Projects().Single();
        var updated = original with { Policy = original.Policy with { IncludeMap = !original.Policy.IncludeMap } };
        _board.Save(updated, original);
        Assert.Throws<InvalidOperationException>(() => _board.Save(original with { Name = "Changed" }, original));
        Assert.Equal(updated, _board.Projects().Single());
    }

    [Fact]
    public async Task SharedMemoryBoundsHistoryAndRanksMultilingualMatchesAheadOfRecency()
    {
        var decisions = Enumerable.Range(0, 10).Select(i => new ArchitectureDecision
        {
            Title = $"Decision {i}", Reason = i == 0 ? "Курсы валют" : "Nonmatching topic",
            Recorded = DateTimeOffset.UtcNow.AddDays(i - 10)
        }).ToArray();
        var memory = new ProjectMemory { ShareSummaries = true, Decisions = [.. decisions] };
        _board.Save(_project with { Policy = _project.Policy with { Knowledge = memory } });
        var done = Enumerable.Range(0, 10).Select(i =>
            NewTask($"Card {i}").Place(i + 1).Start().Complete(i == 0 ? "Курсы" : $"Result {i}").Accept()).ToList();
        done.Add(NewTask("Курсы hidden").Start().Complete("Excluded outcome").Accept().Annotate(""));
        _store.Save(done);
        await using var reloaded = TestBoard.Create(_store, _agent, _logs.CreateLogger<Board>(),
            new GitRepositoryProbe(), new GitWorkspace(), new StackVerifier());
        var preview = await reloaded.PreviewContextAsync(_project.Id, "КУРСЫ", default);
        Assert.Equal(6, preview.Split("Decision ").Length - 1);
        Assert.Equal(5, preview.Split("Card ").Length - 1);
        Assert.Contains("Decision 0", preview);
        Assert.Contains("Card 0", preview);
        Assert.Contains("Card 9", preview);
        Assert.DoesNotContain("Card 1", preview);
        Assert.DoesNotContain("Excluded outcome", preview);
        var recent = await reloaded.PreviewContextAsync(_project.Id, "", default);
        Assert.DoesNotContain("Card 0", recent);
        Assert.DoesNotContain("Decision 0", recent);
    }

    [Fact]
    public async Task SharedMemoryIsPreviewableAndReachesPlanningAndExecutionOnlyAfterSave()
    {
        var task = NewTask("Currency");
        _agent.Run = (_, _) => Task.FromResult("Original result");
        _board.Save(task);
        _board.Start(task.Id);
        await WaitFor(t => t.Stage == Stage.Review);
        _board.Accept(task.Id);
        var accepted = Assert.Single(Items());
        Assert.Empty(await _board.PreviewContextAsync(_project.Id, "Currency", default));
        var active = new ArchitectureDecision { Title = "UTC", Reason = "Avoid timezone bugs" };
        var retired = new ArchitectureDecision
        {
            Title = "Outdated", Reason = "Replaced", Retired = DateTimeOffset.UtcNow.AddMinutes(1)
        };
        var draft = new MemoryChange
        {
            Original = _project, Stack = ".NET 10", Notes = "Rates", Guidelines = "Use async",
            Knowledge = new ProjectMemory
            {
                Architecture = "Hosted service", ShareSummaries = true, Decisions = [retired, active]
            },
            Summaries = new Dictionary<WorkItem, string?> { [accepted] = "Hourly refresh" }
        };
        var preview = await _board.PreviewMemoryAsync(draft, "Currency", default);
        Assert.Contains("Hosted service", preview);
        Assert.Contains("Avoid timezone bugs", preview);
        Assert.Contains("Hourly refresh", preview);
        Assert.DoesNotContain("Original result", preview);
        Assert.DoesNotContain("Outdated", preview);
        Assert.Empty(await _board.PreviewContextAsync(_project.Id, "Currency", default));
        _board.SaveMemory(draft);
        Assert.Equal(preview, await _board.PreviewContextAsync(_project.Id, "Currency", default));
        Assert.Throws<InvalidOperationException>(() => _board.SaveMemory(draft));
        var calls = new List<string>();
        _agent.Run = (attempt, _) =>
        {
            calls.Add(attempt.AnalysisOnly ? attempt.Item.Title : attempt.Project.Instructions);
            return Task.FromResult(attempt.AnalysisOnly ? """[{"title":"Test"}]""" : "Ready");
        };
        await _board.PlanAsync(_project.Id, "Currency", default);
        var idea = Idea.Start(_project.Id, new AgentProfile { Name = "Architect", Instructions = "Ask" });
        await _board.DiscussAsync(idea with { Draft = idea.Draft with { Input = "Currency" } }, null, default);
        var next = NewTask("Use currency");
        _board.Save(next);
        _board.Start(next.Id);
        await WaitFor(t => t.Id == next.Id && t.Stage == Stage.Review);
        Assert.Equal(3, calls.Count);
        Assert.All(calls, text =>
        {
            Assert.Contains("Hourly refresh", text);
            Assert.Contains("Hosted service", text);
            Assert.DoesNotContain("Outdated", text);
        });
        _board.Reopen(task.Id);
        Assert.DoesNotContain("Hourly refresh", await _board.PreviewContextAsync(_project.Id, "", default));
        _board.Delete(task.Id);
        Assert.DoesNotContain("Currency", await _board.PreviewContextAsync(_project.Id, "", default));
    }

    [Fact]
    public async Task SharedMemoryRejectsChangedOrUnrelatedSummariesAndPreservesCurrentQueueState()
    {
        var task = NewTask("Store rates");
        _agent.Run = (_, _) => Task.FromResult("Cached result");
        _board.Save(task);
        _board.Start(task.Id);
        await WaitFor(t => t.Stage == Stage.Review);
        _board.Accept(task.Id);
        var done = Assert.Single(Items());
        var change = new MemoryChange
        {
            Original = _project, Stack = "", Guidelines = "", Notes = "Notes",
            Knowledge = new ProjectMemory { ShareSummaries = true }
        };
        var other = new WorkItem(ProjectId.New(), "Private").Start().Complete("Secret").Accept();
        Assert.Throws<InvalidOperationException>(() => _board.SaveMemory(change with
            { Summaries = new Dictionary<WorkItem, string?> { [other] = "Other project" } }));
        _board.Reopen(task.Id);
        _board.Accept(task.Id);
        Assert.Throws<InvalidOperationException>(() => _board.SaveMemory(change with
            { Summaries = new Dictionary<WorkItem, string?> { [done] = "Outdated" } }));
        Assert.Empty(await _board.PreviewContextAsync(_project.Id, "", default));
        _board.SetQueuePaused(_project.Id, true);
        _board.SaveMemory(change);
        Assert.True(Assert.Single(_board.Projects()).QueuePaused);
        var visible = await _board.PreviewContextAsync(_project.Id, "", default);
        Assert.Contains("Cached result", visible);
        Assert.DoesNotContain("Secret", visible);
        _board.SaveMemory(change with
        {
            Original = Assert.Single(_board.Projects()),
            Summaries = new Dictionary<WorkItem, string?> { [Assert.Single(Items())] = "" }
        });
        Assert.DoesNotContain("Cached result", await _board.PreviewContextAsync(_project.Id, "", default));
    }

    [Fact]
    public void PagesLargeExecutionLogsAfterReopeningWithoutLosingTheirBoundaries()
    {
        var item = new WorkItem(_project.Id, "Read history");
        _board.Save(item);
        var path = Path.Combine(_folder.FullName, "db");
        using (var connection = new Microsoft.Data.Sqlite.SqliteConnection(
            new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString()))
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = """
                WITH RECURSIVE n(i) AS (SELECT 1 UNION ALL SELECT i+1 FROM n WHERE i < 100000)
                INSERT INTO Entry (WorkItemId, Attempt, At, Source, Text)
                SELECT $task, 1, datetime('now'), 'Verification', 'result ' || i FROM n
                """;
            command.Parameters.AddWithValue("$task", item.Id.Value);
            command.ExecuteNonQuery();
        }
        var reopened = new SqliteStore(Options.Create(new StorageOptions { FilePath = path }));
        Assert.Contains(item.Id, reopened.SearchHistory("RESULT 100000"));
        Assert.Empty(reopened.SearchHistory("result 100001"));
        var page = reopened.Page(item.Id, null, false);
        Assert.True(page.Older);
        Assert.Equal(HistoryPage.SIZE, page.Rows.Count);
        Assert.Equal("result 100000", page.Rows[^1].Text);
        var earlier = reopened.Page(item.Id, page.Rows[0].Id, false);
        Assert.True(earlier.Newer);
        var forward = reopened.Page(item.Id, earlier.Rows[^1].Id, true);
        Assert.Equal(page.Rows.Select(e => e.Id), forward.Rows.Select(e => e.Id));
    }

    [Fact]
    public async Task StarterPlanPersistsPausedAndInDependencyOrder()
    {
        var setup = new ProjectSetup
        {
            Database = "SQLite", Authentication = "JWT bearer", Frontend = true, Goal = "Store currency rates"
        };
        var project = new Project("Prototype", RepositoryPath.NewChild(_folder.FullName, "Prototype"))
        {
            Policy = new ExecutionPolicy { Starter = setup, Languages = new() { Main = setup.Profile() } }
        };
        await _board.CreateProjectAsync(project, null, default);
        var stored = _store.Projects().Single(p => p.Id == project.Id);
        Assert.True(stored.QueuePaused);
        Assert.Equal(setup, stored.Policy.Starter);
        var cards = _board.Tasks(project.Id).OrderBy(t => t.Position).ToArray();
        Assert.Equal(5, cards.Length);
        Assert.Empty(cards[0].Dependencies);
        Assert.All(cards, t => Assert.Equal(Stage.Todo, t.Stage));
        for (var i = 1; i < cards.Length; ++i)
            Assert.Equal(cards[i - 1].Id, Assert.Single(cards[i].Dependencies));
        Assert.Contains(setup.Goal, File.ReadAllText(Path.Combine(project.Path.Value, "AGENTS.md")));
    }

    [Fact]
    public async Task AlternativesRequireWorktreesAndProduceIndependentCards()
    {
        var desktop = new TestDesktop { Folder = _folder.FullName };
        desktop.Data.LastProject = _project.Id;
        var screen = new BoardViewModel(_board, desktop, desktop, desktop, desktop);
        const string goal = "Present the daily total";
        await Assert.ThrowsAsync<InvalidOperationException>(() => screen.ExperimentAsync(goal, "List\nTable"));
        _board.Save(_project with { UseWorktrees = true });
        screen.Project = Assert.Single(_board.Projects());
        await Assert.ThrowsAsync<ArgumentException>(() => screen.ExperimentAsync(goal, "List\nlist"));
        await screen.ExperimentAsync(goal, "List\nTable");
        var cards = _board.Tasks(_project.Id);
        Assert.Equal(2, cards.Count);
        Assert.StartsWith("Experiment / ", Assert.Single(cards.Select(t => t.Roadmap).Distinct()));
        Assert.All(cards, t =>
        {
            Assert.Equal(Stage.Todo, t.Stage);
            Assert.Empty(t.Dependencies);
            Assert.False(t.FullAccess);
        });
    }

    [Fact]
    public async Task ProjectCreationRegistersCleanMainWithUnsentIdeaAndNoCards()
    {
        var path = RepositoryPath.NewChild(_folder.FullName, "Rates demo");
        var project = new Project("Rates", path);
        var idea = Idea.Start(project.Id, new AgentProfile { Name = "Architect", Instructions = "Ask questions" });
        var draft = idea with { Draft = idea.Draft with { Title = "Rates", Input = "Expose exchange rates" } };
        await _board.CreateProjectAsync(project, draft, default);
        Assert.Equal("ref: refs/heads/main", File.ReadAllText(Path.Combine(path.Value, ".git", "HEAD")).Trim());
        Assert.True(File.Exists(Path.Combine(path.Value, ".git", "refs", "heads", "main")));
        Assert.Equal(project, _store.Projects().Single(p => p.Id == project.Id));
        var stored = Assert.Single(_store.Ideas(project.Id));
        Assert.Equal("Expose exchange rates", stored.Draft.Input);
        Assert.Empty(stored.Draft.Messages);
        Assert.Empty(_board.Tasks(project.Id));
        await Assert.ThrowsAsync<InvalidOperationException>(() => _board.CreateProjectAsync(project, draft, default));
    }

    [Fact]
    public async Task ProjectCreationRejectsCollisionsCancellationAndInvalidSettingsBeforeRegistration()
    {
        var path = RepositoryPath.NewChild(_folder.FullName, "Existing");
        var project = new Project("Existing", path);
        await Assert.ThrowsAsync<ArgumentException>(() =>
            _board.CreateProjectAsync(project with { MaxConcurrency = 2 }, null, default));
        Assert.False(Directory.Exists(path.Value));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            _board.CreateProjectAsync(project, null, new CancellationToken(true)));
        Assert.False(Directory.Exists(path.Value));
        Directory.CreateDirectory(path.Value);
        var original = Path.Combine(path.Value, "user.txt");
        File.WriteAllText(original, "untouched");
        await Assert.ThrowsAsync<IOException>(() => _board.CreateProjectAsync(project, null, default));
        Assert.Equal("untouched", File.ReadAllText(original));
        Assert.False(Directory.Exists(Path.Combine(path.Value, ".git")));
        Assert.Single(_board.Projects());
    }

    [Theory]
    [InlineData("..")]
    [InlineData("CON.txt")]
    [InlineData("a/b")]
    [InlineData(".git")]
    [InlineData("temp.")]
    public void NewCheckoutMustBeOneValidChildFolder(string name)
    {
        Assert.Throws<ArgumentException>(() => RepositoryPath.NewChild(_folder.FullName, name));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task IdeaDiscussionResumesAndOnlyApprovedCardsCanRun(bool start)
    {
        var architect = new AgentProfile { Name = "Architect", Instructions = "Use MVVM", Access = ProfileAccess.Task };
        var flow = new Workflow { Name = "Build", Developer = architect };
        var idea = Idea.Start(_project.Id, architect);
        var path = Path.Combine(_folder.FullName, "spec.md");
        File.WriteAllText(path, "Rates");
        var file = TaskAttachment.Create(path, File.ReadAllBytes(path));
        var turns = 0;
        _agent.Run = (attempt, _) =>
        {
            if (!attempt.AnalysisOnly) return Task.FromResult("Ready");
            Assert.True(attempt.ReadOnly);
            Assert.False(attempt.FullAccess);
            Assert.Contains("Use MVVM", attempt.Item.Title);
            if (turns++ == 0)
            {
                Assert.Equal(file, Assert.Single(attempt.Item.Attachments));
                attempt.Thread("idea-thread");
                return Task.FromResult("How often?");
            }
            Assert.Equal("idea-thread", attempt.Conversation);
            Assert.Empty(attempt.Item.Attachments);
            Assert.Contains("Hourly", attempt.Item.Title);
            return Task.FromResult("""
                [{"title":"Fetch","description":"Cache","criteria":"Rates available","instructions":"Use DI",
                  "workflow":"Build","fullAccess":true},
                 {"title":"Expose","description":"MCP","criteria":"Tool works","dependsOn":[1]}]
                """);
        };
        _board.Schedule(!start);
        var saved = _board.SaveIdea(idea with { Draft = idea.Draft with { Input = "Rates", Files = [file] } });
        await _board.DiscussAsync(saved, null, default);
        var reopened = Assert.Single(_board.Ideas(_project.Id));
        Assert.Equal("How often?", reopened.Draft.Messages.Last().Text);
        var plan = await _board.DiscussAsync(reopened with { Draft = reopened.Draft with { Input = "Hourly" } },
            new Dictionary<string, Workflow> { ["Build"] = flow }, default);
        Assert.Empty(Items());
        var approved = _board.ApproveIdea(plan, start);
        Assert.Equal(2, approved.Draft.TaskIds.Length);
        Assert.Empty(approved.Draft.Proposal);
        Assert.Throws<InvalidOperationException>(() => _board.ApproveIdea(plan, false));
        Assert.Equal(2, Items().Count);
        Assert.Equal(!start, _board.Projects().Single().QueuePaused);
        var first = Items().Single(t => t.Title == "Fetch");
        Assert.False(first.FullAccess);
        Assert.Equal("Use DI", first.Instructions);
        Assert.Equal(flow, first.Workflow);
        var second = Items().Single(t => t.Title == "Expose");
        Assert.Equal(first.Id, Assert.Single(second.Dependencies));
        Assert.Equal(Stage.Todo, second.Stage);
        if (start) await WaitFor(t => t.Stage == Stage.Review);
        else Assert.Equal(Stage.Todo, first.Stage);
    }

    [Fact]
    public async Task InvalidProposalLeavesUnsentDraftIntact()
    {
        var idea = Idea.Start(_project.Id, new AgentProfile { Name = "Design", Instructions = "Think" });
        var saved = _board.SaveIdea(idea with { Draft = idea.Draft with { Input = "First idea" } });
        _agent.Run = (_, _) => Task.FromResult("""
            [{"title":"Cycle","description":"Bad","criteria":"Never","dependsOn":[1]}]
            """);
        await Assert.ThrowsAsync<InvalidDataException>(() =>
            _board.DiscussAsync(saved, new Dictionary<string, Workflow>(), default));
        Assert.Empty(Items());
        Assert.Equal("First idea", Assert.Single(_board.Ideas(_project.Id)).Draft.Input);
    }

    [Fact]
    public async Task LargeQueueRetainsDependenciesAcrossRepeatedRestarts()
    {
        const int size = 1000;
        var cards = Enumerable.Range(1, size).Select(i => NewTask($"Card {i}")).ToArray();
        for (var i = 1; i < cards.Length; i++)
            cards[i] = cards[i].WithDependencies([cards[i - 1].Id]);
        _board.EnqueuePlan(cards);
        Assert.Equal(size, _board.Snapshot().Count);
        for (var cycle = 0; cycle < 3; cycle++)
        {
            await _board.DisposeAsync();
            _board = TestBoard.Create(_store, _agent, _logs.CreateLogger<Board>(), new GitRepositoryProbe(),
                new GitWorkspace(), new StackVerifier());
            Assert.Equal(cards[^2].Id, Items().Last().Dependencies.Single());
            Assert.Throws<InvalidOperationException>(() => _board.Start(cards[^1].Id));
            Assert.Empty(_store.Checkpoints(cards[^1].Id, 1));
        }
    }

    [Fact]
    public void DeliveryCannotBypassAnIndependentReview()
    {
        var policy = new ExecutionPolicy
        {
            AutoMerge = true, AutoCommit = true, RequireTests = true, FastForwardOnly = true, TargetBranch = "main"
        };
        var project = _project with
        {
            Policy = policy, ReviewWithCodex = true, VerifyBuild = true, VerifyTests = true, UseWorktrees = true
        };
        Assert.Throws<ArgumentException>(() => _board.Save(project));
    }

    [Fact]
    public void ImportedPluginCannotSetHostCommands()
    {
        Assert.Throws<ArgumentException>(() => new ExecutionPolicy { CheckPreset = 5 }.Validate());
        Assert.False(GraphNode.UsesAgent(NodeKind.Plugin));
        Assert.True(GraphNode.CanFail(NodeKind.Plugin));
    }

    [Fact]
    public async Task BudgetStopsAnActiveAttempt()
    {
        _board.Save(_project with { Policy = new ExecutionPolicy { TokenBudget = 50 } });
        _agent.Run = (attempt, _) =>
        {
            attempt.Progress!("Usage", "updates", new EventContext
            {
                ThreadId = "test", TurnId = "test", Total = new TokenCounts { Total = 51 }
            });
            return Task.FromResult("ignored");
        };
        var task = NewTask("Budget");
        _board.Save(task);
        _board.Start(task.Id);
        var stopped = await WaitFor(t => t.Stage == Stage.Blocked);
        Assert.Contains("budget", stopped.Reason);
    }

    [Fact]
    public void BudgetIgnoresResumedBaselinesAndRepeatedCounters()
    {
        var usage = new UsageCounter();
        var context = new EventContext
            { ThreadId = "one", TurnId = "test", Resumed = true, Total = new TokenCounts { Total = 100 } };
        Assert.Equal(0, usage.Add(context));
        Assert.True(usage.Partial);
        Assert.Equal(30, usage.Add(context with { Total = new TokenCounts { Total = 130 } }));
        Assert.Equal(0, usage.Add(context));
        Assert.Equal(100, usage.Add(context with { ThreadId = "two", Resumed = false }));
        Assert.Equal(130, usage.Total);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DelegationSharesOnlyBoundedReadOnlyAdvice(bool fenced)
    {
        _board.Save(_project with { Policy = new ExecutionPolicy { DelegateReviews = true } });
        var item = NewTask("Work").WithWorkflow(new Workflow
        {
            Name = "Team", Turns = 5,
            Developer = new AgentProfile { Name = "Dev", Instructions = "Code", Access = ProfileAccess.Workspace }
        });
        var count = 0;
        _agent.Run = (stage, _) =>
        {
            Interlocked.Increment(ref count);
            if (stage.Profile!.Name == "Dev")
            {
                Assert.Contains("Use the fixture", stage.StagePrompt);
                return Task.FromResult("Ready");
            }
            Assert.True(stage.ReadOnly);
            const string assignments = """{"Architecture":"Which service?","Testing":"Which fixture?"}""";
            return Task.FromResult(stage.Profile.Name != "Coordinator" ? "Needs fixture" :
                stage.StagePrompt.Contains("Needs fixture") ? "Use the fixture" :
                fenced ? $"```json\r\n{assignments}\r\n```" : assignments);
        };
        _board.Save(item);
        _board.Start(item.Id);
        var result = await WaitFor(t => t.Stage == Stage.Review || t.Stage == Stage.Blocked);
        Assert.True(result.Stage == Stage.Review, result.Reason);
        Assert.Equal(5, count);
    }

    [Fact]
    public void BulkPlanningRejectsStaleCardsAndPersistsSchedule()
    {
        _board.EnqueuePlan([NewTask("One"), NewTask("Two")]);
        var cards = _board.Tasks(_project.Id);
        Assert.Throws<ArgumentException>(() => _board.PlanTasks(cards, "a/b/c/d/e", Priority.High));
        _board.PlanTasks(cards, "June / Payments / Read / List", Priority.High);
        Assert.Throws<InvalidOperationException>(() => _board.PlanTasks(cards, "old", Priority.Low));
        Assert.All(_store.Tasks(), task =>
        {
            Assert.Equal(Priority.High, task.Priority);
            Assert.Equal("June / Payments / Read / List", task.Roadmap);
        });
    }

    [Fact]
    public async Task ExhaustedQuotaHoldsQueuedWorkUntilReset()
    {
        var first = NewTask("First");
        var second = NewTask("Second");
        var reset = DateTimeOffset.UtcNow;
        _agent.Run = (attempt, _) =>
        {
            if (attempt.Item.Id == first.Id)
            {
                reset = DateTimeOffset.UtcNow.AddSeconds(1);
                attempt.Limits!([new RateWindow { UsedPercent = 100, Resets = reset }]);
            }
            return Task.FromResult("Done");
        };
        _board.EnqueuePlan([first, second]);
        _board.Schedule(true);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (_board.Snapshot().Any(t => t.Stage != Stage.Review)) await Task.Delay(20, timeout.Token);
        Assert.True(_board.Snapshot().Single(t => t.Id == second.Id).StartedAt >= reset.UtcDateTime);
    }

    [Theory]
    [InlineData(true, Stage.Review)]
    [InlineData(false, Stage.Blocked)]
    public async Task StandardChecksCanRequestOneBoundedCorrection(bool recover, Stage expected)
    {
        await _board.DisposeAsync();
        var checks = new RetryVerifier(recover);
        _board = TestBoard.Create(_store, _agent, _logs.CreateLogger<Board>(), new GitRepositoryProbe(),
            new GitWorkspace(), checks);
        _board.Save(_project with { VerifyBuild = true, Policy = new ExecutionPolicy { Corrections = 1 } });
        var calls = 0;
        _agent.Run = (attempt, _) =>
        {
            calls++;
            if (calls > 1)
            {
                Assert.Equal("thread", attempt.Conversation);
                Assert.Contains("CS1002", attempt.StagePrompt);
            }
            attempt.Thread("thread");
            return Task.FromResult("Implementation");
        };
        var item = NewTask("Verify");
        _board.Save(item);
        _board.Start(item.Id);
        var stopped = await WaitFor(t => t.Stage == Stage.Blocked || t.Stage == Stage.Review);
        Assert.Equal(expected, stopped.Stage);
        Assert.Equal(2, calls);
        Assert.Equal(2, checks.Calls);
    }

    [Fact]
    public void IdeaGrantsMustMatchTheReviewedBatchAndCurrentProjectPolicy()
    {
        var idea = Idea.Start(_project.Id, new AgentProfile { Name = "Architect", Instructions = "Plan" });
        var row = new IdeaTask { Title = "Demo", Description = "Build", Criteria = "Test" };
        var plan = _board.SaveIdea(idea with { Draft = idea.Draft with { Proposal = [row, row] } });
        Assert.Throws<ArgumentException>(() => _board.ApproveIdea(plan, false, new HashSet<int> { 3 }));
        _board.Save(_project with { Policy = _project.Policy with { RequireSandbox = true } });
        Assert.Throws<InvalidOperationException>(() => _board.ApproveIdea(plan, true, new HashSet<int> { 2 }));
        Assert.Empty(Items());
        Assert.False(_board.Running);
        Assert.Equal(2, Assert.Single(_board.Ideas(_project.Id)).Draft.Proposal.Length);
        _board.Save(_project);
        var accepted = _board.ApproveIdea(plan, false, new HashSet<int> { 2 });
        Assert.Equal(accepted.Draft.TaskIds[1], Assert.Single(Items(), item => item.FullAccess).Id);
    }

    [Fact]
    public async Task ChangesAccessOnIdleCardsWithoutLosingResultsOrResumingPrivilegedThreads()
    {
        var card = NewTask("First pass");
        _board.Save(card);
        var original = Assert.Single(Items());
        _board.SetFullAccess(original, true);
        Assert.Throws<InvalidOperationException>(() => _board.SetFullAccess(original, false));
        Assert.True(Assert.Single(_store.Tasks()).FullAccess);
        _agent.Run = (attempt, _) =>
        {
            Assert.True(attempt.FullAccess);
            attempt.Thread("privileged");
            return Task.FromResult("First answer");
        };
        _board.Start(card.Id);
        var review = await WaitFor(t => t.Stage == Stage.Review);
        _board.Accept(review.Id);
        _board.SetFullAccess(Assert.Single(Items()), false);
        var accepted = Assert.Single(_store.Tasks());
        Assert.False(accepted.FullAccess);
        Assert.Null(accepted.ThreadId);
        Assert.Equal(Stage.Done, accepted.Stage);
        Assert.Equal("First answer", accepted.Result);
        _board.Reopen(card.Id);
        _agent.Run = (attempt, _) =>
        {
            Assert.False(attempt.FullAccess);
            Assert.Null(attempt.Conversation);
            Assert.Equal("Follow up", attempt.Item.FollowUp);
            attempt.Thread("restricted");
            return Task.FromResult("Second answer");
        };
        _board.RequestChanges(Assert.Single(Items()), "Follow up");
        var result = await WaitFor(t => t.Stage == Stage.Review);
        Assert.Equal("restricted", result.ThreadId);
        _board.SetFullAccess(result, true);
        Assert.True(Assert.Single(Items()).FullAccess);
        Assert.Contains(_board.History(card.Id), entry => entry.Text == "Full access revoked");
    }

    [Fact]
    public void ProjectLimitsBlockNewGrantsButAllowRevocationOfSavedOnes()
    {
        _board.Save(NewTask("Restricted").WithFullAccess(true));
        var desktop = new TestDesktop { Folder = _folder.FullName };
        var screen = new BoardViewModel(_board, desktop, desktop, desktop, desktop);
        screen.OpenTaskCommand.Execute(Assert.Single(screen.Dashboard.Grants));
        Assert.Equal("Full access", Assert.Single(screen.Lanes.SelectMany(lane => lane.Cards)).Access.Label);
        _board.Save(_project with { Policy = _project.Policy with { Access = ProfileAccess.Workspace } });
        screen.RefreshIfChanged();
        Assert.Equal("Grant restricted", Assert.Single(screen.Lanes.SelectMany(lane => lane.Cards)).Access.Label);
        var alert = Assert.Single(screen.Dashboard.Grants);
        Assert.Equal("Grant restricted", alert.Access.Label);
        Assert.True(alert.Access.CanChange);
        _board.SetFullAccess(alert.Item, false);
        screen.RefreshIfChanged();
        Assert.False(screen.Access!.CanChange);
        Assert.True(screen.Access.ShowHint);
        screen.EditCommand.Execute(EditorMode.Edit);
        Assert.False(screen.Editor.CanChangeAccess);
        Assert.Contains("Use task settings", screen.Editor.AccessHelp);
        var item = Assert.Single(Items());
        Assert.Throws<InvalidOperationException>(() => _board.SetFullAccess(item, true));
        Assert.Throws<InvalidOperationException>(() => _board.EditTask(item, item.WithFullAccess(true)));
        Assert.False(Assert.Single(_store.Tasks()).FullAccess);
    }

    [Fact]
    public void ProjectRestrictionCapsExistingFullAccess()
    {
        var item = NewTask("Limited").WithFullAccess(true);
        var policy = new ExecutionPolicy { Access = Selkie.Models.Workflows.ProfileAccess.Workspace };
        var attempt = new Selkie.Abstractions.Attempt(_project with { Policy = policy }, item,
            _ => { }, (_, _) => { }, (_, _) => throw new InvalidOperationException());
        Assert.False(attempt.FullAccess);
        Assert.True(attempt.Workspace);
        Assert.Throws<ArgumentException>(() => (policy with { Corrections = 3 }).Validate());
    }

    [Fact]
    public async Task FailedPreflightBlocksBeforeSpendingATurn()
    {
        await _board.DisposeAsync();
        _board = TestBoard.Create(_store, _agent, _logs.CreateLogger<Board>(), new GitRepositoryProbe(),
            new GitWorkspace(), new StackVerifier(), new BlockedEnvironment());
        _agent.Run = (_, _) => throw new InvalidOperationException("Unexpected turn");
        var item = NewTask("Preflight");
        _board.Save(item);
        _board.Start(item.Id);
        var stopped = await WaitFor(t => t.Stage == Stage.Blocked);
        Assert.Contains("Install Codex first.", stopped.Reason);
        Assert.Null(stopped.ThreadId);
    }

    [Fact]
    public async Task RepeatedQuestionsRetainIdentityAndRejectStaleAnswers()
    {
        var item = NewTask("Two identical questions");
        _board.Save(item);
        _agent.Run = async (attempt, _) =>
        {
            var first = await attempt.Ask(Block.Question, "Which option?");
            var second = await attempt.Ask(Block.Question, "Which option?");
            return first.Text + second.Text;
        };
        var desktop = new TestDesktop { Folder = _folder.FullName };
        var screen = new BoardViewModel(_board, desktop, desktop, desktop, desktop);
        _board.Start(item.Id);
        var original = await WaitFor(t => t.AwaitingInput);
        screen.RefreshIfChanged();
        Assert.True(screen.Overview);
        var first = Assert.Single(screen.Requests);
        first.Answer = "A";
        first.SendCommand.Execute(null);
        await WaitFor(t => t.AwaitingInput && !ReferenceEquals(t, original));
        screen.RefreshIfChanged();
        var second = Assert.Single(screen.Requests);
        Assert.NotSame(first, second);
        Assert.Empty(second.Answer);
        Assert.Throws<InvalidOperationException>(() => first.SendCommand.Execute(null));
        second.Answer = "B";
        second.SendCommand.Execute(null);
        Assert.Equal("AB", (await WaitFor(t => t.Stage == Stage.Review)).Result);
    }

    [Fact]
    public async Task ReplaysLargeHistoryInPagesAndMarksMissingBaselinesUnavailable()
    {
        var item = NewTask("Replay");
        _board.Save(item);
        _agent.Run = (attempt, _) =>
        {
            attempt.Thread("saved");
            return Task.FromResult("old result");
        };
        _board.Start(item.Id);
        await WaitFor(t => t.Stage == Stage.Review);
        var desktop = new TestDesktop { Folder = _folder.FullName };
        var screen = new BoardViewModel(_board, desktop, desktop, desktop, desktop);
        _agent.Run = (attempt, _) =>
        {
            attempt.Progress!("Usage", "thread total", new EventContext
            {
                Kind = EventKind.Usage, ThreadId = "saved", TurnId = "b", Resumed = true,
                Total = new TokenCounts { Total = 500 }
            });
            return Task.FromResult("latest");
        };
        var review = Assert.Single(Items());
        _board.RequestChanges(review, "continue");
        await WaitFor(t => t.Stage == Stage.Review);
        using var connection = new Microsoft.Data.Sqlite.SqliteConnection(
            new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder
            {
                DataSource = Path.Combine(_folder.FullName, "db"), Pooling = false
            }.ToString());
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            WITH RECURSIVE n(i) AS (SELECT 1 UNION ALL SELECT i+1 FROM n WHERE i < 600)
            INSERT INTO Entry (WorkItemId, Attempt, At, Source, Text)
            SELECT $task, 2, datetime('now'), 'Verification', 'check ' || i FROM n
            """;
        command.Parameters.AddWithValue("$task", item.Id.Value);
        command.ExecuteNonQuery();
        screen.ChooseCommand.Execute(_project);
        screen.SelectCommand.Execute(item);
        Assert.Contains("check 600", screen.History);
        Assert.True(screen.HasOlder);
        Assert.Equal(HistoryPage.SIZE, screen.Attempts.Selected!.Log.Count);
        var latest = screen.Attempts.Selected.Log.First().Id;
        screen.PageLogCommand.Execute("Older");
        Assert.True(screen.HasNewer);
        Assert.Equal(latest - 1, screen.Attempts.Selected!.Log.Last().Id);
        Assert.DoesNotContain("check 600", screen.History);
        screen.PageLogCommand.Execute("Older");
        Assert.False(screen.HasOlder);
        Assert.Contains("unavailable", screen.Attempts.Selected!.Usage);
        screen.PageLogCommand.Execute("Newer");
        Assert.Equal(latest - 1, screen.Attempts.Selected!.Log.Last().Id);
        screen.PageLogCommand.Execute("Latest");
        Assert.False(screen.HasNewer);
        Assert.Contains("Live", screen.PageNote);
        Assert.Contains("check 600", screen.History);
    }

    [Fact]
    public async Task OrdersFiveTasksAndWaitsForHumanWithoutStartingAnother()
    {
        var order = new List<string>();
        _agent.Run = async (attempt, _) =>
        {
            order.Add(attempt.Item.Title);
            if (attempt.Item.Title == "4")
            {
                attempt.Thread("saved");
                Assert.Equal(HumanReply.Answer("Yes"), await attempt.Ask(Block.Question, "Proceed?"));
                Assert.Equal(HumanReply.Decide(false), await attempt.Ask(Block.Approval, "Write?"));
            }
            attempt.Log("Agent", "Working");
            return "Ready";
        };
        for (var i = 0; i < 5; i++)
            _board.Save(NewTask(i.ToString()).Edit(i.ToString(), "", i == 4 ? Priority.High : Priority.Normal));
        _board.Move(Items()[2].Id, true);
        _board.Schedule(true);
        var prompt = await WaitFor(t => t.Block == Block.Question);
        Assert.Throws<InvalidOperationException>(() => _board.Start(Items()[0].Id));
        Assert.Throws<InvalidOperationException>(() => _board.Delete(prompt.Id));
        _board.Schedule(false);
        _board.Respond(prompt, HumanReply.Answer("Yes"));
        var approval = await WaitFor(t => t.Block == Block.Approval);
        Assert.Throws<InvalidOperationException>(() => _board.Respond(prompt, HumanReply.Answer("Yes")));
        Assert.Throws<ArgumentException>(() => _board.Respond(approval, HumanReply.Answer("Approve")));
        _board.Respond(approval, HumanReply.Decide(false));
        var first = await WaitFor(t => t.Stage == Stage.Review);
        Assert.Single(order);
        Assert.Equal("saved", first.ThreadId);
        _board.Accept(first.Id);
        _board.Schedule(true);
        await WaitFor(t => t.Title == "3" && t.Stage == Stage.Review);
        Assert.Equal(["4", "1", "0", "2", "3"], order);
        Assert.Equal(4, Items().Count(t => t.Stage == Stage.Review));
        Assert.Contains(_board.History(first.Id), e => e.Text == "Working");
        Assert.Equal(Stage.Done, _store.Tasks().Single(t => t.Id == first.Id).Stage);
    }

    [Fact]
    public async Task CancelsWaitingSessionAndRetriesSameThread()
    {
        _agent.Run = async (a, _) =>
        {
            a.Thread("old");
            return (await a.Ask(Block.Question, "Continue?")).Text;
        };
        var task = NewTask("Resume");
        _board.Save(task);
        _board.Start(task.Id);
        await WaitFor(t => t.Block == Block.Question);
        _board.Stop(task.Id);
        await WaitFor(t => t.Block == Block.Interrupted);
        _agent.Run = (a, _) => Task.FromResult(a.Item.ThreadId!);
        _board.Start(task.Id);
        var retried = await WaitFor(t => t.Stage == Stage.Review);
        Assert.Equal("old", retried.Result);
        Assert.Equal(2, retried.Attempt);
    }

    [Fact]
    public async Task RestoresInterruptedTasksAndDistinguishesFailures()
    {
        _store.Save([NewTask("crash").Start().Attach("persisted")]);
        await _board.DisposeAsync();
        _board = TestBoard.Create(_store, _agent, _logs.CreateLogger<Board>(),
            new GitRepositoryProbe(), new GitWorkspace(), new StackVerifier());
        var recovered = Assert.Single(Items());
        Assert.Equal(Block.Interrupted, recovered.Block);
        _agent.Run = (_, _) => throw new TurnFailedException("failed");
        _board.Start(recovered.Id);
        await WaitFor(t => t.Block == Block.Failure);
        _agent.Run = (_, _) => throw new IOException("offline");
        _board.Start(recovered.Id, fresh: true);
        Assert.Null((await WaitFor(t => t.Block == Block.Technical)).ThreadId);
    }

    [Fact]
    public async Task IsolatesRepositoriesAndRecoversAbandonedApprovals()
    {
        var other = _folder.CreateSubdirectory("other");
        File.WriteAllText(Path.Combine(other.CreateSubdirectory(".git").FullName, "HEAD"), "ref: refs/heads/main");
        var second = new Project("Other", new RepositoryPath(other.FullName));
        _board.Save(second);
        _agent.Run = async (a, _) => (await a.Ask(Block.Approval, "Allow command?")).Text;
        _board.Save(NewTask("Waiting"));
        _board.Save(new WorkItem(second.Id, "Other repo"));
        _board.Schedule(true);
        var prompt = await WaitFor(t => t.Block == Block.Approval);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        while (_board.Tasks(second.Id).Single().Block != Block.Approval)
            await Task.Delay(10, timeout.Token);
        await _board.DisposeAsync();
        Assert.All(_store.Tasks(), item => Assert.Equal(Block.Interrupted, item.Block));

        // Simulate a process crash after a request was persisted but before a response.
        _store.Save([prompt]);
        _board = TestBoard.Create(_store, _agent, _logs.CreateLogger<Board>(),
            new GitRepositoryProbe(), new GitWorkspace(), new StackVerifier());
        Assert.Equal(Block.Interrupted, Assert.Single(Items()).Block);
        Assert.Throws<InvalidOperationException>(() => _board.Respond(prompt, HumanReply.Decide(true)));
    }

    [Fact]
    public void ValidatesProjectsAndEditsTasks()
    {
        Assert.Throws<ArgumentException>(() => _board.Save(_project with { MaxConcurrency = 2 }));
        Assert.Throws<ArgumentException>(() => _board.Save(_project with { Path = new RepositoryPath("missing") }));
        Assert.Throws<InvalidOperationException>(() => _board.Save(new Project("Duplicate", _project.Path)));
        var task = NewTask("Draft");
        _board.Save(task);
        _board.EditTask(Items().Single(), task.Edit("Edited", "", Priority.High));
        Assert.Equal("Edited", Assert.Single(Items()).Title);
        _board.Delete(task.Id);
        Assert.Empty(Items());
    }

    [Fact]
    public async Task FeedbackResumesTheReviewedThreadAndSurvivesAnInterruptedAttempt()
    {
        var item = NewTask("First pass").WithFullAccess(true);
        _board.Save(item);
        _agent.Run = (a, _) =>
        {
            a.Thread("thread");
            return Task.FromResult("First answer");
        };
        _board.Start(item.Id);
        var review = await WaitFor(t => t.Stage == Stage.Review);
        Assert.Throws<ArgumentException>(() => _board.RequestChanges(review, " "));
        _board.Accept(item.Id);
        Assert.Throws<InvalidOperationException>(() => _board.RequestChanges(review, "stale"));
        _board.Reopen(item.Id);
        var reopened = Assert.Single(Items());
        Assert.Equal("First answer", reopened.Result);
        _agent.Run = (_, _) => throw new IOException("offline");
        _board.RequestChanges(reopened, "Add tests");
        var failed = await WaitFor(t => t.Block == Block.Technical);
        Assert.Equal("Add tests", Assert.Single(_store.Tasks()).FollowUp);
        Assert.True(failed.FullAccess);
        _agent.Run = (a, _) => Task.FromResult($"{a.Item.ThreadId} {a.Item.FollowUp}");
        _board.Start(failed.Id);
        var updated = await WaitFor(t => t.Stage == Stage.Review);
        Assert.Equal("thread Add tests", updated.Result);
        Assert.Equal(3, updated.Attempt);
        var entries = _board.History(item.Id);
        Assert.Equal("Add tests", Assert.Single(entries, e => e.Source == "Follow-up").Text);
        Assert.Contains(entries, e => e.Source == "Agent" && e.Text == "First answer");
    }

    [Fact]
    public async Task PausedProjectsCanRunManuallyAndWaitForEveryReviewBeforeDispatch()
    {
        _agent.Run = (_, _) => Task.FromResult("Ready");
        var paused = _project with { QueuePaused = true, WaitForReview = true };
        _board.Save(paused);
        _board.SetQueuePaused(paused.Id, true);
        _board.Schedule(true);
        var first = NewTask("First");
        _board.Save(first);
        _board.Save(NewTask("Next"));
        Assert.All(Items(), t => Assert.Equal(Stage.Todo, t.Stage));
        _board.Start(first.Id);
        await WaitFor(t => t.Stage == Stage.Review);
        _board.SetQueuePaused(paused.Id, false);
        Assert.True(Assert.Single(_store.Projects()).WaitForReview);
        Assert.Contains(Items(), t => t.Title == "Next" && t.Stage == Stage.Todo);
        _board.Accept(first.Id);
        await WaitFor(t => t.Title == "Next" && t.Stage == Stage.Review);
    }

    [Fact]
    public void RetainsApprovedAttachmentsAndRejectsChangedContent()
    {
        var path = Path.Combine(_folder.FullName, "spec.md");
        var attachment = TaskAttachment.Create(path, "instructions"u8.ToArray());
        var item = NewTask("With files").WithAttachments([attachment]);
        _board.Save(item);
        var saved = Assert.Single(Assert.Single(_store.Tasks()).Attachments);
        Assert.Equal(attachment, saved);
        Assert.Throws<InvalidDataException>(() => saved.Verify("changed"u8.ToArray()));
        Assert.Throws<ArgumentException>(() => item.WithAttachments([saved, saved]));
        _board.EditTask(Items().Single(), item.WithAttachments([]));
        Assert.Empty(Assert.Single(_store.Tasks()).Attachments);
    }

    [Fact]
    public async Task ValidatesTheGraphBeforeSavingAndRequiresAcceptedDependencies()
    {
        _agent.Run = (_, _) => Task.FromResult("Ready");
        var first = NewTask("First");
        var second = NewTask("Next").WithDependencies([first.Id]);
        var cycle = first.WithDependencies([second.Id]);
        Assert.Throws<ArgumentException>(() => _board.EnqueuePlan([cycle, second]));
        Assert.Empty(_store.Tasks());
        _board.EnqueuePlan([second, first]);
        Assert.Throws<ArgumentException>(() => _board.EditTask(Items().Single(t => t.Id == first.Id), cycle));
        Assert.Throws<InvalidOperationException>(() => _board.Delete(first.Id));
        Assert.Throws<InvalidOperationException>(() => _board.Start(second.Id));
        _board.Schedule(true);
        await WaitFor(t => t.Id == first.Id && t.Stage == Stage.Review);
        Assert.Equal(Stage.Todo, Items().Single(t => t.Id == second.Id).Stage);
        _board.Accept(first.Id);
        await WaitFor(t => t.Id == second.Id && t.Stage == Stage.Review);
        Assert.Equal(first.Id, Assert.Single(_store.Tasks().Single(t => t.Id == second.Id).Dependencies));
    }

    [Fact]
    public async Task FailedVerificationBlocksReviewAndSuccessfulRetryRecordsIndependentFindings()
    {
        var config = Path.Combine(_folder.FullName, "Check.csproj");
        File.WriteAllText(config, """
            <Project DefaultTargets="Build">
                <Target Name="Restore" />
                <Target Name="Build"><Error Text="Intentional build failure" /></Target>
            </Project>
            """);
        _board.Save(_project with { VerifyBuild = true, ReviewWithCodex = true });
        var item = NewTask("Verify");
        _board.Save(item);
        _agent.Run = (attempt, _) => Task.FromResult(attempt.ReadOnly ? "Findings" : "Implementation");
        _board.Start(item.Id);
        await WaitFor(t => t.Block == Block.Failure);
        Assert.DoesNotContain(_board.History(item.Id), e => e.Source == "Reviewer");
        File.WriteAllText(config, """
            <Project DefaultTargets="Build">
                <Target Name="Restore" />
                <Target Name="Build"><Message Text="Build succeeded" /></Target>
                <Target Name="VSTest"><Message Text="Tests succeeded" /></Target>
            </Project>
            """);
        _board.Save(_project with { VerifyBuild = true, VerifyTests = true, ReviewWithCodex = true });
        _board.Start(item.Id);
        var reviewed = await WaitFor(t => t.Stage == Stage.Review || t.Stage == Stage.Blocked);
        Assert.True(reviewed.Stage == Stage.Review, reviewed.Reason);
        Assert.Equal("Implementation", reviewed.Result);
        Assert.Contains(_board.History(item.Id), e => e.Text == "dotnet test passed");
        Assert.Equal("Findings", Assert.Single(_board.History(item.Id), e => e.Source == "Reviewer").Text);
    }

    [Fact]
    public async Task GatesPlanningAndReleaseAndRechecksCorrectionsOnTheDeveloperThread()
    {
        var role = new AgentProfile { Name = "Architect", Instructions = "Inspect" };
        var flow = new Workflow
        {
            Name = "Delivery", Architect = role, ApprovePlan = true,
            Developer = role with { Name = "Dev", Access = ProfileAccess.Task },
            Reviewer = role with { Name = "Review" }, Quality = role with { Name = "QA" },
            Release = role with { Name = "Release" }, Retries = 2
        };
        var task = NewTask("Ship").WithWorkflow(flow);
        _board.Save(task);
        var calls = new List<string>();
        var fixes = 0;
        _agent.Run = (stage, _) =>
        {
            var name = stage.Profile!.Name;
            calls.Add(name);
            if (name == "Dev")
            {
                Assert.Equal(fixes == 0 ? null : "main", stage.Conversation);
                if (fixes > 0) Assert.Contains("bug", stage.StagePrompt);
                stage.Thread("main");
                fixes++;
            }
            else
            {
                Assert.True(stage.ReadOnly);
                Assert.Null(stage.Conversation);
                stage.Thread("other");
            }
            var fail = (name == "Review" && fixes == 1) || (name == "QA" && fixes == 2);
            return Task.FromResult(!stage.RequireVerdict ? name : fail
                ? """{"passed":false,"summary":"bug"}""" : """{"passed":true,"summary":"ok"}""");
        };
        _board.Start(task.Id);
        var plan = await WaitFor(t => t.AwaitingInput);
        Assert.Equal(["Architect"], calls);
        _board.Respond(plan, HumanReply.Decide(true));
        var release = await WaitFor(t => t.AwaitingInput && t != plan);
        Assert.Contains("release preparation", release.Reason);
        Assert.Equal(["Architect", "Dev", "Review", "Dev", "Review", "QA", "Dev", "Review", "QA"], calls);
        _board.Respond(release, HumanReply.Decide(true));
        var reviewed = await WaitFor(t => t.Stage == Stage.Review);
        Assert.Equal("main", reviewed.ThreadId);
        Assert.Contains("Release preparation", reviewed.Result);
        Assert.Equal("Release", calls.Last());
    }

    [Theory]
    [InlineData("invalid", 1, 4, "invalid verdict")]
    [InlineData("reject", 0, 4, "Correction limit")]
    [InlineData("reject", 1, 2, "exhausted")]
    [InlineData("reject", 1, 3, "exhausted")]
    [InlineData("decline", 1, 4, "declined")]
    public async Task StopsWorkflowsAtLimitsAndNeverTreatsMissingConsentAsSuccess(string mode, int retries,
        int turns, string reason)
    {
        var role = new AgentProfile { Name = "Role", Instructions = "Check" };
        var flow = new Workflow
        {
            Name = "Check", Developer = role, Reviewer = role, Retries = retries, Turns = turns,
            Release = mode == "decline" ? role : null
        };
        var task = NewTask("Check").WithWorkflow(flow);
        _board.Save(task);
        var calls = 0;
        _agent.Run = (_, _) =>
        {
            calls++;
            return Task.FromResult(mode switch
            {
                "invalid" => """{"passed":true}""",
                "decline" => """{"passed":true,"summary":"ok"}""",
                _ => """{"passed":false,"summary":"error"}"""
            });
        };
        _board.Start(task.Id);
        if (mode == "decline") _board.Respond(await WaitFor(t => t.AwaitingInput), HumanReply.Decide(false));
        Assert.Contains(reason, (await WaitFor(t => t.Block == Block.Failure)).Reason);
        Assert.Equal(2, calls);
    }

    [Fact]
    public async Task AggregatesLatestCountersAcrossRolesAndDeveloperResumes()
    {
        var role = new AgentProfile { Name = "Dev", Instructions = "Implement", Access = ProfileAccess.Workspace };
        var task = NewTask("Counters").WithWorkflow(new Workflow
        {
            Name = "Delivery", Developer = role,
            Reviewer = role with { Name = "Review", Access = ProfileAccess.ReadOnly }
        });
        _board.Save(task);
        var turn = 0;
        _agent.Run = (stage, _) =>
        {
            turn++;
            var thread = stage.ReadOnly ? $"review-{turn}" : "main";
            stage.Thread(thread);
            stage.Progress!("Usage", "counts", new EventContext
            {
                Kind = EventKind.Usage, ThreadId = thread, TurnId = turn.ToString(),
                Resumed = stage.Conversation != null,
                Total = new TokenCounts { Total = turn * 10 }
            });
            return Task.FromResult(turn == 2 ? """{"passed":false,"summary":"Fix"}"""
                : """{"passed":true,"summary":"Good"}""");
        };
        _board.Start(task.Id);
        var reviewed = await WaitFor(t => t.Stage == Stage.Review);
        var desktop = new TestDesktop { Folder = _folder.FullName };
        var screen = new BoardViewModel(_board, desktop, desktop, desktop, desktop);
        screen.ChooseCommand.Execute(_project);
        screen.SelectCommand.Execute(reviewed);
        Assert.Contains("90 tokens", screen.Attempts.Usage.TaskUsage);
        Assert.Contains(screen.Attempts.Selected!.Messages, e => e.Source == "Workflow");
        _board.RequestChanges(reviewed, "Another turn");
        await WaitFor(t => t.Stage == Stage.Review);
        screen.RefreshIfChanged();
        Assert.Contains("170 tokens", screen.Attempts.Usage.TaskUsage);
    }

    [Fact]
    public async Task StopsAtApprovalAndRejectsLateResponses()
    {
        var role = new AgentProfile { Name = "Plan", Instructions = "Inspect" };
        var task = NewTask("Gate").WithWorkflow(new Workflow
        {
            Name = "Gate", Architect = role, Developer = role, ApprovePlan = true
        });
        _agent.Run = (_, _) => Task.FromResult("Plan");
        _board.Save(task);
        _board.Start(task.Id);
        var request = await WaitFor(t => t.AwaitingInput);
        _board.Stop(task.Id);
        await WaitFor(t => t.Block == Block.Interrupted);
        Assert.Throws<InvalidOperationException>(() => _board.Respond(request, HumanReply.Decide(true)));
        Assert.Single(_board.History(task.Id), e => e.Source == "Workflow");
    }

    [Fact]
    public async Task ForwardsFailedBuildDiagnosticsAndRechecksBeforeRelease()
    {
        var role = new AgentProfile { Name = "Dev", Instructions = "Implement", Access = ProfileAccess.Workspace };
        var task = NewTask("Build").WithWorkflow(new Workflow { Name = "Build", Developer = role });
        var path = Path.Combine(_folder.FullName, "Check.csproj");
        File.WriteAllText(path, """
            <Project DefaultTargets="Build">
                <Target Name="Restore" />
                <Target Name="Build"><Error Text="Missing artifact" /></Target>
            </Project>
            """);
        _board.Save(_project with { VerifyBuild = true });
        _board.Save(task);
        var turns = 0;
        _agent.Run = (stage, _) =>
        {
            if (++turns == 2)
            {
                Assert.Contains("Missing artifact", stage.StagePrompt);
                File.WriteAllText(path, """
                    <Project DefaultTargets="Build">
                        <Target Name="Restore" />
                        <Target Name="Build" />
                    </Project>
                    """);
            }
            return Task.FromResult("Implemented");
        };
        _board.Start(task.Id);
        var result = await WaitFor(t => t.Stage == Stage.Review || t.Stage == Stage.Blocked);
        Assert.True(result.Stage == Stage.Review, result.Reason);
        Assert.Equal(2, turns);
        Assert.Contains(_board.History(task.Id), e => e.Text == "dotnet build passed");
    }

    [Fact]
    public async Task JoinsParallelReviewsAndRetriesOnlyAfterAllAnswersArrive()
    {
        var task = NewTask("Fork").WithWorkflow(GraphTests.Example());
        var turns = 0;
        var checks = 0;
        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _agent.Run = async (stage, token) =>
        {
            if (!stage.RequireVerdict)
            {
                if (++turns > 1)
                {
                    Assert.Equal(2, checks);
                    Assert.Equal("dev", stage.Conversation);
                    Assert.Contains("bug", stage.StagePrompt);
                }
                stage.Thread("dev");
                return "Implemented";
            }
            Assert.True(stage.ReadOnly);
            var ordinal = Interlocked.Increment(ref checks);
            if (ordinal == 2) ready.SetResult();
            await ready.Task.WaitAsync(token);
            return ordinal == 1 ? """{"passed":false,"summary":"bug"}""" : """{"passed":true,"summary":"ok"}""";
        };
        _board.Save(task);
        _board.Start(task.Id);
        var result = await WaitFor(t => t.Stage == Stage.Review || t.Stage == Stage.Blocked);
        Assert.True(result.Stage == Stage.Review, result.Reason);
        Assert.Equal(4, checks);
        Assert.Equal(2, turns);
        Assert.Contains(_board.History(task.Id), e => e.Context is { NodeId: 6, NodeStatus: "Retry" });
        Assert.Equal(task.Workflow, Assert.Single(_store.Tasks()).Workflow);
    }

    [Fact]
    public async Task ImportedChecksCannotEnableHostCommands()
    {
        var plan = GraphTests.Example();
        var graph = plan.Graph!;
        var task = NewTask("Build").WithWorkflow(plan with
        {
            Graph = new WorkflowGraph
            {
                Nodes = [.. graph.Nodes, new GraphNode { Id = 8, Kind = NodeKind.Test, Label = "Test" }],
                Links = [.. graph.Links.Where(l => l.To != 7), new(6, 8), new(8, 7)]
            }
        });
        _board.Save(task);
        _board.Start(task.Id);
        Assert.Contains("trusted project", (await WaitFor(t => t.Block == Block.Failure)).Reason);
    }

    [Fact]
    public async Task ScopedPlanLeavesUnrelatedTasksQueuedAndRestoresSelection()
    {
        _agent.Run = (_, _) => Task.FromResult("Built");
        var first = NewTask("First");
        var next = NewTask("Next").WithDependencies([first.Id]);
        var other = NewTask("Outside");
        _board.EnqueuePlan([other, first, next]);
        Assert.Throws<InvalidOperationException>(() =>
            _board.RunPlan(_project.Id, new PlanRun { Cards = [next.Id] }));
        _board.RunPlan(_project.Id, new PlanRun { Cards = [first.Id, next.Id] });
        Assert.Equal(first.Id, (await WaitFor(t => t.Stage == Stage.Review)).Id);
        Assert.Throws<InvalidOperationException>(() => _board.EditTask(Items().Single(t => t.Id == next.Id), next.Edit("Changed", "", Priority.High)));
        Assert.Throws<InvalidOperationException>(() => _board.Delete(next.Id));
        Assert.Throws<InvalidOperationException>(() => _board.Start(other.Id));
        _board.Accept(first.Id);
        Assert.Equal(next.Id, (await WaitFor(t => t.Stage == Stage.Review)).Id);
        _board.Accept(next.Id);
        Assert.False(_board.Running);
        Assert.Equal(Stage.Todo, Items().Single(t => t.Id == other.Id).Stage);
        Assert.Equal([first.Id, next.Id], _store.Projects().Single().Policy.LastPlan!.Cards.ToArray());
    }

    [Fact]
    public async Task ScopedPlanStopsAtCumulativeReportedBudget()
    {
        _agent.Run = (attempt, _) =>
        {
            attempt.Progress!("Usage", "counts", new EventContext
            {
                ThreadId = "test", TurnId = "first", Total = new TokenCounts { Total = 51 }
            });
            return Task.FromResult("Finished");
        };
        var first = NewTask("First");
        var second = NewTask("Second");
        _board.EnqueuePlan([first, second]);
        _board.RunPlan(_project.Id, new PlanRun { Cards = [first.Id, second.Id], Tokens = 100 });
        _board.Accept((await WaitFor(t => t.Stage == Stage.Review)).Id);
        Assert.Contains("budget", (await WaitFor(t => t.Stage == Stage.Blocked)).Reason);
        Assert.Equal(102, _board.PlanTokens);
        var saved = _store.Projects().Single().Policy.LastPlan!;
        Assert.Equal(102, saved.Used);
        Assert.Throws<InvalidOperationException>(() => _board.RunPlan(_project.Id, saved));
        Assert.False(_board.Running);
    }

    [Fact]
    public async Task ResumingAfterRestartKeepsTheOriginalLimitAndOnlyRetriesInterruptedWork()
    {
        var card = NewTask("Resume").Start();
        var run = new PlanRun { Started = DateTimeOffset.UtcNow, Cards = [card.Id], Used = 60, Tokens = 100 };
        _store.Save(_project with { Policy = _project.Policy with { LastPlan = run } });
        _store.Save([card, NewTask("Unrelated")]);
        await using var reloaded = TestBoard.Create(_store, _agent, _logs.CreateLogger<Board>(),
            new GitRepositoryProbe(), new GitWorkspace(), new StackVerifier());
        Assert.False(reloaded.Running);
        _agent.Run = (attempt, _) =>
        {
            attempt.Progress!("Usage", "counts", new EventContext
            {
                ThreadId = "test", TurnId = "retry", Total = new TokenCounts { Total = 41 }
            });
            return Task.FromResult("Finished");
        };
        var last = reloaded.Projects().Single().Policy.LastPlan!;
        Assert.Throws<InvalidOperationException>(() => reloaded.RunPlan(_project.Id, last with { Used = 0 }));
        reloaded.RunPlan(_project.Id, last);
        await Task.Delay(10);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        while (reloaded.Running) await Task.Delay(10, timeout.Token);
        Assert.Equal(101, _store.Projects().Single().Policy.LastPlan!.Used);
        Assert.Contains("Today 41", reloaded.UsageReport());
        await using var again = TestBoard.Create(_store, _agent, _logs.CreateLogger<Board>(),
            new GitRepositoryProbe(), new GitWorkspace(), new StackVerifier());
        again.Machine(new MachineLimits { DailyTokens = 40 }, "");
        Assert.Equal("Daily token limit reached", again.HoldReason);
        Assert.Equal(0, reloaded.Tasks(_project.Id).Single(t => t.Id != card.Id).Attempt);
    }

    [Fact]
    public void IsolatedTasksNamingTheSameFileCannotRunTogether()
    {
        var project = _project with { UseWorktrees = true, MaxConcurrency = 3 };
        var first = NewTask("Update src/Api.cs");
        Assert.False(QueuePolicy.CanShare(project, NewTask("Test API.cs"), [first]));
        Assert.True(QueuePolicy.CanShare(project, NewTask("Test ApiTests.cs"), [first]));
    }

    [Fact]
    public async Task RespectsWindowsAcrossMidnightAndReleasesAResourceHold()
    {
        var window = new MachineLimits { From = 22, To = 6 };
        Assert.True(window.Permits(23));
        Assert.True(window.Permits(0));
        Assert.False(window.Permits(6));
        Assert.Throws<ArgumentException>(() => (window with { Workers = -1 }).Validate());
        var limits = new MachineLimits { Workers = 1, Pressure = true };
        _board.Machine(limits, "CPU pressure");
        _board.Machine(limits with { Pressure = false }, null);
        Assert.Empty(_board.HoldReason);
        _board.Machine(limits, null);
        Assert.Equal("CPU pressure", _board.HoldReason);
        _board.EnqueuePlan([NewTask("Waiting")]);
        _board.Schedule(true);
        _board.Machine(limits with { Workers = 2 }, null);
        Assert.Equal(Stage.Todo, Items().Single().Stage);
        _agent.Run = (_, _) => Task.FromResult("Done");
        _board.Machine(limits, "");
        await WaitFor(t => t.Stage == Stage.Review);
    }

    [Fact]
    public async Task DailyLimitSurvivesDeletion()
    {
        var limits = new MachineLimits { DailyTokens = 40 };
        _board.Machine(limits, "");
        _agent.Run = (attempt, _) =>
        {
            attempt.Progress!("Usage", "counts", new EventContext
            {
                ThreadId = "test", TurnId = "turn", Total = new TokenCounts { Total = 41 }
            });
            return Task.FromResult("Built");
        };
        var card = NewTask("Daily");
        _board.Save(card);
        _board.Start(card.Id);
        await WaitFor(t => t.Stage == Stage.Review);
        _board.Accept(card.Id);
        _board.Delete(card.Id);
        Assert.Equal("Daily token limit reached", _board.HoldReason);
        await using var reloaded = TestBoard.Create(_store, _agent, _logs.CreateLogger<Board>(),
            new GitRepositoryProbe(), new GitWorkspace(), new StackVerifier());
        reloaded.Machine(limits, "");
        Assert.Equal("Daily token limit reached", reloaded.HoldReason);
    }

    [Fact]
    public async Task ResumeWaitsForReview()
    {
        var first = NewTask("First").Place(1).Start().Complete("Built");
        var second = NewTask("Second").Place(2).Start().Fail(Block.Interrupted, "stopped");
        var run = new PlanRun { Started = DateTimeOffset.UtcNow, Mode = PlanMode.Supervised, Cards = [first.Id, second.Id] };
        _store.Save(_project with { WaitForReview = true, Policy = _project.Policy with { LastPlan = run } });
        _store.Save([first, second]);
        _agent.Run = (_, _) => Task.FromResult("Built");
        await using var reloaded = TestBoard.Create(_store, _agent, _logs.CreateLogger<Board>(),
            new GitRepositoryProbe(), new GitWorkspace(), new StackVerifier());
        reloaded.RunPlan(_project.Id, reloaded.Projects().Single().Policy.LastPlan!);
        Assert.Equal(1, reloaded.Tasks(_project.Id).Single(t => t.Id == second.Id).Attempt);
    }

    [Fact]
    public async Task TerminalWriteFailure()
    {
        var finished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _agent.Run = (_, _) => { finished.SetResult(); return Task.FromResult("Built"); };
        var card = NewTask("Write failure");
        _board.Save(card);
        using var connection = new Microsoft.Data.Sqlite.SqliteConnection(
            new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder
            { DataSource = Path.Combine(_folder.FullName, "db"), Pooling = false }.ToString());
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "CREATE TRIGGER reject_review BEFORE INSERT ON Entry WHEN NEW.Text='Ready for review' BEGIN SELECT RAISE(ABORT,'write failure'); END;";
        command.ExecuteNonQuery();
        _board.Schedule(true);
        await finished.Task.WaitAsync(TimeSpan.FromSeconds(15));
        var blocked = await WaitFor(t => t.Block == Block.Interrupted);
        Assert.Contains("Could not save completion", blocked.Reason);
        Assert.False(_board.Running);
        Assert.Equal(Block.Interrupted, _store.Tasks().Single().Block);
    }
    [Fact]
    public void CyrillicSearch()
    {
        var card = NewTask("Test");
        _board.Save(card);
        _store.Save([], new Entry { WorkItemId = card.Id, Text = "Ошибка сборки", Source = "Output" });
        Assert.Single(_board.Search("сборки"));
        Assert.Single(_board.Search("Ошибка"));
    }

    [Fact]
    public async Task ApprovedPlanIsImmutable()
    {
        _agent.Run = (_, _) => Task.FromResult("Built");
        var first = NewTask("First");
        var next = NewTask("Next");
        _board.EnqueuePlan([first, next]);
        _board.RunPlan(_project.Id, new PlanRun { Cards = [first.Id, next.Id] });
        await WaitFor(t => t.Stage == Stage.Review);
        var selected = Items().Single(t => t.Stage == Stage.Todo);
        Assert.Throws<InvalidOperationException>(() => _board.EditTask(Items().Single(t => t.Id == selected.Id), selected.Edit("Edit", "", Priority.High)));
        Assert.Throws<InvalidOperationException>(() => _board.PlanTasks([selected], "Changed", Priority.High));
    }

    [Fact]
    public async Task StopCancelsWhenPlanJournalFails()
    {
        var started = new TaskCompletionSource<CancellationToken>(TaskCreationOptions.RunContinuationsAsynchronously);
        _agent.Run = async (_, token) =>
        {
            started.TrySetResult(token);
            await Task.Delay(Timeout.Infinite, token);
            return "finished";
        };
        var card = NewTask("Active");
        _board.Save(card);
        _board.RunPlan(_project.Id, new PlanRun { Cards = [card.Id] });
        var token = await started.Task.WaitAsync(TimeSpan.FromSeconds(15));
        using var db = new Microsoft.Data.Sqlite.SqliteConnection(
            new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder
            { DataSource = Path.Combine(_folder.FullName, "db"), Pooling = false }.ToString());
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = "CREATE TRIGGER reject_pause BEFORE UPDATE ON Project BEGIN SELECT RAISE(ABORT,'write failure'); END;";
        command.ExecuteNonQuery();
        var error = Record.Exception(() => _board.PausePlan(true));
        command.CommandText = "DROP TRIGGER reject_pause";
        command.ExecuteNonQuery();
        Assert.NotNull(error);
        Assert.False(_board.Running);
        Assert.True(token.IsCancellationRequested, "Stop failed to cancel the worker after a timeline write failed.");
    }

    [Fact]
    public async Task NewTaskSaveRetryIsIdempotentWhenDispatchFails()
    {
        _agent.Run = (_, _) => Task.FromResult("Built");
        var desktop = new TestDesktop { Folder = _folder.FullName };
        desktop.Data.LastProject = _project.Id;
        var vm = new BoardViewModel(_board, desktop, desktop, desktop, desktop);
        _board.Schedule(true);
        vm.EditCommand.Execute(EditorMode.New);
        vm.Editor.Title = "Single task";
        using var db = new Microsoft.Data.Sqlite.SqliteConnection(
            new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder
            { DataSource = Path.Combine(_folder.FullName, "db"), Pooling = false }.ToString());
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = "CREATE TRIGGER reject_start BEFORE INSERT ON Entry WHEN NEW.Text='Started' BEGIN SELECT RAISE(ABORT,'dispatch write failure'); END;";
        command.ExecuteNonQuery();
        await vm.SaveCommand.ExecuteAsync(null);
        Assert.False(vm.Editing);
        Assert.False(_board.Running);
        Assert.Contains("Automatic start failed", vm.QueueStatus);
        var saved = Assert.Single(_store.Tasks());
        command.CommandText = "DROP TRIGGER reject_start";
        command.ExecuteNonQuery();
        _board.Schedule(true);
        await WaitFor(t => t.Stage == Stage.Review);
        Assert.Equal(saved.Id, Assert.Single(_store.Tasks()).Id);
        Assert.Empty(_board.DispatchError);
    }

    [Fact]
    public async Task ReportCountsAcceptedDeliveriesWithCleanupWarnings()
    {
        foreach (var message in new[] { "Merged and verified.", "Merged and verified. Check worktree cleanup. Cleanup cancelled" })
        {
            var task = NewTask(message).Start(isolated: true).Complete("verified").Accept();
            _store.Save([task], new Entry
            {
                WorkItemId = task.Id, Attempt = task.Attempt, Source = "Delivery", Text = message
            });
        }
        await using var reloaded = TestBoard.Create(_store, _agent, _logs.CreateLogger<Board>(),
            new GitRepositoryProbe(), new GitWorkspace(), new StackVerifier());
        var desktop = new TestDesktop { Folder = _folder.FullName };
        desktop.Data.LastProject = _project.Id;
        var vm = new BoardViewModel(reloaded, desktop, desktop, desktop, desktop);
        var report = await vm.AnalyticsAsync(default);
        Assert.Contains("Done 2/2", report);
        Assert.Contains("Delivered automatically 2", report);
    }

    [Fact]
    public async Task StartingAnIdeaClearsPriorDispatchFailure()
    {
        var architect = new AgentProfile { Name = "Architect", Instructions = "Design", Access = ProfileAccess.Task };
        var idea = Idea.Start(_project.Id, architect);
        _agent.Run = (attempt, _) => Task.FromResult(attempt.AnalysisOnly
            ? """[{"title":"Cache","description":"Save rates","criteria":"Rates are available"}]""" : "Ready");
        var saved = _board.SaveIdea(idea with { Draft = idea.Draft with { Input = "Rates" } });
        var plan = await _board.DiscussAsync(saved, new Dictionary<string, Workflow>(), default);
        using var db = new Microsoft.Data.Sqlite.SqliteConnection(
            new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder
            { DataSource = Path.Combine(_folder.FullName, "db"), Pooling = false }.ToString());
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = """
            CREATE TRIGGER reject_start BEFORE INSERT ON Entry WHEN NEW.Text='Started'
            BEGIN SELECT RAISE(ABORT,'dispatch write failure'); END;
            """;
        command.ExecuteNonQuery();
        _board.Schedule(true);
        _board.Save(NewTask("First"));
        Assert.NotEmpty(_board.DispatchError);
        command.CommandText = "DROP TRIGGER reject_start";
        command.ExecuteNonQuery();
        _board.ApproveIdea(plan, true);
        await WaitFor(t => t.Stage == Stage.Review);
        Assert.True(_board.Running);
        Assert.Empty(_board.DispatchError);
    }

    [Fact]
    public async Task BulkQueueAndSubsequentStartsKeepTheirCommittedChangesOnDispatchFailure()
    {
        _agent.Run = (_, _) => Task.FromResult("Built");
        using var db = new Microsoft.Data.Sqlite.SqliteConnection(
            new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder
            { DataSource = Path.Combine(_folder.FullName, "db"), Pooling = false }.ToString());
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = """
            CREATE TRIGGER reject_start BEFORE INSERT ON Entry WHEN NEW.Text='Started'
            BEGIN SELECT RAISE(ABORT,'dispatch write failure'); END;
            """;
        command.ExecuteNonQuery();
        _board.Schedule(true);
        var a = NewTask("First");
        var b = NewTask("Second").WithDependencies([a.Id]);
        _board.EnqueuePlan([a, b]);
        Assert.Equal(2, _store.Tasks().Count);
        Assert.All(Items(), item => Assert.Equal(Stage.Todo, item.Stage));
        Assert.False(_board.Running);
        Assert.NotEmpty(_board.DispatchError);
        _board.RunPlan(_project.Id, new PlanRun { Cards = [a.Id, b.Id] });
        Assert.False(_board.Running);
        command.CommandText = "DROP TRIGGER reject_start";
        command.ExecuteNonQuery();
        _board.RunPlan(_project.Id, _board.ActivePlan!);
        await WaitFor(t => t.Stage == Stage.Review);
        _board.PausePlan(false);
        _board.Accept(a.Id);
        Assert.Empty(_board.DispatchError);
        Assert.Equal(Stage.Todo, Items().Single(t => t.Id == b.Id).Stage);
        _board.Schedule(true);
        await WaitFor(t => t.Id == b.Id && t.Stage == Stage.Review);
    }

    [Fact]
    public void StalePriorityEditPreservesNewerDescription()
    {
        _board.Save(NewTask("First"));
        var original = Items().Single();
        _board.EditTask(original, original.Edit(original.Title, "New description", original.Priority));
        Assert.Equal("New description", Items().Single().Description);
        var stale = original.Edit(original.Title, original.Description, Priority.High);
        Assert.Throws<InvalidOperationException>(() => _board.EditTask(original, stale));
        Assert.Throws<InvalidOperationException>(() => _board.Save(stale));
        Assert.Equal("New description", _store.Tasks().Single().Description);
    }

    [Fact]
    public async Task ManualStartRemainsAvailableDuringSupervisedReview()
    {
        _agent.Run = (_, _) => Task.FromResult("Done");
        var first = NewTask("First");
        var second = NewTask("Second");
        _board.EnqueuePlan([first, second]);
        _board.RunPlan(_project.Id, new PlanRun { Cards = [first.Id, second.Id], Mode = PlanMode.Supervised });
        await WaitFor(t => t.Stage == Stage.Review);
        var next = Items().Single(t => t.Stage == Stage.Todo);
        _board.Start(next.Id);
        await WaitFor(t => t.Id == next.Id && t.Stage == Stage.Review);
        Assert.All(Items(), t => Assert.Equal(Stage.Review, t.Stage));
    }

    [Fact]
    public async Task PlanStopLeavesManualWorkerUnderTaskControl()
    {
        var started = new TaskCompletionSource<CancellationToken>(TaskCreationOptions.RunContinuationsAsynchronously);
        _agent.Run = async (_, token) =>
        {
            started.TrySetResult(token);
            await Task.Delay(Timeout.Infinite, token);
            return "";
        };
        var first = NewTask("Manual");
        _board.Save(first);
        _board.Machine(new MachineLimits { Pressure = true }, "Waiting");
        _board.RunPlan(_project.Id, new PlanRun { Cards = [first.Id] });
        _board.PausePlan(false);
        _board.Machine(new MachineLimits(), "");
        _board.Start(first.Id);
        var token = await started.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(0, _board.PlanWorkerCount);
        Assert.Equal(0, _board.PausePlan(true));
        Assert.False(token.IsCancellationRequested);
        _board.Stop(first.Id);
        await WaitFor(t => t.Stage == Stage.Blocked);
        Assert.True(token.IsCancellationRequested);
    }

    [Fact]
    public async Task ReopenedExternalDependencyResumesAfterAcceptance()
    {
        _agent.Run = (_, _) => Task.FromResult("Done");
        var first = NewTask("Dependency");
        _board.Save(first);
        _board.Start(first.Id);
        await WaitFor(t => t.Stage == Stage.Review);
        _board.Accept(first.Id);
        var second = NewTask("Dependent").WithDependencies([first.Id]);
        _board.Save(second);
        _board.Machine(new MachineLimits { Pressure = true }, "Waiting");
        _board.RunPlan(_project.Id, new PlanRun { Cards = [second.Id] });
        _board.Reopen(first.Id);
        _board.Machine(new MachineLimits(), "");
        Assert.True(_board.Running);
        Assert.Equal(Stage.Todo, Items().Single(t => t.Id == second.Id).Stage);
        _board.Accept(first.Id);
        await WaitFor(t => t.Id == second.Id && t.Stage == Stage.Review);
    }

    [Fact]
    public void StaleEditCannotRecreateDeletedTask()
    {
        var task = NewTask("First");
        _board.Save(task);
        var original = Items().Single();
        var draft = original.Edit("Stale", "", Priority.Normal);
        _board.Delete(task.Id);
        _board.Schedule(true);
        Assert.Throws<InvalidOperationException>(() => _board.EditTask(original, draft));
        Assert.Throws<InvalidOperationException>(() => _board.Save(draft));
        Assert.Empty(Items());
        Assert.Empty(_store.Tasks());
    }

    [Fact]
    public async Task CompletedRunLeavesSchedulerIdle()
    {
        _agent.Run = (_, _) => Task.FromResult("Done");
        var first = NewTask("Only");
        var other = NewTask("Next");
        _board.EnqueuePlan([first, other]);
        _board.RunPlan(_project.Id, new PlanRun { Cards = [first.Id] });
        await WaitFor(t => t.Stage == Stage.Review);
        _board.Accept(first.Id);
        Assert.False(_board.Running);
        Assert.Null(_board.ActivePlan);
        Assert.Contains("Completed", _board.Projects().Single().Policy.LastPlan!.Timeline.Last());
        Assert.Equal("Scheduler paused", _board.ReadDispatchStatus(_project.Id)!.Hold);
    }

    [Fact]
    public void SchedulingDecisionAgreesWithReviewAndConcurrencyRules()
    {
        var card = NewTask("First").Start(isolated: true).Complete("Ready");
        var selection = new HashSet<WorkItemId> { card.Id };
        var project = _project with { WaitForReview = false };
        Assert.Equal(QueueHold.None, QueuePolicy.Evaluate(project, [card], 0, PlanMode.Autonomous, selection));
        Assert.Equal(QueueHold.PlanAttention, QueuePolicy.Evaluate(project, [card], 0, PlanMode.Supervised, selection));
        Assert.Equal(QueueHold.PriorStep, QueuePolicy.Evaluate(project, [card], 1, PlanMode.Assisted, selection));
        Assert.Equal(QueueHold.Review, QueuePolicy.Evaluate(project with { WaitForReview = true }, [card], 0));
        Assert.Equal(QueueHold.WorkerLimit, QueuePolicy.Evaluate(project, [], project.MaxConcurrency));
    }

    [Fact]
    public void PreviousMonitorCannotStopNewPlan()
    {
        var card = NewTask("First");
        _board.Save(card);
        _board.Machine(new MachineLimits { Pressure = true }, "Waiting");
        _board.RunPlan(_project.Id, new PlanRun { Cards = [card.Id] });
        Assert.Throws<InvalidOperationException>(() => _board.PausePlan(true, DateTimeOffset.MinValue));
        Assert.True(_board.Running);
        Assert.Equal(0, _board.PausePlan(false, _board.ActivePlan!.Started));
        Assert.False(_board.Running);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(20)]
    public async Task FailedUsageWritePausesOwnedWorkersAndPreservesLastBudget(long previous)
    {
        var signal = new TaskCompletionSource<(Exception? Error, bool Cancelled)>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        _agent.Run = (attempt, token) =>
        {
            if (previous > 0) attempt.Progress!("Usage", "counts", new EventContext
            {
                ThreadId = "test", TurnId = "first", Total = new TokenCounts { Total = previous }
            });
            using var db = new Microsoft.Data.Sqlite.SqliteConnection(
                new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder
                { DataSource = Path.Combine(_folder.FullName, "db"), Pooling = false }.ToString());
            db.Open();
            using var command = db.CreateCommand();
            command.CommandText = "CREATE TRIGGER reject_usage BEFORE UPDATE ON Project " +
                "BEGIN SELECT RAISE(ABORT,'usage failure'); END;";
            command.ExecuteNonQuery();
            var error = Record.Exception(() => attempt.Progress!("Usage", "counts", new EventContext
            {
                ThreadId = "test", TurnId = "first", Total = new TokenCounts { Total = 51 }
            }));
            command.CommandText = "DROP TRIGGER reject_usage";
            command.ExecuteNonQuery();
            signal.TrySetResult((error, token.IsCancellationRequested));
            token.ThrowIfCancellationRequested();
            return Task.FromResult("Unexpected completion");
        };
        var first = NewTask("First");
        var second = NewTask("Second");
        _board.EnqueuePlan([first, second]);
        _board.RunPlan(_project.Id, new PlanRun { Cards = [first.Id, second.Id], Tokens = 100 });
        var result = await signal.Task.WaitAsync(TimeSpan.FromSeconds(15));
        Assert.Contains("usage failure", result.Error!.GetBaseException().Message);
        Assert.True(result.Cancelled);
        await WaitFor(t => t.Id == first.Id && t.Stage == Stage.Blocked);
        Assert.False(_board.Running);
        Assert.Equal(Stage.Todo, Items().Single(t => t.Id == second.Id).Stage);
        CheckUsage();
        _board.Machine(new MachineLimits { Pressure = true }, "Hold");
        _board.RunPlan(_project.Id, _board.ActivePlan!);
        CheckUsage();

        void CheckUsage()
        {
            Assert.Equal(previous, _store.Projects().Single().Policy.LastPlan!.Used);
            Assert.Equal(previous, _board.ActivePlan!.Used);
            Assert.Equal(previous, _board.PlanTokens);
            Assert.Equal(previous, _store.UsageSince(DateTime.MinValue).Sum(e => e.Context!.Delta));
        }
    }

    [Theory]
    [InlineData(NodeKind.Plugin, true)]
    [InlineData(NodeKind.Plugin, false)]
    [InlineData(NodeKind.Build, true)]
    [InlineData(NodeKind.Build, false)]
    [InlineData(NodeKind.Test, true)]
    [InlineData(NodeKind.Test, false)]
    public async Task GraphRunsRemainingChecksOnlyAfterSuccessfulNode(NodeKind kind, bool fail)
    {
        var verifier = new GraphVerifier(fail);
        var project = _project with
        {
            VerifyBuild = true, VerifyTests = true, Policy = _project.Policy with { CheckPreset = 1 }
        };
        _store.Save(project);
        await using var board = TestBoard.Create(_store, _agent, _logs.CreateLogger<Board>(),
            new GitRepositoryProbe(), new GitWorkspace(), verifier);
        _agent.Run = (_, _) => Task.FromResult("Implemented");
        var card = NewTask("Verify").WithWorkflow(LinearGraph(kind));
        board.Save(card);
        board.Start(card.Id);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        while (board.Tasks(_project.Id).Single().Stage == Stage.InProgress) await Task.Delay(20, timeout.Token);
        var task = board.Tasks(_project.Id).Single();
        Assert.Equal(fail ? Stage.Blocked : Stage.Review, task.Stage);
        Assert.Equal((kind == NodeKind.Build, kind == NodeKind.Test, kind == NodeKind.Plugin ? 1 : 0),
            verifier.Calls.First());
        if (fail) Assert.Single(verifier.Calls);
        else
        {
            Assert.Equal(2, verifier.Calls.Count);
            Assert.Equal((kind != NodeKind.Build, kind != NodeKind.Test, kind == NodeKind.Plugin ? 0 : 1),
                verifier.Calls.Last());
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task GraphApprovalRespectsDecision(bool approved)
    {
        _agent.Run = (_, _) => Task.FromResult("Implemented");
        var card = NewTask("Decision").WithWorkflow(LinearGraph(NodeKind.Approval));
        _board.Save(card);
        _board.Start(card.Id);
        _board.Respond(await WaitFor(t => t.AwaitingInput), HumanReply.Decide(approved));
        var result = await WaitFor(t => t.Stage == Stage.Review || t.Block == Block.Failure);
        Assert.Equal(approved ? Stage.Review : Stage.Blocked, result.Stage);
    }

    private static Workflow LinearGraph(NodeKind kind)
    {
        var plan = GraphTests.Example();
        var nodes = plan.Graph!.Nodes;
        return plan with
        {
            Graph = new WorkflowGraph
            {
                Nodes = [nodes[0], nodes[1], new GraphNode { Id = 3, Kind = kind, Label = kind.ToString() }, nodes[6]],
                Links = [new(1, 2), new(2, 3), new(3, 7)]
            }
        };
    }

    private WorkItem NewTask(string title) => new(_project.Id, title);
    private IReadOnlyList<WorkItem> Items() => _board.Tasks(_project.Id);

    private async Task<WorkItem> WaitFor(Func<WorkItem, bool> condition)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        while (true)
        {
            if (Items().FirstOrDefault(condition) is { } task) return task;
            await Task.Delay(10, timeout.Token);
        }
    }

    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory();
    private readonly FakeAgent _agent = new();
    private readonly LoggerFactory _logs = new();
    private Project _project = null!;
    private Board _board = null!;
    private SqliteStore _store = null!;
}
