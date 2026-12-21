#Requires -Version 7.0
# Render the Windows taskbar and notification glyph at native sizes using WPF.
[CmdletBinding()]
param([string]$Destination = (Join-Path $PSScriptRoot '../assets/selkie-shell.ico'))

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationCore, WindowsBase
$shapes = [Windows.Media.Geometry]::Parse(@"
M 25,22 C 21,18 18,16 13,16 C 9,16 7,18 7,21 C 7,24 10,25 16,26
C 26,28 32,32 32,40 C 32,49 25,55 15,55 C 8,55 1,52 -3,47
L 4,40 C 7,44 11,46 16,46 C 20,46 22,44 22,41
C 22,38 19,37 13,36 C 3,34 -3,30 -3,22 C -3,13 4,7 14,7
C 21,7 27,10 31,15 Z
"@)
$tile = [Windows.Media.LinearGradientBrush]::new(
    [Windows.Media.ColorConverter]::ConvertFromString('#84F9F1'),
    [Windows.Media.ColorConverter]::ConvertFromString('#1CC7E2'), 65)
$ink = [Windows.Media.SolidColorBrush]::new([Windows.Media.ColorConverter]::ConvertFromString('#081B32'))
$sizes = 16, 20, 24, 32, 40, 48, 64, 128, 256
$frames = foreach ($size in $sizes) {
    $drawing = [Windows.Media.DrawingVisual]::new()
    $context = $drawing.RenderOpen()
    try {
        $context.PushTransform([Windows.Media.ScaleTransform]::new($size / 64, $size / 64))
        $context.DrawRoundedRectangle($tile, $null, [Windows.Rect]::new(0, 0, 64, 64), 16, 16)
        $context.PushTransform([Windows.Media.TranslateTransform]::new(17.5, 1))
        $context.DrawGeometry($ink, $null, $shapes)
    }
    finally { $context.Close() }

    $image = [Windows.Media.Imaging.RenderTargetBitmap]::new($size, $size, 96, 96, [Windows.Media.PixelFormats]::Pbgra32)
    $image.Render($drawing)
    $encoder = [Windows.Media.Imaging.PngBitmapEncoder]::new()
    $encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($image))
    $buffer = [IO.MemoryStream]::new()
    try {
        $encoder.Save($buffer)
        [pscustomobject]@{ Pixels = $size; Bytes = $buffer.ToArray() }
    }
    finally { $buffer.Dispose() }
}

# ICO uses zero for a dimension of 256 pixels and one directory entry per image.
$headerBytes = 6
$entryBytes = 16
$offset = $headerBytes + $entryBytes * $frames.Count
$writer = [IO.BinaryWriter]::new([IO.File]::Create($Destination))
try {
    $writer.Write([uint16]0)
    $writer.Write([uint16]1)
    $writer.Write([uint16]$frames.Count)
    foreach ($frame in $frames) {
        $dimension = [byte]($frame.Pixels % 256)
        $writer.Write($dimension)
        $writer.Write($dimension)
        $writer.Write([uint16]0)
        $writer.Write([uint16]1)
        $writer.Write([uint16]32)
        $writer.Write([uint32]$frame.Bytes.Length)
        $writer.Write([uint32]$offset)
        $offset += $frame.Bytes.Length
    }
    foreach ($frame in $frames) { $writer.Write($frame.Bytes) }
}
finally { $writer.Dispose() }
