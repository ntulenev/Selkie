using Selkie.Models.Board;
using Selkie.Presentation.ViewModels;
using Xunit;

namespace Selkie.Desktop.Tests;

public sealed class LogSnapshotTests
{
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
