#requires -Version 7.0
[CmdletBinding()]
param([string]$OutputPath)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
. (Join-Path $PSScriptRoot 'OutputSafety.ps1')
$settings = [xml](Get-Content -Raw -LiteralPath (Join-Path $root 'Directory.Build.props'))
$version = $settings.Project.PropertyGroup.Version
$packages = [xml](Get-Content -Raw -LiteralPath (Join-Path $root 'Directory.Packages.props'))
$toolVersion = ($packages.Project.ItemGroup.PackageVersion | Where-Object Include -eq 'Velopack').Version
if (!$OutputPath) { $OutputPath = Join-Path $root "artifacts/releases/$version" }
$toolPath = Join-Path $root "artifacts/tools/vpk-$toolVersion"
$tool = Join-Path $toolPath 'vpk.exe'
if (!(Test-Path -LiteralPath $tool)) {
    dotnet tool install vpk --version $toolVersion --tool-path $toolPath
    if ($LASTEXITCODE) { throw 'Unable to install the pinned packaging tool.' }
}
if ($version -notmatch '^\d+\.\d+\.\d+(-[a-zA-Z0-9.-]+)?$') { throw "Invalid package version $version" }
$publishRoot = Join-Path $root 'artifacts/publish'
$null = Test-SelkieOutputDirectory $root $publishRoot
$publish = Join-Path $publishRoot "$version-$([guid]::NewGuid().ToString('N'))"
if (Test-Path -LiteralPath $publish) { throw "Publish directory already exists: $publish" }
$project = Join-Path $root 'src/Selkie.App/Selkie.App.csproj'
dotnet publish $project -c Release -r win-x64 --self-contained true -m:1 -o $publish -p:DebugType=None -v:q
if ($LASTEXITCODE) { throw 'Windows publication failed.' }
$exe = Join-Path $publish 'Selkie.App.exe'
if ((Get-Item -LiteralPath $exe).VersionInfo.FileVersion -ne "$version.0") { throw 'Incorrect executable version.' }
$probe = Start-Process -FilePath $exe -ArgumentList '--verify-package' -Wait -WindowStyle Hidden -PassThru
if ($probe.ExitCode -ne 0) { throw 'Packaged application initialization failed.' }
Copy-Item -LiteralPath (Join-Path $root 'LICENSE') -Destination (Join-Path $publish 'LICENSE.txt')
$icon = Join-Path $root 'assets/selkie.ico'
& $tool pack --icon $icon --packId Selkie --packTitle Selkie --packAuthors ntulenev --packVersion $version --packDir $publish --runtime win-x64 --mainExe Selkie.App.exe --outputDir $OutputPath
if ($LASTEXITCODE) { throw 'Velopack failed.' }
$files = Get-ChildItem -LiteralPath $OutputPath -File | Where-Object Name -ne 'SHA256SUMS.txt'
foreach ($pattern in '*Setup.exe', '*Portable.zip', '*-full.nupkg', 'releases.win.json') {
    if (!($files | Where-Object Name -like $pattern)) { throw "Missing $pattern" }
}
$feed = Get-Content -Raw -LiteralPath (Join-Path $OutputPath 'releases.win.json') | ConvertFrom-Json
$package = $feed.Assets | Where-Object { $_.Version -eq $version -and $_.Type -eq 'Full' }
if (!$package) { throw "Missing $version in update feed." }
$packageHash = Get-FileHash -LiteralPath (Join-Path $OutputPath $package.FileName) -Algorithm SHA256
if ($packageHash.Hash -ne $package.SHA256) { throw 'Invalid package hash in the update feed.' }
$portable = $files | Where-Object Name -like '*Portable.zip'
$archive = [System.IO.Compression.ZipFile]::OpenRead($portable.FullName)
try {
    foreach ($entry in 'Selkie.exe','Update.exe','current/Selkie.App.exe','current/coreclr.dll','current/sq.version') {
        if (!$archive.GetEntry($entry)) { throw "Missing portable file $entry" }
    }
} finally {
    $archive.Dispose()
}
$files | Sort-Object Name | ForEach-Object {
    $digest = Get-FileHash -Algorithm SHA256 -LiteralPath $_.FullName
    "$($digest.Hash.ToLowerInvariant())  $($_.Name)"
} | Set-Content -LiteralPath (Join-Path $OutputPath 'SHA256SUMS.txt') -Encoding ascii
# Retain a failed publish for diagnosis. Only remove this run's staging tree after
# package initialization, feed verification, archive inspection and checksumming.
$null = Measure-SelkieOutputBytes $root $publish
Remove-Item -LiteralPath $publish -Recurse -Force -ErrorAction Stop
Write-Output "Windows packages ready in $OutputPath"
