param([string]$MSBuild)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$missing = @"
internal sealed class MissingDocs
{
    public void Run(int x) { }
    /// <summary>
    /// Needs a parameter description.
    /// </summary>
    /// <param name="value"></param>
    public void Empty(int value) { }
    /// <summary>Invalid inline description.</summary>
    public void Layout() { }
}
"@
foreach ($project in 'src/Selkie.Models', 'tests/Selkie.Tests') {
    $directory = Join-Path $root $project
    $path = Join-Path $directory "Probe_$([guid]::NewGuid().ToString('N')).cs"
    $configuration = @"
/// <summary>
/// Raw configuration must stay in the composition root.
/// </summary>
internal class MisplacedConfiguration
{
    private string? Read() => System.Environment.GetEnvironmentVariable("EXAMPLE");
}
"@
    foreach ($sample in @(
        @{ Source = $configuration; Rule = 'SEL004'; Count = 1 }
        @{ Source = $missing; Rule = 'SEL001'; Count = 4 }
        @{ Source = 'internal interface IFirst { } internal interface ISecond { }'; Rule = 'SEL006'; Count = 1 }
        @{ Source = 'internal class Outer { private class Inner { } }'; Rule = 'SEL006'; Count = 1 }
    )) {
        try {
            Set-Content -LiteralPath $path -Value $sample.Source
            if ($MSBuild) {
                $file = Get-ChildItem -LiteralPath $directory -Filter '*.csproj'
                $result = & $MSBuild $file.FullName -m:1 -v:q -nologo 2>&1
            } else {
                $result = dotnet build $directory --no-restore -m:1 -v:q 2>&1
            }
            $status = $LASTEXITCODE
            if ($project.StartsWith('tests') -and $sample.Rule -in 'SEL001', 'SEL004') {
                if ($status -ne 0) { throw "Test exemption failed. $result" }
            } else {
                $diagnostics = @($result -match "error $($sample.Rule)" | Sort-Object -Unique)
                if ($status -eq 0 -or $diagnostics.Count -lt $sample.Count) {
                    throw "Expected $($sample.Count) diagnostics for $($sample.Rule). $result"
                }
            }
        } finally {
            Remove-Item -LiteralPath $path
        }
    }
    Write-Output "$project passed"
}

# These examples must compile or fail for the intended symbol, regardless of spelling or aliases.
$delegated = @'
using Microsoft.Extensions.Logging;

/// <summary>
/// Forwards its logger to a checked constructor.
/// </summary>
internal sealed class Delegated
{
    internal Delegated(ILogger logger) : this(saved: logger, started: true) { }
    private Delegated(ILogger saved, bool started)
    {
        ArgumentNullException.ThrowIfNull(saved);
    }
}
'@
$unchecked = @'
using Microsoft.Extensions.Logging;

/// <summary>
/// Incorrectly forwards the logger as an unchecked object.
/// </summary>
internal sealed class Unchecked
{
    internal Unchecked(ILogger logger) : this(logger, true) { }
    private Unchecked(object saved, bool started) { _saved = saved; }

    private readonly object _saved;
}
'@
$fakeRegistration = @'
/// <summary>
/// Has a familiar name but does not register services.
/// </summary>
internal static class ServiceCollectionExtensions
{
    internal static string? Read() => Environment.GetEnvironmentVariable("EXAMPLE");
}
'@
$directIo = @'
using Disk = System.IO.File;

/// <summary>
/// Attempts to read the disk without an adapter.
/// </summary>
internal static class DirectRead
{
    internal static string Read(string path) => Disk.ReadAllText(path);
}
'@
$diskReader = @'
/// <summary>
/// Attempts to read a file through a path constructor.
/// </summary>
internal static class ReaderProbe
{
    internal static string Read(string path)
    {
        using var reader = new System.IO.StreamReader(path);
        return reader.ReadToEnd();
    }
}
'@
$diskWriter = @'
/// <summary>
/// Attempts to write a file through the path and append overload.
/// </summary>
internal static class WriterProbe
{
    internal static System.IO.StreamWriter Open(string path) => new(append: true, path: path);
}
'@
$memoryStreams = @'
/// <summary>
/// Formats data in memory with no direct file access.
/// </summary>
internal static class StreamProbe
{
    internal static string Read()
    {
        using var buffer = new System.IO.MemoryStream();
        using var writer = new System.IO.StreamWriter(buffer, leaveOpen: true);
        writer.Write("data");
        writer.Flush();
        buffer.Position = 0;
        using var reader = new System.IO.StreamReader(buffer);
        return reader.ReadToEnd();
    }
}
'@
$blocking = @'
namespace Selkie.Presentation.ViewModels;

/// <summary>
/// Attempts to synchronously wait for a pending operation.
/// </summary>
internal static class Blocking
{
    internal static int Read(System.Threading.Tasks.Task<int> task) => task.GetAwaiter().GetResult();
}
'@
foreach ($probe in @(
    @{ Project = 'Core'; Source = $delegated; Rule = '' }
    @{ Project = 'Core'; Source = $unchecked; Rule = 'SEL003' }
    @{ Project = 'Core'; Source = $fakeRegistration; Rule = 'SEL004' }
    @{ Project = 'Presentation'; Source = $blocking; Rule = 'SEL008' }
    @{ Project = 'Presentation'; Source = $directIo; Rule = 'SEL007' }
    @{ Project = 'Presentation'; Source = $diskReader; Rule = 'SEL007' }
    @{ Project = 'Presentation'; Source = $diskWriter; Rule = 'SEL007' }
    @{ Project = 'Presentation'; Source = $memoryStreams; Rule = $null }
)) {
    $project = "Selkie.$($probe.Project)"
    $directory = Join-Path $root "src/$project"
    $path = Join-Path $directory "Probe_$([guid]::NewGuid().ToString('N')).cs"
    try {
        Set-Content -LiteralPath $path -Value $probe.Source
        $file = Join-Path $directory "$project.csproj"
        if ($MSBuild) { $result = & $MSBuild $file -m:1 -v:q -nologo 2>&1 }
        else { $result = dotnet build $file --no-restore -m:1 -v:q 2>&1 }
        if ($probe.Rule) {
            if ($LASTEXITCODE -eq 0 -or !($result -match "error $($probe.Rule)")) {
                throw "Expected $($probe.Rule). $result"
            }
        } elseif ($LASTEXITCODE) { throw "A permitted $project probe failed. $result" }
    } finally { Remove-Item -LiteralPath $path }
}
Write-Output 'Logger delegation, configuration and presentation probes passed'
