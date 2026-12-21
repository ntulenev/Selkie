namespace Selkie.Models.Projects;

/// <summary>
/// Actions available for the committed project history.
/// </summary>
public enum RepositoryOperation { Points, Compare, Restore, Experiment, RevertTask,
    VerifyRelease, ReleaseBranch, InspectTag, PushRelease, DraftRelease, Integrate }
