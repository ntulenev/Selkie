namespace Selkie.Models.Workflows;

/// <summary>
/// Operations supported by the visual workflow interpreter.
/// </summary>
public enum NodeKind
{
    Start, Implement, Agent, Check, Approval, Build, Test, Parallel, Join, Release, Finish, Plugin
}
