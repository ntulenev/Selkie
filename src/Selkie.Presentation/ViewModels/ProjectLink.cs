using Selkie.Models.Projects;

namespace Selkie.Presentation.ViewModels;

/// <summary>
/// Repository link with selection state for the sidebar.
/// </summary>
/// <param name="Project">
/// Registered repository.
/// </param>
/// <param name="Selected">
/// Whether its board is visible.
/// </param>
/// <param name="Unread">
/// Number of unviewed requests, failures and results.
/// </param>
public sealed record ProjectLink(Project Project, bool Selected, int Unread)
{
    public bool HasUnread => Unread > 0;
}
