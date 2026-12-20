using Selkie.Models.Board;
using Selkie.Models.Projects;

namespace Selkie.Abstractions;

/// <summary>
/// Indicates a failed turn, distinct from a transport or configuration error.
/// </summary>
/// <param name="message">
/// Agent-reported failure.
/// </param>
public sealed class TurnFailedException(string message) : Exception(message);
