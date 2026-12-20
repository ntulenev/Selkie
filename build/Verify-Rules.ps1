$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$probe = @'
internal class MissingDocs
{
    public void Run(int x) { }
    private sealed class Nested { }
    /// <summary>Needs a parameter description.</summary>
    /// <param name="value"></param>
    public void Empty(int value) { }
    /// <summary>Invalid
    /// block.</summary>
    public void Layout() { }
}
'@
foreach ($project in 'src/Selkie.Models', 'tests/Selkie.Tests') {
    $directory = Join-Path $root $project
    $path = Join-Path $directory "Probe_$([guid]::NewGuid().ToString('N')).cs"
    try {
        Set-Content -LiteralPath $path -Value $probe
        $result = dotnet build $directory --no-restore -m:1 -v:q 2>&1
        if ($project.StartsWith('src')) {
            $diagnostics = @($result -match 'error SEL001' | Sort-Object -Unique)
            if ($LASTEXITCODE -eq 0 -or $diagnostics.Count -lt 5) {
                throw "Expected SEL001 for types, method, parameter and layout. $result"
            }
        } elseif ($LASTEXITCODE -ne 0) {
            throw "Tests should allow missing documentation. $result"
        }
        Write-Output "$project passed"
    } finally {
        Remove-Item -LiteralPath $path
    }
}
