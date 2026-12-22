#Requires -Version 7.0
# Run from a Windows desktop with the .NET SDK, Git and the WebView2 runtime.
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$review = Join-Path $root "artifacts/coverage/$([Guid]::NewGuid().ToString('N'))"
$null = New-Item -ItemType Directory -Path $review
$variables = @{
    SELKIE_BROWSER_TEST = '1'
    SELKIE_SESSION_STRESS = '1'
    SELKIE_LIVE = $null
    SELKIE_PROFILE_SMOKE = $null
    SELKIE_UI_LAB = $null
    SELKIE_SCREENSHOTS = $null
    SELKIE_HISTORY_FIXTURES = $null
    SELKIE_TREE_SITTER_TEST = $null
    GIT_CONFIG_NOSYSTEM = '1'
    GIT_CONFIG_GLOBAL = 'NUL'
}
$previous = @{}
Push-Location $root
try {
    foreach ($key in $variables.Keys) {
        $previous[$key] = [Environment]::GetEnvironmentVariable($key)
        [Environment]::SetEnvironmentVariable($key, $variables[$key])
    }
    Write-Host "Results directory $review"
    dotnet tool restore --tool-manifest "$root/.config/dotnet-tools.json"
    if ($LASTEXITCODE) { throw 'ReportGenerator restore failed.' }
    dotnet build Selkie.slnx -m:2 -c Release
    if ($LASTEXITCODE) { throw 'Release build failed.' }
    dotnet test Selkie.slnx -m:2 -c Release --no-build --collect:"XPlat Code Coverage" `
        --settings "$PSScriptRoot/Coverage.runsettings" --logger trx --results-directory "$review/results"
    if ($LASTEXITCODE) { throw 'Release tests failed.' }
    $inputs = @(Get-ChildItem "$review/results/*/coverage.cobertura.xml" -File)
    if ($inputs.Count -ne 2) { throw 'Expected independent coverage reports from both test projects.' }
    $reports = $inputs.FullName -join ';'
    dotnet tool run reportgenerator -- "-reports:$reports" "-targetdir:$review/report" `
        "-reporttypes:Html;TextSummary;JsonSummary;Cobertura"
    if ($LASTEXITCODE) { throw 'Could not combine coverage results.' }
    Get-Content "$review/report/Summary.txt" -TotalCount 20
    & "$PSScriptRoot/Assert-Coverage.ps1" -ReportPath "$review/report/Summary.json"
}
finally {
    foreach ($key in $previous.Keys) {
        [Environment]::SetEnvironmentVariable($key, $previous[$key])
    }
    Pop-Location
}
