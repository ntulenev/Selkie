namespace Selkie.Presentation.ViewModels;

/// <summary>
/// Reads fixed action identifiers and the original labels written by older workspaces.
/// </summary>
internal static class CommandHistory
{
    internal static IEnumerable<PaletteCommand> Read(IEnumerable<string> values) =>
        values.Select(Resolve).OfType<PaletteCommand>().Distinct();

    internal static void Record(List<string> values, PaletteCommand command)
    {
        var recent = Read(values).Prepend(command).Distinct().Take(WorkspaceData.HistoryCapacity).ToArray();
        values.Clear();
        values.AddRange(recent.Select(item => item.ToString()));
    }

    private static PaletteCommand? Resolve(string value)
    {
        if (Enum.TryParse<PaletteCommand>(value, out var command) && Enum.IsDefined(command)
            && value == command.ToString()) return command;
        return value switch
        {
            "Quick task" => PaletteCommand.QuickTask,
            "New task" => PaletteCommand.NewTask,
            "New idea" => PaletteCommand.NewIdea,
            "Ask project" => PaletteCommand.AskProject,
            "Git checkpoints" => PaletteCommand.GitCheckpoints,
            "Run plan" => PaletteCommand.RunPlan,
            "Plan with Codex" => PaletteCommand.PlanWithCodex,
            "Run and preview" => PaletteCommand.RunAndPreview,
            "Project chat" => PaletteCommand.ProjectChat,
            "Project memory" => PaletteCommand.ProjectMemory,
            "Project activity" => PaletteCommand.ProjectActivity,
            "Git history" => PaletteCommand.GitHistory,
            "Developer workspace" => PaletteCommand.DeveloperWorkspace,
            "Float selected task log" => PaletteCommand.FloatSelectedTaskLog,
            "Project settings" => PaletteCommand.ProjectSettings,
            "Local storage and shortcuts" => PaletteCommand.LocalStorageAndShortcuts,
            "PowerShell terminals" => PaletteCommand.PowerShellTerminals,
            "Project tools" => PaletteCommand.ProjectTools,
            "Read task fullscreen" => PaletteCommand.ReadTaskFullscreen,
            "New project" => PaletteCommand.NewProject,
            "Next item needing attention" => PaletteCommand.NextItemNeedingAttention,
            "App settings" => PaletteCommand.AppSettings,
            "Agents & workflows" => PaletteCommand.AgentsWorkflows,
            "Workflow designer" => PaletteCommand.WorkflowDesigner,
            "Reset layout" => PaletteCommand.ResetLayout,
            "Save Develop layout" => PaletteCommand.SaveDevelop,
            "Restore Develop layout" => PaletteCommand.RestoreDevelop,
            "Save Review layout" => PaletteCommand.SaveReview,
            "Restore Review layout" => PaletteCommand.RestoreReview,
            "Save Focus layout" => PaletteCommand.SaveFocus,
            "Restore Focus layout" => PaletteCommand.RestoreFocus,
            _ => null
        };
    }
}
