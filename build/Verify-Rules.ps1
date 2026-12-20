$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$probe = 'internal class MissingDocs { public void Run(int x) { } }'
foreach ($project in 'src/Selkie.Models', 'tests/Selkie.Tests') {
    $directory = Join-Path $root $project
    $path = Join-Path $directory "Probe_$([guid]::NewGuid().ToString('N')).cs"
    try {
        Set-Content -LiteralPath $path -Value $probe
        $result = dotnet build $directory --no-restore -v:q 2>&1
        if ($project.StartsWith('src')) {
            if ($LASTEXITCODE -eq 0 -or ($result -match 'error SEL001').Count -lt 2) {
                throw "Expected SEL001 for the type and method. $result"
            }
        } elseif ($LASTEXITCODE -ne 0) {
            throw "Tests should allow missing documentation. $result"
        }
        Write-Output "$project passed"
    } finally {
        Remove-Item -LiteralPath $path
    }
}
