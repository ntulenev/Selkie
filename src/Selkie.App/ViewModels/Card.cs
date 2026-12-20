using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using Selkie.Core;
using Selkie.Models.Board;
using Selkie.Models.Projects;

namespace Selkie.App.ViewModels;

/// <summary>
/// Presentation of one task in its board lane.
/// </summary>
/// <param name="Task">
/// Durable task snapshot.
/// </param>
/// <param name="Selected">
/// Whether the details pane shows this card.
/// </param>
public sealed record Card(WorkItem Task, bool Selected)
{
    public string Status => Task.Stage switch
    {
        Stage.Todo => "Queued",
        Stage.InProgress => "Running",
        Stage.Blocked => Task.Block.ToString(),
        Stage.Review => "Ready",
        _ => "Accepted"
    };
}
