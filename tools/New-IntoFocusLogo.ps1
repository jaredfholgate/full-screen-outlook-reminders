param(
    [string]$GeneratedLogoPath = (Join-Path $PSScriptRoot '..\assets\branding\Into-Focus-Generated-Source.png'),
    [string]$IconPath = (Join-Path $PSScriptRoot '..\assets\AppIcon-Preview.png'),
    [string]$OutputPath = (Join-Path $PSScriptRoot '..\assets\branding\Into-Focus-Logo.png')
)

Add-Type -AssemblyName System.Drawing

$generated = [System.Drawing.Bitmap]::FromFile($GeneratedLogoPath)
$icon = [System.Drawing.Bitmap]::FromFile($IconPath)
$canvas = [System.Drawing.Bitmap]::new(
    1500,
    300,
    [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
$graphics = [System.Drawing.Graphics]::FromImage($canvas)
$graphics.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
$graphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::HighQuality
$graphics.Clear([System.Drawing.Color]::Transparent)

$wordmarkBounds = [System.Drawing.Rectangle]::new(690, 230, 1305, 250)
$wordmark = $generated.Clone($wordmarkBounds, $generated.PixelFormat)
$graphics.DrawImage($icon, 24, 28, 244, 244)
$graphics.DrawImage($wordmark, 292, 58, 1180, 184)

New-Item -ItemType Directory -Force -Path (Split-Path $OutputPath -Parent) | Out-Null
$canvas.Save($OutputPath, [System.Drawing.Imaging.ImageFormat]::Png)

$graphics.Dispose()
$wordmark.Dispose()
$canvas.Dispose()
$icon.Dispose()
$generated.Dispose()
