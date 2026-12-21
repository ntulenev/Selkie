using Selkie.Abstractions;
using Selkie.Presentation;

namespace Selkie.App.Hosting;

/// <summary>
/// Starts trusted service commands for the selected checkout using the host credential store.
/// </summary>
internal interface ILocalRunFactory
{
    /// <summary>
    /// Starts one process owned by the caller.
    /// </summary>
    /// <param name="root">
    /// Checkout selected by the operator.
    /// </param>
    /// <param name="profile">
    /// Approved command and working directory.
    /// </param>
    IRunHandle Start(string root, LaunchProfile profile);

    ICredentialStore Credentials { get; }
}
