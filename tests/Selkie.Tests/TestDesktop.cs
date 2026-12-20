using Selkie.Presentation;

namespace Selkie.Tests;

internal sealed class TestDesktop : IDesktopActions
{
    public string? PickRepository() => Folder;
    public bool ConfirmDeletion(string title) => Confirm;
    public void ReportError(string message) => throw new InvalidOperationException(message);

    internal required string Folder { get; init; }
    internal bool Confirm { get; set; }
}
