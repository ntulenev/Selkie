using Selkie.Models.Board;
using Selkie.Models.Ideas;
using Selkie.Models.Projects;
using Selkie.Models.Workflows;
using Selkie.Presentation;
using Xunit;

namespace Selkie.Tests;

public sealed class WorkspaceInvariantTests
{
    [Fact]
    public void AutomaticSummaryShortensAcceptedTextWithoutSplittingEmoji()
    {
        var running = new WorkItem(ProjectId.New(), "Rates").Start();
        Assert.Throws<InvalidOperationException>(() => TaskSummary.Automatic(running));
        Assert.Equal("Rates", TaskSummary.Automatic(running.Complete("# Header\n> quote").Accept()));
        var prefix = new string('a', TaskSummary.MAX_LENGTH - 2);
        Assert.Equal(prefix + "…", TaskSummary.Automatic(running.Complete(prefix + "🐬 rates").Accept()));
        Assert.Equal(prefix + "b…", TaskSummary.Automatic(running.Complete(prefix + "b rates").Accept()));
    }

    [Fact]
    public void AutoCommitRequiresAnIsolatedBuildAndTestRun()
    {
        var project = new Project("Rates", new RepositoryPath(Path.GetTempPath()))
        {
            Policy = new ExecutionPolicy { AutoCommit = true }, UseWorktrees = true,
            VerifyBuild = true, VerifyTests = true
        };
        project.ValidateScheduling();
        Assert.Throws<ArgumentException>((project with { UseWorktrees = false }).ValidateScheduling);
        Assert.Throws<ArgumentException>((project with { VerifyBuild = false }).ValidateScheduling);
        Assert.Throws<ArgumentException>((project with { VerifyTests = false }).ValidateScheduling);
    }

    [Fact]
    public void AttachmentFormatsHaveSeparateTextAndImageLimits()
    {
        var path = Path.Combine(Path.GetTempPath(), "example");
        Assert.Throws<InvalidDataException>(() => TaskAttachment.Create(path + ".md", []));
        Assert.Throws<InvalidDataException>(() => TaskAttachment.Create(path + ".md", [0]));
        Assert.Throws<InvalidDataException>(() => TaskAttachment.Create(path + ".md", new byte[128 * 1024 + 1]));
        Assert.Throws<InvalidDataException>(() => TaskAttachment.Create(path + ".png", new byte[TaskAttachment.MAX_BYTES + 1]));
        Assert.Equal("jpeg", TaskAttachment.Create(path + ".JPG", [1]).ImageType);
        Assert.Equal("jpeg", TaskAttachment.Create(path + ".jpeg", [1]).ImageType);
        Assert.Equal("webp", TaskAttachment.Create(path + ".webp", [1]).ImageType);
        var files = Enumerable.Range(0, TaskAttachment.MAX_COUNT + 1)
            .Select(i => TaskAttachment.Create(path + i + ".md", [65]));
        Assert.Throws<ArgumentException>(() => new WorkItem(ProjectId.New(), "Rates").WithAttachments(files));
    }

    [Fact]
    public void PersistedPlanRejectsInvalidMembershipAndRetainsOnlyTheLatestTransitions()
    {
        var ids = Enumerable.Range(0, PlanRun.MaxCards).Select(_ => WorkItemId.New()).ToArray();
        var run = new PlanRun { Cards = [.. ids], Tokens = PlanRun.MaxBudget };
        run.Validate();
        PlanRun[] invalid =
        [
            run with { Mode = (PlanMode)999 }, run with { Cards = default }, run with { Cards = [] },
            run with { Cards = run.Cards.Add(WorkItemId.New()) }, run with { Cards = [null!] },
            run with { Cards = [ids[0], ids[0]] }, run with { Tokens = -1 },
            run with { Tokens = PlanRun.MaxBudget + 1 }, run with { Used = -1 },
            run with { Timeline = default }, run with { Timeline = [.. Enumerable.Repeat("event", 65)] }
        ];
        foreach (var item in invalid) Assert.Throws<ArgumentException>(item.Validate);
        for (var i = 1; i <= 65; i++) run = run.Note($"step {i}");
        run.Validate();
        Assert.Equal(64, run.Timeline.Length);
        Assert.EndsWith("step 2", run.Timeline.First());
        Assert.EndsWith("step 65", run.Timeline.Last());
    }

    [Fact]
    public void ProjectSetupChecksEachChoiceBeforeGeneratingAStarter()
    {
        var setup = new ProjectSetup { Docker = true, Database = "SQL Server", Goal = new string('x', 4000) };
        setup.Validate();
        (setup with { Database = "PostgreSQL" }).Validate();
        ProjectSetup[] invalid =
        [
            setup with { Database = "SQLite" }, setup with { Docker = false, Database = "Unknown" },
            setup with { Template = "Unknown" }, setup with { Authentication = "Unknown" },
            setup with { Architecture = "Unknown" }, setup with { Goal = null! },
            setup with { Goal = setup.Goal + "x" }
        ];
        foreach (var item in invalid) Assert.Throws<ArgumentException>(item.Validate);
        foreach (var name in ProjectSetup.Templates)
        {
            var starter = setup with { Template = name };
            Assert.StartsWith(starter.Profile().Language, name);
        }
    }

    [Fact]
    public void ComponentsRequireDistinctFoldersAndSupportedSingleLineProfiles()
    {
        var profile = new LanguageProfile();
        var plan = new LanguagePlan { Main = profile, AffectedOnly = true };
        LanguageProfile[] invalid =
        [
            profile with { Restore = null! }, profile with { Test = new string('x', 1001) },
            profile with { Run = "first\nsecond" }, profile with { Language = " " },
            profile with { Preset = "" }, profile with { Language = new string('x', 65) },
            profile with { Preset = new string('x', 65) }, profile with { Preset = "Unknown" }
        ];
        foreach (var item in invalid) Assert.Throws<ArgumentException>(() => (plan with { Main = item }).Validate());
        Assert.Throws<ArgumentException>(() => (plan with { Additional = default }).Validate());
        Assert.Throws<ArgumentException>(() => (plan with { Additional = [profile] }).Validate());
        Assert.Throws<ArgumentException>(() =>
            (plan with { Additional = [.. Enumerable.Repeat(profile, LanguagePlan.Limit)] }).Validate());
        var service = profile with { Folder = "src/api" };
        var workspace = plan with { Additional = [service, profile with { Folder = "docs" }] };
        workspace.Validate();
        Assert.Equal([profile, service], workspace.Affected(["src/api/Program.cs"]));
    }

    [Fact]
    public void TaskTracksOneIsolatedRevisionAndOnlyResumesOutstandingRequests()
    {
        var task = new WorkItem(ProjectId.New(), "Rates");
        var running = task.Start(isolated: true);
        Assert.Throws<InvalidOperationException>(() => running.Resume());
        Assert.Throws<ArgumentOutOfRangeException>(() => running.Fail(Block.Question, "question"));
        Assert.Throws<InvalidOperationException>(() => task.Start().RecordBase("abcd"));
        Assert.Throws<ArgumentException>(() => running.RecordBase("not a commit"));
        var initialized = running.RecordBase("abcd");
        Assert.Throws<InvalidOperationException>(() => initialized.RecordBase("ffff"));
        var accepted = initialized.Complete("Done").Accept().Annotate("  summary  ");
        Assert.Equal("summary", accepted.SummaryOverride);
        Assert.Null(accepted.Annotate(null).SummaryOverride);
    }

    [Fact]
    public void RejectsIncompleteIdeaHistoryAndUnusableRows()
    {
        var message = new IdeaMessage { Speaker = "Architect", Text = "Ready" };
        var task = new IdeaTask { Title = "Example" };
        var draft = new IdeaDraft
        {
            Architect = new AgentProfile { Name = "Architect", Instructions = "Plan" },
            Messages = [message], Proposal = [task]
        };
        draft.Validate();
        IdeaDraft[] invalid =
        [
            draft with { Messages = default }, draft with { Files = default }, draft with { Proposal = default },
            draft with { TaskIds = default }, draft with { Messages = [null!] }, draft with { TaskIds = [null!] },
            draft with { Messages = [message with { Speaker = " " }] },
            draft with { Messages = [message with { Text = null! }] },
            draft with { Messages = [message with { Files = default }] },
            draft with { Proposal = [.. Enumerable.Repeat(task, IdeaDraft.MAX_TASKS + 1)] }
        ];
        foreach (var item in invalid) Assert.Throws<ArgumentException>(item.Validate);
        IdeaTask[] rows =
        [
            null!, task with { Title = null! }, task with { Description = null! }, task with { Criteria = null! },
            task with { Prerequisites = null! }, task with { Model = null! }, task with { Effort = null! },
            task with { Instructions = null! }, task with { Priority = (Priority)999 }
        ];
        foreach (var row in rows) Assert.Throws<ArgumentException>((draft with { Proposal = [row] }).Validate);
    }

    [Fact]
    public void ValidatesBoundariesForRestoredProjectSettings()
    {
        var max = new ExecutionPolicy
        {
            TargetBranch = new string('a', 200), Memory = new string('m', ExecutionPolicy.MAX_MEMORY),
            PreviousRuns = [.. Enumerable.Repeat("run", ExecutionPolicy.RunLimit)],
            IdleLimit = 3, TokenBudget = 10000000
        };
        max.Validate();
        ExecutionPolicy[] invalid =
        [
            max with { TargetBranch = "two words" }, max with { TargetBranch = null! },
            max with { TargetBranch = max.TargetBranch + "a" }, max with { Memory = null! },
            max with { Memory = max.Memory + "m" }, max with { PreviousRuns = default },
            max with { PreviousRuns = max.PreviousRuns.Add("one more") },
            max with { IdleLimit = -1 }, max with { IdleLimit = 4 },
            max with { TokenBudget = -1 }, max with { TokenBudget = 10000001 }
        ];
        foreach (var project in invalid) Assert.Throws<ArgumentException>(project.Validate);
    }

    [Fact]
    public void RejectsIncompleteAndDisconnectedWorkflowImports()
    {
        var graph = GraphTests.Example().Graph!;
        var nodes = graph.Nodes;
        var links = graph.Links;
        WorkflowGraph[] invalid =
        [
            new() { Nodes = [], Links = links },
            new() { Nodes = nodes, Links = [] },
            new() { Nodes = [.. Enumerable.Repeat(nodes[0], WorkflowGraph.MAX_NODES + 1)], Links = links },
            new() { Nodes = nodes.Add(null!), Links = links },
            new() { Nodes = nodes, Links = links.Add(null!) },
            new() { Nodes = nodes.Add(nodes[0]), Links = links },
            new() { Nodes = nodes, Links = links.Add(links[0]) },
            new() { Nodes = nodes, Links = links.Add(new(3, 300)) },
            new() { Nodes = nodes, Links = links.Add(new(300, 3)) },
            new() { Nodes = nodes, Links = links.RemoveAt(0) },
            new() { Nodes = nodes, Links = links.RemoveAt(2) },
            new() { Nodes = nodes, Links = links.Add(new(6, 3, true)) },
            new() { Nodes = nodes.SetItem(5, nodes[5] with { Retries = 0 }), Links = links }
        ];
        foreach (var item in invalid) Assert.Throws<ArgumentException>(item.Validate);
    }

    [Theory]
    [InlineData("null", false)]
    [InlineData("""{"Version":1,"Nodes":null}""", false)]
    [InlineData("""{"Version":1,"Nodes":[],"Links":null}""", false)]
    [InlineData("Version: 999", true)]
    [InlineData("---\nVersion: 1\n---\nVersion: 2", true)]
    public void RejectsInvalidWorkflowDocuments(string text, bool yaml) =>
        Assert.Throws<InvalidDataException>(() => GraphDocument.Read(text, yaml));

    [Fact]
    public void ImportLimitsMeasureUtf8AndNestedContainers()
    {
        var value = new string('€', GraphDocument.MAX_BYTES / 2);
        Assert.Throws<InvalidDataException>(() => GraphDocument.Read(value, true));
        Assert.Throws<InvalidDataException>(() => GraphDocument.Read(new string('[', 40) + new string(']', 40), true));
        Assert.Throws<ArgumentException>(() => GraphDocument.Write(GraphTests.Example() with { Graph = null }, false));
    }
}
