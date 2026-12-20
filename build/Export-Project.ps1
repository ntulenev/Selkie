# Run only against trusted local .NET projects. Restore and publish execute build logic.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Repository,
    [Parameter(Mandatory)][string]$Project,
    [Parameter(Mandatory)][string]$Output
)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath $Repository).Path
function Read-ProjectGit {
    $value = git -C $root @args
    if ($LASTEXITCODE) { throw 'Git failed while preparing the release.' }
    $value
}
$head = Read-ProjectGit rev-parse HEAD
if (Read-ProjectGit status --porcelain) { throw 'Start with a clean checkout.' }
$tag = Read-ProjectGit describe --tags --exact-match --match 'v[0-9]*' HEAD
if ($tag -notmatch '^v(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)$') { throw 'Select a stable vX.Y.Z tag.' }
$projectPath = (Resolve-Path -LiteralPath (Join-Path $root $Project)).Path
$relative = [IO.Path]::GetRelativePath($root, $projectPath)
if ($relative.StartsWith('..') -or [IO.Path]::IsPathRooted($relative) -or $projectPath -notlike '*.csproj') {
    throw 'Select a .csproj in the tagged repository.'
}
$null = Read-ProjectGit --literal-pathspecs ls-files --error-unmatch -- $relative
$destination = Join-Path $Output "$tag-$([Guid]::NewGuid().ToString('N'))"
$publish = Join-Path $destination 'publish'
$null = New-Item -ItemType Directory -Path $publish
dotnet publish $projectPath -c Release "-p:Version=$($tag.Substring(1))" -o $publish
if ($LASTEXITCODE) { throw 'Publish failed.' }
if ((Read-ProjectGit rev-parse HEAD) -ne $head -or (Read-ProjectGit status --porcelain)) {
    throw 'Checkout changed during publish.'
}
$previous = Read-ProjectGit tag --merged HEAD --sort=-version:refname |
    Where-Object { $_ -match '^v\d+\.\d+\.\d+$' -and $_ -ne $tag } | Select-Object -First 1
$range = if ($previous) { "$previous..$head" } else { $head }
$notes = Read-ProjectGit log --first-parent '--format=- %s (%h)' $range
@("# $tag", '', $notes) | Set-Content -LiteralPath (Join-Path $publish 'ReleaseNotes.md') -Encoding utf8
$archive = Join-Path $destination "$tag.zip"
[IO.Compression.ZipFile]::CreateFromDirectory($publish, $archive)
Get-FileHash -LiteralPath $archive -Algorithm SHA256
