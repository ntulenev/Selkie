#requires -Version 7.0
# Run against a disposable checkout with no external testing dependencies.
$ErrorActionPreference = 'Stop'
$parent = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
$name = "Selkie-clean-$([guid]::NewGuid().ToString('N'))"
$sandbox = Join-Path $parent $name
$clean = Join-Path $sandbox 'build/Clean.ps1'

function New-SelkieFixtureFile([string]$Relative, [string]$Content = 'sample') {
    $file = Join-Path $sandbox $Relative
    $null = [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($file))
    [IO.File]::WriteAllText($file, $Content)
}

function Assert-SelkieFixture([string]$Relative, [bool]$Exists) {
    if ((Test-Path -LiteralPath (Join-Path $sandbox $Relative)) -ne $Exists) {
        throw "Unexpected cleanup result for $Relative, expected existence $Exists"
    }
}

function Assert-SelkieRefusal([string]$Reason) {
    try { & $clean -Mode Deep -Apply | Out-Null }
    catch {
        if ($_.Exception.Message -notmatch $Reason) { throw }
        return
    }
    throw "Expected a refusal matching $Reason"
}

$null = New-Item -ItemType Directory -Path $sandbox
try {
    New-SelkieFixtureFile 'Selkie.slnx' '<Solution><Project Path="src/App/App.csproj"/></Solution>'
    New-SelkieFixtureFile 'Directory.Build.props' '<Project><PropertyGroup><Version>10.0.0</Version></PropertyGroup></Project>'
    New-SelkieFixtureFile 'src/App/App.csproj'
    New-SelkieFixtureFile 'src/App/bin/output.dll'
    New-SelkieFixtureFile 'src/App/obj/cache'
    $null = New-Item -ItemType Directory -Path (Join-Path $sandbox 'build')
    foreach ($script in 'Clean.ps1','OutputSafety.ps1') {
        Copy-Item -LiteralPath (Join-Path $PSScriptRoot $script) -Destination (Join-Path $sandbox 'build')
    }
    $staging = "artifacts/publish/9.0.0-$([guid]::NewGuid().ToString('N'))"
    $copy = "artifacts/package-$([guid]::NewGuid())"
    New-SelkieFixtureFile "$staging/Selkie.App.exe"
    New-SelkieFixtureFile "$copy/Selkie.slnx"
    New-SelkieFixtureFile 'artifacts/tools/vpk-1.2.3/vpk.exe'
    New-SelkieFixtureFile 'artifacts/Selkie-5.0.0-Intro/intro.mp4'
    New-SelkieFixtureFile 'artifacts/package-mine/notes.txt'
    New-SelkieFixtureFile 'artifacts/guide/tasks.json'
    foreach ($v in '8.0.0','9.0.0','10.0.0') {
        foreach ($file in 'assets.win.json','RELEASES','releases.win.json',"Selkie-$v-full.nupkg",
            'Selkie-win-Portable.zip','Selkie-win-Setup.exe','SHA256SUMS.txt') {
            New-SelkieFixtureFile "artifacts/releases/$v/$file"
        }
    }
    New-SelkieFixtureFile 'artifacts/releases/8.0.0/notes.txt'
    & $clean -Mode Deep | Out-Null
    & $clean -Mode Deep -Apply -WhatIf | Out-Null
    Assert-SelkieFixture 'src/App/bin' $true
    Assert-SelkieFixture $staging $true
    New-SelkieFixtureFile "$staging/intro.mp4"
    Assert-SelkieRefusal 'Protected video'
    Assert-SelkieFixture $copy $true
    Remove-Item -LiteralPath (Join-Path $sandbox "$staging/intro.mp4")
    if ($IsWindows) {
        $link = Join-Path $sandbox "$copy/junction"
        $null = New-Item -ItemType Junction -Path $link -Target (Join-Path $sandbox 'artifacts/guide')
        try { Assert-SelkieRefusal 'containing a link' }
        finally { Remove-Item -LiteralPath $link }
    }
    & $clean -Apply | Out-Null
    Assert-SelkieFixture 'src/App/bin' $false
    Assert-SelkieFixture 'src/App/obj' $false
    Assert-SelkieFixture $staging $true
    & $clean -Mode Artifacts -Apply | Out-Null
    Assert-SelkieFixture $copy $false
    Assert-SelkieFixture $staging $false
    Assert-SelkieFixture 'artifacts/releases/9.0.0' $true
    Assert-SelkieFixture 'artifacts/tools/vpk-1.2.3' $true
    & $clean -Mode Deep -Apply | Out-Null
    Assert-SelkieFixture 'artifacts/releases/9.0.0' $false
    Assert-SelkieFixture 'artifacts/tools/vpk-1.2.3' $false
    Assert-SelkieFixture 'artifacts/releases/10.0.0/SHA256SUMS.txt' $true
    Assert-SelkieFixture 'artifacts/releases/8.0.0/notes.txt' $true
    Assert-SelkieFixture 'artifacts/Selkie-5.0.0-Intro/intro.mp4' $true
    Assert-SelkieFixture 'artifacts/package-mine/notes.txt' $true
    Assert-SelkieFixture 'artifacts/guide/tasks.json' $true
    git -C $sandbox init --quiet
    if ($LASTEXITCODE) { throw 'Fixture Git init failed.' }
    New-SelkieFixtureFile 'src/App/bin/tracked.txt'
    git -C $sandbox add -f -- src/App/bin/tracked.txt
    if ($LASTEXITCODE) { throw 'Fixture Git add failed.' }
    Assert-SelkieRefusal 'tracked'
    Assert-SelkieFixture 'src/App/bin/tracked.txt' $true
    Write-Output 'Cleanup checks passed.'
} finally {
    $folder = Get-Item -LiteralPath $sandbox -Force
    if ($folder.Parent.FullName -ne [IO.DirectoryInfo]::new($parent).FullName.TrimEnd([IO.Path]::DirectorySeparatorChar) -or
        $folder.Name -ne $name -or ($folder.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw "Unexpected test directory: $sandbox"
    }
    Remove-Item -LiteralPath $folder.FullName -Recurse -Force
}
