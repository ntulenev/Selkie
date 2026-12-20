using System.Diagnostics;
using System.Text;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Selkie.Abstractions;

namespace Selkie.Codex;

/// <summary>
/// Local CLI launcher settings.
/// </summary>
public sealed class CodexOptions
{
    public string Executable { get; set; } = "codex";
}
