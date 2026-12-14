param(
    [string]$AssetsPath = (Join-Path $PSScriptRoot '..\assets')
)

Add-Type -AssemblyName System.Drawing

function Fill-RoundedRectangle(
    [System.Drawing.Graphics]$Graphics,
    [System.Drawing.Brush]$Brush,
    [float]$X,
    [float]$Y,
    [float]$Width,
    [float]$Height,
    [float]$Radius)
{
    $path = [System.Drawing.Drawing2D.GraphicsPath]::new()
    $diameter = $Radius * 2
    $path.AddArc($X, $Y, $diameter, $diameter, 180, 90)
    $path.AddArc($X + $Width - $diameter, $Y, $diameter, $diameter, 270, 90)
    $path.AddArc($X + $Width - $diameter, $Y + $Height - $diameter, $diameter, $diameter, 0, 90)
    $path.AddArc($X, $Y + $Height - $diameter, $diameter, $diameter, 90, 90)
    $path.CloseFigure()
    $Graphics.FillPath($Brush, $path)
    $path.Dispose()
}

function New-AppIconBitmap([int]$Size, [bool]$Paused = $false)
{
    $bitmap = [System.Drawing.Bitmap]::new(
        $Size,
        $Size,
        [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    $graphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::HighQuality
    $graphics.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $graphics.Clear([System.Drawing.Color]::Transparent)
    $unit = $Size / 16.0

    $background = [System.Drawing.SolidBrush]::new([System.Drawing.Color]::FromArgb(255, 18, 31, 52))
    $card = [System.Drawing.SolidBrush]::new([System.Drawing.Color]::FromArgb(255, 248, 250, 255))
    $accent = [System.Drawing.SolidBrush]::new([System.Drawing.Color]::FromArgb(255, 91, 140, 255))
    $detail = [System.Drawing.SolidBrush]::new([System.Drawing.Color]::FromArgb(255, 53, 78, 117))
    Fill-RoundedRectangle $graphics $background (0.25 * $unit) (0.25 * $unit) (15.5 * $unit) (15.5 * $unit) (3.25 * $unit)
    Fill-RoundedRectangle $graphics $card (2.35 * $unit) (3.05 * $unit) (11.1 * $unit) (10.05 * $unit) (1.35 * $unit)
    $graphics.FillRectangle(
        $accent,
        [System.Drawing.RectangleF]::new(2.35 * $unit, 3.05 * $unit, 11.1 * $unit, 3.0 * $unit))
    $graphics.FillEllipse($card, 4.1 * $unit, 2.0 * $unit, 1.25 * $unit, 2.45 * $unit)
    $graphics.FillEllipse($card, 10.45 * $unit, 2.0 * $unit, 1.25 * $unit, 2.45 * $unit)

    foreach ($column in 0..2)
    {
        foreach ($row in 0..1)
        {
            $graphics.FillEllipse(
                $detail,
                (4.15 + ($column * 2.15)) * $unit,
                (7.35 + ($row * 2.05)) * $unit,
                1.05 * $unit,
                1.05 * $unit)
        }
    }

    $graphics.FillEllipse(
        $background,
        8.85 * $unit,
        8.85 * $unit,
        6.35 * $unit,
        6.35 * $unit)
    if ($Paused)
    {
        $graphics.FillEllipse(
            $detail,
            9.45 * $unit,
            9.45 * $unit,
            5.15 * $unit,
            5.15 * $unit)
        Fill-RoundedRectangle $graphics $card (10.65 * $unit) (10.55 * $unit) (0.9 * $unit) (3.0 * $unit) (0.35 * $unit)
        Fill-RoundedRectangle $graphics $card (12.45 * $unit) (10.55 * $unit) (0.9 * $unit) (3.0 * $unit) (0.35 * $unit)
    }
    else
    {
        $graphics.FillEllipse(
            $accent,
            9.45 * $unit,
            9.45 * $unit,
            5.15 * $unit,
            5.15 * $unit)
        Fill-RoundedRectangle $graphics $card (11.55 * $unit) (10.25 * $unit) (0.9 * $unit) (2.05 * $unit) (0.45 * $unit)
        Fill-RoundedRectangle $graphics $card (11.55 * $unit) (11.55 * $unit) (2.0 * $unit) (0.9 * $unit) (0.45 * $unit)
    }

    $background.Dispose()
    $card.Dispose()
    $accent.Dispose()
    $detail.Dispose()
    $graphics.Dispose()
    return $bitmap
}

New-Item -ItemType Directory -Force -Path $AssetsPath | Out-Null

$preview = New-AppIconBitmap 512 $false
$preview.Save(
    (Join-Path $AssetsPath 'AppIcon-Preview.png'),
    [System.Drawing.Imaging.ImageFormat]::Png)
$preview.Dispose()

$pausedPreview = New-AppIconBitmap 512 $true
$pausedPreview.Save(
    (Join-Path $AssetsPath 'AppIcon-Paused-Preview.png'),
    [System.Drawing.Imaging.ImageFormat]::Png)
$pausedPreview.Dispose()

$sizes = @(16, 20, 24, 32, 40, 48, 64, 96, 128, 256)
function Write-AppIcon([bool]$Paused, [string]$Name)
{
    $images = foreach ($size in $sizes)
    {
        $bitmap = New-AppIconBitmap $size $Paused
        $imageStream = [System.IO.MemoryStream]::new()
        $bitmap.Save($imageStream, [System.Drawing.Imaging.ImageFormat]::Png)
        $bitmap.Dispose()
        [PSCustomObject]@{
            Size = $size
            Bytes = $imageStream.ToArray()
        }
        $imageStream.Dispose()
    }

    $offset = 6 + (16 * $images.Count)
    $stream = [System.IO.MemoryStream]::new()
    $writer = [System.IO.BinaryWriter]::new($stream)
    $writer.Write([UInt16]0)
    $writer.Write([UInt16]1)
    $writer.Write([UInt16]$images.Count)
    foreach ($image in $images)
    {
        $dimension = if ($image.Size -eq 256) { 0 } else { $image.Size }
        $writer.Write([byte]$dimension)
        $writer.Write([byte]$dimension)
        $writer.Write([byte]0)
        $writer.Write([byte]0)
        $writer.Write([UInt16]1)
        $writer.Write([UInt16]32)
        $writer.Write([UInt32]$image.Bytes.Length)
        $writer.Write([UInt32]$offset)
        $offset += $image.Bytes.Length
    }
    foreach ($image in $images)
    {
        $writer.Write($image.Bytes)
    }
    $writer.Flush()
    [System.IO.File]::WriteAllBytes(
        (Join-Path $AssetsPath $Name),
        $stream.ToArray())
    $writer.Dispose()
    $stream.Dispose()
    Write-Output "Generated $(Join-Path $AssetsPath $Name) with $($images.Count) sizes."
}

Write-AppIcon $false 'AppIcon.ico'
Write-AppIcon $true 'AppIconPaused.ico'
