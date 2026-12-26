#Requires -Version 7.0
# Run selected optional integrations against a Release build. Fail on missing or skipped tests.
[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [ValidateSet('Pytest', 'Npm', 'Go', 'Maven', 'Cargo', 'TreeSitter', 'Starters')]
    [string[]] $Profile
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$results = Join-Path $root "artifacts/profiles/$([Guid]::NewGuid().ToString('N'))"
$null = New-Item -ItemType Directory -Path $results
$checks = @{
    Pytest = 'RunsRealPytestChecks'
    Npm = 'RunsRealNpmChecks'
    Go = 'RunsRealGoChecks'
    Maven = 'RunsRealMavenChecks'
    Cargo = 'RunsRealCargoChecks'
    TreeSitter = 'UsesConfiguredTreeSitterGrammarWhenEnabled'
    Starters = 'BuildsAndTestsGeneratedStarters'
}
$smoke = $env:SELKIE_PROFILE_SMOKE
$grammar = $env:SELKIE_TREE_SITTER_TEST
try {
    $env:SELKIE_PROFILE_SMOKE = '1'
    $env:SELKIE_TREE_SITTER_TEST = '1'
    foreach ($name in ($Profile | Sort-Object -Unique)) {
        $check = $checks[$name]
        $project = if ($name -eq 'Starters') { 'Selkie.Tests' } else { 'Selkie.Desktop.Tests' }
        dotnet test "$root/tests/$project" -c Release --no-build --filter "FullyQualifiedName~.$check" `
            --results-directory $results --logger "trx;LogFileName=$name.trx"
        if ($LASTEXITCODE) { throw "Failed $name checks." }
        [xml] $report = Get-Content -LiteralPath "$results/$name.trx" -Raw
        $passed = @($report.TestRun.Results.UnitTestResult | Where-Object {
            $_.testName.EndsWith(".$check") -and $_.outcome -eq 'Passed'
        })
        if ($passed.Count -ne 1) { throw "Expected one executed and passing $name check." }
    }
    Write-Host "Profile reports in $results"
}
finally {
    $env:SELKIE_PROFILE_SMOKE = $smoke
    $env:SELKIE_TREE_SITTER_TEST = $grammar
}
