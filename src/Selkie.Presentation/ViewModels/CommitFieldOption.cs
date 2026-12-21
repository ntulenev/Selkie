using Selkie.Abstractions;

namespace Selkie.Presentation.ViewModels;

/// <summary>
/// Connects a typed Git search field to the shared WPF choice template.
/// </summary>
/// <param name="Value">
/// Field used by the repository reader.
/// </param>
public sealed record CommitFieldOption(CommitField Value)
{
    public string Label => Value.ToString();
}
