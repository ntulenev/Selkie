using Selkie.Models.Board;
using Selkie.Presentation.ViewModels;
using Xunit;

namespace Selkie.Desktop.Tests;

public sealed class LogSnapshotTests
{
    [Fact]
    public void LegacyCommandOutputPrecedesTheNextApprovalPrompt()
    {
        var task = WorkItemId.New();
        var transcript = new Transcript();
        var log = transcript.Read(new HistoryPage([
            new Entry { Id = 1, WorkItemId = task, Source = "Output", Text = "passed" },
            new Entry { Id = 2, WorkItemId = task, Source = "Request", Text = "continue?" }
        ], false, false), task);
        Assert.StartsWith("passed" + Environment.NewLine, log.Text);
        Assert.EndsWith("continue?" + Environment.NewLine, log.Text);
    }

    [Theory]
    [InlineData("other", "turn", "1")]
    [InlineData("thread", "other", "1")]
    [InlineData("thread", "turn", "2")]
    public void ParallelStreamsCompleteIndependentlyAndReplayInOrder(string thread, string turn, string item)
    {
        var task = WorkItemId.New();
        var transcript = new Transcript();
        var first = new EventContext { ThreadId = "thread", TurnId = "turn", ItemId = "1" };
        var second = new EventContext { ThreadId = thread, TurnId = turn, ItemId = item };
        var rows = new List<Entry>();
        Add(first, "Text", "draft A", EventKind.MessageDelta);
        Add(second, "Text", "draft B", EventKind.MessageDelta);
        Add(first, "Command", "run A", EventKind.CommandStart);
        Add(second, "Command", "run B", EventKind.CommandStart);
        Add(first, "Output", "output A", EventKind.CommandOutput);
        Add(second, "Output", "output B", EventKind.CommandOutput);
        var live = Read();
        Assert.Equal(["draft A", "draft B", "output A", "output B"], transcript.Conversation.Select(m => m.Text));
        Add(second, "Command", "done B\n", EventKind.CommandEnd);
        Add(second, "Agent", "final B", EventKind.Message);
        var half = Read();
        Assert.Contains("draft A", half.Text);
        Assert.Contains("output A", half.Text);
        Assert.Contains("done B\noutput B", half.Text);
        Assert.DoesNotContain("draft B", half.Text);
        foreach (var text in new[] { "draft A", "output A", "output B" })
            Assert.Equal(half.Text.IndexOf(text, StringComparison.Ordinal),
                half.Translate(live, live.Text.IndexOf(text, StringComparison.Ordinal)));
        Add(first, "Output", " more", EventKind.CommandOutput);
        Add(first, "Command", "done A\naggregate A\n", EventKind.CommandEnd);
        Add(first, "Agent", "final A", EventKind.Message);
        var complete = Read();
        Assert.DoesNotContain("draft", complete.Text);
        Assert.DoesNotContain("output A", complete.Text);
        Assert.Contains("done B\noutput B", complete.Text);
        Assert.Contains("done A\naggregate A\n", complete.Text);
        string[] expected = ["final A", "final B", "done A\naggregate A\n", "done B\noutput B"];
        Assert.Equal(expected, transcript.Conversation.Select(m => m.Text));
        transcript.Read(new HistoryPage([rows[^1]], true, false), task);
        Assert.Equal(complete.Text, Read().Text);
        Assert.Equal(expected, transcript.Conversation.Select(m => m.Text));

        LogSnapshot Read() => transcript.Read(new HistoryPage(rows.ToArray(), false, false), task);

        void Add(EventContext context, string source, string text, EventKind kind) => rows.Add(new Entry
        {
            Id = rows.Count + 1, WorkItemId = task, Source = source, Text = text, Context = context with { Kind = kind }
        });
    }

    [Fact]
    public void AttemptsAndLegacyCommandsPreserveUnfinishedStreams()
    {
        var task = WorkItemId.New();
        var transcript = new Transcript();
        var log = transcript.Read(new HistoryPage([
            new Entry { Id = 1, WorkItemId = task, Source = "Command", Text = "build" },
            new Entry { Id = 2, WorkItemId = task, Source = "Output", Text = "partial" },
            new Entry { Id = 3, WorkItemId = task, Source = "Command", Text = "test" },
            new Entry { Id = 4, WorkItemId = task, Source = "Text", Text = "previous" },
            new Entry { Id = 5, WorkItemId = task, Source = "Agent", Text = "new", Attempt = 1 }
        ], false, false), task);
        Assert.Contains("partial", log.Text);
        Assert.Contains("previous", log.Text);
        Assert.Equal(["buildpartial", "test", "previous", "new"], transcript.Conversation.Select(m => m.Text));
    }

    [Theory]
    [InlineData("", "ok\n")]
    [InlineData("ok\n", "ok\n")]
    [InlineData("ok\r\n", "ok\r\n")]
    [InlineData("ok", "ok")]
    [InlineData("final\n", "final\n")]
    [InlineData(null, "ok\n")]
    public void CommandReplayUsesTheAggregateOrTheStreamExactlyOnce(string? aggregate, string expected)
    {
        const string status = "completed (exit 0)";
        var task = WorkItemId.New();
        var transcript = new Transcript();
        var start = Row(1, "Command", "run", EventKind.CommandStart);
        var chunk = Row(2, "Output", "ok\n", EventKind.CommandOutput);
        var end = Row(3, "Command", aggregate == null ? status : status + "\n" + aggregate, EventKind.CommandEnd);
        var page = new HistoryPage([start, chunk, end], false, false);
        var live = transcript.Read(new HistoryPage([start, chunk], false, false), task);
        var completed = transcript.Read(page, task);
        Check(completed);
        if (string.IsNullOrEmpty(aggregate))
            Assert.Equal(completed.Text.IndexOf("ok", StringComparison.Ordinal),
                completed.Translate(live, live.Text.IndexOf("ok", StringComparison.Ordinal)));
        transcript.Read(new HistoryPage([end], true, false), task);
        Check(transcript.Read(page, task));

        void Check(LogSnapshot log)
        {
            var message = Assert.Single(transcript.Conversation);
            Assert.Equal("run", message.Heading);
            Assert.Equal(status + "\n" + expected, message.Text);
            Assert.EndsWith(message.Text + Environment.NewLine, log.Text);
            Assert.Equal(expected.Contains("ok") ? 2 : 1, log.Text.Split("ok").Length);
        }

        Entry Row(int id, string source, string text, EventKind kind) => new()
        {
            Id = id, WorkItemId = task, Source = source, Text = text,
            Context = new EventContext { ThreadId = "thread", TurnId = "turn", ItemId = "1", Kind = kind }
        };
    }

    [Fact]
    public void StreamedChunksKeepTheirOwnIdentityWhenCommittedAndPaged()
    {
        var task = WorkItemId.New();
        var transcript = new Transcript();
        var first = new Entry { Id = 1, WorkItemId = task, Source = "Output", Text = "ok" };
        var second = new Entry { Id = 2, WorkItemId = task, Source = "Output", Text = "ok" };
        var done = new Entry { Id = 3, WorkItemId = task, Source = "Board", Text = "Done" };
        var live = transcript.Read(new HistoryPage([first, second], false, false), task);
        var committed = transcript.Read(new HistoryPage([first, second, done], false, false), task);
        Assert.StartsWith("okok" + Environment.NewLine, committed.Text);
        Assert.Equal(3, committed.Translate(live, 3));
        var paged = transcript.Read(new HistoryPage([second, done], true, false), task);
        Assert.Equal(-1, paged.Translate(committed, 1));
        Assert.Equal(1, paged.Translate(committed, 3));
        Assert.Equal(-1, paged.Translate(committed, committed.Text.Length));
    }

    [Fact]
    public void SwitchingTasksDoesNotSelectAnIdenticalEventOnAnotherCard()
    {
        var transcript = new Transcript();
        var previous = Read(WorkItemId.New());
        var next = Read(WorkItemId.New());
        Assert.Equal(previous.Text, next.Text);
        Assert.Equal(-1, next.Translate(previous, 0));

        LogSnapshot Read(WorkItemId task)
        {
            var entry = new Entry { Id = 1, WorkItemId = task, Source = "Text", Text = "Hello" };
            return transcript.Read(new HistoryPage([entry], false, false), task);
        }
    }
}
