# Validate each component before traversing a generated directory. Resolve-Path alone
# would allow a junction beneath the checkout to redirect cleanup elsewhere.
function Test-SelkieOutputDirectory([string]$Root, [string]$Path) {
    $full = [IO.Path]::GetFullPath($Path)
    $prefix = $Root + [IO.Path]::DirectorySeparatorChar
    $comparison = if ($IsWindows) { [StringComparison]::OrdinalIgnoreCase } else { [StringComparison]::Ordinal }
    if (!$full.StartsWith($prefix, $comparison)) { throw "Output outside the checkout: $full" }
    $cursor = $Root
    foreach ($part in [IO.Path]::GetRelativePath($Root, $full).Split([IO.Path]::DirectorySeparatorChar)) {
        $cursor = [IO.Path]::Combine($cursor, $part)
        if (!(Test-Path -LiteralPath $cursor)) { return $false }
        $entry = Get-Item -LiteralPath $cursor -Force
        if (!$entry.PSIsContainer -or ($entry.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Refusing to traverse a link or non-directory at $cursor"
        }
    }
    return $true
}

function Measure-SelkieOutputBytes([string]$Root, [string]$Path) {
    if (!(Test-SelkieOutputDirectory $Root $Path)) { throw "Missing output: $Path" }
    $pending = [Collections.Generic.Stack[IO.DirectoryInfo]]::new()
    $pending.Push([IO.DirectoryInfo]::new($Path))
    [long]$bytes = 0
    while ($pending.Count) {
        foreach ($item in $pending.Pop().EnumerateFileSystemInfos()) {
            if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) {
                throw "Refusing to remove a tree containing a link at $($item.FullName)"
            }
            if ($item -is [IO.DirectoryInfo]) {
                $pending.Push($item)
            } else {
                if ($item.Extension -in '.mp4','.webm','.mov','.wmv','.mkv','.avi','.m4v') {
                    throw "Protected video found at $($item.FullName)"
                }
                $bytes += $item.Length
            }
        }
    }
    return $bytes
}
