using Selkie.Models.Board;
using Selkie.Models.Projects;
using Selkie.Presentation;
using Xunit;

namespace Selkie.Desktop.Tests;

public sealed class WorkspacePreferenceTests
{
    [Fact]
    public void MissingPreferenceCollectionsCannotReplaceTheWorkspace()
    {
        foreach (var name in new[]
        {
            "LaunchHistory", "RecentProjects", "LastTasks", "QuickKeys", "Blueprints", "Machine", "Library",
            "Layouts", "Drafts", "Templates", "Archived", "Agents", "Screenshots", "ReviewNotes", "Scenarios",
            "Starters", "Launches", "Standards", "Requests", "VisualWorkflows"
        })
        {
            var data = new WorkspaceData();
            typeof(WorkspaceData).GetProperty(name)!.SetValue(data, null);
            Assert.ThrowsAny<ArgumentException>(data.Validate);
        }
    }

    [Fact]
    public void DamagedEntriesAndInvalidPreferencesAreRejectedBeforeSnapshot()
    {
        var key = new ProjectId(Guid.NewGuid());
        Action<WorkspaceData>[] changes =
        [
            d => d.Library[""] = "note",
            d => d.Library[new string('x', 1000)] = "note",
            d => d.Library["name"] = " ",
            d => d.Library["name"] = new string('x', 8001),
            d => d.LaunchHistory.Add(null!),
            d => d.LaunchHistory.Add(new() { Root = ".", Name = "x", Started = default }),
            d => d.LaunchHistory.Add(new() { Root = "", Name = "x", Started = DateTime.UtcNow }),
            d => d.Blueprints["kit"] = null!,
            d => d.Standards["rules"] = null!,
            d => d.Layouts["saved"] = null!,
            d => d.Layouts["saved"] = new() { Split = 1 },
            d => d.Layouts["saved"] = new() { Split = 0 },
            d => d.Layouts["saved"] = new() { Split = double.NaN },
            d => d.Layouts["saved"] = new() { Split = .5, Height = double.NaN },
            d => d.Layouts["saved"] = new() { Split = .5, Sidebar = double.NegativeInfinity },
            d => d.Archived.Add(null!),
            d => d.ReviewNotes.Add(null!),
            d => d.Screenshots[Guid.NewGuid()] = " ",
            d => d.Scenarios[key] = null!,
            d => d.Starters.Add(null!),
            d => d.Launches[key] = null!,
            d => d.Launches[key] = [null!],
            d => d.Launches[key] = [new() { Name = "test", Command = " " }],
            d => d.Requests[key] = null!,
            d => d.Requests[key] = [null!],
            d => d.VisualWorkflows.Add(null!),
            d => d.SidebarWidth = double.PositiveInfinity,
            d => d.InspectorHeight = double.NaN,
            d => d.DetailsShare = double.NaN,
            d => d.RetentionDays = -1,
            d => d.BackupCount = -1,
            d => d.BackupCount = int.MaxValue
        ];
        foreach (var damage in changes)
        {
            var data = new WorkspaceData();
            damage(data);
            Assert.ThrowsAny<ArgumentException>(data.Validate);
        }
    }

    [Fact]
    public void PresetValidationRejectsIncompleteCardsAndInvalidEnums()
    {
        var card = new TaskPreset("Title", "", "", Priority.Normal, "", "", []);
        foreach (var invalid in new TaskPreset[]
        {
            null!, card with { Files = null! }, card with { Dependencies = [null!] },
            card with { Title = null! }, card with { Instructions = null! }, card with { Description = null! },
            card with { Model = null! }, card with { Effort = null! }, card with { Priority = (Priority)99 }
        })
        {
            var data = new WorkspaceData();
            data.Templates["draft"] = invalid;
            Assert.Throws<ArgumentException>(data.Validate);
        }
    }
}
