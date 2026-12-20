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
