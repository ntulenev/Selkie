namespace Selkie.Models.Workflows;

/// <summary>
/// Maximum access of one role. Task access still requires a separate grant on the work item.
/// </summary>
public enum ProfileAccess
{
    ReadOnly,
    Workspace,
    Task
}
