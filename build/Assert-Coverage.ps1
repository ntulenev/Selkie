#Requires -Version 7.0
[CmdletBinding()]
param([Parameter(Mandatory)][string]$ReportPath)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$root = Split-Path -Parent $PSScriptRoot
$report = Get-Content -LiteralPath $ReportPath -Raw | ConvertFrom-Json
$minimum = @{
    'Selkie.Abstractions' = @{ Lines = 90; Branches = 88 }
    'Selkie.App'          = @{ Lines = 82; Branches = 68 }
    'Selkie.Codex'        = @{ Lines = 90; Branches = 78 }
    'Selkie.Core'         = @{ Lines = 93; Branches = 84 }
    'Selkie.Models'       = @{ Lines = 98; Branches = 92 }
    'Selkie.Persistence'  = @{ Lines = 89; Branches = 75 }
    'Selkie.Presentation' = @{ Lines = 95; Branches = 88 }
}
$expected = (Get-ChildItem "$root/src/Selkie.*/*.csproj").BaseName
if ((Compare-Object $expected $report.coverage.assemblies.name) -or
    (Compare-Object $expected @($minimum.Keys))) {
    throw 'Every production assembly must have a coverage report and an explicit threshold.'
}

function Test-SelkieCoverage {
    param($Metrics, [string]$Name, [long]$Lines, [long]$Branches)
    if ($Metrics.coverablelines -le 0 -or $Metrics.totalbranches -le 0) {
        throw "$Name has no measurable coverage."
    }
    $lineRate = 100.0 * $Metrics.coveredlines / $Metrics.coverablelines
    $branchRate = 100.0 * $Metrics.coveredbranches / $Metrics.totalbranches
    Write-Host ('{0,-22} {1,6:N2}% lines  {2,6:N2}% branches' -f $Name, $lineRate, $branchRate)
    if (100L * $Metrics.coveredlines -lt $Lines * $Metrics.coverablelines -or
        100L * $Metrics.coveredbranches -lt $Branches * $Metrics.totalbranches) {
        "$Name requires $Lines% line and $Branches% branch coverage."
    }
}

$failures = @(
    foreach ($assembly in $report.coverage.assemblies) {
        $limits = $minimum[$assembly.name]
        Test-SelkieCoverage $assembly $assembly.name $limits.Lines $limits.Branches
    }
    Test-SelkieCoverage $report.summary 'All production code' 90 82
)
if ($failures.Count) { throw ($failures -join [Environment]::NewLine) }
