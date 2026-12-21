using Selkie.Models.Board;
using Selkie.Presentation.ViewModels;
using Xunit;

namespace Selkie.Desktop.Tests;

public sealed class LogSnapshotTests
{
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
