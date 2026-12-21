#requires -Version 7.0
<#
.SYNOPSIS
Preview generated Selkie directories. Add -Apply to remove the listed outputs.
.PARAMETER Mode
Standard covers solution bin and obj. Artifacts adds disposable builds and test runs.
Deep also cleans tool caches and old releases, retaining the current and latest release.
.EXAMPLE
./build/Clean.ps1
.EXAMPLE
./build/Clean.ps1 -Mode Artifacts
.EXAMPLE
./build/Clean.ps1 -Mode Deep -Apply
#>
[CmdletBinding(SupportsShouldProcess)]
param(
    [ValidateSet('Standard','Artifacts','Deep')][string]$Mode = 'Standard',
    [switch]$Apply
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$root = (Get-Item -LiteralPath (Split-Path -Parent $PSScriptRoot)).FullName
$solution = Join-Path $root 'Selkie.slnx'
. (Join-Path $PSScriptRoot 'OutputSafety.ps1')
$projects = @(Select-Xml -LiteralPath $solution -XPath '/Solution//Project')
if (!$projects.Count) { throw 'No projects found in Selkie.slnx.' }

function Get-SelkieOutputFolders([string]$Parent, [string]$Pattern) {
    if (Test-SelkieOutputDirectory $root $Parent) {
        foreach ($child in Get-ChildItem -LiteralPath $Parent -Directory -Force) {
            if ($child.Name -match $Pattern -and (Test-SelkieOutputDirectory $root $child.FullName)) {
                $child
            }
        }
    }
}

function Get-SelkieOldReleases([string]$Parent) {
    $current = (Select-Xml -LiteralPath (Join-Path $root 'Directory.Build.props') -XPath '/Project/PropertyGroup/Version').Node.InnerText
    if ($current -notmatch '^\d+\.\d+\.\d+$') { throw 'Expected a stable version in Directory.Build.props.' }
    $releases = @(Get-SelkieOutputFolders $Parent '^\d+\.\d+\.\d+(-before-[a-z0-9-]+)?$')
    $stable = @($releases | Where-Object Name -NotMatch '-' | Sort-Object { [version]$_.Name } -Descending)
    if (!$stable.Count) { return }
    foreach ($release in $releases) {
        $number = $release.Name.Split('-')[0]
        if ([version]$number -ge [version]$current -or [version]$number -ge [version]$stable[0].Name) { continue }
        # Leave custom archives and folders containing any unrelated files alone.
        $expected = @('assets.win.json','RELEASES','releases.win.json',"Selkie-$number-full.nupkg",
            'Selkie-win-Portable.zip','Selkie-win-Setup.exe','SHA256SUMS.txt')
        $files = @(Get-ChildItem -LiteralPath $release.FullName -Force)
        if ($files.Count -eq $expected.Count -and !($files | Where-Object { $_.PSIsContainer -or $_.Name -notin $expected })) {
            $release.FullName
        }
    }
}

function Get-SelkieArtifacts {
    $artifacts = Join-Path $root 'artifacts'
    if (!(Test-SelkieOutputDirectory $root $artifacts)) { return }
    $guid = '[a-f0-9]{8}-(?:[a-f0-9]{4}-){3}[a-f0-9]{12}'
    $publish = Join-Path $artifacts 'publish'
    foreach ($item in Get-SelkieOutputFolders $publish '^\d+\.\d+\.\d+(-[a-z0-9.-]+)?-[a-f0-9]{32}$') {
        $item.FullName
    }
    # Disposable solution copies from packaging, validation and architecture checks.
    $copies = "^((package|rules|audit|check-35|checks42|suite32)-$guid|audit(42|43)-\d{13})$"
    foreach ($item in Get-SelkieOutputFolders $artifacts $copies) {
        if ([IO.File]::Exists((Join-Path $item.FullName 'Selkie.slnx'))) { $item.FullName }
    }
    $checks = @{
        "^verified-$guid$" = 'releases.win.json'
        "^verify-icons-$guid$" = 'Selkie.exe'
        '^portable-smoke-[a-f0-9]{32}$' = '.portable'
        '^db-smoke\d+$' = 'Selkie.App.exe'
        '^staging-vpk$' = 'releases.win.json'
        '^history431-\d{13}$' = 'generate.py'
    }
    foreach ($pattern in $checks.Keys) {
        foreach ($item in Get-SelkieOutputFolders $artifacts $pattern) {
            if ([IO.File]::Exists((Join-Path $item.FullName $checks[$pattern]))) { $item.FullName }
        }
    }
    $captures = "^((studio|gallery|ideas|memory34|git33|new32)-$guid|(final-)?gallery\d+[a-z]?)$"
    foreach ($item in Get-SelkieOutputFolders $artifacts $captures) {
        if (!(Get-ChildItem -LiteralPath $item.FullName -Force | Where-Object { $_.PSIsContainer -or $_.Extension -ne '.png' })) {
            $item.FullName
        }
    }
    foreach ($name in 'gallery/bin','gallery/obj','guide/bin','guide/obj','guide/mcp-check','guide/ready-check') {
        $folder = Join-Path $artifacts $name
        if (Test-SelkieOutputDirectory $root $folder) { $folder }
    }
    if ($Mode -ne 'Deep') { return }
    Get-SelkieOldReleases (Join-Path $artifacts 'releases')
    foreach ($item in Get-SelkieOutputFolders $artifacts '^v0\.\d+\.\d+$') {
        if ([IO.File]::Exists((Join-Path $item.FullName 'Selkie.App.exe'))) { $item.FullName }
    }
    foreach ($item in Get-SelkieOutputFolders (Join-Path $artifacts 'tools') '^vpk-\d+\.\d+\.\d+$') {
        $item.FullName
    }
    foreach ($name in 'pack-tools','tools700','guide/cli/node_modules') {
        $folder = Join-Path $artifacts $name
        if (Test-SelkieOutputDirectory $root $folder) { $folder }
    }
}

$targets = @(foreach ($project in $projects) {
    $relative = $project.Node.GetAttribute('Path').Replace('\','/')
    if ($relative -notmatch '^(src|tests|build)/[^/]+/[^/]+\.csproj$' -or
        $relative.Split('/') -contains '..' -or $relative.Split('/') -contains '.') {
        throw "Unexpected project entry $relative"
    }
    $projectFile = [IO.Path]::GetFullPath($relative, $root)
    if (!(Test-Path -LiteralPath $projectFile -PathType Leaf)) { throw "Missing $projectFile" }
    foreach ($leaf in 'bin','obj') {
        $target = Join-Path (Split-Path -Parent $projectFile) $leaf
        if (Test-SelkieOutputDirectory $root $target) { $target }
    }
})
if ($Mode -ne 'Standard') { $targets += @(Get-SelkieArtifacts) }
$targets = @($targets | Sort-Object -Unique)

# Check every target before the first deletion, including any forcibly tracked files.
if ($targets.Count -and (Test-Path -LiteralPath (Join-Path $root '.git'))) {
    $paths = @($targets | ForEach-Object { [IO.Path]::GetRelativePath($root, $_).Replace('\','/') + '/' })
    $tracked = git -C $root --literal-pathspecs ls-files -- @paths
    if ($LASTEXITCODE -or $tracked) { throw "Cannot clean tracked or unverifiable paths: $tracked" }
}
$sizes = @{}
[long]$total = 0
foreach ($target in $targets) {
    $sizes[$target] = Measure-SelkieOutputBytes $root $target
    $total += $sizes[$target]
}
$removed = 0
$failures = 0
foreach ($target in $targets) {
    if (!$Apply) { Write-Output ("Would remove {0} ({1:N1} MB)" -f $target, ($sizes[$target] / 1e6)); continue }
    if ($PSCmdlet.ShouldProcess($target, 'Remove generated Selkie output')) {
        if ((Measure-SelkieOutputBytes $root $target) -ne $sizes[$target]) { throw "Output changed. Retry cleanup: $target" }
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
Write-Output ("$Mode | Projects $($projects.Count) | Found $($targets.Count) | Selected {0:N2} GB | Removed $removed | Failed $failures" -f ($total / 1e9))
if (!$Apply) { Write-Output 'Preview only. Use -Apply to clean.' }
if ($failures) { throw 'Some outputs could not be removed. Close any process locking them and run again.' }
