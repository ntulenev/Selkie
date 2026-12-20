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
public sealed record ProjectLink(Project Project, bool Selected);
