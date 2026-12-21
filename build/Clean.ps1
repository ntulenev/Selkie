#requires -Version 7.0
<#
.SYNOPSIS
Lists the bin and obj directories for projects in Selkie.slnx. Use -Apply to remove them.
.EXAMPLE
./build/Clean.ps1
.EXAMPLE
./build/Clean.ps1 -Apply
#>
[CmdletBinding(SupportsShouldProcess)]
param([switch]$Apply)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$root = (Get-Item -LiteralPath (Split-Path -Parent $PSScriptRoot)).FullName
$solution = Join-Path $root 'Selkie.slnx'
$prefix = $root + [IO.Path]::DirectorySeparatorChar
$projects = @(Select-Xml -LiteralPath $solution -XPath '/Solution//Project')
if (!$projects.Count) { throw 'No projects found in Selkie.slnx.' }

function Assert-SelkieOutputPath([string]$Path) {
    $full = [IO.Path]::GetFullPath($Path)
    if (!$full.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase) -or
        (Split-Path -Leaf $full) -notin @('bin','obj')) {
        throw "Unexpected output path $full"
    }
    $cursor = $root
    foreach ($part in [IO.Path]::GetRelativePath($root, $full).Split([IO.Path]::DirectorySeparatorChar)) {
        $cursor = Join-Path $cursor $part
        if (!(Test-Path -LiteralPath $cursor)) { return }
        $entry = Get-Item -LiteralPath $cursor -Force
        if (!$entry.PSIsContainer -or ($entry.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Refusing to clean a link or non-directory at $cursor"
        }
    }
}

$targets = foreach ($project in $projects) {
    $relative = $project.Node.GetAttribute('Path').Replace('\','/')
    if ($relative -notmatch '^(src|tests|build)/[^/]+/[^/]+\.csproj$' -or
        $relative.Split('/') -contains '..' -or $relative.Split('/') -contains '.') {
        throw "Unexpected project entry $relative"
    }
    $projectFile = [IO.Path]::GetFullPath($relative, $root)
    if (!(Test-Path -LiteralPath $projectFile -PathType Leaf)) { throw "Missing $projectFile" }
    foreach ($leaf in 'bin','obj') {
        $target = Join-Path (Split-Path -Parent $projectFile) $leaf
        Assert-SelkieOutputPath $target
        if (Test-Path -LiteralPath $target -PathType Container) { $target }
    }
}
$targets = @($targets | Sort-Object -Unique)
$removed = 0
$failures = 0
foreach ($target in $targets) {
    if (!$Apply) { Write-Output "Would remove $target"; continue }
    if ($PSCmdlet.ShouldProcess($target, 'Remove solution build output')) {
        Assert-SelkieOutputPath $target
        try {
            Remove-Item -LiteralPath $target -Recurse -Force -ErrorAction Stop
            $removed++
            Write-Output "Removed $target"
        }
        catch {
            $failures++
            Write-Warning $_.Exception.Message
        }
    }
}
Write-Output "Projects $($projects.Count) | Found $($targets.Count) | Removed $removed | Failed $failures"
if (!$Apply) { Write-Output 'Preview only. Use -Apply to clean.' }
if ($failures) { throw 'Some outputs could not be removed. Close any process locking them and run again.' }
